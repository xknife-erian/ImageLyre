using System.Reflection;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using FluentAssertions;
using ImageLyre.Contracts.Commands;
using ImageLyre.Contracts.Keyboard;
using ImageLyre.Feature.CommandPalette;
using ImageLyre.Feature.CommandPalette.Internal;
using ImageLyre.Shell.Contracts.Keybinding;
using ImageLyre.UI.Headless.Tests;
using Xunit;

namespace UnitTest.ImageLyre.Feature.CommandPalette;

/// <summary>命令面板窗口：属性、焦点、Ctrl+K/Ctrl+9 模式切换、IME 安全键盘、失活关闭、手势、刷新与执行生命周期。</summary>
[Collection("HeadlessUi")]
public sealed class CommandPaletteWindowTests : HeadlessUiTestBase
{
    private static CommandDescriptor CreateCommand(
        string commandId,
        string displayName,
        string? titleKey = null,
        Func<object?, CancellationToken, Task<CommandResult>>? execute = null) => new()
        {
            CommandId = commandId,
            DisplayName = displayName,
            TitleKey = titleKey,
            ExecuteAsync = execute ?? ((_, _) => Task.FromResult(CommandResult.Success())),
        };

    private static WindowHarness CreateHarness(
        CommandPaletteMode mode = CommandPaletteMode.Palette,
        bool withKeybindings = true,
        bool withHabits = false,
        IReadOnlyList<string>? recent = null,
        Action<FakeKeybindingService>? seedKeybindings = null,
        Action<FakeCommandRegistry>? seedCommands = null,
        Action<TestLocalizationService>? seedLocalization = null,
        params CommandDescriptor[] commands)
    {
        var owner = new Window
        {
            Width = 320,
            Height = 200,
        };
        var focusTarget = new TextBox();
        owner.Content = focusTarget;
        owner.Show();
        Dispatcher.UIThread.RunJobs();
        focusTarget.Focus().Should().BeTrue();
        Dispatcher.UIThread.RunJobs();

        var registry = new FakeCommandRegistry();
        foreach (CommandDescriptor command in commands)
            registry.RegisterCommand(command);
        seedCommands?.Invoke(registry);

        FakeKeybindingService? keybindings = null;
        if (withKeybindings)
        {
            keybindings = new FakeKeybindingService();
            seedKeybindings?.Invoke(keybindings);
        }

        FakeHabitService? habits = withHabits ? new FakeHabitService() : null;
        var store = new CommandPaletteRecentStore(habits);
        if (recent is not null)
        {
            for (int index = recent.Count - 1; index >= 0; index--)
                store.Record(recent[index]);
        }

        var localization = new TestLocalizationService();
        localization.SetText(CommandPaletteStringKeys.WindowTitle, "命令面板", "Command Palette");
        localization.SetText(CommandPaletteStringKeys.SearchPlaceholder, "搜索命令", "Search commands");
        localization.SetText(CommandPaletteStringKeys.SectionRecent, "最近", "Recent");
        localization.SetText(CommandPaletteStringKeys.SectionCommands, "命令", "Commands");
        localization.SetText(CommandPaletteStringKeys.NoResults, "没有匹配的命令", "No matching commands");
        localization.SetText(CommandPaletteStringKeys.NoRecent, "没有最近使用的命令", "No recent commands");
        seedLocalization?.Invoke(localization);

        var lifetime = new CommandPaletteLifetime();
        var ime = new FakeImeState();
        var window = new CommandPaletteWindow(
            registry,
            localization,
            keybindings,
            store,
            lifetime,
            owner,
            ime,
            mode);
        window.Show(owner);
        Dispatcher.UIThread.RunJobs();

        return new WindowHarness(owner, focusTarget, registry, keybindings, habits, store, lifetime, ime, localization, window);
    }

    private static void Press(Window window, Key key, RawInputModifiers modifiers = RawInputModifiers.None) =>
        window.KeyPress(key, modifiers, PhysicalKey.None, null);

