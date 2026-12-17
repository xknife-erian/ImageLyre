using System.Globalization;
using System.Text;
using System.Text.Json;

namespace ImageLyre.Contracts.Diagnostics;

/// <summary>自检支持包导出的选项。</summary>
/// <param name="IncludeLogTail">是否显式勾选日志尾；默认不包含原始日志正文。</param>
/// <param name="MaxLogLines">日志尾最多包含的行数。</param>
/// <param name="MaxLogBytes">日志尾最多包含的 UTF-8 字节数。</param>
/// <param name="MaxTotalBytes">支持包总量的上限，默认与 SYS-005 的 20 MB 口径一致。</param>
public sealed record SelfCheckSupportPackageOptions(
    bool IncludeLogTail = false,
    int MaxLogLines = 200,
    int MaxLogBytes = 64 * 1024,
    long MaxTotalBytes = SelfCheckReportFormatter.MaxSupportPackageBytes)
{
    /// <summary>默认导出选项：不包含日志尾，20 MB 总量上限。</summary>
    public static SelfCheckSupportPackageOptions Default { get; } = new();
}

/// <summary>支持包预览结果：尚未落盘，可由调用方展示内容、限制与问题后再决定写出。</summary>
/// <param name="FileName">带时间戳与构建哈希的安全文件名。</param>
/// <param name="Content">脱敏后的支持包 JSON 内容。</param>
/// <param name="TotalBytes">内容 UTF-8 字节数。</param>
/// <param name="IncludesLogTail">内容是否包含日志尾。</param>
/// <param name="LogTruncated">日志尾是否因行数、字节或总量上限发生截断。</param>
/// <param name="LogLineCount">实际包含的日志行数。</param>
/// <param name="LogByteCount">实际包含的日志行 UTF-8 字节数。</param>
/// <param name="Issues">导出阶段的封闭诊断问题。</param>
public sealed record SelfCheckSupportPackagePreview(
    string FileName,
    string Content,
    long TotalBytes,
    bool IncludesLogTail,
    bool LogTruncated,
    int LogLineCount,
    int LogByteCount,
    IReadOnlyList<SelfCheckIssue> Issues)
{
    /// <summary>预览是否没有阻断写出的 <c>LYRE-SELF-005</c> 问题。</summary>
    public bool Success => Issues.All(issue =>
        !string.Equals(issue.Code, SelfCheckDiagnosticCodes.ReportWriteFailed, StringComparison.Ordinal));
}

/// <summary>支持包写出的结果。</summary>
/// <param name="Success">是否成功写出。</param>
/// <param name="FilePath">写出成功时的完整路径；失败时为 <see langword="null"/>。</param>
/// <param name="ErrorCode">失败时的封闭诊断码，取 <c>LYRE-SELF-005</c>；成功时为 <see langword="null"/>。</param>
/// <param name="Reason">失败原因。</param>
/// <param name="Issues">失败时的结构化问题。</param>
public sealed record SelfCheckReportWriteResult(
    bool Success,
    string? FilePath,
    string? ErrorCode,
    string? Reason,
    IReadOnlyList<SelfCheckIssue>? Issues = null);

/// <summary>自检脱敏摘要与支持包的纯格式化器；原始快照不直接对外输出。</summary>
/// <remarks>
/// <para>
/// 摘要默认不含原始日志正文，脱敏用户名、主机名、会话与路径；支持包只有在调用方显式勾选日志尾后才包含
/// 经过同一脱敏与上限裁剪的日志行，原始命令行参数不导出，只保留无路径、无会话值的模式开关。
/// </para>
/// <para>
/// 写出支持包时要求调用方先取得预览并显式传入，使用 UTF-8 与同目录临时文件原子替换；失败返回
/// <c>LYRE-SELF-005</c> 而不抛出，调用方展示本地化原因。
/// </para>
/// </remarks>
public static class SelfCheckReportFormatter
{
    private static readonly HashSet<string> s_modeSwitches = new(StringComparer.Ordinal)
    {
        "--dev",
        "--version",
        "--help",
        "--plugins",
        "--platform",
        "plugins",
        "platform",
        "--text",
    };

    private static readonly JsonSerializerOptions s_jsonOptions = new(JsonSerializerDefaults.Web);

    /// <summary>支持包默认总量上限，单位字节。</summary>
    public const long MaxSupportPackageBytes = 20L * 1024 * 1024;

