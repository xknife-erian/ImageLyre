using Cangming.PicoPlugins.Core;
using Cangming.PicoPlugins.Core.Modules;
using FluentAssertions;
using ImageLyre.Contracts.Governance;
using ImageLyre.Contracts.Platform;
using Xunit;

namespace ImageLyre.Governance.Tests;

/// <summary>守住治理 builder 的空快照、失败原因、依赖图、分级与受限模式。</summary>
public sealed class PluginGovernanceBuilderTests
{
    [Fact(DisplayName = "1.空插件清单返回空快照")]
    public void Test001()
    {
        // Act
        PluginSnapshot snapshot = new PluginGovernanceBuilder().Build([]);

        // Assert
        snapshot.CapturedAt.Offset.Should().Be(TimeSpan.Zero);
        snapshot.Plugins.Should().BeEmpty();
        snapshot.Roots.Should().BeEmpty();
        snapshot.Diagnostics.Should().BeEmpty();
        snapshot.Restricted.IsRestricted.Should().BeFalse();
        snapshot.Restricted.MissingContracts.Should().BeEmpty();
    }

    [Fact(DisplayName = "2.Broken 条目被列出，失败原因来自 sink")]
    public void Test002()
    {
        // Arrange
        var sink = new GovernanceDiagnosticSink();
        sink.Report(new GovernanceDiagnostic(
            DiagnosticCodes.PluginConstructionFailed, "boom", "broken", null));
        PluginDescriptor broken = Descriptor(
            "broken",
            state: PluginStateName.Failed);

        // Act
        PluginSnapshot snapshot = new PluginGovernanceBuilder().Build([broken], sinkDiagnostics: sink.Snapshot());

        // Assert
        PluginRecord record = snapshot.Plugins.Single();
        record.Id.Should().Be("broken");
        record.State.Should().Be(PluginStateName.Failed);
        record.FailureReason.Should().Be("boom");
        snapshot.Diagnostics.Should().ContainSingle(
            diagnostic => diagnostic.Code == DiagnosticCodes.PluginConstructionFailed &&
                          diagnostic.PluginId == "broken");
    }

    [Fact(DisplayName = "3.插件状态与来源映射到冻结名称")]
    public void Test003()
    {
        PluginMapping.ToStateName(PluginState.Running).Should().Be(PluginStateName.Running);
        PluginMapping.ToStateName(PluginState.Failed).Should().Be(PluginStateName.Failed);
        PluginMapping.ToStateName(PluginState.Disabled).Should().Be(PluginStateName.Disabled);
        PluginMapping.ToOriginName(PluginOrigin.Local).Should().Be("Local");
        PluginMapping.ToOriginName(PluginOrigin.Sandbox).Should().Be("Sandbox");
    }

    [Fact(DisplayName = "4.Requires、Optional、After 三类边都出现在依赖树")]
    public void Test004()
    {
        // Arrange
        PluginDescriptor alpha = Descriptor("alpha", typeof(AlphaModule));
        PluginDescriptor beta = Descriptor("beta", typeof(BetaModule));
        PluginDescriptor gamma = Descriptor("gamma", typeof(GammaModule));
        PluginDescriptor consumer = Descriptor(
            "consumer",
            typeof(ConsumerModule),
            dependencies:
            [
                new PluginDependencyDescriptor(typeof(AlphaContract), Required: true),
                new PluginDependencyDescriptor(typeof(BetaContract), Required: false),
            ],
            order: [typeof(GammaContract)]);

        // Act
        PluginSnapshot snapshot = new PluginGovernanceBuilder().Build([alpha, beta, gamma, consumer]);

        // Assert
        snapshot.Roots.Select(root => root.EdgeKind).Should().Contain(
            [DependencyEdgeKind.Requires, DependencyEdgeKind.Optional, DependencyEdgeKind.After]);
        PluginRecord record = snapshot.Plugins.Single(item => item.Id == "consumer");
        record.DependencyCount.Should().Be(2);
        record.Grade.Should().Be(DependencyGrade.Low);
    }

    [Fact(DisplayName = "5.缺失必需契约产生 contract.missing 并标记根节点")]
    public void Test005()
    {
        // Arrange
        PluginDescriptor consumer = Descriptor(
            "consumer",
            typeof(ConsumerModule),
            dependencies: [new PluginDependencyDescriptor(typeof(AlphaContract), Required: true)]);

        // Act
        PluginSnapshot snapshot = new PluginGovernanceBuilder().Build([consumer]);

        // Assert
        snapshot.Diagnostics.Should().ContainSingle(
            diagnostic => diagnostic.Code == DiagnosticCodes.ContractMissing &&
                          diagnostic.Contract == typeof(AlphaContract).FullName);
        PluginDependencyNode root = snapshot.Roots.Single();
        root.MissingProvider.Should().BeTrue();
        root.ProviderPluginId.Should().BeNull();
    }

