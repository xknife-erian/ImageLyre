using System.IO.Compression;
using System.Text;
using System.Text.Json;

namespace ImageLyre.Bootstrap.Installing;

/// <summary>兼容校验结果；拒绝时携带稳定短码与原因，成功时携带清单身份。</summary>
/// <param name="IsCompatible">是否可进入 cangming Stage。</param>
/// <param name="PackageId">zip 根部清单的 id；解析失败时为空。</param>
/// <param name="PackageVersion">zip 根部清单的 version；解析失败时为空。</param>
/// <param name="RejectionCode">拒绝短码；通过时为 <see langword="null"/>。</param>
/// <param name="Reason">拒绝原因；通过时为 <see langword="null"/>。</param>
public sealed record CompatibilityDecision(
    bool IsCompatible,
    string? PackageId,
    string? PackageVersion,
    string? RejectionCode,
    string? Reason)
{
    /// <summary>创建通过结果。</summary>
    public static CompatibilityDecision Accept(string packageId, string packageVersion) =>
        new(true, packageId, packageVersion, null, null);

    /// <summary>创建拒绝结果。</summary>
    public static CompatibilityDecision Reject(
        string code,
        string reason,
        string? packageId = null,
        string? packageVersion = null) =>
        new(false, packageId, packageVersion, code, reason);
}

/// <summary>安装前只读 zip 根部 <c>plugin.json</c>，校验清单版本与宿主版本区间。</summary>
/// <remarks>
/// <para>
/// 只接受 zip 根部名为 <c>plugin.json</c> 的条目，不落盘；条目未压缩大小上限 64 KiB，防止 zip bomb。
/// 嵌套清单不参与。cangming 的清单解析容错不适用于安装：坏清单必须拒绝，不能静默当作无清单。
/// </para>
/// <para>
/// `lyre.requiresHost.min`/`max` 是包含边界；缺省一侧无界，`lyre` 整体缺失也接受。`plugin.json.version` 必须是
/// 四段（cangming 0.1.12.1204 的 Stage 用 `Version.ToString(4)`）；三段或无法解析的版本在 Stage 前拒绝。
/// 区间版本仍允许三段，由宿主规范化为四段比较。这里只做宿主兼容，不解释插件之间的依赖区间。
/// </para>
/// </remarks>
public static class PluginCompatibilityPolicy
{
    /// <summary>清单条目的未压缩大小上限（64 KiB）。</summary>
    public const int MaxManifestBytes = 64 * 1024;

    /// <summary>校验 zip 根部清单与宿主版本区间。</summary>
    /// <param name="zipPath">插件 zip 路径。</param>
    /// <param name="hostVersion">宿主产品版本，由组合根注入，不在本类读程序集。</param>
    /// <returns>通过或带拒绝码的决定。</returns>
    /// <exception cref="ArgumentNullException"><paramref name="hostVersion"/> 为 <see langword="null"/>。</exception>
    public static CompatibilityDecision Check(string zipPath, Version hostVersion)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(zipPath);
        ArgumentNullException.ThrowIfNull(hostVersion);

        if (!File.Exists(zipPath))
            return CompatibilityDecision.Reject("ZipMissing", $"插件包不存在：{zipPath}");

