using FluentAssertions;
using ImageLyre.Contracts;
using ImageLyre.Contracts.Commands;
using ImageLyre.Contracts.Keyboard;
using ImageLyre.Localization;
using ImageLyre.Module.Shell.Internal;
using ImageLyre.Shell.Contracts.Keybinding;
using ImageLyre.Shell.Contracts.Menus;
using ImageLyre.Shell.Menus;
using Xunit;

namespace ImageLyre.Module.Shell.Tests;

/// <summary>守住菜单投影的标题回退、命令过滤与诊断、可用性、手势状态过滤与空菜单隐藏。</summary>
public sealed class ShellMenuProjectorTests
{
    [Fact(DisplayName = "1.菜单项解析标题与 Effective 手势，并按命令可用性决定启用状态")]
    public void Test001()
    {
        // Arrange
        var harness = new ProjectorHarness();
        harness.Add("menu.view", "视图");
        harness.Add("item.light", "浅色");
        harness.Commands.Seed(Command("lyre.theme.light", "cmd.light", "浅色"));
        harness.Keybindings.SetEntry("lyre.theme.light", new KeyCombination(KeyCode.F1), KeybindingStatus.Effective);
        harness.Menus.RegisterMenu(new MenuDefinition("view", "menu.view", 20));
        harness.Menus.RegisterItem(new MenuItemDefinition("view", "light", "item.light", "lyre.theme.light"));

        // Act
        IReadOnlyList<ShellMenuModel> menus = harness.Project();

        // Assert
        ShellMenuModel menu = menus.Should().ContainSingle().Subject;
        menu.MenuId.Should().Be("view");
        menu.Title.Should().Be("视图");
        menu.IsEnabled.Should().BeTrue();
        ShellMenuItemModel item = menu.Items.Should().ContainSingle().Subject;
        item.CommandId.Should().Be("lyre.theme.light");
        item.Title.Should().Be("浅色");
        item.Gesture.Should().Be("F1");
        item.IsEnabled.Should().BeTrue();
        harness.Commands.CanExecuteCalls.Should().Equal(("lyre.theme.light", (object?)null));
    }

    [Fact(DisplayName = "2.命令未注册时隐藏菜单项并记录 LYRE-MENU-001")]
    public void Test002()
    {
        // Arrange
        var harness = new ProjectorHarness();
        harness.Add("menu.view", "视图");
        harness.Add("item.missing", "缺失");
        harness.Menus.RegisterMenu(new MenuDefinition("view", "menu.view"));
        harness.Menus.RegisterItem(new MenuItemDefinition("view", "missing", "item.missing", "lyre.missing"));

        // Act
        IReadOnlyList<ShellMenuModel> menus = harness.Project();

        // Assert
        menus.Should().BeEmpty();
        harness.Logger.Entries.Should().Contain(entry =>
            entry.Level == Microsoft.Extensions.Logging.LogLevel.Warning
            && entry.Message.Contains("LYRE-MENU-001", StringComparison.Ordinal)
            && entry.Message.Contains("lyre.missing", StringComparison.Ordinal));
    }

    [Fact(DisplayName = "3.命令不含 User 面时隐藏菜单项并记录 LYRE-MENU-002")]
    public void Test003()
    {
        // Arrange
        var harness = new ProjectorHarness();
        harness.Add("menu.view", "视图");
        harness.Add("item.auto", "自动化");
        harness.Commands.Seed(new CommandDescriptor
        {
            CommandId = "lyre.auto",
            DisplayName = "Auto",
            TitleKey = "cmd.auto",
            Surfaces = CommandSurface.Automation,
            ExecuteAsync = (_, _) => Task.FromResult(CommandResult.Success()),
        });
        harness.Menus.RegisterMenu(new MenuDefinition("view", "menu.view"));
        harness.Menus.RegisterItem(new MenuItemDefinition("view", "auto", "item.auto", "lyre.auto"));

        // Act
        IReadOnlyList<ShellMenuModel> menus = harness.Project();

        // Assert
        menus.Should().BeEmpty();
        harness.Logger.Entries.Should().Contain(entry =>
            entry.Message.Contains("LYRE-MENU-002", StringComparison.Ordinal)
            && entry.Message.Contains("lyre.auto", StringComparison.Ordinal));
    }