    [Fact(DisplayName = "1.窗口宽 560、最大高 480、无边框、不可调整、拥有者居中且初始焦点在搜索框")]
    public async Task Test001()
    {
        await RunOnHeadlessUiAsync(() =>
        {
            // Arrange & Act
            using WindowHarness harness = CreateHarness(
                commands: CreateCommand("lyre.test.alpha", "Alpha"));

            // Assert
            CommandPaletteWindow window = harness.Window;
            window.Title.Should().Be("命令面板");
            window.Width.Should().Be(560);
            window.MaxHeight.Should().Be(480);
            window.CanResize.Should().BeFalse();
            window.ShowInTaskbar.Should().BeFalse();
            window.WindowDecorations.Should().Be(WindowDecorations.None);
            window.WindowStartupLocation.Should().Be(WindowStartupLocation.CenterOwner);
            window.SearchTextBox.PlaceholderText.Should().Be("搜索命令");
            window.IsVisible.Should().BeTrue();
            window.IsSearchBoxFocused.Should().BeTrue();
        });
    }

    [Fact(DisplayName = "2.Ctrl+9 切到最近模式并清空查询，Ctrl+K 切回普通模式并清空查询")]
    public async Task Test002()
    {
        await RunOnHeadlessUiAsync(() =>
        {
            // Arrange
            using WindowHarness harness = CreateHarness(
                recent: ["lyre.test.beta"],
                commands:
                [
                    CreateCommand("lyre.test.alpha", "Alpha"),
                    CreateCommand("lyre.test.beta", "Beta"),
                ]);
            CommandPaletteWindow window = harness.Window;
            window.SearchTextBox.Text = "alpha";
            Dispatcher.UIThread.RunJobs();

            // Act
            Press(window, Key.D9, RawInputModifiers.Control);
            Dispatcher.UIThread.RunJobs();
            CommandPaletteMode afterRecent = window.Mode;
            string recentQuery = window.SearchTextBox.Text ?? string.Empty;
            IReadOnlyList<string> recentIds = [.. window.VisibleItems.Select(item => item.CommandId)];
            window.SearchTextBox.Text = "beta";
            Dispatcher.UIThread.RunJobs();
            Press(window, Key.K, RawInputModifiers.Control);
            Dispatcher.UIThread.RunJobs();

            // Assert
            afterRecent.Should().Be(CommandPaletteMode.Recent);
            recentQuery.Should().BeEmpty();
            recentIds.Should().Equal("lyre.test.beta");
            window.Mode.Should().Be(CommandPaletteMode.Palette);
            window.SearchTextBox.Text.Should().BeEmpty();
            window.IsSearchBoxFocused.Should().BeTrue();
        });
    }

    [Fact(DisplayName = "3.键表 Effective 条目显示组合键文本，非 Effective 不显示手势")]
    public async Task Test003()
    {
        await RunOnHeadlessUiAsync(() =>
        {
            // Arrange & Act
            using WindowHarness harness = CreateHarness(
                seedKeybindings: keybindings =>
                {
                    keybindings.Set(new KeybindingEntry
                    {
                        CommandId = "lyre.test.alpha",
                        Shortcut = new KeyCombination(KeyCode.S, ModifierKeys.Control | ModifierKeys.Shift),
                        Scope = KeybindingScope.Global,
                        Origin = KeybindingOrigin.Default,
                        Status = KeybindingStatus.Effective,
                    });
                    keybindings.Set(new KeybindingEntry
                    {
                        CommandId = "lyre.test.beta",
                        Shortcut = new KeyCombination(KeyCode.B),
                        Scope = KeybindingScope.Global,
                        Origin = KeybindingOrigin.UserBound,
                        Status = KeybindingStatus.Shadowed,
                        ShadowedByCommandId = "lyre.test.alpha",
                    });
                },
                commands:
                [
                    CreateCommand("lyre.test.alpha", "Alpha"),
                    CreateCommand("lyre.test.beta", "Beta"),
                ]);

            // Assert
            harness.Window.VisibleItems.Single(item => item.CommandId == "lyre.test.alpha")
                .Gesture.Should().Be("Ctrl+Shift+S");
            harness.Window.VisibleItems.Single(item => item.CommandId == "lyre.test.beta")
                .Gesture.Should().BeNull();
        });
    }

