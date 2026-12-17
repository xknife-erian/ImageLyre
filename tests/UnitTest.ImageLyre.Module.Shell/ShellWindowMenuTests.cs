using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using FluentAssertions;
using ImageLyre.Contracts.Commands;
using ImageLyre.Contracts.Keyboard;
using ImageLyre.Shell.Contracts.Keybinding;
using ImageLyre.Shell.Contracts.Menus;
using Xunit;
using AtomMenu = AtomUI.Desktop.Controls.Menu;
using AtomMenuItem = AtomUI.Desktop.Controls.MenuItem;

namespace ImageLyre.Module.Shell.Tests;

/// <summary>真实壳窗口菜单的渲染、命令点击、可用性刷新、手势、语言切换、打开延后与释放测试。</summary>
[Collection("HeadlessUi")]
public sealed class ShellWindowMenuTests : ShellHeadlessUiTestBase
{
    [Fact(DisplayName = "1.视图菜单渲染三个主题项且没有键表时无手势")]
    public async Task Test001()
    {
        await RunOnHeadlessUiAsync(() =>
        {
            using var harness = ShellKeyboardHarness.Create();
            harness.Window.Show();
            Dispatcher.UIThread.RunJobs();

            AtomMenuItem view = FindTopMenu(harness.Window, "视图");
            string[] titles = [.. view.Items.OfType<AtomMenuItem>().Select(item => HeaderText(item.Header))];

            harness.Menus.GetItems("view").Select(item => item.CommandId)
                .Should().Contain("lyre.commands.palette");
            titles.Should().Equal("浅色", "深色", "跟随系统");
            view.Items.OfType<AtomMenuItem>().Should().OnlyContain(item => item.IsEnabled);
            view.Items.OfType<AtomMenuItem>().Should().OnlyContain(item => GestureText(item.Header) == null);
            harness.Window.Close();
            Dispatcher.UIThread.RunJobs();
        });
    }

    [Fact(DisplayName = "2.命令 CanExecute=false 时菜单项禁用，可用性事件刷新后恢复启用")]
    public async Task Test002()
    {
        await RunOnHeadlessUiAsync(() =>
        {
            bool enabled = false;
            var commands = new FakeCommandRegistry
            {
                CanExecuteHandler = (commandId, _) => commandId != "lyre.theme.dark" || enabled,
            };
            using var harness = ShellKeyboardHarness.Create(commands: commands);
            harness.Window.Show();
            Dispatcher.UIThread.RunJobs();

            AtomMenuItem viewBefore = FindTopMenu(harness.Window, "视图");
            FindMenuItem(viewBefore, "深色").IsEnabled.Should().BeFalse();
            FindMenuItem(viewBefore, "浅色").IsEnabled.Should().BeTrue();

            enabled = true;
            commands.RaiseChange(new CommandRegistryChange(CommandChangeKind.AvailabilityChanged, null));
            Dispatcher.UIThread.RunJobs();

            AtomMenuItem viewAfter = FindTopMenu(harness.Window, "视图");
            viewAfter.Items.OfType<AtomMenuItem>().Should().OnlyContain(item => item.IsEnabled);
            harness.Window.Close();
            Dispatcher.UIThread.RunJobs();
        });
    }

    [Fact(DisplayName = "3.点击菜单项只调用命令注册表 ExecuteAsync")]
    public async Task Test003()
    {
        await RunOnHeadlessUiAsync(() =>
        {
            var commands = new FakeCommandRegistry
            {
                ExecuteHandler = (_, _, _) => Task.FromResult(CommandResult.Success()),
            };
            using var harness = ShellKeyboardHarness.Create(commands: commands);
            harness.Window.Show();
            Dispatcher.UIThread.RunJobs();

            AtomMenuItem item = FindMenuItem(FindTopMenu(harness.Window, "视图"), "浅色");
            Click(item);

            commands.ExecuteCalls.Should().Equal((
                "lyre.theme.light",
                (object?)null,
                CancellationToken.None));
            harness.Window.Close();
            Dispatcher.UIThread.RunJobs();
        });
    }

