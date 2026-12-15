using Avalonia.Threading;
using Cangming.PicoPlugins;
using Cangming.PicoPlugins.Core;
using Cangming.PicoPlugins.Core.Features;
using Cangming.PicoPlugins.Core.Modules;
using Cangming.PicoPlugins.Core.Support;
using FluentAssertions;
using ImageLyre.Contracts.Diagnostics;
using ImageLyre.Contracts.Governance;
using ImageLyre.Contracts.Platform;
using ImageLyre.Feature.Plugins;
using ImageLyre.Feature.Plugins.Internal;
using ImageLyre.Localization;
using ImageLyre.Shell.Contracts;
using ImageLyre.Shell.Contracts.Menus;
using ImageLyre.Shell.Menus;
using ImageLyre.UI.Headless.Tests;
using System.Reflection;
using Xunit;

namespace UnitTest.ImageLyre.Feature.Plugins;

/// <summary>守住插件治理面板的依赖声明、菜单/订阅生命周期、附件访问器与刷新异常口径。</summary>
public sealed class PluginsFeatureTests : HeadlessUiTestBase
{
    private static (PluginsFeature Feature, FakeGovernance Governance, MenuRegistry Menus, LocalizationService Localization)
        CreateStarted(
            CountingModuleBuilder<IPlatformCapabilities>? platform = null,
            CountingModuleBuilder<IPerformanceMonitor>? performance = null)
    {
        var localization = new LocalizationService();
        var menus = new MenuRegistry();
        var governance = new FakeGovernance();
        var modules = new TestModulesManager
        {
            PlatformBuilder = platform,
            PerformanceBuilder = performance,
        };
        var feature = new PluginsFeature();

        ((ISupportUsingIoC)feature).InjectAsync(new Lazy<IIoCManager>(
                new FakeIoC(localization, menus, governance)))
            .GetAwaiter().GetResult();
        ((ISupportUsingModule)feature).InjectAsync(new Lazy<IModulesManager>(() => modules))
            .GetAwaiter().GetResult();
        feature.StartServiceAsync().GetAwaiter().GetResult().Should().BeTrue();

        return (feature, governance, menus, localization);
    }

    private static PluginsPanel GetPanel(PluginsFeature feature) =>
        (PluginsPanel)typeof(PluginsFeature)
            .GetField("_panel", BindingFlags.Instance | BindingFlags.NonPublic)!
            .GetValue(feature)!;

    private static Delegate GetPanelAccessor(PluginsPanel panel, string fieldName) =>
        (Delegate)typeof(PluginsPanel)
            .GetField(fieldName, BindingFlags.Instance | BindingFlags.NonPublic)!
            .GetValue(panel)!;

    [Fact(DisplayName = "1.插件声明为 lyre.feature.plugins 与「插件面板」")]
    public void Test001()
    {
        // Arrange & Act
        var attribute = (PluginAttribute?)Attribute.GetCustomAttribute(
            typeof(PluginsFeature), typeof(PluginAttribute));

        // Assert
        attribute.Should().NotBeNull();
        attribute!.Id.Should().Be("lyre.feature.plugins");
        attribute.Name.Should().Be("插件面板");
    }

    [Fact(DisplayName = "2.启动注册菜单与治理订阅，停止后全部撤销且退订")]
    public async Task Test002()
    {
        // Arrange
        (PluginsFeature feature, FakeGovernance governance, MenuRegistry menus, LocalizationService _) =
            CreateStarted();
        menus.Menus.Select(menu => menu.Id).Should().Equal("plugins");
        governance.ChangedSubscriberCount.Should().Be(1);

        // Act
        bool stopped = await feature.StopServiceAsync();

        // Assert
        stopped.Should().BeTrue();
        menus.Menus.Should().BeEmpty();
        menus.GetItems("plugins").Should().BeEmpty();
        governance.ChangedSubscriberCount.Should().Be(0);

        feature.Dispose();
    }

    [Fact(DisplayName = "3.OnStart 注册菜单失败时回滚已注册的插件菜单与订阅")]
    public async Task Test003()
    {
        // Arrange
        var localization = new LocalizationService();
        var menus = new MenuRegistry();
        var governance = new FakeGovernance();
        menus.RegisterMenu(new MenuDefinition("blocker", "blocker.menu", 0));
        menus.RegisterItem(new MenuItemDefinition(
            "blocker", "blocker.refresh", "blocker.refresh", 0, CommandId: "lyre.plugins.refresh"));
        var feature = new PluginsFeature();
        await ((ISupportUsingIoC)feature).InjectAsync(new Lazy<IIoCManager>(
            new FakeIoC(localization, menus, governance)));
        await ((ISupportUsingModule)feature).InjectAsync(
            new Lazy<IModulesManager>(() => new TestModulesManager()));

        // Act
        Func<Task> start = () => feature.StartServiceAsync();
        var failure = await start.Should().ThrowAsync<InvalidOperationException>();

        // Assert
        failure.Which.Message.Should().Contain("lyre.plugins.refresh");
        menus.Menus.Select(menu => menu.Id).Should().Equal("blocker");
        menus.GetItems("plugins").Should().BeEmpty();
        governance.ChangedSubscriberCount.Should().Be(0);
    }

