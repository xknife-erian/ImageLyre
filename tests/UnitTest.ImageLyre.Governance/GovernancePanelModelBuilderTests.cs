using FluentAssertions;
using ImageLyre.Contracts.Diagnostics;
using ImageLyre.Contracts.Governance;
using ImageLyre.Contracts.Platform;
using Xunit;

namespace ImageLyre.Governance.Tests;

/// <summary>守住治理面板的纯数据投影：插件行、依赖树行、运行读数与受限提示。</summary>
public sealed class GovernancePanelModelBuilderTests
{
    [Fact(DisplayName = "1.插件行与快照插件一一对应，空快照得到空行")]
    public void Test001()
    {
        PluginSnapshot empty = Snapshot([]);
        PluginSnapshot one = Snapshot([
            Record("lyre.shell.workbench", "工作台壳", "Running"),
            Record("lyre.test.broken", "故障样本", "Failed", failure: "构造失败"),
        ]);

        GovernancePanelModel emptyModel = GovernancePanelModelBuilder.Build(empty);
        GovernancePanelModel model = GovernancePanelModelBuilder.Build(one);

        emptyModel.PluginRows.Should().BeEmpty();
        model.PluginRows.Should().HaveCount(2);
        model.PluginRows.Select(row => row.Id).Should().ContainInOrder("lyre.shell.workbench", "lyre.test.broken");
        model.PluginRows[1].FailureReason.Should().Be("构造失败");
    }

    [Fact(DisplayName = "2.缺失与重复提供方在依赖行留下「缺」「重」标记")]
    public void Test002()
    {
        var node = new PluginDependencyNode(
            "ImageLyre.Contracts.Platform.IPlatformCapabilities",
            null,
            DependencyEdgeKind.Requires,
            MissingProvider: true,
            DuplicateProvider: true,
            []);

        GovernancePanelModel model = GovernancePanelModelBuilder.Build(Snapshot([], [node]));

        DependencyPanelRow row = model.DependencyRows.Should().ContainSingle().Subject;
        row.Text.Should().Contain("Requires");
        row.Text.Should().Contain("缺");
        row.Text.Should().Contain("重");
        row.Indent.Should().Be(0);
    }

    [Fact(DisplayName = "3.依赖树按子节点逐层增加缩进")]
    public void Test003()
    {
        var child = new PluginDependencyNode(
            "ImageLyre.Contracts.Diagnostics.IPerformanceMonitor",
            "lyre.capability.performance",
            DependencyEdgeKind.After,
            false,
            false,
            []);
        var root = new PluginDependencyNode(
            "ImageLyre.Contracts.Platform.IPlatformCapabilities",
            "lyre.capability.platform",
            DependencyEdgeKind.Requires,
            false,
            false,
            [child]);

        GovernancePanelModel model = GovernancePanelModelBuilder.Build(Snapshot([], [root]));

        model.DependencyRows.Should().HaveCount(2);
        model.DependencyRows[0].Indent.Should().Be(0);
        model.DependencyRows[0].EdgeKind.Should().Be(DependencyEdgeKind.Requires);
        model.DependencyRows[1].Indent.Should().Be(1);
        model.DependencyRows[1].EdgeKind.Should().Be(DependencyEdgeKind.After);
    }

    [Fact(DisplayName = "4.受限快照生成缺失契约提示行")]
    public void Test004()
    {
        string contract = "ImageLyre.Contracts.Platform.IPlatformCapabilities";
        var restricted = new RestrictedModeStatus(true, [contract], "缺少必需契约");
        PluginSnapshot snapshot = Snapshot([], restricted: restricted);

        GovernancePanelModel model = GovernancePanelModelBuilder.Build(snapshot);

        model.RestrictedHint.Should().NotBeNullOrWhiteSpace();
        model.RestrictedHint.Should().Contain(contract);
    }

    [Fact(DisplayName = "5.运行读数固定五项，平台缺失只影响 OS，性能缺失整组标不可用")]
    public void Test005()
    {
        PluginSnapshot snapshot = Snapshot([]);
        var performance = new PerformanceSnapshot
        {
            Timestamp = DateTimeOffset.UtcNow,
            WorkingSetMb = 12.5,
            ManagedHeapMb = 8,
            CpuPercent = 4.2,
            ThreadCount = 7,
            Uptime = TimeSpan.FromSeconds(65),
        };

        GovernancePanelModel noData = GovernancePanelModelBuilder.Build(snapshot);
        GovernancePanelModel withData = GovernancePanelModelBuilder.Build(
            snapshot,
            performance: performance,
            platform: new FakePlatform(OperatingSystemKind.Windows));
        GovernancePanelModel noPlatform = GovernancePanelModelBuilder.Build(snapshot, performance);

        noData.RuntimeRows.Should().HaveCount(5);
        noData.RuntimeRows.Should().OnlyContain(row => !row.IsAvailable);
        withData.RuntimeRows.Should().HaveCount(5);
        withData.RuntimeRows.Should().OnlyContain(row => row.IsAvailable);
        withData.RuntimeRows[0].Value.Should().Be("Windows");
        withData.RuntimeRows[1].Value.Should().Be("12.5 MB");
        withData.RuntimeRows[2].Value.Should().Be("7");
        withData.RuntimeRows[3].Value.Should().Be("4.2%");
        withData.RuntimeRows[4].Value.Should().Be("00:01:05");
        noPlatform.RuntimeRows[0].IsAvailable.Should().BeFalse();
        noPlatform.RuntimeRows.Skip(1).Should().OnlyContain(row => row.IsAvailable);
    }

    private static PluginSnapshot Snapshot(
        IReadOnlyList<PluginRecord>? plugins,
        IReadOnlyList<PluginDependencyNode>? roots = null,
        RestrictedModeStatus? restricted = null) =>
        new(
            DateTimeOffset.UtcNow,
            plugins ?? [],
            roots ?? [],
            [],
            restricted ?? new RestrictedModeStatus(false, [], null));

    private static PluginRecord Record(
        string id,
        string name,
        string state,
        string? failure = null) =>
        new(
            id,
            name,
            "1.0.0",
            state,
            IsModule: true,
            "Local",
            "Test.Assembly",
            [],
            0,
            DependencyGrade.None,
            failure);

    private sealed class FakePlatform(OperatingSystemKind currentOS) : IPlatformCapabilities
    {
        public OperatingSystemKind CurrentOS { get; } = currentOS;

        public bool Supports(PlatformCapability capability) => true;

        public IObservable<PlatformCapability> CapabilityChanged => System.Reactive.Linq.Observable.Never<PlatformCapability>();
    }
}