    [Fact(DisplayName = "4.命令缺失与非 User 命令隐藏，空顶层菜单不出现在菜单栏")]
    public async Task Test004()
    {
        await RunOnHeadlessUiAsync(() =>
        {
            var commands = new FakeCommandRegistry();
            commands.Seed(new CommandDescriptor
            {
                CommandId = "lyre.test.automation",
                DisplayName = "Automation",
                TitleKey = "lyre.test.automation.title",
                Surfaces = CommandSurface.Automation,
                ExecuteAsync = (_, _) => Task.FromResult(CommandResult.Success()),
            });
            using var harness = ShellKeyboardHarness.Create(commands: commands);
            harness.Window.Show();
            Dispatcher.UIThread.RunJobs();

            harness.Menus.RegisterMenu(new MenuDefinition("empty", ShellStringKeys.MenuThemeSystem));
            harness.Menus.RegisterItem(new MenuItemDefinition(
                "empty", "missing", ShellStringKeys.MenuFile, "lyre.test.missing"));
            harness.Menus.RegisterItem(new MenuItemDefinition(
                "empty", "automation", ShellStringKeys.MenuPlaceholderItem, "lyre.test.automation"));
            harness.Menus.RegisterMenu(new MenuDefinition("mixed", ShellStringKeys.MenuThemeDark));
            harness.Menus.RegisterItem(new MenuItemDefinition(
                "mixed", "missing", ShellStringKeys.MenuFile, "lyre.test.missing"));
            harness.Menus.RegisterItem(new MenuItemDefinition(
                "mixed", "light", ShellStringKeys.MenuThemeLight, "lyre.theme.light"));
            Dispatcher.UIThread.RunJobs();

            string[] headers = TopMenuHeaders(harness.Window);
            headers.Should().Contain("视图");
            headers.Should().Contain("深色");
            headers.Should().NotContain("跟随系统");
            headers.Should().NotContain("（菜单项由插件提供）");
            AtomMenuItem mixed = FindTopMenu(harness.Window, "深色");
            mixed.Items.OfType<AtomMenuItem>().Select(item => HeaderText(item.Header))
                .Should().Equal("浅色");
            harness.Window.Close();
            Dispatcher.UIThread.RunJobs();
        });
    }

    [Fact(DisplayName = "5.菜单项标题键缺失回退命令标题，顶层标题缺失隐藏且不显示裸键")]
    public async Task Test005()
    {
        await RunOnHeadlessUiAsync(() =>
        {
            var commands = new FakeCommandRegistry();
            commands.Seed(new CommandDescriptor
            {
                CommandId = "lyre.test.fallback",
                DisplayName = "Fallback Title",
                TitleKey = "lyre.test.missing.command.title",
                Surfaces = CommandSurface.User,
                ExecuteAsync = (_, _) => Task.FromResult(CommandResult.Success()),
            });
            using var harness = ShellKeyboardHarness.Create(commands: commands);
            harness.Window.Show();
            Dispatcher.UIThread.RunJobs();

            harness.Menus.RegisterMenu(new MenuDefinition("custom", ShellStringKeys.MenuThemeDark));
            harness.Menus.RegisterItem(new MenuItemDefinition(
                "custom", "fallback", "lyre.test.missing.item.title", "lyre.test.fallback"));
            harness.Menus.RegisterMenu(new MenuDefinition("broken", "lyre.test.missing.menu.title"));
            harness.Menus.RegisterItem(new MenuItemDefinition(
                "broken", "light", ShellStringKeys.MenuThemeLight, "lyre.theme.light"));
            Dispatcher.UIThread.RunJobs();

            AtomMenuItem custom = FindTopMenu(harness.Window, "深色");
            HeaderText(FindMenuItem(custom, "Fallback Title").Header).Should().Be("Fallback Title");
            TopMenuHeaders(harness.Window).Should().NotContain("lyre.test.missing.menu.title");
            harness.Window.Close();
            Dispatcher.UIThread.RunJobs();
        });
    }

    [Fact(DisplayName = "6.手势只从 Effective 键表条目显示，Unbound 与 Conflict 不显示")]
    public async Task Test006()
    {
        await RunOnHeadlessUiAsync(() =>
        {
            var keybindings = new FakeKeybindingService();
            keybindings.SetEntry("lyre.theme.light", new KeyCombination(KeyCode.F1), KeybindingStatus.Effective);
            keybindings.SetEntry("lyre.theme.dark", new KeyCombination(KeyCode.D1), KeybindingStatus.Unbound);
            keybindings.SetEntry("lyre.theme.system", new KeyCombination(KeyCode.D2), KeybindingStatus.Conflict);
            using var harness = ShellKeyboardHarness.Create(keybindings: keybindings);
            harness.Window.Show();
            Dispatcher.UIThread.RunJobs();

            AtomMenuItem view = FindTopMenu(harness.Window, "视图");
            GestureText(FindMenuItem(view, "浅色").Header).Should().Be("F1");
            GestureText(FindMenuItem(view, "深色").Header).Should().BeNull();
            GestureText(FindMenuItem(view, "跟随系统").Header).Should().BeNull();
            harness.Window.Close();
            Dispatcher.UIThread.RunJobs();
        });
    }

