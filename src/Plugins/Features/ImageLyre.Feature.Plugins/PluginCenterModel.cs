using System.Text;
using ImageLyre.Contracts;
using ImageLyre.Contracts.Diagnostics;
using ImageLyre.Contracts.Governance;

namespace ImageLyre.Feature.Plugins;

/// <summary>插件中心首屏健康结论。</summary>
internal enum PluginCenterHealth
{
    Normal,
    Degraded,
    Restricted,
    Failed,
}

/// <summary>首屏健康结论与受影响能力。</summary>
/// <param name="Health">健康等级。</param>
/// <param name="Affected">失败插件或缺失契约的可读名称。</param>
internal sealed record PluginCenterHealthResult(PluginCenterHealth Health, IReadOnlyList<string> Affected);

/// <summary>插件页用户层的一行；只含名称、版本、状态、失败原因与核心标记，不含 Id/模块/契约等技术列。</summary>
/// <param name="Name">插件显示名。</param>
/// <param name="Version">插件版本。</param>
/// <param name="State">本地化后的运行状态。</param>
/// <param name="FailureReason">失败原因；无失败时为 <see langword="null"/>。</param>
/// <param name="IsCore">是否为内置核心。</param>
internal sealed record PluginCenterUserRow(
    string Name,
    string Version,
    string State,
    string? FailureReason,
    bool IsCore);

/// <summary>插件页的两组用户层行与空态标记。</summary>
/// <param name="CoreRows">内置核心插件行。</param>
/// <param name="OtherRows">非内置插件行；当前版本通常为空。</param>
/// <param name="ShowEmptyThirdParty">是否显示“仅包含内置核心插件”的空态说明。</param>
internal sealed record PluginCenterPluginPage(
    IReadOnlyList<PluginCenterUserRow> CoreRows,
    IReadOnlyList<PluginCenterUserRow> OtherRows,
    bool ShowEmptyThirdParty);

/// <summary>插件中心纯投影逻辑：把治理/保护/操作契约转成用户层行、健康结论与诊断文本。</summary>
/// <remarks>本类不触碰控件、不写日志、不调用插件管理器；窗口与测试共用同一投影口径。</remarks>
internal static class PluginCenterModel
{
    /// <summary>构造插件页用户层数据；核心标记来自保护策略，<c>Origin</c> 不参与来源展示。</summary>
    internal static PluginCenterPluginPage BuildPluginPage(
        PluginSnapshot snapshot,
        IPluginProtectionPolicy policy,
        ILocalizationService localization)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentNullException.ThrowIfNull(policy);
        ArgumentNullException.ThrowIfNull(localization);

        var core = new List<PluginCenterUserRow>();
        var other = new List<PluginCenterUserRow>();
        foreach (PluginRecord plugin in snapshot.Plugins)
        {
            bool isCore = policy.IsProtected(plugin.Id);
            var row = new PluginCenterUserRow(
                plugin.Name,
                plugin.Version,
                StateText(localization, plugin.State),
                plugin.FailureReason,
                isCore);
            (isCore ? core : other).Add(row);
        }

