using Cangming.PicoPlugins.Core;
using Cangming.PicoPlugins.Core.Modules;
using FluentAssertions;
using ImageLyre.Contracts;
using ImageLyre.Contracts.Commands;
using ImageLyre.Localization;
using ImageLyre.Shell.Contracts.Menus;
using ImageLyre.Shell.Contracts.Theming;
using ImageLyre.Shell.Menus;
using Xunit;

namespace ImageLyre.Module.Shell.Tests;

/// <summary>守住壳注册的三个主题命令、菜单 CommandId、执行体、失败回滚与停止释放。</summary>
public sealed class ShellModuleThemeCommandTests
{
    [Fact(DisplayName = "1.启动注册三个 User 主题命令并把视图菜单四项改为 CommandId")]
    public async Task Test001()
    {
        // Arrange
        var harness = new ModuleHarness();

        // Act
        bool started = await harness.StartAsync();
        string[] commandIds = [.. harness.Commands.GetAllCommands(CommandSurface.User).Select(c => c.CommandId)];
        string[] viewCommands = [.. harness.Menus.GetItems("view").Select(item => item.CommandId)];

        // Assert
        started.Should().BeTrue();
        commandIds.OrderBy(id => id, StringComparer.Ordinal).Should().Equal(
            "lyre.plugins.center",
            "lyre.theme.dark",
            "lyre.theme.light",
            "lyre.theme.system");
        viewCommands.Should().Equal(
            "lyre.theme.light",
            "lyre.theme.dark",
            "lyre.theme.system",
            "lyre.commands.palette");
        harness.Commands.GetCommand("lyre.theme.light")!.TitleKey.Should().Be(ShellStringKeys.MenuThemeLight);
        harness.Commands.GetCommand("lyre.theme.dark")!.TitleKey.Should().Be(ShellStringKeys.MenuThemeDark);
        harness.Commands.GetCommand("lyre.theme.system")!.TitleKey.Should().Be(ShellStringKeys.MenuThemeSystem);
        harness.Commands.GetCommand("lyre.theme.light")!.Surfaces.Should().Be(CommandSurface.User);
        harness.Commands.GetCommand("lyre.theme.light")!.DefaultShortcut.Should().BeNull();
        harness.Menus.GetItems("view").Should().Equal(
            new MenuItemDefinition("view", "lyre.shell.theme.light", ShellStringKeys.MenuThemeLight, "lyre.theme.light", 10),
            new MenuItemDefinition("view", "lyre.shell.theme.dark", ShellStringKeys.MenuThemeDark, "lyre.theme.dark", 20),
            new MenuItemDefinition("view", "lyre.shell.theme.system", ShellStringKeys.MenuThemeSystem, "lyre.theme.system", 30),
            new MenuItemDefinition("view", "lyre.shell.commandPalette", "lyre.shell.menu.commandPalette", "lyre.commands.palette", 40));
        harness.Commands.GetCommand("lyre.commands.palette").Should().BeNull("命令面板命令属于命令面板 Feature，不由壳注册");
        await harness.Module.StopServiceAsync();
        harness.Module.Dispose();
    }