    [Fact(DisplayName = "7.键表缺席时菜单照常显示但不显示命令默认键手势")]
    public async Task Test007()
    {
        await RunOnHeadlessUiAsync(() =>
        {
            var commands = new FakeCommandRegistry();
            commands.Seed(new CommandDescriptor
            {
                CommandId = "lyre.test.about",
                DisplayName = "About",
                TitleKey = ShellStringKeys.MenuThemeLight,
                Surfaces = CommandSurface.User,
                DefaultShortcut = new KeyCombination(KeyCode.F1),
                ExecuteAsync = (_, _) => Task.FromResult(CommandResult.Success()),
            });
            using var harness = ShellKeyboardHarness.Create(commands: commands);
            harness.Window.Show();
            Dispatcher.UIThread.RunJobs();

            harness.Menus.RegisterMenu(new MenuDefinition("custom", ShellStringKeys.MenuThemeDark));
            harness.Menus.RegisterItem(new MenuItemDefinition(
                "custom", "about", ShellStringKeys.MenuPlaceholderItem, "lyre.test.about"));
            Dispatcher.UIThread.RunJobs();

            AtomMenuItem custom = FindTopMenu(harness.Window, "深色");
            AtomMenuItem item = FindMenuItem(custom, "（菜单项由插件提供）");
            GestureText(item.Header).Should().BeNull();
            harness.Window.Close();
            Dispatcher.UIThread.RunJobs();
        });
    }

    [Fact(DisplayName = "8.连续命令可用性事件合并为一次菜单重建")]
    public async Task Test008()
    {
        await RunOnHeadlessUiAsync(() =>
        {
            var commands = new FakeCommandRegistry();
            using var harness = ShellKeyboardHarness.Create(commands: commands);
            harness.Window.Show();
            Dispatcher.UIThread.RunJobs();
            int before = commands.GetCommandCalls.Count;

            for (int i = 0; i < 5; i++)
            {
                commands.RaiseChange(new CommandRegistryChange(CommandChangeKind.AvailabilityChanged, null));
            }

            Dispatcher.UIThread.RunJobs();
            int after = commands.GetCommandCalls.Count;

            (after - before).Should().Be(5);
            harness.Window.Close();
            Dispatcher.UIThread.RunJobs();
        });
    }

    [Fact(DisplayName = "9.顶层菜单打开期间刷新延后，关闭后重建一次")]
    public async Task Test009()
    {
        await RunOnHeadlessUiAsync(() =>
        {
            var commands = new FakeCommandRegistry();
            using var harness = ShellKeyboardHarness.Create(commands: commands);
            harness.Window.Show();
            Dispatcher.UIThread.RunJobs();
            AtomMenuItem view = FindTopMenu(harness.Window, "视图");
            view.Open();
            Dispatcher.UIThread.RunJobs();
            view.IsSubMenuOpen.Should().BeTrue();
            int before = commands.GetCommandCalls.Count;

            commands.RaiseChange(new CommandRegistryChange(CommandChangeKind.AvailabilityChanged, null));
            Dispatcher.UIThread.RunJobs();
            int whileOpen = commands.GetCommandCalls.Count;
            view.Close();
            Dispatcher.UIThread.RunJobs();
            int afterClose = commands.GetCommandCalls.Count;

            whileOpen.Should().Be(before);
            afterClose.Should().Be(before + 5);
            harness.Window.Close();
            Dispatcher.UIThread.RunJobs();
        });
    }

    [Fact(DisplayName = "10.语言切换后贡献菜单标题与菜单项标题刷新")]
    public async Task Test010()
    {
        await RunOnHeadlessUiAsync(() =>
        {
            using var harness = ShellKeyboardHarness.Create();
            harness.Window.Show();
            Dispatcher.UIThread.RunJobs();

            harness.Localization.SetLanguageAsync("en-US").GetAwaiter().GetResult();
            Dispatcher.UIThread.RunJobs();

            AtomMenuItem view = FindTopMenu(harness.Window, "View");
            view.Items.OfType<AtomMenuItem>().Select(item => HeaderText(item.Header))
                .Should().Equal("Light", "Dark", "Follow system");
            harness.Window.Close();
            Dispatcher.UIThread.RunJobs();
        });
    }

