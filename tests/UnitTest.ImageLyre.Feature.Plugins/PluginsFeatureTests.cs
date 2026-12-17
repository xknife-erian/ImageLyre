using Avalonia.Threading;
using Cangming.PicoPlugins;
using Cangming.PicoPlugins.Avalonias.Core;
using Cangming.PicoPlugins.Core;
using Cangming.PicoPlugins.Core.Features;
using Cangming.PicoPlugins.Core.Modules;
using Cangming.PicoPlugins.Core.Support;
using FluentAssertions;
using ImageLyre.Contracts.Commands;
using ImageLyre.Contracts.Diagnostics;
using ImageLyre.Contracts.Governance;
using ImageLyre.Contracts.Platform;
using ImageLyre.Feature.Plugins;
using ImageLyre.Feature.Plugins.Internal;
using ImageLyre.Localization;
using ImageLyre.Shell.Attachments;
using ImageLyre.Shell.Contracts;
using ImageLyre.Shell.Contracts.Menus;
using ImageLyre.Shell.Menus;
using ImageLyre.UI.Headless.Tests;
using System.Reflection;
using Xunit;

namespace UnitTest.ImageLyre.Feature.Plugins;

/// <summary>守住插件治理面板的依赖声明、菜单/命令/订阅生命周期、附件访问器与刷新异常口径。</summary>
public sealed class PluginsFeatureTests : HeadlessUiTestBase
{
    private const string RefreshCommandId = "lyre.plugins.refresh";

    private static (PluginsFeature Feature, FakeGovernance Governance, MenuRegistry Menus, LocalizationService Localization, FakeCommandRegistry Commands)
        CreateStarted(
            CountingModuleBuilder<IPlatformCapabilities>? platform = null,
            CountingModuleBuilder<IPerformanceMonitor>? performance = null)
    {
        var localization = new LocalizationService();
        var menus = new MenuRegistry();
        var governance = new FakeGovernance();
        var commands = new FakeCommandRegistry();
        var modules = new TestModulesManager
        {
            PlatformBuilder = platform,
            PerformanceBuilder = performance,
            Commands = commands,
        };
        var feature = new PluginsFeature();

        ((ISupportUsingIoC)feature).InjectAsync(new Lazy<IIoCManager>(
                new FakeIoC(localization, menus, governance)))
            .GetAwaiter().GetResult();
        ((ISupportUsingModule)feature).InjectAsync(new Lazy<IModulesManager>(() => modules))
            .GetAwaiter().GetResult();
        feature.StartServiceAsync().GetAwaiter().GetResult().Should().BeTrue();

        return (feature, governance, menus, localization, commands);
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
        (PluginsFeature feature, FakeGovernance governance, MenuRegistry menus, LocalizationService _, FakeCommandRegistry commands) =
            CreateStarted();
        menus.Menus.Should().ContainSingle()
            .Which.Should().Be(new MenuDefinition("plugins", PluginsStringKeys.MenuPlugins, 50));
        MenuItemDefinition item = menus.GetItems("plugins").Should().ContainSingle().Subject;
        item.Should().Be(new MenuItemDefinition("plugins", "refresh", PluginsStringKeys.MenuRefresh, RefreshCommandId));
        governance.ChangedSubscriberCount.Should().Be(1);

        // Act
        bool stopped = await feature.StopServiceAsync();

        // Assert
        stopped.Should().BeTrue();
        menus.Menus.Should().BeEmpty();
        menus.GetItems("plugins").Should().BeEmpty();
        governance.ChangedSubscriberCount.Should().Be(0);
        commands.ActiveCommands.Should().BeEmpty();

        feature.Dispose();
    }

    [Fact(DisplayName = "3.OnStart 菜单项注册失败时逆序清理已注册菜单、命令与订阅并保留文案源")]
    public async Task Test003()
    {
        // Arrange
        var localization = new LocalizationService();
        var innerMenus = new MenuRegistry();
        var menus = new FakeMenuRegistry(innerMenus)
        {
            RegisterItemException = new InvalidOperationException("菜单项注册失败。"),
        };
        var governance = new FakeGovernance();
        var commands = new FakeCommandRegistry();
        var feature = new PluginsFeature();
        await ((ISupportUsingIoC)feature).InjectAsync(new Lazy<IIoCManager>(
            new FakeIoC(localization, menus, governance)));
        await ((ISupportUsingModule)feature).InjectAsync(
            new Lazy<IModulesManager>(() => new TestModulesManager { Commands = commands }));

        // Act
        Func<Task> start = () => feature.StartServiceAsync();
        var failure = await start.Should().ThrowAsync<InvalidOperationException>();

        // Assert
        failure.Which.Message.Should().Contain("菜单项注册失败");
        menus.Calls.Should().Equal("menu:plugins", "item:refresh");
        menus.Menus.Should().BeEmpty();
        menus.GetItems("plugins").Should().BeEmpty();
        commands.RegisterCalls.Should().ContainSingle().Which.CommandId.Should().Be(RefreshCommandId);
        commands.ActiveCommands.Should().BeEmpty();
        governance.ChangedSubscriberCount.Should().Be(0);
        localization.Get(PluginsStringKeys.MenuRefresh).Should().Be("刷新治理面板", "文案源没有移除接口，启动失败后的残留属于既有缺口");
    }