    /// <summary>过滤出可报告的模式开关，丢弃路径、会话值与未知参数。</summary>
    /// <param name="arguments">原始命令行参数；允许为 <see langword="null"/>。</param>
    /// <returns>只含白名单模式开关的列表。</returns>
    public static IReadOnlyList<string> FilterModeSwitches(IEnumerable<string>? arguments)
    {
        if (arguments is null)
            return [];

        var result = new List<string>();
        foreach (string argument in arguments)
        {
            if (!s_modeSwitches.Contains(argument))
                continue;
            if (argument.Contains('/') ||
                argument.Contains('\\') ||
                argument.Contains(':'))
            {
                continue;
            }

            result.Add(argument);
        }

        return result;
    }

    /// <summary>把快照格式化为脱敏的公共摘要 JSON。</summary>
    /// <param name="snapshot">宿主自检快照，不得为 <see langword="null"/>。</param>
    /// <returns>schema 为 <c>lyre.selfcheck/v1</c> 的脱敏 JSON。</returns>
    public static string FormatSummaryJson(SelfCheckSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ReportDocument document = CreateDocument(snapshot, logTail: null, includesLogTail: false);
        return JsonSerializer.Serialize(document, s_jsonOptions);
    }

    /// <summary>把快照格式化为脱敏的可读文本摘要。</summary>
    /// <param name="snapshot">宿主自检快照，不得为 <see langword="null"/>。</param>
    /// <returns>不含原始日志正文与原始参数的多行文本。</returns>
    public static string FormatSummaryText(SelfCheckSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        string session = string.IsNullOrWhiteSpace(snapshot.SessionId)
            ? "未关联 Welcome 会话"
            : "已关联 Welcome 会话（已脱敏）";
        var builder = new StringBuilder();
        builder.AppendLine("自检摘要（lyre.selfcheck/v1）");
        builder.AppendLine($"采集时间: {snapshot.CapturedAt:O}");
        builder.AppendLine($"启动标识: {snapshot.LaunchId}");
        builder.AppendLine($"应用: {snapshot.AppVersion}（{snapshot.BuildConfig}，{snapshot.BuildHash ?? "构建哈希不可用"}）");
        builder.AppendLine($"Git: {snapshot.GitCommit ?? "未知"} / {snapshot.GitBranch ?? "未知"}");
        builder.AppendLine($"{session}");
        builder.AppendLine($"运行环境: {snapshot.OsDescription} / {snapshot.RuntimeVersion} / {snapshot.ProcessArchitecture}");
        builder.AppendLine($"进程: {snapshot.ProcessId}，工作集 {snapshot.WorkingSetBytes} 字节，线程 {snapshot.ThreadCount}");
        builder.AppendLine($"启动耗时: {snapshot.StartupElapsedMs.ToString("F1", CultureInfo.InvariantCulture)} 毫秒");
        builder.AppendLine($"日志目录: {Redact(snapshot.LogDirectory, snapshot.SessionId) ?? "不可用"}");
        builder.AppendLine($"最近日志: {Redact(snapshot.RecentLogFile, snapshot.SessionId) ?? "不可用"}");
        if (snapshot.StartupSteps.Count > 0)
        {
            builder.AppendLine("启动步骤:");
            foreach (StartupStepSnapshot step in snapshot.StartupSteps)
            {
                builder.AppendLine(
                    $"- {step.Id} [{step.Group}/{step.Phase}/{step.Outcome}] {step.ElapsedMs.ToString("F1", CultureInfo.InvariantCulture)} 毫秒");
            }
        }

        if (snapshot.Issues.Count > 0)
        {
            builder.AppendLine("问题:");
            foreach (SelfCheckIssue issue in snapshot.Issues)
            {
                builder.AppendLine(
                    $"- {issue.Code} {Redact(issue.Message, snapshot.SessionId)}"
                    + (issue.Field is null ? string.Empty : $"（字段 {issue.Field}）"));
            }
        }

        return builder.ToString();
    }

