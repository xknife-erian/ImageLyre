namespace ImageLyre.Contracts.Governance;

/// <summary>宿主策略诊断码；不加入治理快照的封闭诊断码集合，也不进入 <c>lyre.plugins/v1</c>。</summary>
public static class PluginProtectionDiagnosticCodes
{
    /// <summary>启动策略不可用：发行清单为 v1、未知 schema、缺失或非法。</summary>
    public const string PolicyUnavailable = "LYRE-PROTECT-001";

    /// <summary>受保护插件缺失或启动失败。</summary>
    public const string ProtectedPluginUnavailable = "LYRE-PROTECT-002";

    /// <summary>策略拒绝的非法用户操作。</summary>
    public const string OperationDenied = "LYRE-PROTECT-003";
}

/// <summary>一条宿主策略诊断，与治理快照的 <see cref="GovernanceDiagnostic"/> 相互独立。</summary>
/// <param name="Code">固定为 <see cref="PluginProtectionDiagnosticCodes"/> 中的值。</param>
/// <param name="Message">可读原因，包含足够的定位信息。</param>
/// <param name="PluginId">相关插件 Id；清单级诊断时为 <see langword="null"/>。</param>
public sealed record PluginProtectionDiagnostic(
    string Code,
    string Message,
    string? PluginId = null);

/// <summary>受保护插件评估结果：是否阻断启动以及对应诊断。</summary>
/// <param name="BlocksStartup">存在缺失或失败的启动关键插件时为 <see langword="true"/>。</param>
/// <param name="Diagnostics">受保护插件缺失或启动失败的诊断，按策略顺序排列。</param>
public sealed record PluginProtectionEvaluation(
    bool BlocksStartup,
    IReadOnlyList<PluginProtectionDiagnostic> Diagnostics);

/// <summary>保护策略的纯规则：评估受保护插件缺失或失败的影响，并判定非法用户操作。</summary>
/// <remarks>
/// 本类只做纯判定，不读写启动流程、插件管理器或日志；宿主启动步骤与后续生命周期服务按需调用，critical 与 protected
/// 两轴各自按策略查询结果处理，不互相推导。
/// </remarks>
public static class PluginProtectionRules
{
    /// <summary>评估当前插件集合中受保护插件的缺失与失败，并判定是否需要阻断启动。</summary>
    /// <param name="policy">保护策略，不可为 <see langword="null"/>。</param>
    /// <param name="presentPluginIds">当前已知的插件 Id 集合，不可为 <see langword="null"/>。</param>
    /// <param name="failedPluginIds">当前状态为启动失败的插件 Id 集合，不可为 <see langword="null"/>。</param>
    /// <returns>评估结果；启动关键插件缺失或失败时 <see cref="PluginProtectionEvaluation.BlocksStartup"/> 为 <see langword="true"/>。</returns>
    /// <exception cref="ArgumentNullException">任一参数为 <see langword="null"/>。</exception>
    public static PluginProtectionEvaluation Evaluate(
        IPluginProtectionPolicy policy,
        IEnumerable<string> presentPluginIds,
        IEnumerable<string> failedPluginIds)
    {
        ArgumentNullException.ThrowIfNull(policy);
        ArgumentNullException.ThrowIfNull(presentPluginIds);
        ArgumentNullException.ThrowIfNull(failedPluginIds);

        var present = new HashSet<string>(
            presentPluginIds.Where(static id => !string.IsNullOrWhiteSpace(id)),
            StringComparer.Ordinal);
        var failed = new HashSet<string>(
            failedPluginIds.Where(static id => !string.IsNullOrWhiteSpace(id)),
            StringComparer.Ordinal);

        var diagnostics = new List<PluginProtectionDiagnostic>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        bool blocksStartup = false;

        foreach (string pluginId in policy.ProtectedPlugins.Concat(policy.CriticalPlugins))
        {
            if (string.IsNullOrWhiteSpace(pluginId) || !seen.Add(pluginId))
                continue;

            bool isProtected = policy.IsProtected(pluginId);
            bool isCritical = policy.IsCritical(pluginId);
            if (!isProtected && !isCritical)
                continue;

            bool isPresent = present.Contains(pluginId);
            if (isPresent && !failed.Contains(pluginId))
                continue;

            string role = isCritical ? "启动关键插件" : "受保护插件";
            string state = isPresent ? "启动失败" : "缺失";
            diagnostics.Add(new PluginProtectionDiagnostic(
                PluginProtectionDiagnosticCodes.ProtectedPluginUnavailable,
                $"{role} '{pluginId}' {state}。",
                pluginId));
            blocksStartup |= isCritical;
        }

        return new PluginProtectionEvaluation(blocksStartup, diagnostics);
    }

    /// <summary>按保护策略判定一个用户操作是否应被拒绝；允许时返回 <see langword="null"/>。</summary>
    /// <param name="policy">保护策略，不可为 <see langword="null"/>。</param>
    /// <param name="pluginId">目标插件 Id。</param>
    /// <param name="operation">拟执行的操作。</param>
    /// <returns>被拒绝时返回 <see cref="PluginProtectionDiagnosticCodes.OperationDenied"/> 诊断，否则为 <see langword="null"/>。</returns>
    /// <exception cref="ArgumentNullException"><paramref name="policy"/> 为 <see langword="null"/>。</exception>
    public static PluginProtectionDiagnostic? RejectOperation(
        IPluginProtectionPolicy policy,
        string pluginId,
        PluginOperation operation)
    {
        ArgumentNullException.ThrowIfNull(policy);

        if (string.IsNullOrWhiteSpace(pluginId) || !policy.IsProtected(pluginId))
            return null;

        if (operation is not (PluginOperation.Disable or PluginOperation.Uninstall))
            return null;

        return new PluginProtectionDiagnostic(
            PluginProtectionDiagnosticCodes.OperationDenied,
            $"受保护插件 '{pluginId}' 不允许由用户执行 {operation} 操作。",
            pluginId);
    }
}