    [Fact(DisplayName = "11.命令与键表供应商先停时点击异常被捕获且退订不抛")]
    public async Task Test011()
    {
        await RunOnHeadlessUiAsync(() =>
        {
            var keybindings = new FakeKeybindingService();
            var commands = new FakeCommandRegistry();
            using var harness = ShellKeyboardHarness.Create(commands: commands, keybindings: keybindings);
            harness.Window.Show();
            Dispatcher.UIThread.RunJobs();
            commands.Stop();
            keybindings.Stop();
            AtomMenuItem item = FindMenuItem(FindTopMenu(harness.Window, "视图"), "浅色");

            Action click = () => Click(item);

            click.Should().NotThrow();
            commands.ExecuteCalls.Should().Contain(("lyre.theme.light", (object?)null, CancellationToken.None));
            Action dispose = () => harness.Window.Dispose();
            dispose.Should().NotThrow();
            commands.ObserverCount.Should().Be(0);
            keybindings.ObserverCount.Should().Be(0);
            Dispatcher.UIThread.RunJobs();
        });
    }

    [Fact(DisplayName = "12.Dispose 丢弃待处理刷新并退订命令、键表与菜单事件")]
    public async Task Test012()
    {
        await RunOnHeadlessUiAsync(() =>
        {
            var keybindings = new FakeKeybindingService();
            var commands = new FakeCommandRegistry();
            using var harness = ShellKeyboardHarness.Create(commands: commands, keybindings: keybindings);
            int before = commands.GetCommandCalls.Count;

            commands.RaiseChange(new CommandRegistryChange(CommandChangeKind.AvailabilityChanged, null));
            keybindings.RaiseChanged(new KeybindingChange(KeybindingChangeKind.PresetChanged, null, "lyre.default"));
            int calls = commands.GetCommandCalls.Count;

            harness.Window.Dispose();
            Dispatcher.UIThread.RunJobs();
            harness.Menus.RegisterMenu(new MenuDefinition("late", ShellStringKeys.MenuThemeLight));
            harness.Localization.SetLanguageAsync("en-US").GetAwaiter().GetResult();
            Dispatcher.UIThread.RunJobs();

            calls.Should().Be(before);
            commands.GetCommandCalls.Should().HaveCount(before);
            commands.ObserverCount.Should().Be(0);
            keybindings.ObserverCount.Should().Be(0);
            harness.Window.Title.Should().Be("ImageLyre 工作台");
        });
    }

    [Fact(DisplayName = "13.命令面板命令注册后视图菜单显示命令面板项，键表缺席仍可点击执行")]
    public async Task Test013()
    {
        await RunOnHeadlessUiAsync(() =>
        {
            var commands = new FakeCommandRegistry
            {
                ExecuteHandler = (_, _, _) => Task.FromResult(CommandResult.Success()),
            };
            commands.Seed(PaletteCommand(CommandSurface.User));
            using var harness = ShellKeyboardHarness.Create(commands: commands);
            harness.Window.Show();
            Dispatcher.UIThread.RunJobs();

            AtomMenuItem view = FindTopMenu(harness.Window, "视图");
            view.Items.OfType<AtomMenuItem>().Select(item => HeaderText(item.Header))
                .Should().Equal("浅色", "深色", "跟随系统", "命令面板");
            AtomMenuItem palette = FindMenuItem(view, "命令面板");
            GestureText(palette.Header).Should().BeNull("键表服务缺席时不显示任何手势");

            Click(palette);

            commands.ExecuteCalls.Should().Contain((
                "lyre.commands.palette",
                (object?)null,
                CancellationToken.None));

            harness.Localization.SetLanguageAsync("en-US").GetAwaiter().GetResult();
            Dispatcher.UIThread.RunJobs();
            FindTopMenu(harness.Window, "View")
                .Items.OfType<AtomMenuItem>().Select(item => HeaderText(item.Header))
                .Should().Equal("Light", "Dark", "Follow system", "Command Palette");
            harness.Window.Close();
            Dispatcher.UIThread.RunJobs();
        });
    }

    [Fact(DisplayName = "14.Ctrl+K 键表冲突时命令面板项不显示手势，但仍经菜单执行命令")]
    public async Task Test014()
    {
        await RunOnHeadlessUiAsync(() =>
        {
            var keybindings = new FakeKeybindingService();
            keybindings.SetEntry(
                "lyre.commands.palette",
                new KeyCombination(KeyCode.K, ModifierKeys.Control),
                KeybindingStatus.Conflict);
            var commands = new FakeCommandRegistry
            {
                ExecuteHandler = (_, _, _) => Task.FromResult(CommandResult.Success()),
            };
            commands.Seed(PaletteCommand(CommandSurface.User));
            using var harness = ShellKeyboardHarness.Create(commands: commands, keybindings: keybindings);
            harness.Window.Show();
            Dispatcher.UIThread.RunJobs();

            AtomMenuItem palette = FindMenuItem(FindTopMenu(harness.Window, "视图"), "命令面板");
            GestureText(palette.Header).Should().BeNull();

            Click(palette);

            commands.ExecuteCalls.Should().Contain((
                "lyre.commands.palette",
                (object?)null,
                CancellationToken.None));
            harness.Window.Close();
            Dispatcher.UIThread.RunJobs();
        });
    }

