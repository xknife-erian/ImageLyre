using System.Globalization;
using ImageLyre.Contracts.Diagnostics;
using ImageLyre.Contracts.Governance;
using ImageLyre.Contracts.Platform;

namespace ImageLyre.Governance;

/// <summary>治理面板的一行插件摘要。</summary>
public sealed record PluginPanelRow(
    string Id,
    string Name,
    string State,
    bool IsModule,
    string Origin,
    IReadOnlyList<string> ProvidedContracts,
    int DependencyCount,
    string Grade,
    string? FailureReason);

/// <summary>治理面板的一行依赖树文本；Indent 是相对根节点的层级。</summary>
public sealed record DependencyPanelRow(
    string Text,
    int Indent,
    string EdgeKind,
    bool MissingProvider,
    bool DuplicateProvider);

/// <summary>治理面板「运行」页的一行读数；IsAvailable 为 false 时 UI 显示本地化的「不可用」。</summary>
public sealed record RuntimePanelRow(string LabelKey, string Value, bool IsAvailable = true);

/// <summary>三个页签共享的只读面板模型。</summary>
public sealed record GovernancePanelModel(
    IReadOnlyList<PluginPanelRow> PluginRows,
    IReadOnlyList<DependencyPanelRow> DependencyRows,
    IReadOnlyList<RuntimePanelRow> RuntimeRows,
    string? RestrictedHint);

/// <summary>治理面板运行页的稳定标签键；与 Feature.Plugins 的资源源共用。</summary>
public static class GovernancePanelRuntimeKeys
{
    /// <summary>操作系统标签。</summary>
    public const string Os = "lyre.feature.plugins.runtime.os";

    /// <summary>内存标签。</summary>
    public const string Memory = "lyre.feature.plugins.runtime.memory";

    /// <summary>线程数标签。</summary>
    public const string Threads = "lyre.feature.plugins.runtime.threads";

    /// <summary>CPU 标签。</summary>
    public const string Cpu = "lyre.feature.plugins.runtime.cpu";

    /// <summary>运行时长标签。</summary>
    public const string Uptime = "lyre.feature.plugins.runtime.uptime";
}

/// <summary>把治理快照与运行读数投影成可测试的纯模型，UI 不再自行计算行。</summary>
public static class GovernancePanelModelBuilder
{
    /// <summary>生成面板模型。</summary>
    /// <param name="snapshot">治理快照，不可为 <see langword="null"/>。</param>
    /// <param name="performance">性能快照；为空时运行读数为占位。</param>
    /// <param name="platform">平台能力；为空时 OS 值为占位。</param>
    /// <returns>三个页签共用的只读模型。</returns>
    public static GovernancePanelModel Build(
        PluginSnapshot snapshot,
        PerformanceSnapshot? performance = null,
        IPlatformCapabilities? platform = null)
    {
        ArgumentNullException.ThrowIfNull(snapshot);

        PluginPanelRow[] pluginRows =
        [
            .. snapshot.Plugins.Select(plugin => new PluginPanelRow(
                plugin.Id,
                plugin.Name,
                plugin.State,
                plugin.IsModule,
                plugin.Origin,
                plugin.ProvidedContracts,
                plugin.DependencyCount,
                plugin.Grade,
                plugin.FailureReason)),
        ];

        var dependencyRows = new List<DependencyPanelRow>();
        foreach (PluginDependencyNode root in snapshot.Roots)
            AppendDependency(root, 0, dependencyRows);

        string? restrictedHint = snapshot.Restricted.IsRestricted
                                     ? string.Join("、", snapshot.Restricted.MissingContracts)
                                     : null;

        return new GovernancePanelModel(
            pluginRows,
            dependencyRows,
            BuildRuntimeRows(performance, platform),
            restrictedHint);
    }

    private static void AppendDependency(
        PluginDependencyNode node,
        int indent,
        List<DependencyPanelRow> rows)
    {
        string markers = (node.MissingProvider ? " [缺]" : string.Empty) +
                         (node.DuplicateProvider ? " [重]" : string.Empty);
        rows.Add(new DependencyPanelRow(
            $"{node.EdgeKind} {node.Contract}{markers}",
            indent,
            node.EdgeKind,
            node.MissingProvider,
            node.DuplicateProvider));

        foreach (PluginDependencyNode child in node.Children)
            AppendDependency(child, indent + 1, rows);
    }

    private static RuntimePanelRow[] BuildRuntimeRows(
        PerformanceSnapshot? performance,
        IPlatformCapabilities? platform) =>
    [
        new(
            GovernancePanelRuntimeKeys.Os,
            platform?.CurrentOS.ToString() ?? string.Empty,
            platform is not null),
        new(
            GovernancePanelRuntimeKeys.Memory,
            performance is null
                ? string.Empty
                : $"{performance.WorkingSetMb.ToString("F1", CultureInfo.InvariantCulture)} MB",
            performance is not null),
        new(
            GovernancePanelRuntimeKeys.Threads,
            performance?.ThreadCount.ToString(CultureInfo.InvariantCulture) ?? string.Empty,
            performance is not null),
        new(
            GovernancePanelRuntimeKeys.Cpu,
            performance is null
                ? string.Empty
                : $"{performance.CpuPercent.ToString("F1", CultureInfo.InvariantCulture)}%",
            performance is not null),
        new(
            GovernancePanelRuntimeKeys.Uptime,
            performance is null
                ? string.Empty
                : performance.Uptime.ToString(@"hh\:mm\:ss", CultureInfo.InvariantCulture),
            performance is not null),
    ];
}
