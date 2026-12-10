using System.Text.Json;
using Cangming.PicoPlugins;
using Microsoft.Extensions.Logging;

namespace ImageLyre.Bootstrap.Installing;

/// <summary>宿主侧安装接缝：只负责校验、调用 cangming Stage 与读取公开投影。</summary>
/// <remarks>
/// 不提供 Activate/Commit/Rollback；激活与结算由下一次启动的 cangming 链完成。实现不持有静态状态，
/// 由宿主组合根按作用域创建。
/// </remarks>
public interface IPluginInstallService
{
    /// <summary>校验并暂存一个插件包；不替换当前版本，也不激活。</summary>
    /// <param name="zipPath">插件 zip 路径。</param>
    /// <returns>暂存结果或拒绝原因；服务不抛安装业务异常。</returns>
    PluginStageOutcome Stage(string zipPath);

    /// <summary>读取实际安装根的一级包目录投影；不读 <c>.records</c>/<c>.staging</c> 私有格式。</summary>
    /// <returns>按包目录名排序的投影；没有受管根时为空集合。</returns>
    IReadOnlyList<InstalledPluginProjection> InspectInstalled();
}

/// <summary>一次 Stage 的宿主结果；拒绝与通过共用同一形状。</summary>
/// <param name="Accepted">是否通过兼容校验并进入 Stage。</param>
/// <param name="Skipped">cangming 是否因同版本同摘要跳过暂存；只表示没有新暂存。</param>
/// <param name="PackageId">cangming 返回的包名；拒绝时可能来自清单。</param>
/// <param name="Version">cangming 返回或清单声明的版本。</param>
/// <param name="ContentDigest">cangming 返回的内容摘要；拒绝时为空。</param>
/// <param name="StagingDirectory">非 Skipped 时的暂存目录；Skipped 为空。</param>
/// <param name="RejectionCode">拒绝短码；通过时为 <see langword="null"/>。</param>
/// <param name="Reason">拒绝原因；通过时为 <see langword="null"/>。</param>
/// <param name="Elapsed">本次 Stage 耗时。</param>
public sealed record PluginStageOutcome(
    bool Accepted,
    bool Skipped,
    string? PackageId,
    string? Version,
    string? ContentDigest,
    string? StagingDirectory,
    string? RejectionCode,
    string? Reason,
    TimeSpan Elapsed);

/// <summary>实际安装根一级包目录的公开投影；不包含私有事务状态。</summary>
/// <param name="PackageId">包目录名。</param>
/// <param name="Version">该目录根部 <c>plugin.json</c> 的 version；缺失时为空串。</param>
/// <param name="Directory">包目录绝对路径。</param>
/// <param name="HasPreviousVersion">是否存在 <c>{包名}.previous-{version}-{guid}</c>。</param>
/// <param name="HasStagedTransaction">是否存在 <c>.staging/{包名}-*</c>。</param>
public sealed record InstalledPluginProjection(
    string PackageId,
    string Version,
    string Directory,
    bool HasPreviousVersion,
    bool HasStagedTransaction);

/// <summary>只调用 cangming Stage、读取公开目录投影的安装服务。</summary>
/// <remarks>
/// <para>
/// Stage 先由 <see cref="PluginCompatibilityPolicy"/> 读 zip 根部清单与宿主版本区间，再调用
/// <see cref="PluginPackageInstaller.Stage"/>；失败只返回结果并写 <c>ImageLyre.Bootstrap.Installing</c>
/// 审计日志，不向调用方抛业务异常。
/// </para>
/// <para>
/// InspectInstalled 只枚举实际 scope root 的一级包目录，跳过 <c>.records</c>、<c>.staging</c>、
/// <c>*.previous-*</c> 与 scope 标记；不读私有记录。服务没有静态字段，作用域和宿主版本在构造时固定。
/// </para>
/// </remarks>
public sealed class PluginInstallService : IPluginInstallService
{
    private static readonly StringComparison s_pathComparison =
        OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