    [Fact(DisplayName = "4.键表服务缺席时所有行不显示手势")]
    public async Task Test004()
    {
        await RunOnHeadlessUiAsync(() =>
        {
            // Arrange & Act
            using WindowHarness harness = CreateHarness(
                withKeybindings: false,
                commands: CreateCommand("lyre.test.alpha", "Alpha"));

            // Assert
            harness.Window.VisibleItems.Should().ContainSingle().Which.Gesture.Should().BeNull();
        });
    }

    [Fact(DisplayName = "5.不可用命令仍显示但置灰，搜索框聚焦时 Enter 不执行也不关闭窗口")]
    public async Task Test005()
    {
        await RunOnHeadlessUiAsync(() =>
        {
            // Arrange
            using WindowHarness harness = CreateHarness(
                commands: CreateCommand("lyre.test.alpha", "Alpha"));
            harness.Commands.Disable("lyre.test.alpha");
            harness.Commands.RaiseAvailabilityChanged();
            Dispatcher.UIThread.RunJobs();
            CommandPaletteItem item = harness.Window.VisibleItems.Should().ContainSingle().Subject;

            // Act
            Press(harness.Window, Key.Enter);
            Dispatcher.UIThread.RunJobs();

            // Assert
            item.IsEnabled.Should().BeFalse();
            harness.Commands.ExecuteCalls.Should().BeEmpty();
            harness.Window.IsVisible.Should().BeTrue();
        });
    }

    [Fact(DisplayName = "6.非组合态 Esc 关闭窗口、归还打开前焦点并退订所有事件")]
    public async Task Test006()
    {
        await RunOnHeadlessUiAsync(() =>
        {
            // Arrange
            using WindowHarness harness = CreateHarness(
                commands: CreateCommand("lyre.test.alpha", "Alpha"));
            harness.Ime.IsKnown.Should().BeTrue();
            harness.Ime.IsComposing.Should().BeFalse();

            // Act
            Press(harness.Window, Key.Escape);
            Dispatcher.UIThread.RunJobs();

            // Assert
            harness.Window.IsVisible.Should().BeFalse();
            harness.FocusTarget.IsFocused.Should().BeTrue();
            harness.Commands.Changes.ObserverCount.Should().Be(0);
            harness.Keybindings!.Changes.ObserverCount.Should().Be(0);
            harness.Localization.LanguageChangedSubscriberCount.Should().Be(0);
        });
    }

    [Fact(DisplayName = "7.窗口失活时自动关闭")]
    public async Task Test007()
    {
        await RunOnHeadlessUiAsync(() =>
        {
            // Arrange
            using WindowHarness harness = CreateHarness(
                commands: CreateCommand("lyre.test.alpha", "Alpha"));
            harness.Window.IsVisible.Should().BeTrue();

            // Act
            RaiseDeactivated(harness.Window);
            Dispatcher.UIThread.RunJobs();

            // Assert
            harness.Window.IsVisible.Should().BeFalse();
        });
    }

    [Fact(DisplayName = "8.组合态下搜索框 Esc、Enter 与上下键全部留给输入法，不关闭也不执行")]
    public async Task Test008()
    {
        await RunOnHeadlessUiAsync(() =>
        {
            // Arrange
            using WindowHarness harness = CreateHarness(
                commands:
                [
                    CreateCommand("lyre.test.alpha", "Alpha"),
                    CreateCommand("lyre.test.beta", "Beta"),
                ]);
            harness.Ime.IsComposing = true;
            CommandPaletteItem selectedBefore = harness.Window.SelectedItem!;

            // Act
            Press(harness.Window, Key.Down);
            Press(harness.Window, Key.Enter);
            Press(harness.Window, Key.Escape);
            Dispatcher.UIThread.RunJobs();

            // Assert
            harness.Window.IsVisible.Should().BeTrue();
            harness.Commands.ExecuteCalls.Should().BeEmpty();
            harness.Window.SelectedItem.Should().BeSameAs(selectedBefore);
        });
    }