    [Fact(DisplayName = "4.声明平台与性能为可选依赖、命令注册表为必需依赖，并声明均在启动前")]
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
            new ModuleDependency(typeof(ICommandRegistry), true),
        });
        order.Should().Equal(new[] { typeof(IPlatformCapabilities), typeof(IPerformanceMonitor), typeof(ICommandRegistry) });
    }

    [Fact(DisplayName = "5.上下文 Platform、Performance 与 Commands 均以 Lazy 暴露")]
    public void Test005()
    {
        // Arrange
        Type platformType = typeof(PluginsFeatureContext)
            .GetProperty(nameof(PluginsFeatureContext.Platform))!
            .PropertyType;
        Type performanceType = typeof(PluginsFeatureContext)
            .GetProperty(nameof(PluginsFeatureContext.Performance))!
            .PropertyType;
        Type commandsType = typeof(PluginsFeatureContext)
            .GetProperty(nameof(PluginsFeatureContext.Commands))!
            .PropertyType;

        // Act & Assert
        platformType.Should().Be(typeof(Lazy<IPlatformCapabilities>));
        performanceType.Should().Be(typeof(Lazy<IPerformanceMonitor>));
        commandsType.Should().Be(typeof(Lazy<ICommandRegistry>));
    }

    [Fact(DisplayName = "6.RegisterAttachments 不捕获 context，附着时不求值可选契约，显式刷新才读取")]
    public async Task Test006()
    {
        await RunOnHeadlessUiAsync(() =>
        {
            // Arrange
            var platform = new CountingModuleBuilder<IPlatformCapabilities>(() => new FakePlatformCapabilities());
            var performance = new CountingModuleBuilder<IPerformanceMonitor>(() => new FakePerformanceMonitor());
            (PluginsFeature feature, FakeGovernance _, MenuRegistry _, LocalizationService _, FakeCommandRegistry _) =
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

    [Fact(DisplayName = "9.启动注册 lyre.plugins.refresh 命令，描述符为 User 面且标题键使用现有刷新键")]
    public async Task Test009()
    {
        // Arrange & Act
        (PluginsFeature _, FakeGovernance _, MenuRegistry _, LocalizationService _, FakeCommandRegistry commands) =
            CreateStarted();
        CommandDescriptor descriptor = commands.ActiveCommands.Should().ContainSingle().Subject;

        // Assert
        descriptor.CommandId.Should().Be(RefreshCommandId);
        descriptor.Surfaces.Should().Be(CommandSurface.User);
        descriptor.TitleKey.Should().Be(PluginsStringKeys.MenuRefresh);
        descriptor.DisplayName.Should().Be("Refresh governance panel");
        descriptor.DefaultShortcut.Should().BeNull();
        descriptor.Keywords.Should().Equal("插件", "刷新", "治理", "plugins", "refresh", "governance");
    }

    [Fact(DisplayName = "10.经命令注册表执行 lyre.plugins.refresh 触发一次治理刷新")]
    public async Task Test010()
    {
        await RunOnHeadlessUiAsync(() =>
        {
            // Arrange
            (PluginsFeature feature, FakeGovernance governance, MenuRegistry _, LocalizationService _, FakeCommandRegistry commands) =
                CreateStarted();
            int refreshesBefore = governance.RefreshCount;

            // Act
            CommandResult result = commands.ExecuteAsync(RefreshCommandId).GetAwaiter().GetResult();

            // Assert
            result.IsSuccess.Should().BeTrue();
            governance.RefreshCount.Should().Be(refreshesBefore + 1);
            commands.ExecuteCalls.Should().ContainSingle().Which.CommandId.Should().Be(RefreshCommandId);

            feature.Dispose();
        });
    }

    [Fact(DisplayName = "11.命令注册失败时不留下菜单与订阅，文案源残留")]
    public async Task Test011()
    {
        // Arrange
        var localization = new LocalizationService();
        var menus = new MenuRegistry();
        var governance = new FakeGovernance();
        var commands = new FakeCommandRegistry
        {
            RegisterException = new InvalidOperationException("命令注册失败。"),
        };
        var feature = new PluginsFeature();
        await ((ISupportUsingIoC)feature).InjectAsync(new Lazy<IIoCManager>(
            new FakeIoC(localization, menus, governance)));
        await ((ISupportUsingModule)feature).InjectAsync(
            new Lazy<IModulesManager>(() => new TestModulesManager { Commands = commands }));

        // Act
        Func<Task> start = () => feature.StartServiceAsync();
        var failure = await start.Should().ThrowAsync<InvalidOperationException>();

        // Assert
        failure.Which.Message.Should().Contain("命令注册失败");
        menus.Menus.Should().BeEmpty();
        menus.GetItems("plugins").Should().BeEmpty();
        governance.ChangedSubscriberCount.Should().Be(0);
        commands.RegisterCalls.Should().ContainSingle().Which.CommandId.Should().Be(RefreshCommandId);
        commands.ActiveCommands.Should().BeEmpty();
        localization.Get(PluginsStringKeys.MenuRefresh).Should().Be("刷新治理面板", "文案源没有移除接口，启动失败后的残留属于既有缺口");
    }

    [Fact(DisplayName = "12.OnDispose 释放命令与菜单句柄并退订治理事件")]
    public void Test012()
    {
        // Arrange
        (PluginsFeature feature, FakeGovernance governance, MenuRegistry menus, LocalizationService _, FakeCommandRegistry commands) =
            CreateStarted();

        // Act
        feature.Dispose();

        // Assert
        commands.ActiveCommands.Should().BeEmpty("OnDispose 必须释放命令句柄");
        menus.Menus.Should().BeEmpty("OnDispose 必须撤销菜单注册");
        menus.GetItems("plugins").Should().BeEmpty();
        governance.ChangedSubscriberCount.Should().Be(0);
    }

    [Fact(DisplayName = "13.工具栏按钮使用共享 CommandRegistryICommand 并经 lyre.plugins.refresh 执行治理刷新")]
    public async Task Test013()
    {
        await RunOnHeadlessUiAsync(() =>
        {
            // Arrange
            (PluginsFeature feature, FakeGovernance governance, MenuRegistry _, LocalizationService _, FakeCommandRegistry commands) =
                CreateStarted();
            var registry = new FakeAttachmentRegistry();
            feature.RegisterAttachments(registry);
            ToolbarButtonAttachment button = registry.Attachments
                .Should().ContainSingle(entry => entry.SlotName == ShellSlots.Toolbar)
                .Subject.Attachment.Should().BeOfType<ToolbarButtonAttachment>().Subject;
            int refreshesBefore = governance.RefreshCount;

            // Act
            button.Command.Execute(null);

            // Assert
            button.Command.Should().BeOfType<CommandRegistryICommand>();
            button.Command.CanExecute(null).Should().BeTrue();
            governance.RefreshCount.Should().Be(refreshesBefore + 1);
            commands.ExecuteCalls.Should().ContainSingle()
                .Which.Should().Be(new CommandExecuteCall(RefreshCommandId, null));
            feature.Dispose();
        });
    }

    [Fact(DisplayName = "14.命令注销后工具栏禁用，停止后按钮点击不再触发且手写包装已删除")]
    public async Task Test014()
    {
        await RunOnHeadlessUiAsync(() =>
        {
            // Arrange
            (PluginsFeature feature, FakeGovernance governance, MenuRegistry _, LocalizationService _, FakeCommandRegistry commands) =
                CreateStarted();
            var registry = new FakeAttachmentRegistry();
            feature.RegisterAttachments(registry);
            ToolbarButtonAttachment button = registry.Attachments
                .Should().ContainSingle(entry => entry.SlotName == ShellSlots.Toolbar)
                .Subject.Attachment.Should().BeOfType<ToolbarButtonAttachment>().Subject;
            button.Command.CanExecute(null).Should().BeTrue();

            // Act
            commands.UnregisterCommand(RefreshCommandId);
            bool disabledAfterUnregister = button.Command.CanExecute(null);
            feature.StopServiceAsync().GetAwaiter().GetResult();
            int executeCallsAfterStop = commands.ExecuteCalls.Count;
            int refreshesAfterStop = governance.RefreshCount;
            button.Command.Execute(null);

            // Assert
            disabledAfterUnregister.Should().BeFalse();
            button.Command.CanExecute(null).Should().BeFalse();
            commands.ExecuteCalls.Should().HaveCount(executeCallsAfterStop);
            governance.RefreshCount.Should().Be(refreshesAfterStop);
            typeof(PluginsFeature).Assembly.GetType("ImageLyre.Feature.Plugins.Internal.RefreshCommand")
                .Should().BeNull();
            feature.Dispose();
        });
    }
}