    /// <summary>构造支持包预览；不写出文件。</summary>
    /// <param name="snapshot">宿主自检快照，不得为 <see langword="null"/>。</param>
    /// <param name="logTail">要包含的日志尾；未勾选日志时忽略。</param>
    /// <param name="options">导出上限与日志勾选选项；为 <see langword="null"/> 时使用默认值。</param>
    /// <returns>预览内容、大小与问题列表。</returns>
    public static SelfCheckSupportPackagePreview PreviewSupportPackage(
        SelfCheckSnapshot snapshot,
        LogTailResult? logTail,
        SelfCheckSupportPackageOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        options ??= SelfCheckSupportPackageOptions.Default;
        ValidateOptions(options);

        var issues = new List<SelfCheckIssue>();
        var selectedLines = new List<string>();
        LogTailResult? trimmedTail = null;
        bool includesLogTail = options.IncludeLogTail;
        bool logTruncated = false;
        int logByteCount = 0;

        if (includesLogTail)
        {
            if (logTail is null)
            {
                issues.Add(new SelfCheckIssue(
                    SelfCheckDiagnosticCodes.LogUnavailable,
                    "尚未读取日志尾，支持包不包含日志。",
                    "LogTail"));
            }
            else
            {
                (selectedLines, logByteCount, logTruncated) = TrimLogTail(
                    logTail,
                    options.MaxLogLines,
                    options.MaxLogBytes);
                if (logTruncated)
                {
                    issues.Add(new SelfCheckIssue(
                        SelfCheckDiagnosticCodes.LogUnavailable,
                        "日志尾已按行数或字节上限截断。",
                        "LogTail"));
                }

                LogTailResult redactedTail = logTail with
                {
                    LogFile = Redact(logTail.LogFile, snapshot.SessionId),
                    Lines = [.. selectedLines.Select(line => Redact(line, snapshot.SessionId) ?? string.Empty)],
                    Truncated = logTail.Truncated || logTruncated,
                    Reason = Redact(logTail.Reason, snapshot.SessionId),
                };
                trimmedTail = redactedTail;
                if (!redactedTail.Available)
                {
                    issues.Add(new SelfCheckIssue(
                        SelfCheckDiagnosticCodes.LogUnavailable,
                        redactedTail.Reason ?? "日志尾不可用。",
                        "LogTail"));
                }
            }
        }

        ReportDocument document = CreateDocument(snapshot, trimmedTail, includesLogTail);
        string content = JsonSerializer.Serialize(document, s_jsonOptions);
        long totalBytes = Encoding.UTF8.GetByteCount(content);

        while (includesLogTail && totalBytes > options.MaxTotalBytes && selectedLines.Count > 0)
        {
            selectedLines.RemoveAt(0);
            logTruncated = true;
            logByteCount = Encoding.UTF8.GetByteCount(string.Join('\n', selectedLines));
            if (trimmedTail is not null)
            {
                trimmedTail = trimmedTail with
                {
                    Lines = [.. selectedLines.Select(line => Redact(line, snapshot.SessionId) ?? string.Empty)],
                    Truncated = true,
                };
            }

            document = CreateDocument(snapshot, trimmedTail, includesLogTail);
            content = JsonSerializer.Serialize(document, s_jsonOptions);
            totalBytes = Encoding.UTF8.GetByteCount(content);
        }

        if (totalBytes > options.MaxTotalBytes)
        {
            issues.Add(new SelfCheckIssue(
                SelfCheckDiagnosticCodes.ReportWriteFailed,
                "支持包超过总量上限，未导出。",
                "SupportPackage"));
        }

        if (includesLogTail && logTruncated && issues.All(issue =>
                !string.Equals(issue.Code, SelfCheckDiagnosticCodes.LogUnavailable, StringComparison.Ordinal)))
        {
            issues.Add(new SelfCheckIssue(
                SelfCheckDiagnosticCodes.LogUnavailable,
                "日志尾已按支持包上限截断。",
                "LogTail"));
        }

        var filename = CreateFileName(snapshot);
        return new SelfCheckSupportPackagePreview(
            filename,
            content,
            totalBytes,
            includesLogTail,
            logTruncated,
            selectedLines.Count,
            logByteCount,
            issues);
    }

    /// <summary>把已预览的支持包原子写入指定目录。</summary>
    /// <param name="preview">由 <see cref="PreviewSupportPackage"/> 取得的预览，不得为 <see langword="null"/>。</param>
    /// <param name="outputDirectory">输出目录，不得为空白。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>写出结果；失败时返回 <c>LYRE-SELF-005</c>。</returns>
    public static Task<SelfCheckReportWriteResult> WriteSupportPackageAsync(
        SelfCheckSupportPackagePreview preview,
        string outputDirectory,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(preview);
        ArgumentException.ThrowIfNullOrWhiteSpace(outputDirectory);
        cancellationToken.ThrowIfCancellationRequested();

        if (!preview.Success)
        {
            return Task.FromResult(Failure(
                preview.Issues.FirstOrDefault(issue =>
                    string.Equals(issue.Code, SelfCheckDiagnosticCodes.ReportWriteFailed, StringComparison.Ordinal))?.Message
                ?? "支持包预览包含阻断写出的问题。",
                preview.Issues));
        }

        byte[] bytes = Encoding.UTF8.GetBytes(preview.Content);
        if (bytes.Length > MaxSupportPackageBytes)
            return Task.FromResult(Failure("支持包超过 20 MB 总量上限。", []));
        if (!string.Equals(Path.GetFileName(preview.FileName), preview.FileName, StringComparison.Ordinal))
            return Task.FromResult(Failure("支持包文件名非法。", []));

        return WriteAtomicallyAsync(preview.FileName, bytes, outputDirectory, cancellationToken);
    }