        try
        {
            using ZipArchive archive = ZipFile.OpenRead(zipPath);
            ZipArchiveEntry? manifestEntry = archive.Entries.FirstOrDefault(
                entry => string.Equals(entry.FullName, "plugin.json", StringComparison.OrdinalIgnoreCase));

            if (manifestEntry is null)
                return CompatibilityDecision.Reject("ManifestMissing", "zip 根部缺少 plugin.json。");
            if (manifestEntry.Length > MaxManifestBytes)
                return CompatibilityDecision.Reject(
                    "ManifestTooLarge",
                    $"plugin.json 超过 {MaxManifestBytes} 字节上限：{manifestEntry.Length} 字节。");

            string json;
            using (Stream stream = manifestEntry.Open())
            using (var reader = new StreamReader(
                       stream,
                       new UTF8Encoding(encoderShouldEmitUTF8Identifier: false),
                       detectEncodingFromByteOrderMarks: true))
            {
                json = reader.ReadToEnd();
            }

            if (Encoding.UTF8.GetByteCount(json) > MaxManifestBytes)
                return CompatibilityDecision.Reject(
                    "ManifestTooLarge",
                    $"plugin.json 实际内容超过 {MaxManifestBytes} 字节上限。");

            using JsonDocument document = JsonDocument.Parse(json);
            JsonElement root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
                return CompatibilityDecision.Reject("ManifestInvalid", "plugin.json 顶层必须是 JSON 对象。");

            int manifestVersion = 1;
            if (TryGetProperty(root, "v", out JsonElement versionNode))
            {
                if (versionNode.ValueKind != JsonValueKind.Number
                    || !versionNode.TryGetInt32(out manifestVersion)
                    || manifestVersion != 1)
                {
                    return CompatibilityDecision.Reject(
                        "UnsupportedManifestVersion",
                        $"plugin.json v={versionNode.GetRawText()} 不受支持，当前只接受 1。");
                }
            }

            if (!TryReadNonEmptyString(root, "id", out string? packageId))
                return CompatibilityDecision.Reject("MissingId", "plugin.json 的 id 缺失或为空。");
            if (!TryReadNonEmptyString(root, "version", out string? packageVersion))
                return CompatibilityDecision.Reject("MissingVersion", "plugin.json 的 version 缺失或为空。");

            // cangming 0.1.12.1204 的 Stage 以 Version.ToString(4) 落安装键；三段会抛 ArgumentException。
            if (!Version.TryParse(packageVersion, out Version? declaredVersion))
            {
                return CompatibilityDecision.Reject(
                    "InvalidVersion",
                    $"plugin.json.version 无法解析：{packageVersion}。",
                    packageId,
                    packageVersion);
            }

            if (declaredVersion.Revision < 0)
            {
                return CompatibilityDecision.Reject(
                    "VersionNotFourPart",
                    $"plugin.json.version “{packageVersion}” 不是四段；cangming 0.1.12.1204 的 Stage 需要四段版本（例如 1.0.0.0）。",
                    packageId,
                    packageVersion);
            }

            if (!TryReadHostRange(root, out Version? minimum, out Version? maximum, out string? rangeError))
                return CompatibilityDecision.Reject(
                    "InvalidHostRange", rangeError ?? "lyre.requiresHost 无法解析。", packageId, packageVersion);

            Version host = Normalize(hostVersion);
            if (minimum is not null && host < minimum)
            {
                return CompatibilityDecision.Reject(
                    "HostOutOfRange",
                    $"宿主版本 {host} 低于最低要求 {minimum}。",
                    packageId,
                    packageVersion);
            }

            if (maximum is not null && host > maximum)
            {
                return CompatibilityDecision.Reject(
                    "HostOutOfRange",
                    $"宿主版本 {host} 高于最高要求 {maximum}。",
                    packageId,
                    packageVersion);
            }

            return CompatibilityDecision.Accept(packageId!, packageVersion!);
        }
        catch (InvalidDataException ex)
        {
            return CompatibilityDecision.Reject(
                "InvalidZip",
                $"插件包无法读取（zip 损坏或不是 zip）：{ex.Message}");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return CompatibilityDecision.Reject(
                "ZipReadFailed",
                $"插件包读取失败：{ex.GetType().Name}：{ex.Message}");
        }
        catch (JsonException ex)
        {
            return CompatibilityDecision.Reject(
                "ManifestInvalid",
                $"plugin.json JSON 解析失败：{ex.Message}");
        }
    }

    private static bool TryReadHostRange(
        JsonElement root,
        out Version? minimum,
        out Version? maximum,
        out string? error)
    {
        minimum = null;
        maximum = null;
        error = null;

        if (!TryGetProperty(root, "lyre", out JsonElement lyreNode) || lyreNode.ValueKind == JsonValueKind.Null)
            return true;
        if (lyreNode.ValueKind != JsonValueKind.Object)
        {
            error = "lyre 必须是 JSON 对象。";
            return false;
        }

        if (!TryGetProperty(lyreNode, "requiresHost", out JsonElement requiresNode)
            || requiresNode.ValueKind == JsonValueKind.Null)
            return true;
        if (requiresNode.ValueKind != JsonValueKind.Object)
        {
            error = "lyre.requiresHost 必须是 JSON 对象。";
            return false;
        }

        if (!TryReadOptionalVersion(requiresNode, "min", out minimum, out error)
            || !TryReadOptionalVersion(requiresNode, "max", out maximum, out error))
            return false;

        if (minimum is not null && maximum is not null && minimum > maximum)
        {
            error = $"lyre.requiresHost 区间逆序：min={minimum} > max={maximum}。";
            return false;
        }

        return true;
    }

    private static bool TryReadOptionalVersion(
        JsonElement element,
        string name,
        out Version? value,
        out string? error)
    {
        value = null;
        error = null;

        if (!TryGetProperty(element, name, out JsonElement node))
            return true;
        if (node.ValueKind != JsonValueKind.String
            || string.IsNullOrWhiteSpace(node.GetString()))
        {
            error = $"lyre.requiresHost.{name} 必须是非空版本字符串。";
            return false;
        }

        if (!Version.TryParse(node.GetString(), out Version? parsed)
            || parsed.Major < 0 || parsed.Minor < 0 || parsed.Build < -1 || parsed.Revision < -1)
        {
            error = $"lyre.requiresHost.{name} 不是合法版本：{node.GetRawText()}。";
            return false;
        }

        value = Normalize(parsed);
        return true;
    }

    private static Version Normalize(Version version) =>
        new(version.Major, Math.Max(version.Minor, 0), Math.Max(version.Build, 0), Math.Max(version.Revision, 0));

    private static bool TryReadNonEmptyString(JsonElement root, string name, out string? value)
    {
        value = null;
        if (!TryGetProperty(root, name, out JsonElement node) || node.ValueKind != JsonValueKind.String)
            return false;

        value = node.GetString()?.Trim();
        return !string.IsNullOrWhiteSpace(value);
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