        return new PluginCenterPluginPage(core, other, other.Count == 0);
    }

    /// <summary>把治理运行状态映射为本地化状态文本；未知状态保留原值。</summary>
    internal static string StateText(ILocalizationService localization, string state)
    {
        ArgumentNullException.ThrowIfNull(localization);
        return state switch
        {
            "Running" => localization.Get(PluginsStringKeys.StateRunning),
            "Failed" => localization.Get(PluginsStringKeys.StateFailed),
            "Disabled" => localization.Get(PluginsStringKeys.StateDisabled),
            "Stopped" => localization.Get(PluginsStringKeys.StateStopped),
            _ => state,
        };
    }

    /// <summary>根据失败插件、受限模式与依赖诊断给出首屏健康结论。</summary>
    internal static PluginCenterHealthResult EvaluateHealth(PluginSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);

        var affected = new List<string>();
        bool failed = false;
        foreach (PluginRecord plugin in snapshot.Plugins)
        {
            if (plugin.State == "Failed")
            {
                failed = true;
                affected.Add(plugin.Name);
            }
        }

        foreach (string contract in snapshot.Restricted.MissingContracts)
            affected.Add(contract);

        PluginCenterHealth health = failed
            ? PluginCenterHealth.Failed
            : snapshot.Restricted.IsRestricted
                ? PluginCenterHealth.Restricted
                : snapshot.Diagnostics.Count > 0
                    ? PluginCenterHealth.Degraded
                    : PluginCenterHealth.Normal;
        return new PluginCenterHealthResult(health, affected);
    }

    /// <summary>构造选中插件的诊断层详情文本，包含技术列与管理操作原因。</summary>
    internal static string BuildPluginDetail(
        PluginRecord plugin,
        IPluginProtectionPolicy policy,
        IPluginOperationAvailability operations,
        ILocalizationService localization)
    {
        ArgumentNullException.ThrowIfNull(plugin);
        ArgumentNullException.ThrowIfNull(policy);
        ArgumentNullException.ThrowIfNull(operations);
        ArgumentNullException.ThrowIfNull(localization);

        var builder = new StringBuilder();
        builder.AppendLine($"{localization.Get(PluginsStringKeys.DetailId)}{plugin.Id}");
        builder.AppendLine($"{localization.Get(PluginsStringKeys.DetailModule)}{(plugin.IsModule ? "Module" : "Feature")}");
        builder.AppendLine($"{localization.Get(PluginsStringKeys.DetailAssembly)}{plugin.Assembly}");
        builder.AppendLine($"{localization.Get(PluginsStringKeys.DetailDependencies)}{plugin.DependencyCount}");
        builder.AppendLine($"{localization.Get(PluginsStringKeys.DetailGrade)}{plugin.Grade}");
        builder.AppendLine($"{localization.Get(PluginsStringKeys.DetailContracts)}{string.Join(", ", plugin.ProvidedContracts)}");
        builder.AppendLine($"{localization.Get(PluginsStringKeys.DetailCritical)}{(policy.IsCritical(plugin.Id) ? localization.Get(PluginsStringKeys.Yes) : localization.Get(PluginsStringKeys.No))}");
        builder.AppendLine($"{localization.Get(PluginsStringKeys.DetailProtected)}{(policy.IsProtected(plugin.Id) ? localization.Get(PluginsStringKeys.Yes) : localization.Get(PluginsStringKeys.No))}");
        IReadOnlyList<PluginOperationAvailability> availability = operations.GetOperations(plugin.Id);
        var reasons = availability
            .Where(operation => !operation.IsAvailable)
            .Select(operation => $"{operation.Operation}: {operation.UnavailableReason}")
            .Distinct(StringComparer.Ordinal)
            .ToArray();
        builder.AppendLine(reasons.Length == 0
            ? localization.Get(PluginsStringKeys.DetailOperations)
            : $"{localization.Get(PluginsStringKeys.DetailOperations)}{localization.Get(PluginsStringKeys.DetailOperationUnavailable)} {string.Join(" ", reasons)}");
        return builder.ToString().TrimEnd();
    }

    /// <summary>把依赖树根节点递归投影为缩进文本；缺失与重复提供方带标记，深度限制防止异常环。</summary>
    internal static string FormatDependencies(
        PluginSnapshot snapshot,
        ILocalizationService localization,
        int maxDepth = 8)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentNullException.ThrowIfNull(localization);

        var builder = new StringBuilder();
        foreach (PluginDependencyNode root in snapshot.Roots)
            AppendDependency(builder, root, localization, 0, Math.Max(0, maxDepth));
        return builder.ToString().TrimEnd();
    }

    private static void AppendDependency(
        StringBuilder builder,
        PluginDependencyNode node,
        ILocalizationService localization,
        int depth,
        int maxDepth)
    {
        if (depth > maxDepth)
            return;

        builder.Append(' ', depth * 2);
        builder.Append(node.Contract);
        builder.Append(" -> ");
        builder.Append(node.ProviderPluginId ?? localization.Get(PluginsStringKeys.Unavailable));
        if (node.MissingProvider)
            builder.Append($" [{localization.Get(PluginsStringKeys.DependenciesMissing)}]");
        if (node.DuplicateProvider)
            builder.Append($" [{localization.Get(PluginsStringKeys.DependenciesDuplicate)}]");
        builder.AppendLine();
        foreach (PluginDependencyNode child in node.Children)
            AppendDependency(builder, child, localization, depth + 1, maxDepth);
    }

    /// <summary>格式化槽位附件类别列表。</summary>
    internal static string FormatAttachmentKinds(IReadOnlyList<AttachmentKind> kinds)
    {
        ArgumentNullException.ThrowIfNull(kinds);
        return string.Join(", ", kinds.Select(kind => kind.ToString()));
    }

    /// <summary>读取可选的性能监控快照；提供者缺席或采样失败时返回 <see langword="null"/>。</summary>
    internal static PerformanceSnapshot? TryReadPerformance(Lazy<IPerformanceMonitor>? performance)
    {
        try
        {
            return performance?.Value.GetPerformanceSnapshot();
        }
        catch
        {
            return null;
        }
    }
}