    private static async Task<SelfCheckReportWriteResult> WriteAtomicallyAsync(
        string fileName,
        byte[] bytes,
        string outputDirectory,
        CancellationToken cancellationToken)
    {
        string? temporaryPath = null;
        try
        {
            Directory.CreateDirectory(outputDirectory);
            string filePath = Path.Combine(outputDirectory, fileName);
            temporaryPath = Path.Combine(
                outputDirectory,
                $"{fileName}.{Guid.NewGuid():N}.tmp");
            await using (var stream = new FileStream(
                             temporaryPath,
                             FileMode.CreateNew,
                             FileAccess.Write,
                             FileShare.None,
                             4096,
                             FileOptions.Asynchronous | FileOptions.WriteThrough))
            {
                await stream.WriteAsync(bytes, cancellationToken).ConfigureAwait(false);
                await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
                stream.Flush(flushToDisk: true);
            }

            File.Move(temporaryPath, filePath, overwrite: true);
            temporaryPath = null;
            return new SelfCheckReportWriteResult(true, filePath, null, null);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            return Failure($"写出支持包失败：{ex.Message}", []);
        }
        finally
        {
            if (temporaryPath is not null)
            {
                try
                {
                    File.Delete(temporaryPath);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    // 临时文件清理失败不覆盖原始错误。
                }
            }
        }
    }

    private static SelfCheckReportWriteResult Failure(string reason, IReadOnlyList<SelfCheckIssue> issues) =>
        new(
            false,
            null,
            SelfCheckDiagnosticCodes.ReportWriteFailed,
            reason,
            issues.Count > 0
                ? issues
                : [new SelfCheckIssue(SelfCheckDiagnosticCodes.ReportWriteFailed, reason, "SupportPackage")]);

    private static void ValidateOptions(SelfCheckSupportPackageOptions options)
    {
        if (options.MaxLogLines < 0)
            throw new ArgumentOutOfRangeException(nameof(options), "MaxLogLines 不能为负。");
        if (options.MaxLogBytes < 0)
            throw new ArgumentOutOfRangeException(nameof(options), "MaxLogBytes 不能为负。");
        if (options.MaxTotalBytes <= 0)
            throw new ArgumentOutOfRangeException(nameof(options), "MaxTotalBytes 必须大于 0。");
    }

    private static (List<string> Lines, int Bytes, bool Truncated) TrimLogTail(
        LogTailResult logTail,
        int maxLines,
        int maxBytes)
    {
        var selected = new List<string>();
        int usedBytes = 0;
        for (int index = logTail.Lines.Count - 1; index >= 0; index--)
        {
            if (selected.Count >= maxLines)
                break;
            string line = logTail.Lines[index];
            int lineBytes = Encoding.UTF8.GetByteCount(line);
            int additional = selected.Count == 0 ? lineBytes : lineBytes + 1;
            if (usedBytes + additional > maxBytes)
                break;

            selected.Insert(0, line);
            usedBytes += additional;
        }

        bool truncated = logTail.Truncated || selected.Count < logTail.Lines.Count;
        return (selected, usedBytes, truncated);
    }

    private static string CreateFileName(SelfCheckSnapshot snapshot)
    {
        string timestamp = snapshot.CapturedAt
            .ToUniversalTime()
            .ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
        string hash = string.IsNullOrWhiteSpace(snapshot.BuildHash)
            ? "unknown"
            : new string(snapshot.BuildHash
                .Where(character => char.IsLetterOrDigit(character) || character is '-' or '_')
                .Take(16)
                .ToArray());
        if (hash.Length == 0)
            hash = "unknown";
        return $"selfcheck-{timestamp}-{hash}.json";
    }