    [Fact(DisplayName = "4.菜单项标题键缺失时回退命令 TitleKey，再缺失时回退 DisplayName")]
    public void Test004()
    {
        // Arrange
        var harness = new ProjectorHarness();
        harness.Add("menu.view", "视图");
        harness.Add("cmd.title", "命令标题");
        harness.Commands.Seed(Command("lyre.a", "cmd.title", "Fallback A"));
        harness.Commands.Seed(Command("lyre.b", "missing.title", "Fallback B"));
        harness.Menus.RegisterMenu(new MenuDefinition("view", "menu.view"));
        harness.Menus.RegisterItem(new MenuItemDefinition("view", "a", "missing.item.a", "lyre.a"));
        harness.Menus.RegisterItem(new MenuItemDefinition("view", "b", "missing.item.b", "lyre.b"));

        // Act
        IReadOnlyList<ShellMenuModel> menus = harness.Project();

        // Assert
        menus.Single().Items.Select(item => item.Title).Should().Equal("命令标题", "Fallback B");
    }

    [Fact(DisplayName = "5.菜单项标题键与命令标题均无法解析时隐藏并记录 LYRE-MENU-003")]
    public void Test005()
    {
        // Arrange
        var harness = new ProjectorHarness();
        harness.Add("menu.view", "视图");
        harness.Commands.Seed(new CommandDescriptor
        {
            CommandId = "lyre.a",
            DisplayName = " ",
            TitleKey = "missing.command.title",
            Surfaces = CommandSurface.User,
            ExecuteAsync = (_, _) => Task.FromResult(CommandResult.Success()),
        });
        harness.Menus.RegisterMenu(new MenuDefinition("view", "menu.view"));
        harness.Menus.RegisterItem(new MenuItemDefinition("view", "a", "missing.item.title", "lyre.a"));

        // Act
        IReadOnlyList<ShellMenuModel> menus = harness.Project();

        // Assert
        menus.Should().BeEmpty();
        harness.Logger.Entries.Should().Contain(entry =>
            entry.Message.Contains("LYRE-MENU-003", StringComparison.Ordinal)
            && entry.Message.Contains("missing.item.title", StringComparison.Ordinal));
    }

    [Fact(DisplayName = "6.顶层菜单标题无法解析时隐藏并记录 LYRE-MENU-003，不再查询命令")]
    public void Test006()
    {
        // Arrange
        var harness = new ProjectorHarness();
        harness.Menus.RegisterMenu(new MenuDefinition("view", "missing.menu.title"));
        harness.Menus.RegisterItem(new MenuItemDefinition("view", "light", "item.light", "lyre.theme.light"));

        // Act
        IReadOnlyList<ShellMenuModel> menus = harness.Project();

        // Assert
        menus.Should().BeEmpty();
        harness.Logger.Entries.Should().Contain(entry =>
            entry.Message.Contains("LYRE-MENU-003", StringComparison.Ordinal)
            && entry.Message.Contains("missing.menu.title", StringComparison.Ordinal));
        harness.Commands.GetCommandCalls.Should().BeEmpty();
    }

    [Fact(DisplayName = "7.过滤后没有可见菜单项时隐藏顶层菜单并记录诊断")]
    public void Test007()
    {
        // Arrange
        var harness = new ProjectorHarness();
        harness.Add("menu.view", "视图");
        harness.Menus.RegisterMenu(new MenuDefinition("view", "menu.view"));
        harness.Menus.RegisterItem(new MenuItemDefinition("view", "missing", "item.missing", "lyre.missing"));

        // Act
        IReadOnlyList<ShellMenuModel> menus = harness.Project();

        // Assert
        menus.Should().BeEmpty();
        harness.Logger.Entries.Should().Contain(entry =>
            entry.Message.Contains("view", StringComparison.Ordinal)
            && entry.Message.Contains("过滤后没有可见菜单项", StringComparison.Ordinal));
    }

