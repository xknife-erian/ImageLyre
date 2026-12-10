using System.Text.Json;
using Cangming.PicoPlugins;

namespace ImageLyre.Bootstrap.Installing;

/// <summary>安装根作用域发现结果：基根、实际 scope root 与只读诊断。</summary>
/// <param name="BaseRoot">宿主配置的安装基根，不是包目录。</param>
/// <param name="ScopeRoot">与当前 app/profile/hostBuild/library/schema 匹配的唯一 v1 根；无匹配时为 <see langword="null"/>。</param>
/// <param name="Diagnostics">发现过程中的只读诊断；调用方负责写安装审计日志。</param>
public sealed record PluginInstallScope(
    string BaseRoot,
    string? ScopeRoot,
    IReadOnlyList<PluginInstallDiagnostic> Diagnostics);

/// <summary>安装根发现诊断；<see cref="Code"/> 是稳定短码，不进入治理诊断码表。</summary>
/// <param name="Code">诊断短码，例如 <c>SchemaOutdated</c>、<c>ScopeMarkerUnreadable</c>。</param>
/// <param name="Message">面向安装日志的中文原因。</param>
public sealed record PluginInstallDiagnostic(string Code, string Message);

/// <summary>按 cangming 的 scope 标记发现受管安装根；不读私有记录，也不猜 library/schema。</summary>
/// <remarks>
/// <para>
/// cangming 的 <c>InstallRoot</c> 是基根，实际根是
/// <c>{基根}/{app}/{profile}/{hostBuild}/Cangming.PicoPlugins/v1</c>，由五个字段的
/// <c>.cangming-scope.json</c> 标记确认。本类只读这些标记，不创建目录、不读取 <c>.records</c>/<c>.staging</c>。
/// </para>
/// <para>
/// 发现按受限深度遍历；遇到重解析点（符号链接/Junction）直接跳过，绝不跟随到基根之外。当前 cangming
/// 0.1.12.1204 的安装 schema 固定为 1；发现更高 schema 时仍返回唯一的 v1 并留下 <c>SchemaOutdated</c>
/// 诊断，不静默丢弃当前可用根。多个当前 schema 根视为损坏，返回空 root。
/// </para>
/// </remarks>
public static class PluginInstallPaths
{
    /// <summary>scope 标记文件名；与 cangming 的安装事务共享的公开文件约定。</summary>
    public const string ScopeFileName = ".cangming-scope.json";

    /// <summary>当前 cangming 安装库名。</summary>
    public const string CurrentLibrary = "Cangming.PicoPlugins";

    /// <summary>当前安装布局 schema；升级 cangming 时由契约测试强制复核。</summary>
    public const int CurrentInstallSchema = 1;

    // ponytail: 实际路径固定为基根 + app/profile/hostBuild/library/v1（5 层），留 1 层余量即可；
    // 若 cangming 未来改变布局，先更新本常量与 DESIGN-0004，再改深度。
    private const int MaxSearchDepth = 6;

