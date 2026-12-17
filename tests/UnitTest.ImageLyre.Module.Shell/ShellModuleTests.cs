using Cangming.PicoPlugins.Core;
using Cangming.PicoPlugins.Core.Modules;
using Cangming.PicoPlugins.Exceptions;
using FluentAssertions;
using ImageLyre.Contracts;
using ImageLyre.Contracts.Commands;
using ImageLyre.Localization;
using ImageLyre.Shell.Contracts.Menus;
using ImageLyre.Shell.Menus;
using Xunit;

namespace ImageLyre.Module.Shell.Tests;

/// <summary>守住 <see cref="ShellModule"/> 的主题菜单生命周期、启动回滚与上下文 Habits 约定，不构造窗口、不触碰用户目录。</summary>
public sealed class ShellModuleTests
{
    [Fact(DisplayName = "1.上下文未注入时读取 Habits 抛出未就绪异常，不静默降级为 null")]
    public void Test001()
    {
        // Arrange
        var context = new ShellModuleContext();

        // Act
        Action readHabits = () => _ = context.Habits;

        // Assert
        readHabits.Should().Throw<PluginIsNotLoadedYetException>()
            .WithMessage("*ShellModuleContext*尚未完成注入*");
    }

    [Fact(DisplayName = "2.启动注册视图菜单与三个主题项，停止后全部撤销且 Stop×2 幂等")]
    public async Task Test002()
    {
        // Arrange
        var localization = new LocalizationService();
        var menus = new MenuRegistry();
        var commands = new FakeCommandRegistry();
        var module = new ShellModule();
        await module.InjectAsync(new Lazy<IModulesManager>(() => new ShellTestModulesManager(commands: commands)));
        await module.InjectAsync(new Lazy<IIoCManager>(() => new TestIoC(localization, menus)));

        // Act
        bool started = await module.StartServiceAsync();
        string[] registeredMenus = [.. menus.Menus.Select(menu => menu.Id)];
        string[] registeredItems = [.. menus.GetItems("view").Select(item => item.Id)];
        bool firstStop = await module.StopServiceAsync();
        bool secondStop = await module.StopServiceAsync();

        // Assert
        started.Should().BeTrue();
        registeredMenus.Should().Equal("view", "extensions");
        registeredItems.Should().Equal(
            "lyre.shell.theme.light",
            "lyre.shell.theme.dark",
            "lyre.shell.theme.system",
            "lyre.shell.commandPalette");
        firstStop.Should().BeTrue();
        secondStop.Should().BeTrue();
        menus.Menus.Should().BeEmpty();
        menus.GetItems("view").Should().BeEmpty();
        commands.GetCommand("lyre.theme.light").Should().BeNull();
        commands.GetCommand("lyre.theme.dark").Should().BeNull();
        commands.GetCommand("lyre.theme.system").Should().BeNull();
        commands.GetCommand("lyre.plugins.center").Should().BeNull();
    }

    [Fact(DisplayName = "3.OnDispose 释放启动时已注册的菜单句柄")]
    public async Task Test003()
    {
        // Arrange
        var localization = new LocalizationService();
        var menus = new MenuRegistry();
        var commands = new FakeCommandRegistry();
        var module = new ShellModule();
        await module.InjectAsync(new Lazy<IModulesManager>(() => new ShellTestModulesManager(commands: commands)));
        await module.InjectAsync(new Lazy<IIoCManager>(() => new TestIoC(localization, menus)));
        (await module.StartServiceAsync()).Should().BeTrue();

        // Act
        module.Dispose();

        // Assert
        menus.Menus.Should().BeEmpty();
        menus.GetItems("view").Should().BeEmpty();
        commands.GetCommand("lyre.theme.light").Should().BeNull();
    }

    [Fact(DisplayName = "4.主题项注册失败时回滚已注册的视图菜单与菜单项")]
    public async Task Test004()
    {
        // Arrange：命令注册表已占用 dark 主题命令，OnStart 注册到第二条命令时必然失败。
        var localization = new LocalizationService();
        var menus = new MenuRegistry();
        var commands = new FakeCommandRegistry();
        menus.RegisterMenu(new MenuDefinition("blocker", "blocker.menu", 0));
        commands.Seed(new CommandDescriptor
        {
            CommandId = "lyre.theme.dark",
            DisplayName = "Dark",
            TitleKey = "lyre.shell.menu.theme.dark",
            Surfaces = CommandSurface.User,
            ExecuteAsync = (_, _) => Task.FromResult(CommandResult.Success()),
        });
        var module = new ShellModule();
        await module.InjectAsync(new Lazy<IModulesManager>(() => new ShellTestModulesManager(commands: commands)));
        await module.InjectAsync(new Lazy<IIoCManager>(() => new TestIoC(localization, menus)));

        // Act
        Func<Task> start = () => module.StartServiceAsync();
        var failure = await start.Should().ThrowAsync<InvalidOperationException>();

        // Assert
        failure.Which.Message.Should().Contain("lyre.theme.dark");
        menus.Menus.Select(menu => menu.Id).Should().Equal("blocker");
        menus.GetItems("view").Should().BeEmpty();
        commands.GetCommand("lyre.theme.light").Should().BeNull();
        commands.GetCommand("lyre.theme.dark").Should().NotBeNull();
        (await module.StopServiceAsync()).Should().BeTrue();
    }

    /// <summary>只解析本地化与菜单注册表的最小 IoC 桩，避免为生命周期测试引入完整容器。</summary>
    private sealed class TestIoC(ILocalizationService localization, IMenuRegistry menus) : IIoCManager
    {
        public object? Resolve(Type serviceType) =>
            serviceType == typeof(ILocalizationService) ? localization
            : serviceType == typeof(IMenuRegistry) ? menus
            : null;

        public TService? Resolve<TService>() where TService : notnull => (TService?)Resolve(typeof(TService));

        public TService? ResolveKeyed<TService>(object serviceKey) where TService : notnull => default;
    }
}
