using System.Text.Json;
using ImageLyre.Contracts.Governance;

namespace ImageLyre.Governance;

/// <summary>发行清单中的一项必需契约。</summary>
/// <param name="Contract">契约全名。</param>
/// <param name="Reason">为什么该契约必须存在。</param>
public sealed record RequiredContract(string Contract, string Reason);

/// <summary>发行清单：登记必须存在的能力、官方插件与保护策略两轴。</summary>
/// <param name="Schema">清单 schema 标识，必须是 <c>lyre.release-manifest/v2</c>。</param>
/// <param name="RequiredContracts">必须由至少一个插件提供的契约。</param>
/// <param name="OfficialPlugins">官方插件 Id。</param>
/// <param name="ProtectedPlugins">受保护插件 Id；当前为 13 个产品插件。</param>
/// <param name="CriticalPlugins">启动关键插件 Id；当前为 Shell、Commands 与 ActionConditions。</param>
public sealed record ReleaseManifest(
    string Schema,
    IReadOnlyList<RequiredContract> RequiredContracts,
    IReadOnlyList<string> OfficialPlugins,
    IReadOnlyList<string> ProtectedPlugins,
    IReadOnlyList<string> CriticalPlugins)
{
    /// <summary>当前支持的清单 schema。</summary>
    public const string CurrentSchema = "lyre.release-manifest/v2";
}

/// <summary>清单读取结果：成功时带清单，失败时同时带治理诊断与策略诊断，不抛异常。</summary>
/// <param name="Manifest">解析成功的清单；失败时为 <see langword="null"/>。</param>
/// <param name="Diagnostic">进入治理快照的 <c>manifest.invalid</c> 诊断；成功时为 <see langword="null"/>。</param>
/// <param name="ProtectionDiagnostic">
/// 启动保护策略读取失败时的 <c>LYRE-PROTECT-001</c> 诊断；成功时为 <see langword="null"/>。
/// </param>
public sealed record ReleaseManifestReadResult(
    ReleaseManifest? Manifest,
    GovernanceDiagnostic? Diagnostic,
    PluginProtectionDiagnostic? ProtectionDiagnostic = null);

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

            if (document is null)
                return Invalid("发行清单为空。");

            if (!string.Equals(document.Schema, ReleaseManifest.CurrentSchema, StringComparison.Ordinal))
            {
                return Invalid(
                    $"发行清单 schema '{document.Schema ?? "<缺失>"}' 不是 lyre.release-manifest/v2；"
                    + "v1 仅用于迁移/工具，启动只接受 v2。");
            }

            var missing = new List<string>();
            if (document.RequiredContracts is null)
                missing.Add("requiredContracts");
            if (document.OfficialPlugins is null)
                missing.Add("officialPlugins");
            if (document.ProtectedPlugins is null)
                missing.Add("protectedPlugins");
            if (document.CriticalPlugins is null)
                missing.Add("criticalPlugins");
            if (missing.Count > 0)
                return Invalid($"发行清单缺少 {string.Join("、", missing)}。");

            var required = new List<RequiredContract>();
            foreach (RequiredContractDocument? item in document.RequiredContracts!)
            {
                if (item is null)
                    return Invalid("requiredContracts 的 contract 与 reason 都不能为空。");

                string? contract = item.Contract;
                string? reason = item.Reason;
                if (string.IsNullOrWhiteSpace(contract) || string.IsNullOrWhiteSpace(reason))
                    return Invalid("requiredContracts 的 contract 与 reason 都不能为空。");

                required.Add(new RequiredContract(contract, reason));
            }

            if (required.Count == 0)
                return Invalid("requiredContracts 至少要登记一项必需契约。");

            string? officialError = ValidatePluginIds("officialPlugins", document.OfficialPlugins!);
            if (officialError is not null)
                return Invalid(officialError);

            string? protectedError = ValidatePluginIds("protectedPlugins", document.ProtectedPlugins!);
            if (protectedError is not null)
                return Invalid(protectedError);
            if (document.ProtectedPlugins!.Count == 0)
                return Invalid("protectedPlugins 至少要登记一个插件，不能静默降级为空保护。");

            string? criticalError = ValidatePluginIds("criticalPlugins", document.CriticalPlugins!);
            if (criticalError is not null)
                return Invalid(criticalError);
            if (document.CriticalPlugins!.Count == 0)
                return Invalid("criticalPlugins 至少要登记一个插件。");

            return new ReleaseManifestReadResult(
                new ReleaseManifest(
                    ReleaseManifest.CurrentSchema,
                    required,
                    [.. document.OfficialPlugins!],
                    [.. document.ProtectedPlugins!],
                    [.. document.CriticalPlugins!]),
                null);
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            return Invalid($"发行清单读取失败：{ex.Message}");
        }
    }

    private static ReleaseManifestReadResult Invalid(string message) =>
        new(
            null,
            new GovernanceDiagnostic(DiagnosticCodes.ManifestInvalid, message, null, null),
            new PluginProtectionDiagnostic(PluginProtectionDiagnosticCodes.PolicyUnavailable, message));

    private static string? ValidatePluginIds(string field, IReadOnlyList<string> ids)
    {
        if (ids.Any(id => string.IsNullOrWhiteSpace(id)))
            return $"{field} 不能包含空白 Id。";

        if (ids.Distinct(StringComparer.Ordinal).Count() != ids.Count)
            return $"{field} 不能包含重复 Id。";

        return null;
    }

    private sealed record ReleaseManifestDocument(
        string? Schema,
        IReadOnlyList<RequiredContractDocument?>? RequiredContracts,
        IReadOnlyList<string>? OfficialPlugins,
        IReadOnlyList<string>? ProtectedPlugins,
        IReadOnlyList<string>? CriticalPlugins);

    private sealed record RequiredContractDocument(string? Contract, string? Reason);
}