    [Fact(DisplayName = "9.非组合态搜索框上下键移动选择，Enter 先关闭窗口再执行选中命令并记录最近")]
    public async Task Test009()
    {
        await RunOnHeadlessUiAsync(() =>
        {
            // Arrange
            using WindowHarness harness = CreateHarness(
                commands:
                [
                    CreateCommand("lyre.test.alpha", "Alpha"),
                    CreateCommand("lyre.test.beta", "Beta"),
                ]);
            bool visibleWhenExecuted = true;
            harness.Commands.BeforeExecute = _ => visibleWhenExecuted = harness.Window.IsVisible;

            // Act
            Press(harness.Window, Key.Down);
            Dispatcher.UIThread.RunJobs();
            CommandPaletteItem selected = harness.Window.SelectedItem!;
            Press(harness.Window, Key.Enter);
            Dispatcher.UIThread.RunJobs();

            // Assert
            selected.CommandId.Should().Be("lyre.test.beta");
            visibleWhenExecuted.Should().BeFalse("执行命令前面板必须已经关闭");
            harness.Commands.ExecuteCalls.Should().ContainSingle()
                .Which.CommandId.Should().Be("lyre.test.beta");
            harness.Window.IsVisible.Should().BeFalse();
            harness.Store.Recent.Should().Equal("lyre.test.beta");
        });
    }

    [Fact(DisplayName = "10.组合状态未知时搜索框 Enter 不执行，Tab 把焦点移到结果列表后列表 Enter 执行")]
    public async Task Test010()
    {
        await RunOnHeadlessUiAsync(() =>
        {
            // Arrange
            using WindowHarness harness = CreateHarness(
                commands: CreateCommand("lyre.test.alpha", "Alpha"));
            harness.Ime.IsKnown = false;

            // Act
            Press(harness.Window, Key.Enter);
            Dispatcher.UIThread.RunJobs();
            bool executedFromSearch = harness.Commands.ExecuteCalls.Count > 0;
            Press(harness.Window, Key.Tab);
            Dispatcher.UIThread.RunJobs();
            bool listFocused = harness.Window.IsResultsListFocused;
            Press(harness.Window, Key.Enter);
            Dispatcher.UIThread.RunJobs();

            // Assert
            executedFromSearch.Should().BeFalse();
            listFocused.Should().BeTrue();
            harness.Commands.ExecuteCalls.Should().ContainSingle()
                .Which.CommandId.Should().Be("lyre.test.alpha");
            harness.Window.IsVisible.Should().BeFalse();
        });
    }

    [Fact(DisplayName = "11.列表聚焦时不可用命令上下键仍可选择但 Enter 不执行，Esc 关闭窗口")]
    public async Task Test011()
    {
        await RunOnHeadlessUiAsync(() =>
        {
            // Arrange
            using WindowHarness harness = CreateHarness(
                commands:
                [
                    CreateCommand("lyre.test.alpha", "Alpha"),
                    CreateCommand("lyre.test.beta", "Beta"),
                ]);
            harness.Commands.Disable("lyre.test.alpha");
            harness.Commands.Disable("lyre.test.beta");
            harness.Commands.RaiseAvailabilityChanged();
            Dispatcher.UIThread.RunJobs();
            Press(harness.Window, Key.Tab);
            Dispatcher.UIThread.RunJobs();

            // Act
            Press(harness.Window, Key.Enter);
            Dispatcher.UIThread.RunJobs();
            bool stillOpen = harness.Window.IsVisible;
            Press(harness.Window, Key.Escape);
            Dispatcher.UIThread.RunJobs();

            // Assert
            harness.Commands.ExecuteCalls.Should().BeEmpty();
            stillOpen.Should().BeTrue();
            harness.Window.IsVisible.Should().BeFalse();
        });
    }