    [Fact(DisplayName = "6.同一契约两个提供方产生重复诊断并标记边")]
    public void Test006()
    {
        // Arrange
        PluginDescriptor first = Descriptor("alpha-one", typeof(AlphaModule));
        PluginDescriptor second = Descriptor("alpha-two", typeof(DuplicateAlphaModule));
        PluginDescriptor consumer = Descriptor(
            "consumer",
            typeof(ConsumerModule),
            dependencies: [new PluginDependencyDescriptor(typeof(AlphaContract), Required: true)]);

        // Act
        PluginSnapshot snapshot = new PluginGovernanceBuilder().Build([first, second, consumer]);

        // Assert
        snapshot.Diagnostics.Should().ContainSingle(
            diagnostic => diagnostic.Code == DiagnosticCodes.ContractMultipleProviders &&
                          diagnostic.Contract == typeof(AlphaContract).FullName);
        PluginDependencyNode root = snapshot.Roots.Single();
        root.DuplicateProvider.Should().BeTrue();
        root.ProviderPluginId.Should().Be("alpha-one");
    }

    [Fact(DisplayName = "7.依赖环产生 dependency.cycle 并在环处截断")]
    public void Test007()
    {
        // Arrange
        PluginDescriptor alpha = Descriptor(
            "alpha",
            typeof(AlphaModule),
            dependencies: [new PluginDependencyDescriptor(typeof(BetaContract), Required: true)]);
        PluginDescriptor beta = Descriptor(
            "beta",
            typeof(BetaModule),
            dependencies: [new PluginDependencyDescriptor(typeof(AlphaContract), Required: true)]);

        // Act
        PluginSnapshot snapshot = new PluginGovernanceBuilder().Build([alpha, beta]);

        // Assert
        snapshot.Diagnostics.Should().ContainSingle(
            diagnostic => diagnostic.Code == DiagnosticCodes.DependencyCycle);
        snapshot.Roots.Should().HaveCount(2);
        snapshot.Roots.Should().OnlyContain(root => root.Children.Count == 1);
        snapshot.Roots.SelectMany(root => root.Children)
            .SelectMany(child => child.Children)
            .Should()
            .OnlyContain(grandchild => grandchild.Children.Count == 0);
    }

    [Theory(DisplayName = "8.分级边界为 0/3/4/10/11")]
    [InlineData(0, DependencyGrade.None)]
    [InlineData(3, DependencyGrade.Low)]
    [InlineData(4, DependencyGrade.Medium)]
    [InlineData(10, DependencyGrade.Medium)]
    [InlineData(11, DependencyGrade.High)]
    public void Test008(int count, string expectedGrade)
    {
        // Arrange
        var dependencies = new List<PluginDependencyDescriptor>();
        for (int index = 0; index < count; index++)
            dependencies.Add(new PluginDependencyDescriptor(typeof(GradeContract), Required: true));
        PluginDescriptor descriptor = Descriptor(
            "graded",
            typeof(ConsumerModule),
            dependencies: dependencies);

        // Act
        PluginSnapshot snapshot = new PluginGovernanceBuilder().Build([descriptor]);

        // Assert
        snapshot.Plugins.Single().DependencyCount.Should().Be(count);
        snapshot.Plugins.Single().Grade.Should().Be(expectedGrade);
    }

    [Fact(DisplayName = "9.快照不共享输入的可变集合")]
    public void Test009()
    {
        // Arrange
        var plugins = new List<PluginDescriptor> { Descriptor("alpha", typeof(AlphaModule)) };

        // Act
        PluginSnapshot snapshot = new PluginGovernanceBuilder().Build(plugins);
        plugins.Add(Descriptor("beta", typeof(BetaModule)));

        // Assert
        snapshot.Plugins.Should().ContainSingle();
        snapshot.Plugins[0].Id.Should().Be("alpha");
    }

    [Fact(DisplayName = "10.缺失 IPlatformCapabilities 时进入受限模式并列出契约名")]
    public void Test010()
    {
        // Arrange
        string contract = typeof(IPlatformCapabilities).FullName!;
        var manifest = new ReleaseManifest(
            ReleaseManifest.CurrentSchema,
            [new RequiredContract(contract, "平台能力是其他能力的前置")],
            [],
            [],
            []);

        // Act
        PluginSnapshot snapshot = new PluginGovernanceBuilder().Build([], manifest);

        // Assert
        snapshot.Restricted.IsRestricted.Should().BeTrue();
        snapshot.Restricted.MissingContracts.Should().ContainSingle(contract);
        snapshot.Restricted.Reason.Should().Contain(contract);
    }

    [Fact(DisplayName = "11.清单登记不存在的官方插件产生 manifest.mismatch")]
    public void Test011()
    {
        // Arrange
        var manifest = new ReleaseManifest(
            ReleaseManifest.CurrentSchema,
            [],
            ["ghost.plugin"],
            [],
            []);
        PluginDescriptor alpha = Descriptor("alpha", typeof(AlphaModule));

        // Act
        PluginSnapshot snapshot = new PluginGovernanceBuilder().Build([alpha], manifest);

        // Assert
        snapshot.Diagnostics.Should().ContainSingle(
            diagnostic => diagnostic.Code == DiagnosticCodes.ManifestMismatch &&
                          diagnostic.PluginId == "ghost.plugin");
    }