    [Fact(DisplayName = "15.命令面板命令不含 User 面时视图菜单隐藏该项")]
    public async Task Test015()
    {
        await RunOnHeadlessUiAsync(() =>
        {
            var commands = new FakeCommandRegistry();
            commands.Seed(PaletteCommand(CommandSurface.Automation));
            using var harness = ShellKeyboardHarness.Create(commands: commands);
            harness.Window.Show();
            Dispatcher.UIThread.RunJobs();

            harness.Menus.GetItems("view").Select(item => item.CommandId)
                .Should().Contain("lyre.commands.palette");
            AtomMenuItem view = FindTopMenu(harness.Window, "视图");
            view.Items.OfType<AtomMenuItem>().Select(item => HeaderText(item.Header))
                .Should().Equal("浅色", "深色", "跟随系统");
            harness.Window.Close();
            Dispatcher.UIThread.RunJobs();
        });
    }

    [Fact(DisplayName = "16.命令面板命令运行期注册后视图菜单出现该项，注销后再次隐藏")]
    public async Task Test016()
    {
        await RunOnHeadlessUiAsync(() =>
        {
            var commands = new FakeCommandRegistry();
            using var harness = ShellKeyboardHarness.Create(commands: commands);
            harness.Window.Show();
            Dispatcher.UIThread.RunJobs();
            FindTopMenu(harness.Window, "视图").Items.OfType<AtomMenuItem>()
                .Select(item => HeaderText(item.Header))
                .Should().Equal("浅色", "深色", "跟随系统");

            IDisposable handle = commands.RegisterCommand(PaletteCommand(CommandSurface.User));
            Dispatcher.UIThread.RunJobs();
            FindTopMenu(harness.Window, "视图").Items.OfType<AtomMenuItem>()
                .Select(item => HeaderText(item.Header))
                .Should().Equal("浅色", "深色", "跟随系统", "命令面板");

            handle.Dispose();
            Dispatcher.UIThread.RunJobs();
            FindTopMenu(harness.Window, "视图").Items.OfType<AtomMenuItem>()
                .Select(item => HeaderText(item.Header))
                .Should().Equal("浅色", "深色", "跟随系统");
            harness.Window.Close();
            Dispatcher.UIThread.RunJobs();
        });
    }

    private static CommandDescriptor PaletteCommand(CommandSurface surfaces) => new()
    {
        CommandId = "lyre.commands.palette",
        DisplayName = "Command Palette",
        TitleKey = "lyre.feature.commandpalette.command.title",
        Surfaces = surfaces,
        DefaultShortcut = new KeyCombination(KeyCode.K, ModifierKeys.Control),
        ExecuteAsync = (_, _) => Task.FromResult(CommandResult.Success()),
    };

    private static AtomMenu FindRootMenu(ShellWindow window) =>
        window.GetVisualDescendants()
            .OfType<AtomMenu>()
            .Single(menu => menu.Items.OfType<AtomMenuItem>()
                .Any(item => HeaderText(item.Header) is "文件" or "File"));

    private static string[] TopMenuHeaders(ShellWindow window) =>
        [.. FindRootMenu(window).Items.OfType<AtomMenuItem>().Select(item => HeaderText(item.Header))];

    private static AtomMenuItem FindTopMenu(ShellWindow window, string title) =>
        FindRootMenu(window).Items.OfType<AtomMenuItem>()
            .Single(item => HeaderText(item.Header) == title);

    private static AtomMenuItem FindMenuItem(AtomMenuItem topMenu, string title) =>
        topMenu.Items.OfType<AtomMenuItem>()
            .Single(item => HeaderText(item.Header) == title);

    private static string HeaderText(object? header) => header switch
    {
        string text => text,
        StackPanel { Children.Count: > 0 } panel when panel.Children[0] is TextBlock title => title.Text ?? string.Empty,
        _ => header?.ToString() ?? string.Empty,
    };

    private static string? GestureText(object? header) =>
        header is StackPanel { Children.Count: > 1 } panel && panel.Children[1] is TextBlock gesture
            ? gesture.Text
            : null;

    private static void Click(AtomMenuItem item) =>
        item.RaiseEvent(new RoutedEventArgs(Avalonia.Controls.MenuItem.ClickEvent));
}
