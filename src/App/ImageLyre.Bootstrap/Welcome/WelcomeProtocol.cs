using System.Text;
using System.Text.Json;

namespace ImageLyre.Bootstrap.Welcome;

/// <summary>启动画面进程与主程序之间的单行文本协议，Welcome 工程用源码链接共享本文件。</summary>
/// <remarks>
/// <para>
/// 行格式只有三种：<c>MESSAGE &lt;base64&gt;</c>、<c>READY</c> 与 <c>FAILED &lt;base64&gt;</c>；管道名为
/// <c>imagelyre.welcome.&lt;session&gt;</c>，会话由 Welcome 生成、主程序通过 <c>--session</c> 接收。
/// base64 承载 UTF-8 文本，避免状态或异常消息里的换行破坏单行协议。
/// </para>
/// <para>
/// 本文件不引用任何 ImageLyre 或 UI 类型，因此 Welcome 可以只链接它而不引用 Bootstrap 工程；
/// 三端管道统一使用 <c>NamedPipeServerStream</c>/<c>NamedPipeClientStream</c>。
/// </para>
/// </remarks>
public static class WelcomeProtocol
{
    private static readonly JsonSerializerOptions s_jsonOptions = new(JsonSerializerDefaults.Web);

    /// <summary>主程序接收的会话参数名。</summary>
    public const string SessionOption = "--session";

    /// <summary>主程序接收的启动画面进程 Id 参数名。</summary>
    public const string SplashPidOption = "--splash-pid";

    /// <summary>进度消息行前缀。</summary>
    public const string MessagePrefix = "MESSAGE ";

    /// <summary>主窗体就绪行。</summary>
    public const string Ready = "READY";

    /// <summary>失败消息行前缀。</summary>
    public const string FailedPrefix = "FAILED ";

    /// <summary>实际日志目录与回退原因的消息行前缀。</summary>
    public const string LogDirectoryPrefix = "LOGDIR ";

    /// <summary>固定启动载荷文件名。</summary>
    public const string StartupPayloadFileName = "startup-last.json";

    /// <summary>固定启动载荷 schema。</summary>
    public const string StartupPayloadSchema = "lyre.startup/v1";