    [Fact(DisplayName = "12.可选契约缺失只标记边，不产生缺失诊断")]
    public void Test012()
    {
        // Arrange
        PluginDescriptor consumer = Descriptor(
            "consumer",
            typeof(ConsumerModule),
            dependencies: [new PluginDependencyDescriptor(typeof(AlphaContract), Required: false)]);

        // Act
        PluginSnapshot snapshot = new PluginGovernanceBuilder().Build([consumer]);

        // Assert
        snapshot.Diagnostics.Should().NotContain(
            diagnostic => diagnostic.Code == DiagnosticCodes.ContractMissing);
        snapshot.Roots.Single().EdgeKind.Should().Be(DependencyEdgeKind.Optional);
        snapshot.Roots.Single().MissingProvider.Should().BeTrue();
    }

    [Fact(DisplayName = "13.清单读取失败诊断进入快照但不改变插件记录")]
    public void Test013()
    {
        // Arrange
        var diagnostic = new GovernanceDiagnostic(
            DiagnosticCodes.ManifestInvalid, "清单缺失", null, null);
        PluginDescriptor alpha = Descriptor("alpha", typeof(AlphaModule));

        // Act
        PluginSnapshot snapshot = new PluginGovernanceBuilder().Build(
            [alpha],
            manifest: null,
            manifestDiagnostic: diagnostic);

        // Assert
        snapshot.Diagnostics.Should().ContainSingle(
            item => item.Code == DiagnosticCodes.ManifestInvalid && item.Message == "清单缺失");
        snapshot.Plugins.Should().ContainSingle();
        snapshot.Restricted.IsRestricted.Should().BeFalse();
    }

    [Fact(DisplayName = "14.附着失败诊断进入快照并成为插件失败原因")]
    public void Test014()
    {
        // Arrange
        var sink = new GovernanceDiagnosticSink();
        sink.Report(new GovernanceDiagnostic(
            DiagnosticCodes.AttachmentFailed, "attach boom", "feature", null));
        PluginDescriptor feature = Descriptor(
            "feature",
            typeof(ConsumerModule),
            isModule: false);

        // Act
        PluginSnapshot snapshot = new PluginGovernanceBuilder().Build([feature], sinkDiagnostics: sink.Snapshot());

        // Assert
        snapshot.Diagnostics.Should().ContainSingle(
            diagnostic => diagnostic.Code == DiagnosticCodes.AttachmentFailed &&
                          diagnostic.PluginId == "feature");
        snapshot.Plugins.Single().FailureReason.Should().Be("attach boom");
    }

    [Fact(DisplayName = "15.必需契约有提供方时不进入受限模式")]
    public void Test015()
    {
        // Arrange
        string contract = typeof(IPlatformCapabilities).FullName!;
        var manifest = new ReleaseManifest(
            ReleaseManifest.CurrentSchema,
            [new RequiredContract(contract, "平台能力是其他能力的前置")],
            [],
            [],
            []);
        PluginDescriptor platform = Descriptor("platform", typeof(PlatformStandIn));

        // Act
        PluginSnapshot snapshot = new PluginGovernanceBuilder().Build([platform], manifest);

        // Assert
        snapshot.Restricted.IsRestricted.Should().BeFalse();
        snapshot.Restricted.MissingContracts.Should().BeEmpty();
    }

    private static PluginDescriptor Descriptor(
        string id,
        Type? pluginType = null,
        IReadOnlyList<PluginDependencyDescriptor>? dependencies = null,
        IReadOnlyList<Type>? order = null,
        string state = PluginStateName.Running,
        string origin = nameof(PluginOrigin.Local),
        bool isModule = true,
        string? failure = null) =>
        new(
            id,
            id,
            "1.0.0",
            state,
            IsModule: isModule,
            origin,
            "Test.Assembly",
            pluginType,
            dependencies ?? [],
            order ?? [],
            failure);

    private sealed class AlphaContract;
    private sealed class BetaContract;
    private sealed class GammaContract;
    private sealed class GradeContract;

    private sealed class AlphaModule : BasePicoModule<AlphaContract>
    {
        protected override AlphaContract Module => new();
    }

    private sealed class DuplicateAlphaModule : IModuleBuilder<AlphaContract>
    {
        public Lazy<AlphaContract> Build(params object[] args) => new(() => new AlphaContract());
    }

    private sealed class BetaModule : IModuleBuilder<BetaContract>
    {
        public Lazy<BetaContract> Build(params object[] args) => new(() => new BetaContract());
    }

    private sealed class GammaModule : IModuleBuilder<GammaContract>
    {
        public Lazy<GammaContract> Build(params object[] args) => new(() => new GammaContract());
    }

    private sealed class PlatformStandIn : IModuleBuilder<IPlatformCapabilities>
    {
        public Lazy<IPlatformCapabilities> Build(params object[] args) =>
            new(() => throw new NotSupportedException("测试只验证映射，不取平台能力实例。"));
    }

    private sealed class ConsumerModule
    {
    }
}