    [Theory(DisplayName = "8.只有 Effective 且带 Shortcut 的条目显示手势，其余状态隐藏")]
    [InlineData(KeybindingStatus.Unbound)]
    [InlineData(KeybindingStatus.Shadowed)]
    [InlineData(KeybindingStatus.Conflict)]
    public void Test008(KeybindingStatus status)
    {
        // Arrange
        var harness = new ProjectorHarness();
        harness.Add("menu.view", "视图");
        harness.Add("item.preferences", "首选项");
        harness.Commands.Seed(Command("lyre.tools.preferences", "cmd.preferences", "Preferences"));
        harness.Keybindings.SetEntry(
            "lyre.tools.preferences",
            new KeyCombination(KeyCode.Comma, ModifierKeys.Control),
            status);
        harness.Menus.RegisterMenu(new MenuDefinition("tools", "menu.view"));
        harness.Menus.RegisterItem(new MenuItemDefinition(
            "tools",
            "preferences",
            "item.preferences",
            "lyre.tools.preferences"));

        // Act
        ShellMenuItemModel item = harness.Project().Single().Items.Single();

        // Assert
        item.Gesture.Should().BeNull();
    }

    [Fact(DisplayName = "9.键表不提供者或条目无 Shortcut 时不显示手势，也不读取命令默认键")]
    public void Test009()
    {
        // Arrange
        var harness = new ProjectorHarness();
        harness.Add("menu.view", "视图");
        harness.Add("item.about", "关于");
        harness.Commands.Seed(new CommandDescriptor
        {
            CommandId = "lyre.help.about",
            DisplayName = "About",
            TitleKey = "cmd.about",
            Surfaces = CommandSurface.User,
            DefaultShortcut = new KeyCombination(KeyCode.F1),
            ExecuteAsync = (_, _) => Task.FromResult(CommandResult.Success()),
        });
        harness.Keybindings.SetEntry("lyre.help.about", null, KeybindingStatus.Effective);
        harness.Menus.RegisterMenu(new MenuDefinition("help", "menu.view"));
        harness.Menus.RegisterItem(new MenuItemDefinition("help", "about", "item.about", "lyre.help.about"));

        // Act
        ShellMenuItemModel withEffectiveButNoShortcut = harness.Project().Single().Items.Single();
        IReadOnlyList<ShellMenuModel> withoutService = ShellMenuProjector.Project(
            harness.Menus,
            harness.Commands,
            keybindings: null,
            harness.Localization,
            harness.Logger);

        // Assert
        withEffectiveButNoShortcut.Gesture.Should().BeNull();
        withoutService.Single().Items.Single().Gesture.Should().BeNull();
    }

    [Fact(DisplayName = "10.菜单项 IsEnabled=false 或命令不可执行时显示为禁用，顶层 IsEnabled 保留")]
    public void Test010()
    {
        // Arrange
        var harness = new ProjectorHarness();
        harness.Add("menu.view", "视图");
        harness.Commands.Seed(Command("lyre.a", "cmd.a", "A", canExecute: false));
        harness.Commands.Seed(Command("lyre.b", "cmd.b", "B", canExecute: true));
        harness.Menus.RegisterMenu(new MenuDefinition("view", "menu.view", IsEnabled: false));
        harness.Menus.RegisterItem(new MenuItemDefinition("view", "a", "item.a", "lyre.a"));
        harness.Menus.RegisterItem(new MenuItemDefinition("view", "b", "item.b", "lyre.b", IsEnabled: false));

        // Act
        ShellMenuModel menu = harness.Project().Single();

        // Assert
        menu.IsEnabled.Should().BeFalse();
        menu.Items.Select(item => item.IsEnabled).Should().Equal(false, false);
    }

    private static CommandDescriptor Command(
        string commandId,
        string titleKey,
        string displayName,
        bool canExecute = true) => new()
    {
        CommandId = commandId,
        DisplayName = displayName,
        TitleKey = titleKey,
        Surfaces = CommandSurface.User,
        CanExecutePredicate = canExecute ? null : static _ => false,
        ExecuteAsync = (_, _) => Task.FromResult(CommandResult.Success()),
    };

    private sealed class ProjectorHarness
    {
        private readonly TestLocalizationSource _source = new();

        public ProjectorHarness()
        {
            Localization = new LocalizationService();
            Localization.AddSource(_source);
        }

        public MenuRegistry Menus { get; } = new();

        public FakeCommandRegistry Commands { get; } = new();

        public FakeKeybindingService Keybindings { get; } = new();

        public LocalizationService Localization { get; }

        public RecordingLogger Logger { get; } = new();

        public void Add(string key, string text) => _source.Add(key, "zh-CN", text);

        public IReadOnlyList<ShellMenuModel> Project() =>
            ShellMenuProjector.Project(Menus, Commands, Keybindings, Localization, Logger);
    }
}