    private static ReportDocument CreateDocument(
        SelfCheckSnapshot snapshot,
        LogTailResult? logTail,
        bool includesLogTail)
    {
        string? sessionId = snapshot.SessionId is null ? null : "<redacted>";
        return new ReportDocument(
            SelfCheckSchema.Version,
            snapshot.CapturedAt,
            snapshot.LaunchId,
            sessionId,
            snapshot.WelcomeSessionAssociated,
            snapshot.AppVersion,
            snapshot.BuildConfig,
            snapshot.BuildHash,
            snapshot.GitCommit,
            snapshot.GitBranch,
            snapshot.OsDescription,
            snapshot.RuntimeVersion,
            snapshot.ProcessArchitecture,
            snapshot.ProcessId,
            snapshot.ProcessStartTime,
            Redact(snapshot.ExecutablePath, snapshot.SessionId),
            FilterModeSwitches(snapshot.ModeSwitches),
            snapshot.StartupSteps.Select(step => new StartupStepSnapshot(
                step.Id,
                step.Group,
                step.Phase,
                step.Outcome,
                step.ElapsedMs,
                Redact(step.ErrorType, snapshot.SessionId),
                step.RolledBack,
                step.Diagnostics.Select(diagnostic => new StartupStepDiagnostic(
                    diagnostic.Module,
                    Redact(diagnostic.Message, snapshot.SessionId) ?? string.Empty)).ToArray())).ToArray(),
            snapshot.StartupElapsedMs,
            snapshot.WorkingSetBytes,
            snapshot.ThreadCount,
            Redact(snapshot.LogDirectory, snapshot.SessionId),
            Redact(snapshot.RecentLogFile, snapshot.SessionId),
            Redact(snapshot.StartupReportPath, snapshot.SessionId),
            snapshot.Issues.Select(issue => new SelfCheckIssue(
                issue.Code,
                Redact(issue.Message, snapshot.SessionId) ?? string.Empty,
                issue.Field)).ToArray(),
            snapshot.Availability.Select(entry => new SelfCheckAvailability(
                entry.Field,
                entry.State,
                Redact(entry.Reason, snapshot.SessionId))).ToArray(),
            includesLogTail,
            logTail);
    }

    private static string? Redact(string? value, string? sessionId)
    {
        if (string.IsNullOrEmpty(value))
            return value;

        string result = value;
        string? userProfile = NullIfWhiteSpace(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));
        string? localApplicationData = NullIfWhiteSpace(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData));
        string? applicationData = NullIfWhiteSpace(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData));
        string? tempPath = NullIfWhiteSpace(Path.GetTempPath().TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
        result = ReplaceRoot(result, localApplicationData, "%LOCALAPPDATA%");
        result = ReplaceRoot(result, applicationData, "%APPDATA%");
        result = ReplaceRoot(result, userProfile, "%USERPROFILE%");
        result = ReplaceRoot(result, tempPath, "%TEMP%");
        result = ReplaceToken(result, Environment.UserName, "<user>");
        result = ReplaceToken(result, Environment.UserDomainName, "<domain>");
        result = ReplaceToken(result, Environment.MachineName, "<host>");
        result = ReplaceToken(result, sessionId, "<session>");
        return result;
    }

    private static string ReplaceRoot(string value, string? root, string token)
    {
        if (string.IsNullOrWhiteSpace(root))
            return value;

        return value.Replace(root.TrimEnd('\\', '/'), token, StringComparison.OrdinalIgnoreCase);
    }

    private static string ReplaceToken(string value, string? token, string replacement)
    {
        if (string.IsNullOrWhiteSpace(token) || token.Length < 2)
            return value;

        return value.Replace(token, replacement, StringComparison.OrdinalIgnoreCase);
    }

    private static string? NullIfWhiteSpace(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value;

    private sealed record ReportDocument(
        string Schema,
        DateTimeOffset CapturedAt,
        string LaunchId,
        string? SessionId,
        bool WelcomeSessionAssociated,
        string AppVersion,
        string BuildConfig,
        string? BuildHash,
        string? GitCommit,
        string? GitBranch,
        string OsDescription,
        string RuntimeVersion,
        string ProcessArchitecture,
        int ProcessId,
        DateTimeOffset? ProcessStartTime,
        string? ExecutablePath,
        IReadOnlyList<string> ModeSwitches,
        IReadOnlyList<StartupStepSnapshot> StartupSteps,
        double StartupElapsedMs,
        long WorkingSetBytes,
        int ThreadCount,
        string? LogDirectory,
        string? RecentLogFile,
        string? StartupReportPath,
        IReadOnlyList<SelfCheckIssue> Issues,
        IReadOnlyList<SelfCheckAvailability> Availability,
        bool IncludesLogTail,
        LogTailResult? LogTail);
}
