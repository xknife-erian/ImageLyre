using Cangming.PicoPlugins.Core;
using Cangming.PicoPlugins.Core.Modules;
using FluentAssertions;
using ImageLyre.Contracts;
using ImageLyre.Contracts.Commands;
using ImageLyre.Localization;
using ImageLyre.Shell.Contracts.Menus;
using ImageLyre.Shell.Contracts.PluginCenter;
using ImageLyre.Shell.Menus;
using Xunit;

namespace ImageLyre.Module.Shell.Tests;

/// <summary>守住 T04 扩展菜单、插件…叶子、宿主级 lyre.plugins.center 命令与桌面宿主缺席/异常降级。</summary>
public sealed class ShellModulePluginCenterTests
{
    [Fact(DisplayName = "1.启动注册扩展菜单与插件…叶子，并注册无默认快捷键的宿主级 User 命令")]
    public async Task Test001()
    {
        // Arrange
        (ShellModule module, FakeCommandRegistry commands, MenuRegistry menus, FakePluginCenterHost _, _) =
            CreateHarness();

        // Act
        bool started = await module.StartServiceAsync();

        // Assert
        started.Should().BeTrue();
        menus.Menus.Should().Contain(menu => menu.Id == "extensions" && menu.TitleKey == ShellStringKeys.MenuExtensions);
        menus.GetItems("extensions").Should().Equal(
            new MenuItemDefinition(
                "extensions",
                "lyre.shell.pluginCenter",
                ShellStringKeys.MenuPluginCenter,
                "lyre.plugins.center",
                10));
        CommandDescriptor descriptor = commands.GetCommand("lyre.plugins.center")!;
        descriptor.Surfaces.Should().Be(CommandSurface.User);
        descriptor.TitleKey.Should().Be(ShellStringKeys.MenuPluginCenter);
        descriptor.DescriptionKey.Should().Be(ShellStringKeys.CommandPluginCenterDescription);
        descriptor.DefaultShortcut.Should().BeNull();
        descriptor.Keywords.Should().Equal("插件", "插件中心", "扩展", "plugins", "plugin center", "extensions");
        await module.StopServiceAsync();
        module.Dispose();
    }

    [Fact(DisplayName = "2.执行宿主级命令调用 IPluginCenterHost.OpenAsync；宿主缺席时返回失败而不抛异常")]
    public async Task Test002()
    {
        // Arrange
        (ShellModule module, FakeCommandRegistry commands, MenuRegistry _, FakePluginCenterHost host, _) =
            CreateHarness();
        (await module.StartServiceAsync()).Should().BeTrue();

        // Act
        CommandResult success = await commands.ExecuteAsync(
            "lyre.plugins.center",
            cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        success.IsSuccess.Should().BeTrue();
        host.OpenCalls.Should().Be(1);
        await module.StopServiceAsync();
        module.Dispose();

        (ShellModule missingModule, FakeCommandRegistry missingCommands, MenuRegistry _, FakePluginCenterHost _, _) =
            CreateHarness(withHost: false);
        (await missingModule.StartServiceAsync()).Should().BeTrue();
        CommandResult missing = await missingCommands.ExecuteAsync(
            "lyre.plugins.center",
            cancellationToken: TestContext.Current.CancellationToken);
        missing.IsSuccess.Should().BeFalse();
        missing.ErrorMessage.Should().Contain("插件中心宿主不可用");
        await missingModule.StopServiceAsync();
        missingModule.Dispose();
    }

    [Fact(DisplayName = "3.宿主打开异常被命令收敛为失败结果；停止与释放撤销扩展菜单和命令")]
    public async Task Test003()
    {
        // Arrange
        var host = new FakePluginCenterHost { OpenException = new InvalidOperationException("提供者打开失败") };
        (ShellModule module, FakeCommandRegistry commands, MenuRegistry menus, _, _) =
            CreateHarness(host, withHost: true);
        (await module.StartServiceAsync()).Should().BeTrue();

        // Act
        CommandResult result = await commands.ExecuteAsync(
            "lyre.plugins.center",
            cancellationToken: TestContext.Current.CancellationToken);
        await module.StopServiceAsync();
        module.Dispose();

        // Assert
        result.IsSuccess.Should().BeFalse();
        result.ErrorMessage.Should().Contain("打开插件中心失败");
        host.OpenCalls.Should().Be(1);
        menus.Menus.Should().BeEmpty();
        commands.GetCommand("lyre.plugins.center").Should().BeNull();
    }

    private static (ShellModule Module, FakeCommandRegistry Commands, MenuRegistry Menus, FakePluginCenterHost Host, LocalizationService Localization)
        CreateHarness(FakePluginCenterHost? host = null, bool withHost = true)
    {
        var localization = new LocalizationService();
        var menus = new MenuRegistry();
        var commands = new FakeCommandRegistry();
        FakePluginCenterHost effectiveHost = host ?? new FakePluginCenterHost();
        var ioc = new TestIoC(localization, menus, withHost ? effectiveHost : null);
        var module = new ShellModule();
        module.InjectAsync(new Lazy<IModulesManager>(() => new ShellTestModulesManager(commands: commands)))
            .GetAwaiter().GetResult();
        module.InjectAsync(new Lazy<IIoCManager>(() => ioc)).GetAwaiter().GetResult();
        return (module, commands, menus, effectiveHost, localization);
    }

    private sealed class FakePluginCenterHost : IPluginCenterHost
    {
        public int OpenCalls { get; private set; }

        public Exception? OpenException { get; set; }

        public IDisposable RegisterContentProvider(IPluginCenterContentProvider provider) =>
            throw new NotSupportedException();

        public Task OpenAsync(CancellationToken cancellationToken)
        {
            OpenCalls++;
            if (OpenException is { } exception)
                throw exception;

            return Task.CompletedTask;
        }
    }

    private sealed class TestIoC(
        ILocalizationService localization,
        IMenuRegistry menus,
        IPluginCenterHost? pluginCenterHost) : IIoCManager
    {
        public object? Resolve(Type serviceType) =>
            serviceType == typeof(ILocalizationService) ? localization
            : serviceType == typeof(IMenuRegistry) ? menus
            : serviceType == typeof(IPluginCenterHost) ? pluginCenterHost
            : null;

        public TService? Resolve<TService>() where TService : notnull => (TService?)Resolve(typeof(TService));

        public TService? ResolveKeyed<TService>(object serviceKey) where TService : notnull => default;
    }
}