    [Fact(DisplayName = "12.成功执行后写入最近并在 UI 线程刷盘")]
    public async Task Test012()
    {
        await RunOnHeadlessUiAsync(() =>
        {
            // Arrange
            int uiThreadId = Environment.CurrentManagedThreadId;
            using WindowHarness harness = CreateHarness(
                withHabits: true,
                commands: CreateCommand("lyre.test.alpha", "Alpha"));
            harness.Commands.ExecuteHandler = (_, _, _) => Task.FromResult(CommandResult.Success());

            // Act
            Press(harness.Window, Key.Enter);
            Dispatcher.UIThread.RunJobs();

            // Assert
            harness.Habits!.Calls.Should().Equal(
                "get:[commandpalette.recent]",
                "flush",
                "set:[commandpalette.recent]",
                "flush");
            harness.Habits.Values["[commandpalette.recent]"].Should().BeEquivalentTo(
                new[] { "lyre.test.alpha" },
                options => options.WithStrictOrdering());
            harness.Habits.ThreadIds.Should().OnlyContain(id => id == uiThreadId);
        });
    }

    [Fact(DisplayName = "13.命令返回非成功结果时只记录不写最近且窗口保持关闭")]
    public async Task Test013()
    {
        await RunOnHeadlessUiAsync(() =>
        {
            // Arrange
            using WindowHarness harness = CreateHarness(
                commands: CreateCommand("lyre.test.alpha", "Alpha"));
            harness.Commands.ExecuteHandler = (_, _, _) => Task.FromResult(CommandResult.Failed("失败"));

            // Act
            Press(harness.Window, Key.Enter);
            Dispatcher.UIThread.RunJobs();

            // Assert
            harness.Commands.ExecuteCalls.Should().ContainSingle();
            harness.Store.Recent.Should().BeEmpty();
            harness.Window.IsVisible.Should().BeFalse();
        });
    }

    [Fact(DisplayName = "14.命令执行抛异常时不向 UI 线程抛出、不写最近且窗口已关闭")]
    public async Task Test014()
    {
        await RunOnHeadlessUiAsync(() =>
        {
            // Arrange
            using WindowHarness harness = CreateHarness(
                commands: CreateCommand("lyre.test.alpha", "Alpha"));
            harness.Commands.ExecuteHandler = (_, _, _) => throw new InvalidOperationException("执行失败");

            // Act
            Action press = () => Press(harness.Window, Key.Enter);
            Exception? error = null;
            try
            {
                press();
                Dispatcher.UIThread.RunJobs();
            }
            catch (Exception ex)
            {
                error = ex;
            }

            // Assert
            error.Should().BeNull();
            harness.Commands.ExecuteCalls.Should().ContainSingle();
            harness.Store.Recent.Should().BeEmpty();
            harness.Window.IsVisible.Should().BeFalse();
        });
    }

    [Fact(DisplayName = "15.打开期间命令注册表变化后刷新列表")]
    public async Task Test015()
    {
        await RunOnHeadlessUiAsync(() =>
        {
            // Arrange
            using WindowHarness harness = CreateHarness(
                commands: CreateCommand("lyre.test.alpha", "Alpha"));

            // Act
            using IDisposable registration = harness.Commands.RegisterCommand(
                CreateCommand("lyre.test.gamma", "Gamma"));
            Dispatcher.UIThread.RunJobs();

            // Assert
            harness.Window.VisibleItems.Select(item => item.CommandId)
                .Should().Equal("lyre.test.alpha", "lyre.test.gamma");
        });
    }