    private readonly PicoPluginsOptions _options;
    private readonly Version _hostVersion;
    private readonly ILogger<PluginInstallService> _logger;

    /// <summary>创建一个绑定到固定安装作用域与宿主版本的服务。</summary>
    /// <param name="options">安装作用域选项；必须有 app/profile/hostBuild。</param>
    /// <param name="hostVersion">宿主产品版本，由组合根注入。</param>
    /// <param name="logger">安装审计日志。</param>
    /// <exception cref="ArgumentNullException">任一参数为 <see langword="null"/>。</exception>
    public PluginInstallService(
        PicoPluginsOptions options,
        Version hostVersion,
        ILogger<PluginInstallService> logger)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(hostVersion);
        ArgumentNullException.ThrowIfNull(logger);

        _options = options;
        _hostVersion = hostVersion;
        _logger = logger;
    }

    /// <inheritdoc />
    public PluginStageOutcome Stage(string zipPath)
    {
        long started = System.Diagnostics.Stopwatch.GetTimestamp();
        CompatibilityDecision decision = PluginCompatibilityPolicy.Check(zipPath, _hostVersion);
        if (!decision.IsCompatible)
        {
            TimeSpan rejectedElapsed = System.Diagnostics.Stopwatch.GetElapsedTime(started);
            _logger.LogWarning(
                "安装拒绝：package={PackageId} version={Version} code={Code} reason={Reason} elapsedMs={ElapsedMs}",
                decision.PackageId,
                decision.PackageVersion,
                decision.RejectionCode,
                decision.Reason,
                rejectedElapsed.TotalMilliseconds);
            return new PluginStageOutcome(
                Accepted: false,
                Skipped: false,
                decision.PackageId,
                decision.PackageVersion,
                ContentDigest: null,
                StagingDirectory: null,
                decision.RejectionCode,
                decision.Reason,
                rejectedElapsed);
        }

        try
        {
            PluginStageResult result = PluginPackageInstaller.Stage(zipPath, _options);
            TimeSpan elapsed = System.Diagnostics.Stopwatch.GetElapsedTime(started);
            if (!result.Skipped)
                ValidateStagingRoot(result);

            _logger.LogInformation(
                "安装暂存完成：package={PackageId} version={Version} digest={Digest} skipped={Skipped} elapsedMs={ElapsedMs}",
                result.PackageId,
                result.Version,
                result.ContentDigest,
                result.Skipped,
                elapsed.TotalMilliseconds);
            return new PluginStageOutcome(
                Accepted: true,
                result.Skipped,
                result.PackageId,
                result.Version,
                result.ContentDigest,
                result.StagingDirectory,
                RejectionCode: null,
                Reason: null,
                elapsed);
        }
        catch (Exception ex)
        {
            TimeSpan elapsed = System.Diagnostics.Stopwatch.GetElapsedTime(started);
            string code = ex is InvalidOperationException ? "StageRejected" : "StageFailed";
            _logger.LogWarning(
                ex,
                "安装 Stage 失败：package={PackageId} version={Version} code={Code} elapsedMs={ElapsedMs}",
                decision.PackageId,
                decision.PackageVersion,
                code,
                elapsed.TotalMilliseconds);
            return new PluginStageOutcome(
                Accepted: false,
                Skipped: false,
                decision.PackageId,
                decision.PackageVersion,
                ContentDigest: null,
                StagingDirectory: null,
                code,
                ex.Message,
                elapsed);
        }
    }

    /// <inheritdoc />
    public IReadOnlyList<InstalledPluginProjection> InspectInstalled()
    {
        PluginInstallScope scope = PluginInstallPaths.FindScopeRoot(_options);
        LogDiagnostics(scope);
        if (scope.ScopeRoot is null || !Directory.Exists(scope.ScopeRoot))
            return [];

        var projections = new List<InstalledPluginProjection>();
        foreach (string directory in Directory.EnumerateDirectories(scope.ScopeRoot))
        {
            string package = Path.GetFileName(directory);
            if (ShouldSkipDirectory(package))
                continue;

            projections.Add(new InstalledPluginProjection(
                package,
                ReadManifestVersion(directory),
                directory,
                HasPreviousVersion(scope.ScopeRoot, package),
                HasStagedTransaction(scope.ScopeRoot, package)));
        }

        return projections.OrderBy(item => item.PackageId, StringComparer.Ordinal).ToArray();
    }

    private void ValidateStagingRoot(PluginStageResult result)
    {
        if (string.IsNullOrWhiteSpace(result.StagingDirectory))
            return;

        PluginInstallScope scope = PluginInstallPaths.FindScopeRoot(_options);
        LogDiagnostics(scope);
        if (scope.ScopeRoot is not null
            && IsUnder(result.StagingDirectory, scope.ScopeRoot))
            return;

        _logger.LogWarning(
            "Stage 返回的暂存目录不在当前 scope root 下：package={PackageId} staging={StagingDirectory} scope={ScopeRoot}",
            result.PackageId,
            result.StagingDirectory,
            scope.ScopeRoot);
    }

    private void LogDiagnostics(PluginInstallScope scope)
    {
        foreach (PluginInstallDiagnostic diagnostic in scope.Diagnostics)
        {
            _logger.LogWarning(
                "{Code}：{Message}",
                diagnostic.Code,
                diagnostic.Message);
        }
    }

    private static bool ShouldSkipDirectory(string name) =>
        string.Equals(name, ".records", StringComparison.OrdinalIgnoreCase)
        || string.Equals(name, ".staging", StringComparison.OrdinalIgnoreCase)
        || name.Contains(".previous-", StringComparison.OrdinalIgnoreCase);

    private static string ReadManifestVersion(string directory)
    {
        string path = Path.Combine(directory, "plugin.json");
        if (!File.Exists(path))
            return string.Empty;

        try
        {
            using JsonDocument document = JsonDocument.Parse(File.ReadAllText(path));
            if (document.RootElement.ValueKind == JsonValueKind.Object
                && TryGetProperty(document.RootElement, "version", out JsonElement version)
                && version.ValueKind == JsonValueKind.String)
                return version.GetString()?.Trim() ?? string.Empty;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            // 投影读不到版本时保留空版本，不读取私有记录来猜。
        }

        return string.Empty;
    }

    private static bool HasStagedTransaction(string scopeRoot, string package)
    {
        string staging = Path.Combine(scopeRoot, ".staging");
        if (!Directory.Exists(staging))
            return false;

        try
        {
            return Directory.EnumerateFileSystemEntries(staging)
                .Select(Path.GetFileName)
                .Any(name => name is not null
                             && name.StartsWith(package + "-", StringComparison.OrdinalIgnoreCase));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private static bool HasPreviousVersion(string scopeRoot, string package)
    {
        string prefix = package + ".previous-";
        foreach (string path in Directory.EnumerateDirectories(scopeRoot))
        {
            string name = Path.GetFileName(path);
            if (!name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                continue;

            string suffix = name[prefix.Length..];
            int separator = suffix.LastIndexOf('-');
            if (separator <= 0 || suffix.Length - separator - 1 != 32)
                continue;

            string version = suffix[..separator];
            string guid = suffix[(separator + 1)..];
            if (version is "failed" or "uninstalled")
                continue;
            if (Guid.TryParseExact(guid, "N", out _))
                return true;
        }

        return false;
    }

    private static bool IsUnder(string path, string root)
    {
        string fullPath = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        string fullRoot = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
        return fullPath.StartsWith(fullRoot + Path.DirectorySeparatorChar, s_pathComparison)
               || string.Equals(fullPath, fullRoot, s_pathComparison);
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
}