    [Fact(DisplayName = "2.执行主题命令经主题服务 ApplyAsync 并返回成功结果")]
    public async Task Test002()
    {
        // Arrange
        var theme = new FakeThemeService();
        var harness = new ModuleHarness(theme);
        (await harness.StartAsync()).Should().BeTrue();

        // Act
        CommandResult result = await harness.Commands.ExecuteAsync(
            "lyre.theme.light",
            cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        result.IsSuccess.Should().BeTrue();
        theme.Applied.Should().Equal(new ThemeChoice("lyre.default", ThemePreference.Light));
        await harness.Module.StopServiceAsync();
        harness.Module.Dispose();
    }

    [Fact(DisplayName = "3.运行期停止与释放都撤销主题命令与视图菜单句柄，Stop×2 幂等")]
    public async Task Test003()
    {
        // Arrange
        var harness = new ModuleHarness();
        (await harness.StartAsync()).Should().BeTrue();

        // Act
        bool firstStop = await harness.Module.StopServiceAsync();
        bool secondStop = await harness.Module.StopServiceAsync();
        harness.Module.Dispose();

        // Assert
        firstStop.Should().BeTrue();
        secondStop.Should().BeTrue();
        harness.Commands.GetCommand("lyre.theme.light").Should().BeNull();
        harness.Commands.GetCommand("lyre.theme.dark").Should().BeNull();
        harness.Commands.GetCommand("lyre.theme.system").Should().BeNull();
        harness.Commands.GetCommand("lyre.plugins.center").Should().BeNull();
        harness.Menus.Menus.Should().BeEmpty();
        harness.Menus.GetItems("view").Should().BeEmpty();
    }

    [Fact(DisplayName = "4.视图菜单注册失败时回滚已登记的三个主题命令")]
    public async Task Test004()
    {
        // Arrange
        var harness = new ModuleHarness();
        harness.Menus.RegisterMenu(new MenuDefinition("view", ShellStringKeys.MenuView));
        await harness.InjectAsync();

        // Act
        Func<Task> start = () => harness.Module.StartServiceAsync();

        // Assert
        await start.Should().ThrowAsync<InvalidOperationException>()
            .WithMessage("*view*");
        harness.Commands.GetCommand("lyre.theme.light").Should().BeNull();
        harness.Commands.GetCommand("lyre.theme.dark").Should().BeNull();
        harness.Commands.GetCommand("lyre.theme.system").Should().BeNull();
        harness.Commands.GetCommand("lyre.plugins.center").Should().BeNull();
        harness.Menus.GetItems("view").Should().BeEmpty();
        (await harness.Module.StopServiceAsync()).Should().BeTrue();
    }

    [Fact(DisplayName = "5.三个主题命令的 Keywords 含中英文视图主题与各自别名，默认键保持为空")]
    public async Task Test005()
    {
        // Arrange
        var harness = new ModuleHarness();
        (await harness.StartAsync()).Should().BeTrue();

        // Act
        CommandDescriptor light = harness.Commands.GetCommand("lyre.theme.light")!;
        CommandDescriptor dark = harness.Commands.GetCommand("lyre.theme.dark")!;
        CommandDescriptor system = harness.Commands.GetCommand("lyre.theme.system")!;

        // Assert
        light.Keywords.Should().Equal("视图", "主题", "浅色", "view", "theme", "light");
        dark.Keywords.Should().Equal("视图", "主题", "深色", "view", "theme", "dark");
        system.Keywords.Should().Equal("视图", "主题", "跟随系统", "view", "theme", "system");
        light.DefaultShortcut.Should().BeNull();
        dark.DefaultShortcut.Should().BeNull();
        system.DefaultShortcut.Should().BeNull();
        await harness.Module.StopServiceAsync();
        harness.Module.Dispose();
    }

    private sealed class ModuleHarness
    {
        private readonly LocalizationService _localization = new();
        private readonly TestIoC _ioc;

        public ModuleHarness(IThemeService? theme = null)
        {
            _ioc = new TestIoC(_localization, Menus, theme);
            Module = new ShellModule();
        }

        public ShellModule Module { get; }

        public MenuRegistry Menus { get; } = new();

        public FakeCommandRegistry Commands { get; } = new();

        public async Task InjectAsync()
        {
            await Module.InjectAsync(new Lazy<IModulesManager>(() => new ShellTestModulesManager(commands: Commands)));
            await Module.InjectAsync(new Lazy<IIoCManager>(() => _ioc));
        }

        public async Task<bool> StartAsync()
        {
            await InjectAsync();
            return await Module.StartServiceAsync();
        }

        private sealed class TestIoC(
            ILocalizationService localization,
            IMenuRegistry menus,
            IThemeService? theme) : IIoCManager
        {
            public object? Resolve(Type serviceType) =>
                serviceType == typeof(ILocalizationService) ? localization
                : serviceType == typeof(IMenuRegistry) ? menus
                : serviceType == typeof(IThemeService) ? theme
                : null;

            public TService? Resolve<TService>() where TService : notnull => (TService?)Resolve(typeof(TService));

            public TService? ResolveKeyed<TService>(object serviceKey) where TService : notnull => default;
        }
    }

    private sealed class FakeThemeService : IThemeService
    {
        private readonly List<ThemeChoice> _applied = [];

        public IReadOnlyList<ThemeChoice> Applied => _applied;

        public ThemeChoice Current { get; private set; } = new("lyre.default", ThemePreference.System);

        public IReadOnlyList<ThemeOption> Themes => [];

        public bool IsApplying => false;

        public event EventHandler<ThemeChoice>? Changed
        {
            add
            {
            }
            remove
            {
            }
        }

        public Task<ThemeChangeOutcome> ApplyAsync(ThemeChoice choice, CancellationToken cancellationToken)
        {
            _applied.Add(choice);
            Current = choice;
            return Task.FromResult(ThemeChangeOutcome.Committed);
        }
    }
}