    [Fact(DisplayName = "16.打开期间键表变化后刷新手势")]
    public async Task Test016()
    {
        await RunOnHeadlessUiAsync(() =>
        {
            // Arrange
            using WindowHarness harness = CreateHarness(
                commands: CreateCommand("lyre.test.alpha", "Alpha"));
            harness.Window.VisibleItems.Single().Gesture.Should().BeNull();

            // Act
            harness.Keybindings!.Set(new KeybindingEntry
            {
                CommandId = "lyre.test.alpha",
                Shortcut = new KeyCombination(KeyCode.A, ModifierKeys.Control),
                Scope = KeybindingScope.Global,
                Origin = KeybindingOrigin.UserBound,
                Status = KeybindingStatus.Effective,
            });
            harness.Keybindings.Raise(new KeybindingChange(
                KeybindingChangeKind.UserBindingChanged,
                "lyre.test.alpha",
                "lyre.default"));
            Dispatcher.UIThread.RunJobs();

            // Assert
            harness.Window.VisibleItems.Single().Gesture.Should().Be("Ctrl+A");
        });
    }

    [Fact(DisplayName = "17.打开期间语言切换后标题、搜索框占位与命令行文案刷新")]
    public async Task Test017()
    {
        await RunOnHeadlessUiAsync(() =>
        {
            // Arrange
            using WindowHarness harness = CreateHarness(
                seedLocalization: localization =>
                {
                    localization.SetText("test.alpha.title", "阿尔法", "Alpha Title");
                },
                commands: CreateCommand("lyre.test.alpha", "Alpha Fallback", "test.alpha.title"));
            harness.Window.VisibleItems.Single().Title.Should().Be("阿尔法");

            // Act
            harness.Localization.SetLanguageAsync("en-US").GetAwaiter().GetResult();
            Dispatcher.UIThread.RunJobs();

            // Assert
            harness.Window.Title.Should().Be("Command Palette");
            harness.Window.SearchTextBox.PlaceholderText.Should().Be("Search commands");
            harness.Window.VisibleItems.Single().Title.Should().Be("Alpha Title");
        });
    }

    [Fact(DisplayName = "18.最近历史里的缺失命令只过滤显示，不删除存储的历史")]
    public async Task Test018()
    {
        await RunOnHeadlessUiAsync(() =>
        {
            // Arrange & Act
            using WindowHarness harness = CreateHarness(
                recent: ["lyre.test.removed", "lyre.test.alpha"],
                commands: CreateCommand("lyre.test.alpha", "Alpha"));

            // Assert
            harness.Window.VisibleItems.Select(item => item.CommandId)
                .Should().Equal("lyre.test.alpha", "lyre.test.alpha");
            harness.Window.CurrentResult.Sections[0].Kind.Should().Be(CommandPaletteSectionKind.Recent);
            harness.Window.CurrentResult.Sections[0].Items.Should().ContainSingle()
                .Which.CommandId.Should().Be("lyre.test.alpha");
            harness.Store.Recent.Should().Equal("lyre.test.removed", "lyre.test.alpha");
        });
    }

    [Fact(DisplayName = "19.普通模式查询无命中时显示本地化无结果提示")]
    public async Task Test019()
    {
        await RunOnHeadlessUiAsync(() =>
        {
            // Arrange
            using WindowHarness harness = CreateHarness(
                commands: CreateCommand("lyre.test.alpha", "Alpha"));

            // Act
            harness.Window.SearchTextBox.Text = "missing";
            Dispatcher.UIThread.RunJobs();

            // Assert
            harness.Window.CurrentResult.EmptyState.Should().Be(CommandPaletteEmptyState.NoResults);
            harness.Window.VisibleItems.Should().BeEmpty();
            harness.Window.EmptyMessage.Should().Be("没有匹配的命令");
        });
    }

    [Fact(DisplayName = "20.最近模式无最近命令时显示本地化无最近提示")]
    public async Task Test020()
    {
        await RunOnHeadlessUiAsync(() =>
        {
            // Arrange
            using WindowHarness harness = CreateHarness(
                commands: CreateCommand("lyre.test.alpha", "Alpha"));

            // Act
            harness.Window.SwitchMode(CommandPaletteMode.Recent);
            Dispatcher.UIThread.RunJobs();

            // Assert
            harness.Window.CurrentResult.EmptyState.Should().Be(CommandPaletteEmptyState.NoRecent);
            harness.Window.EmptyMessage.Should().Be("没有最近使用的命令");
        });
    }