    /// <summary>解析安装基根：显式 <see cref="PicoPluginsOptions.InstallRoot"/> 优先，否则走用户数据根。</summary>
    /// <param name="options">插件作用域选项；不得为 <see langword="null"/>。</param>
    /// <returns>规范化后的基根路径。</returns>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> 为 <see langword="null"/>。</exception>
    public static string ResolveBaseRoot(PicoPluginsOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        if (!string.IsNullOrWhiteSpace(options.InstallRoot))
            return Path.GetFullPath(options.InstallRoot);

        string userRoot = string.IsNullOrWhiteSpace(options.UserDataRoot)
            ? Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)
            : Path.GetFullPath(options.UserDataRoot);
        return Path.Combine(userRoot, ".cangming", "plugin", "installed");
    }

    /// <summary>按当前选项解析基根并发现实际 scope root。</summary>
    /// <param name="options">插件作用域选项。</param>
    /// <returns>发现结果；标记缺失/损坏时 root 为空，诊断仍返回。</returns>
    public static PluginInstallScope FindScopeRoot(PicoPluginsOptions options) =>
        FindScopeRoot(ResolveBaseRoot(options), options);

    /// <summary>在指定基根下发现与当前选项匹配的实际安装根。</summary>
    /// <param name="baseRoot">安装基根，不能当作包目录。</param>
    /// <param name="options">当前 app/profile/hostBuild 作用域。</param>
    /// <returns>唯一匹配的 v1 root；多个当前根、标记损坏或缺失时为 <see langword="null"/>。</returns>
    /// <exception cref="ArgumentNullException">参数为 <see langword="null"/>。</exception>
    public static PluginInstallScope FindScopeRoot(string baseRoot, PicoPluginsOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentException.ThrowIfNullOrWhiteSpace(baseRoot);

        string root = Path.GetFullPath(baseRoot);
        var diagnostics = new List<PluginInstallDiagnostic>();
        var current = new List<string>();
        var markers = new List<(string Path, ScopeMarker Marker)>();

        if (!Directory.Exists(root))
            return new PluginInstallScope(root, null, diagnostics);

        FindMarkers(root, 0, markers, diagnostics);

        foreach ((string markerPath, ScopeMarker marker) in markers)
        {
            if (!MatchesScope(marker, options))
            {
                diagnostics.Add(new PluginInstallDiagnostic(
                    "ScopeMismatch",
                    $"安装根 scope 不匹配，已忽略：{markerPath}（app={marker.App}, profile={marker.Profile}, "
                    + $"hostBuild={marker.HostBuild}, library={marker.Library}, schema={marker.InstallSchema}）"));
                continue;
            }

            string directory = Path.GetDirectoryName(markerPath)!;
            if (marker.InstallSchema > CurrentInstallSchema)
            {
                diagnostics.Add(new PluginInstallDiagnostic(
                    "SchemaOutdated",
                    $"检测到更高安装 schema 的根，保留当前 v{CurrentInstallSchema}：{directory}（schema={marker.InstallSchema}）"));
                continue;
            }

            if (marker.InstallSchema < CurrentInstallSchema)
            {
                diagnostics.Add(new PluginInstallDiagnostic(
                    "LowerSchemaIgnored",
                    $"忽略较低安装 schema 的根：{directory}（schema={marker.InstallSchema}）"));
                continue;
            }

            if (!string.Equals(
                    Path.GetFileName(directory),
                    $"v{CurrentInstallSchema}",
                    StringComparison.OrdinalIgnoreCase))
            {
                diagnostics.Add(new PluginInstallDiagnostic(
                    "UnexpectedScopePath",
                    $"scope 标记所在目录不是 v{CurrentInstallSchema}：{directory}"));
                continue;
            }

            current.Add(directory);
        }

        if (current.Count > 1)
        {
            diagnostics.Add(new PluginInstallDiagnostic(
                "MultipleCurrentScopes",
                $"发现 {current.Count} 个当前安装根，按损坏处理：{string.Join(", ", current)}"));
            return new PluginInstallScope(root, null, diagnostics);
        }

        return new PluginInstallScope(root, current.Count == 1 ? current[0] : null, diagnostics);
    }

    private static void FindMarkers(
        string directory,
        int depth,
        List<(string Path, ScopeMarker Marker)> markers,
        List<PluginInstallDiagnostic> diagnostics)
    {
        if (depth > MaxSearchDepth)
            return;

        if (IsReparsePoint(directory))
        {
            diagnostics.Add(new PluginInstallDiagnostic("SymlinkSkipped", $"跳过重解析点目录：{directory}"));
            return;
        }

        string markerPath = Path.Combine(directory, ScopeFileName);
        if (File.Exists(markerPath))
        {
            ScopeMarker? marker = TryReadMarker(markerPath, diagnostics);
            if (marker is not null)
                markers.Add((markerPath, marker));
        }

        if (depth == MaxSearchDepth)
            return;

        IEnumerable<string> children;
        try
        {
            children = Directory.EnumerateDirectories(directory);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            diagnostics.Add(new PluginInstallDiagnostic(
                "ScopeReadFailed",
                $"无法枚举安装基根目录：{directory}（{ex.GetType().Name}：{ex.Message}）"));
            return;
        }

        foreach (string child in children)
            FindMarkers(child, depth + 1, markers, diagnostics);
    }

    private static bool IsReparsePoint(string directory)
    {
        try
        {
            return (File.GetAttributes(directory) & FileAttributes.ReparsePoint) != 0;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private static bool MatchesScope(ScopeMarker marker, PicoPluginsOptions options) =>
        string.Equals(marker.App, options.StableAppId, StringComparison.Ordinal)
        && string.Equals(marker.Profile, options.Profile, StringComparison.Ordinal)
        && string.Equals(marker.HostBuild, options.HostBuildId, StringComparison.Ordinal)
        && string.Equals(marker.Library, CurrentLibrary, StringComparison.Ordinal);

    private static ScopeMarker? TryReadMarker(string path, List<PluginInstallDiagnostic> diagnostics)
    {
        try
        {
            string json = File.ReadAllText(path);
            using JsonDocument document = JsonDocument.Parse(json);
            JsonElement root = document.RootElement;

            if (root.ValueKind != JsonValueKind.Object
                || !TryReadString(root, "app", out string? app)
                || !TryReadString(root, "profile", out string? profile)
                || !TryReadString(root, "hostBuild", out string? hostBuild)
                || !TryReadString(root, "library", out string? library)
                || !TryReadInt(root, "installSchema", out int installSchema))
            {
                diagnostics.Add(new PluginInstallDiagnostic(
                    "ScopeMarkerUnreadable", $"安装根 scope 标记缺少字段或类型错误：{path}"));
                return null;
            }

            return new ScopeMarker(app, profile, hostBuild, library, installSchema);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            diagnostics.Add(new PluginInstallDiagnostic(
                "ScopeMarkerUnreadable",
                $"安装根 scope 标记不可读：{path}（{ex.GetType().Name}：{ex.Message}）"));
            return null;
        }
    }

    private static bool TryReadString(JsonElement root, string name, out string? value)
    {
        value = null;
        if (!TryGetProperty(root, name, out JsonElement element) || element.ValueKind != JsonValueKind.String)
            return false;

        value = element.GetString();
        return !string.IsNullOrWhiteSpace(value);
    }

    private static bool TryReadInt(JsonElement root, string name, out int value)
    {
        value = 0;
        return TryGetProperty(root, name, out JsonElement element)
               && element.ValueKind == JsonValueKind.Number
               && element.TryGetInt32(out value);
    }

    private static bool TryGetProperty(JsonElement root, string name, out JsonElement value)
    {
        foreach (JsonProperty property in root.EnumerateObject())
        {
            if (string.Equals(property.Name, name, StringComparison.OrdinalIgnoreCase))
            {
                value = property.Value;
                return true;
            }
        }

        value = default;
        return false;
    }

    private sealed record ScopeMarker(
        string? App,
        string? Profile,
        string? HostBuild,
        string? Library,
        int InstallSchema);
}