    [Fact(DisplayName = "4.声明平台与性能为可选依赖，并声明两者均在启动前")]
    public void Test004()
    {
        // Arrange
        var feature = new PluginsFeature();

        // Act
        var dependencies = feature.GetDeclaredDependencies();
        IReadOnlyList<Type> order = feature.GetDeclaredStartupOrder();

        // Assert
        dependencies.Should().Equal(new[]
        {
            new ModuleDependency(typeof(IPlatformCapabilities), false),
            new ModuleDependency(typeof(IPerformanceMonitor), false),
        });
        order.Should().Equal(new[] { typeof(IPlatformCapabilities), typeof(IPerformanceMonitor) });
    }

    [Fact(DisplayName = "5.上下文 Platform 与 Performance 均以 Lazy 暴露")]
    public void Test005()
    {
        // Arrange
        Type platformType = typeof(PluginsFeatureContext)
            .GetProperty(nameof(PluginsFeatureContext.Platform))!
            .PropertyType;
        Type performanceType = typeof(PluginsFeatureContext)
            .GetProperty(nameof(PluginsFeatureContext.Performance))!
            .PropertyType;

        // Act & Assert
        platformType.Should().Be(typeof(Lazy<IPlatformCapabilities>));
        performanceType.Should().Be(typeof(Lazy<IPerformanceMonitor>));
    }

    [Fact(DisplayName = "6.RegisterAttachments 不捕获 context，附着时不求值可选契约，显式刷新才读取")]
    public async Task Test006()
    {
        await RunOnHeadlessUiAsync(() =>
        {
            // Arrange
            var platform = new CountingModuleBuilder<IPlatformCapabilities>(() => new FakePlatformCapabilities());
            var performance = new CountingModuleBuilder<IPerformanceMonitor>(() => new FakePerformanceMonitor());
            (PluginsFeature feature, FakeGovernance _, MenuRegistry _, LocalizationService _) =
                CreateStarted(platform, performance);
            platform.ValueAccessCount.Should().Be(0);
            performance.ValueAccessCount.Should().Be(0);
            var registry = new FakeAttachmentRegistry();

            // Act
            feature.RegisterAttachments(registry);
            PluginsPanel panel = GetPanel(feature);
            Delegate platformAccessor = GetPanelAccessor(panel, "_platform");
            Delegate performanceAccessor = GetPanelAccessor(panel, "_performance");

            // Assert
            registry.ContributedSlots.Should().BeEmpty();
            registry.Attachments.Select(entry => entry.SlotName)
                .Should().Equal(ShellSlots.Toolbar, ShellSlots.Panel);
            platformAccessor.Target.Should().NotBeOfType<PluginsFeatureContext>();
            platformAccessor.Target.Should().NotBeOfType<PluginsFeature>();
            performanceAccessor.Target.Should().NotBeOfType<PluginsFeatureContext>();
            performanceAccessor.Target.Should().NotBeOfType<PluginsFeature>();
            platform.ValueAccessCount.Should().Be(0);
            performance.ValueAccessCount.Should().Be(0);

            panel.Refresh();
            platform.ValueAccessCount.Should().Be(1);
            performance.ValueAccessCount.Should().Be(1);

            feature.Dispose();
        });
    }

    [Fact(DisplayName = "7.PluginsPanel.Refresh 不吞掉契约异常")]
    public async Task Test007()
    {
        await RunOnHeadlessUiAsync(() =>
        {
            // Arrange
            var panel = new PluginsPanel(
                new LocalizationService(),
                new FakeGovernance(),
                () => throw new InvalidOperationException("平台能力求值失败"),
                () => null);

            // Act
            Action refresh = () => panel.Refresh();

            // Assert
            refresh.Should().Throw<InvalidOperationException>().WithMessage("*平台能力求值失败*");
        });
    }

    [Fact(DisplayName = "8.可选契约缺席时 PluginsPanel 刷新不抛异常")]
    public async Task Test008()
    {
        await RunOnHeadlessUiAsync(() =>
        {
            // Arrange
            var panel = new PluginsPanel(
                new LocalizationService(),
                new FakeGovernance(),
                () => null,
                () => null);

            // Act
            Action refresh = () => panel.Refresh();

            // Assert
            refresh.Should().NotThrow();
        });
    }
}