    [Fact(DisplayName = "21.关闭后再次发布命令与键表变化不再触发窗口刷新")]
    public async Task Test021()
    {
        await RunOnHeadlessUiAsync(() =>
        {
            // Arrange
            using WindowHarness harness = CreateHarness(
                commands: CreateCommand("lyre.test.alpha", "Alpha"));
            Press(harness.Window, Key.Escape);
            Dispatcher.UIThread.RunJobs();

            // Act
            harness.Commands.RaiseAvailabilityChanged();
            harness.Keybindings!.Raise(new KeybindingChange(
                KeybindingChangeKind.AllUserBindingsReset,
                null,
                "lyre.default"));
            Dispatcher.UIThread.RunJobs();

            // Assert
            harness.Commands.Changes.ObserverCount.Should().Be(0);
            harness.Keybindings.Changes.ObserverCount.Should().Be(0);
            harness.Localization.LanguageChangedSubscriberCount.Should().Be(0);
            harness.Window.IsVisible.Should().BeFalse();
        });
    }

    [Fact(DisplayName = "22.最近历史中的缺失命令重新注册后再次出现在最近分区")]
    public async Task Test022()
    {
        await RunOnHeadlessUiAsync(() =>
        {
            // Arrange
            using WindowHarness harness = CreateHarness(
                recent: ["lyre.test.removed", "lyre.test.alpha"],
                commands: CreateCommand("lyre.test.alpha", "Alpha"));
            harness.Window.CurrentResult.Sections[0].Items.Should().ContainSingle()
                .Which.CommandId.Should().Be("lyre.test.alpha");
            harness.Store.Recent.Should().Equal("lyre.test.removed", "lyre.test.alpha");

            // Act
            using IDisposable registration = harness.Commands.RegisterCommand(
                CreateCommand("lyre.test.removed", "Removed"));
            Dispatcher.UIThread.RunJobs();

            // Assert
            harness.Window.CurrentResult.Sections[0].Items.Select(item => item.CommandId)
                .Should().Equal("lyre.test.removed", "lyre.test.alpha");
        });
    }

    private static void RaiseDeactivated(Window window)
    {
        Type? baseType = window.GetType().BaseType;
        while (baseType is not null)
        {
            FieldInfo? field = baseType.GetField(
                "Deactivated",
                BindingFlags.Instance | BindingFlags.NonPublic);
            if (field?.GetValue(window) is EventHandler handler)
            {
                handler(window, EventArgs.Empty);
                return;
            }

            baseType = baseType.BaseType;
        }

        throw new InvalidOperationException("未找到 Window 的 Deactivated 事件委托。");
    }

    private sealed class WindowHarness(
        Window owner,
        TextBox focusTarget,
        FakeCommandRegistry commands,
        FakeKeybindingService? keybindings,
        FakeHabitService? habits,
        CommandPaletteRecentStore store,
        CommandPaletteLifetime lifetime,
        FakeImeState ime,
        TestLocalizationService localization,
        CommandPaletteWindow window) : IDisposable
    {
        public Window Owner => owner;

        public TextBox FocusTarget => focusTarget;

        public FakeCommandRegistry Commands => commands;

        public FakeKeybindingService? Keybindings => keybindings;

        public FakeHabitService? Habits => habits;

        public CommandPaletteRecentStore Store => store;

        public FakeImeState Ime => ime;

        public TestLocalizationService Localization => localization;

        public CommandPaletteWindow Window => window;

        public void Dispose()
        {
            if (window.IsVisible)
                window.Close();
            Dispatcher.UIThread.RunJobs();
            if (owner.IsVisible)
                owner.Close();
            Dispatcher.UIThread.RunJobs();
            lifetime.Dispose();
        }
    }
}