    /// <summary>固定启动载荷的默认路径。</summary>
    public static string DefaultStartupPayloadPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "ImageLyre",
        StartupPayloadFileName);

    /// <summary>按会话生成命名管道名。</summary>
    /// <param name="session">Welcome 生成的会话标识，不得为空白。</param>
    /// <returns>形如 <c>imagelyre.welcome.&lt;session&gt;</c> 的管道名。</returns>
    public static string PipeName(string session)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(session);
        return $"imagelyre.welcome.{session}";
    }

    /// <summary>把文本编码为 base64 行载荷。</summary>
    /// <param name="text">任意 UTF-8 文本。</param>
    /// <returns>base64 字符串。</returns>
    public static string Encode(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return Convert.ToBase64String(Encoding.UTF8.GetBytes(text));
    }

    /// <summary>把 base64 行载荷解码为文本。</summary>
    /// <param name="payload">base64 字符串。</param>
    /// <returns>UTF-8 文本；载荷非法时返回空串，由调用方按协议错误处理。</returns>
    public static string Decode(string? payload)
    {
        if (string.IsNullOrWhiteSpace(payload))
            return string.Empty;

        try
        {
            return Encoding.UTF8.GetString(Convert.FromBase64String(payload));
        }
        catch (FormatException)
        {
            return string.Empty;
        }
    }

    /// <summary>构造进度消息行。</summary>
    public static string MessageLine(string text) => MessagePrefix + Encode(text);

    /// <summary>构造失败消息行。</summary>
    public static string FailedLine(string reason) => FailedPrefix + Encode(reason);

    /// <summary>构造实际日志目录与回退原因的消息行。</summary>
    /// <param name="logDirectory">宿主实际使用的日志目录，不得为空白。</param>
    /// <param name="fallbackReason">日志目录回退原因；未回退时为 <see langword="null"/>。</param>
    /// <returns>以 <see cref="LogDirectoryPrefix"/> 开头的单行协议文本。</returns>
    public static string LogDirectoryLine(string logDirectory, string? fallbackReason = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(logDirectory);
        string payload = JsonSerializer.Serialize(
            new WelcomeLogLocationPayload(logDirectory, fallbackReason),
            s_jsonOptions);
        return LogDirectoryPrefix + Encode(payload);
    }

    /// <summary>解析实际日志目录消息行。</summary>
    /// <param name="line">协议行。</param>
    /// <param name="location">解析成功时的日志位置；失败时为 <see langword="null"/>。</param>
    /// <returns>是否为合法的日志目录消息行。</returns>
    public static bool TryParseLogDirectoryLine(string? line, out WelcomeLogLocation? location)
    {
        location = null;
        if (string.IsNullOrWhiteSpace(line) ||
            !line.StartsWith(LogDirectoryPrefix, StringComparison.Ordinal))
        {
            return false;
        }

        string json = Decode(line[LogDirectoryPrefix.Length..]);
        if (string.IsNullOrWhiteSpace(json))
            return false;

        try
        {
            using JsonDocument document = JsonDocument.Parse(json);
            JsonElement root = document.RootElement;
            string? logDirectory = TryGetString(root, "logDirectory");
            if (string.IsNullOrWhiteSpace(logDirectory))
                return false;

            location = new WelcomeLogLocation(
                logDirectory,
                TryGetString(root, "fallbackReason"));
            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    /// <summary>按固定路径读取最后一次启动载荷的失败摘要；失败时不抛出。</summary>
    /// <param name="path">载荷路径；为 <see langword="null"/> 或空白时使用 <see cref="DefaultStartupPayloadPath"/>。</param>
    /// <returns>读取到的摘要；文件缺失、损坏或 schema 不匹配时以 <see cref="WelcomeStartupSummary.Available"/> 为假并带上最小原因。</returns>
    public static WelcomeStartupSummary ReadStartupSummary(string? path = null)
    {
        string filePath = string.IsNullOrWhiteSpace(path) ? DefaultStartupPayloadPath : path;
        try
        {
            if (!File.Exists(filePath))
                return Unavailable("启动载荷不存在。");

            byte[] bytes = File.ReadAllBytes(filePath);
            using JsonDocument document = JsonDocument.Parse(bytes);
            JsonElement root = document.RootElement;
            if (!string.Equals(TryGetString(root, "schema"), StartupPayloadSchema, StringComparison.Ordinal))
                return Unavailable("启动载荷 schema 不匹配。");

            return new WelcomeStartupSummary(
                Available: true,
                Succeeded: TryGetBoolean(root, "success") ?? false,
                LaunchId: TryGetString(root, "launchId"),
                RootCauseType: TryGetString(root, "rootCauseType"),
                RootCauseMessage: TryGetString(root, "rootCauseMessage"),
                FailedStepId: TryGetString(root, "failedStepId"),
                LogDirectory: TryGetString(root, "logDirectory"),
                LogDirectoryFallbackReason: TryGetString(root, "logDirectoryFallbackReason"),
                StartupReportPath: TryGetString(root, "startupReportPath"),
                BuildHash: TryGetString(root, "buildHash"),
                ReadError: null);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException
                                       or JsonException or NotSupportedException)
        {
            return Unavailable($"读取启动载荷失败：{ex.Message}");
        }
    }

    /// <summary>把启动摘要与日志位置组合成失败面可显示的最小文本。</summary>
    /// <param name="summary">读取到的启动摘要，不得为 <see langword="null"/>。</param>
    /// <param name="logDirectory">管道或调用方提供的实际日志目录；为 <see langword="null"/> 时取摘要中的目录。</param>
    /// <param name="fallbackReason">日志目录回退原因；为 <see langword="null"/> 时取摘要中的原因。</param>
    /// <returns>包含根因、失败步骤、日志目录与回退原因的多行文本。</returns>
    public static string FormatFailureDetail(
        WelcomeStartupSummary summary,
        string? logDirectory = null,
        string? fallbackReason = null)
    {
        ArgumentNullException.ThrowIfNull(summary);
        var builder = new StringBuilder();
        if (summary.Available)
        {
            if (!string.IsNullOrWhiteSpace(summary.RootCauseType) ||
                !string.IsNullOrWhiteSpace(summary.RootCauseMessage))
            {
                builder.AppendLine($"根因：{summary.RootCauseType ?? "未知"}：{summary.RootCauseMessage ?? "无消息"}");
            }

            if (!string.IsNullOrWhiteSpace(summary.FailedStepId))
                builder.AppendLine($"失败步骤：{summary.FailedStepId}");
            if (!string.IsNullOrWhiteSpace(summary.BuildHash))
                builder.AppendLine($"构建：{summary.BuildHash}");
        }
        else
        {
            builder.AppendLine($"启动载荷不可用：{summary.ReadError ?? "未知原因。"}");
        }

        string? actualLogDirectory = string.IsNullOrWhiteSpace(logDirectory)
            ? summary.LogDirectory
            : logDirectory;
        builder.AppendLine($"实际日志目录：{actualLogDirectory ?? "未知。"}");
        string? actualFallbackReason = string.IsNullOrWhiteSpace(fallbackReason)
            ? summary.LogDirectoryFallbackReason
            : fallbackReason;
        if (!string.IsNullOrWhiteSpace(actualFallbackReason))
            builder.AppendLine($"日志回退原因：{actualFallbackReason}");

        return builder.ToString().TrimEnd();
    }

    private static WelcomeStartupSummary Unavailable(string error) =>
        new(
            Available: false,
            Succeeded: false,
            LaunchId: null,
            RootCauseType: null,
            RootCauseMessage: null,
            FailedStepId: null,
            LogDirectory: null,
            LogDirectoryFallbackReason: null,
            StartupReportPath: null,
            BuildHash: null,
            ReadError: error);

    private static string? TryGetString(JsonElement element, string propertyName) =>
        element.TryGetProperty(propertyName, out JsonElement value) &&
        value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    private static bool? TryGetBoolean(JsonElement element, string propertyName) =>
        element.TryGetProperty(propertyName, out JsonElement value) &&
        value.ValueKind is JsonValueKind.True or JsonValueKind.False
            ? value.GetBoolean()
            : null;

    private sealed record WelcomeLogLocationPayload(string LogDirectory, string? FallbackReason);
}

/// <summary>实际日志目录与回退原因。</summary>
/// <param name="LogDirectory">宿主实际使用的日志目录。</param>
/// <param name="FallbackReason">日志目录回退原因；未回退时为 <see langword="null"/>。</param>
public sealed record WelcomeLogLocation(string LogDirectory, string? FallbackReason);

/// <summary>Welcome 读取到的最小启动失败摘要。</summary>
/// <param name="Available">是否成功读取并校验启动载荷。</param>
/// <param name="Succeeded">启动载荷记录的是否为成功启动。</param>
/// <param name="LaunchId">启动标识。</param>
/// <param name="RootCauseType">根因异常类型。</param>
/// <param name="RootCauseMessage">根因消息。</param>
/// <param name="FailedStepId">首个失败步骤标识。</param>
/// <param name="LogDirectory">宿主实际使用的日志目录。</param>
/// <param name="LogDirectoryFallbackReason">日志目录回退原因。</param>
/// <param name="StartupReportPath">最后一次启动报告路径。</param>
/// <param name="BuildHash">构建哈希。</param>
/// <param name="ReadError">读取失败时的最小原因。</param>
public sealed record WelcomeStartupSummary(
    bool Available,
    bool Succeeded,
    string? LaunchId,
    string? RootCauseType,
    string? RootCauseMessage,
    string? FailedStepId,
    string? LogDirectory,
    string? LogDirectoryFallbackReason,
    string? StartupReportPath,
    string? BuildHash,
    string? ReadError);
