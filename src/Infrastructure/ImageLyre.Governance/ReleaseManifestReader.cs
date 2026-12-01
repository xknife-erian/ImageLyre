using System.Text.Json;
using ImageLyre.Contracts.Governance;

namespace ImageLyre.Governance;

/// <summary>发行清单中的一项必需契约。</summary>
/// <param name="Contract">契约全名。</param>
/// <param name="Reason">为什么该契约必须存在。</param>
public sealed record RequiredContract(string Contract, string Reason);

/// <summary>发行清单：只登记必须存在的能力与官方插件身份。</summary>
/// <param name="Schema">清单 schema 标识，必须是 <c>lyre.release-manifest/v1</c>。</param>
/// <param name="RequiredContracts">必须由至少一个插件提供的契约。</param>
/// <param name="OfficialPlugins">官方插件 Id。</param>
public sealed record ReleaseManifest(
    string Schema,
    IReadOnlyList<RequiredContract> RequiredContracts,
    IReadOnlyList<string> OfficialPlugins)
{
    /// <summary>当前支持的清单 schema。</summary>
    public const string CurrentSchema = "lyre.release-manifest/v1";
}

/// <summary>清单读取结果：成功时带清单，失败时带 <c>manifest.invalid</c> 诊断，不抛异常。</summary>
/// <param name="Manifest">解析成功的清单；失败时为 <see langword="null"/>。</param>
/// <param name="Diagnostic">失败诊断；成功时为 <see langword="null"/>。</param>
public sealed record ReleaseManifestReadResult(ReleaseManifest? Manifest, GovernanceDiagnostic? Diagnostic);

/// <summary>只读发行清单读取器；缺失、损坏或 schema 不匹配都收敛为诊断。</summary>
public static class ReleaseManifestReader
{
    /// <summary>读取并校验一份发行清单。</summary>
    /// <param name="path">清单路径；为空或文件不存在时返回 <c>manifest.invalid</c>。</param>
    /// <returns>清单或诊断，二者恰有一个非空。</returns>
    public static ReleaseManifestReadResult Read(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
            return Invalid($"发行清单不存在：{path ?? "<null>"}");

        try
        {
            ReleaseManifestDocument? document = JsonSerializer.Deserialize<ReleaseManifestDocument>(
                File.ReadAllText(path),
                new JsonSerializerOptions { PropertyNameCaseInsensitive = true });

            if (document is null || !string.Equals(document.Schema, ReleaseManifest.CurrentSchema, StringComparison.Ordinal))
                return Invalid("发行清单 schema 不是 lyre.release-manifest/v1。");

            if (document.RequiredContracts is null || document.OfficialPlugins is null)
                return Invalid("发行清单缺少 requiredContracts 或 officialPlugins。");

            var required = new List<RequiredContract>();
            foreach (RequiredContractDocument item in document.RequiredContracts)
            {
                if (string.IsNullOrWhiteSpace(item.Contract) || string.IsNullOrWhiteSpace(item.Reason))
                    return Invalid("requiredContracts 的 contract 与 reason 都不能为空。");
                required.Add(new RequiredContract(item.Contract, item.Reason));
            }

            if (document.OfficialPlugins.Any(string.IsNullOrWhiteSpace))
                return Invalid("officialPlugins 不能包含空 Id。");

            if (required.Count == 0)
                return Invalid("requiredContracts 至少要登记一项必需契约。");

            return new ReleaseManifestReadResult(
                new ReleaseManifest(document.Schema, required, [.. document.OfficialPlugins]),
                null);
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            return Invalid($"发行清单读取失败：{ex.Message}");
        }
    }

    private static ReleaseManifestReadResult Invalid(string message) =>
        new(null, new GovernanceDiagnostic(DiagnosticCodes.ManifestInvalid, message, null, null));

    private sealed record ReleaseManifestDocument(
        string Schema,
        IReadOnlyList<RequiredContractDocument>? RequiredContracts,
        IReadOnlyList<string>? OfficialPlugins);

    private sealed record RequiredContractDocument(string Contract, string Reason);
}
