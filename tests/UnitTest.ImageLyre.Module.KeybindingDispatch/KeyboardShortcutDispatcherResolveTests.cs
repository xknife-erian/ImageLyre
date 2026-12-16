using FluentAssertions;
using ImageLyre.Contracts.Commands;
using ImageLyre.Contracts.Keyboard;
using ImageLyre.Shell.Contracts.Keybinding;
using Xunit;

namespace ImageLyre.Module.KeybindingDispatch.Tests;

/// <summary>守住同步解析的输入门、文本输入/IME 规则、范围回退边界、冲突与可用性映射、不缓存与不抛异常。</summary>
public sealed class KeyboardShortcutDispatcherResolveTests
{
    [Fact(DisplayName = "1.可用绑定返回 Ready 并携带命令与范围，Handled=true，CanExecute 参数为 null 且不执行命令")]
    public void Test001()
    {
        // Arrange
        var harness = new DispatcherHarness();
        harness.Keybindings.AddEffective("lyre.test.alpha", TestKeys.F1);
        harness.Commands.CanExecuteHandler = (_, _) => true;

        // Act
        KeybindingResolution resolution = harness.Resolve(TestKeys.F1);

        // Assert
        resolution.Should().Be(new KeybindingResolution(
            true,
            KeybindingResolutionStatus.Ready,
            "lyre.test.alpha",
            KeybindingScope.Global,
            null));
        harness.Keybindings.FindCalls.Should().Equal(new FindCall(TestKeys.F1, KeybindingScope.Global));
        harness.Commands.CanExecuteCalls.Should().Equal(("lyre.test.alpha", (object?)null));
        harness.Commands.ExecuteCalls.Should().BeEmpty();
        harness.Keybindings.Mutations.Should().BeEmpty();
    }

    [Fact(DisplayName = "2.无条目返回 NoBinding，不消费且不查询命令可用性")]
    public void Test002()
    {
        // Arrange
        var harness = new DispatcherHarness();

        // Act
        KeybindingResolution resolution = harness.Resolve(TestKeys.F1);

        // Assert
        resolution.Should().Be(new KeybindingResolution(
            false,
            KeybindingResolutionStatus.NoBinding,
            null,
            null,
            null));
        harness.Keybindings.FindCalls.Should().Equal(new FindCall(TestKeys.F1, KeybindingScope.Global));
        harness.Commands.CanExecuteCalls.Should().BeEmpty();
    }

    [Fact(DisplayName = "3.命中命令不可用返回 CommandUnavailable、Handled=false 并保留命令与范围")]
    public void Test003()
    {
        // Arrange
        var harness = new DispatcherHarness();
        harness.Keybindings.AddEffective("lyre.test.alpha", TestKeys.F1);
        harness.Commands.CanExecuteHandler = (commandId, _) => commandId == "lyre.test.other";

        // Act
        KeybindingResolution resolution = harness.Resolve(TestKeys.F1);

        // Assert
        resolution.Should().Be(new KeybindingResolution(
            false,
            KeybindingResolutionStatus.CommandUnavailable,
            "lyre.test.alpha",
            KeybindingScope.Global,
            null));
        harness.Commands.CanExecuteCalls.Should().Equal(("lyre.test.alpha", (object?)null));
        harness.Commands.ExecuteCalls.Should().BeEmpty();
    }

    [Fact(DisplayName = "4.WindowActive=false 返回 Suppressed，不查找、不查可用性也不消费")]
    public void Test004()
    {
        // Arrange
        var harness = new DispatcherHarness();
        harness.Keybindings.AddEffective("lyre.test.alpha", TestKeys.F1);

        // Act
        KeybindingResolution resolution = harness.Resolve(TestKeys.F1, windowActive: false);

        // Assert
        resolution.Should().Be(new KeybindingResolution(
            false,
            KeybindingResolutionStatus.Suppressed,
            null,
            null,
            null));
        harness.Keybindings.FindCalls.Should().BeEmpty();
        harness.Commands.CanExecuteCalls.Should().BeEmpty();
        harness.Commands.ExecuteCalls.Should().BeEmpty();
    }

    [Theory(DisplayName = "5.TextInput 中文本与编辑类无命令修饰键被抑制，命中 Global 绑定也不消费")]
    [InlineData(KeyCode.A)]
    [InlineData(KeyCode.D1)]
    [InlineData(KeyCode.Comma)]
    [InlineData(KeyCode.Space)]
    [InlineData(KeyCode.Enter)]
    [InlineData(KeyCode.Backspace)]
    [InlineData(KeyCode.Delete)]
    [InlineData(KeyCode.Up)]
    [InlineData(KeyCode.Home)]
    [InlineData(KeyCode.PageDown)]
    [InlineData(KeyCode.NumPad5)]
    public void Test005(KeyCode key)
    {
        // Arrange
        var harness = new DispatcherHarness();
        KeyCombination shortcut = new(key);
        harness.Keybindings.AddEffective("lyre.test.global", shortcut);

        // Act
        KeybindingResolution resolution = harness.Resolve(shortcut, KeybindingScope.TextInput);

        // Assert
        resolution.Should().Be(new KeybindingResolution(
            false,
            KeybindingResolutionStatus.Suppressed,
            null,
            null,
            null));
        harness.Commands.CanExecuteCalls.Should().BeEmpty();
        harness.Commands.ExecuteCalls.Should().BeEmpty();
    }

    [Fact(DisplayName = "6.TextInput 中 Shift 变体可打印键同样被抑制")]
    public void Test006()
    {
        // Arrange
        var harness = new DispatcherHarness();
        harness.Keybindings.AddEffective("lyre.test.global", TestKeys.ShiftA);

        // Act
        KeybindingResolution resolution = harness.Resolve(TestKeys.ShiftA, KeybindingScope.TextInput);

        // Assert
        resolution.Should().Be(new KeybindingResolution(
            false,
            KeybindingResolutionStatus.Suppressed,
            null,
            null,
            null));
        harness.Commands.CanExecuteCalls.Should().BeEmpty();
    }

    [Theory(DisplayName = "7.TextInput 中 F1、F5 与 Control 组合仍可分发")]
    [InlineData(KeyCode.F1, ModifierKeys.None)]
    [InlineData(KeyCode.F5, ModifierKeys.None)]
    [InlineData(KeyCode.K, ModifierKeys.Control)]
    [InlineData(KeyCode.S, ModifierKeys.Control)]
    public void Test007(KeyCode key, ModifierKeys modifiers)
    {
        // Arrange
        var harness = new DispatcherHarness();
        KeyCombination shortcut = new(key, modifiers);
        harness.Keybindings.AddEffective("lyre.test.command", shortcut);
        harness.Commands.CanExecuteHandler = (_, _) => true;

        // Act
        KeybindingResolution resolution = harness.Resolve(shortcut, KeybindingScope.TextInput);

        // Assert
        resolution.Should().Be(new KeybindingResolution(
            true,
            KeybindingResolutionStatus.Ready,
            "lyre.test.command",
            KeybindingScope.Global,
            null));
    }

    [Theory(DisplayName = "8.IsImeComposing=true 时文本与编辑类键被抑制，即使焦点范围是 Global")]
    [InlineData(KeyCode.A)]
    [InlineData(KeyCode.Space)]
    [InlineData(KeyCode.Enter)]
    [InlineData(KeyCode.Delete)]
    [InlineData(KeyCode.Left)]
    public void Test008(KeyCode key)
    {
        // Arrange
        var harness = new DispatcherHarness();
        KeyCombination shortcut = new(key);
        harness.Keybindings.AddEffective("lyre.test.global", shortcut);

        // Act
        KeybindingResolution resolution = harness.Resolve(
            shortcut,
            KeybindingScope.Global,
            isImeComposing: true);

        // Assert
        resolution.Should().Be(new KeybindingResolution(
            false,
            KeybindingResolutionStatus.Suppressed,
            null,
            null,
            null));
        harness.Commands.CanExecuteCalls.Should().BeEmpty();
    }

    [Theory(DisplayName = "9.IsImeComposing=true 时 F1 与 Control 组合仍可分发")]
    [InlineData(KeyCode.F1, ModifierKeys.None)]
    [InlineData(KeyCode.K, ModifierKeys.Control)]
    public void Test009(KeyCode key, ModifierKeys modifiers)
    {
        // Arrange
        var harness = new DispatcherHarness();
        KeyCombination shortcut = new(key, modifiers);
        harness.Keybindings.AddEffective("lyre.test.command", shortcut);

        // Act
        KeybindingResolution resolution = harness.Resolve(
            shortcut,
            KeybindingScope.Global,
            isImeComposing: true);

        // Assert
        resolution.Should().Be(new KeybindingResolution(
            true,
            KeybindingResolutionStatus.Ready,
            "lyre.test.command",
            KeybindingScope.Global,
            null));
    }

    [Theory(DisplayName = "10.TextInput 中带 Control/Alt/Windows 的组合仍可分发且不被抑制")]
    [InlineData(KeyCode.A, ModifierKeys.Alt)]
    [InlineData(KeyCode.A, ModifierKeys.Windows)]
    [InlineData(KeyCode.S, ModifierKeys.Control | ModifierKeys.Shift)]
    public void Test010(KeyCode key, ModifierKeys modifiers)
    {
        // Arrange
        var harness = new DispatcherHarness();
        KeyCombination shortcut = new(key, modifiers);
        harness.Keybindings.AddEffective("lyre.test.command", shortcut);

        // Act
        KeybindingResolution resolution = harness.Resolve(shortcut, KeybindingScope.TextInput);

        // Assert
        resolution.Should().Be(new KeybindingResolution(
            true,
            KeybindingResolutionStatus.Ready,
            "lyre.test.command",
            KeybindingScope.Global,
            null));
    }

    [Theory(DisplayName = "11.TextInput 中未列入抑制清单的 Tab 与 Esc 仍可分发")]
    [InlineData(KeyCode.Tab)]
    [InlineData(KeyCode.Escape)]
    public void Test011(KeyCode key)
    {
        // Arrange
        var harness = new DispatcherHarness();
        KeyCombination shortcut = new(key);
        harness.Keybindings.AddEffective("lyre.test.command", shortcut);

        // Act
        KeybindingResolution resolution = harness.Resolve(shortcut, KeybindingScope.TextInput);

        // Assert
        resolution.Should().Be(new KeybindingResolution(
            true,
            KeybindingResolutionStatus.Ready,
            "lyre.test.command",
            KeybindingScope.Global,
            null));
    }

    [Fact(DisplayName = "12.TextInput 显式绑定优先于默认抑制与 Global 同键绑定")]
    public void Test012()
    {
        // Arrange
        var harness = new DispatcherHarness();
        harness.Keybindings.AddEffective("lyre.test.global", TestKeys.A, KeybindingScope.Global);
        harness.Keybindings.AddEffective("lyre.test.text", TestKeys.A, KeybindingScope.TextInput);
        harness.Commands.CanExecuteHandler = (_, _) => true;

        // Act
        KeybindingResolution resolution = harness.Resolve(TestKeys.A, KeybindingScope.TextInput);

        // Assert
        resolution.Should().Be(new KeybindingResolution(
            true,
            KeybindingResolutionStatus.Ready,
            "lyre.test.text",
            KeybindingScope.TextInput,
            null));
        harness.Commands.CanExecuteCalls.Should().Equal(("lyre.test.text", (object?)null));
    }

    [Fact(DisplayName = "13.TextInput 显式绑定命中但命令不可用时返回 CommandUnavailable 而非 Suppressed")]
    public void Test013()
    {
        // Arrange
        var harness = new DispatcherHarness();
        harness.Keybindings.AddEffective("lyre.test.text", TestKeys.A, KeybindingScope.TextInput);
        harness.Commands.CanExecuteHandler = (_, _) => false;

        // Act
        KeybindingResolution resolution = harness.Resolve(TestKeys.A, KeybindingScope.TextInput);

        // Assert
        resolution.Should().Be(new KeybindingResolution(
            false,
            KeybindingResolutionStatus.CommandUnavailable,
            "lyre.test.text",
            KeybindingScope.TextInput,
            null));
    }

    [Theory(DisplayName = "14.Canvas/Panel 本范围绑定优先于 Global 同 Chord")]
    [InlineData(KeybindingScope.Canvas)]
    [InlineData(KeybindingScope.Panel)]
    public void Test014(KeybindingScope scope)
    {
        // Arrange
        var harness = new DispatcherHarness();
        harness.Keybindings.AddEffective("lyre.test.global", TestKeys.F5, KeybindingScope.Global);
        harness.Keybindings.AddEffective("lyre.test.local", TestKeys.F5, scope);

        // Act
        KeybindingResolution resolution = harness.Resolve(TestKeys.F5, scope);

        // Assert
        resolution.Should().Be(new KeybindingResolution(
            true,
            KeybindingResolutionStatus.Ready,
            "lyre.test.local",
            scope,
            null));
        harness.Keybindings.FindCalls.Should().Equal(new FindCall(TestKeys.F5, scope));
    }

    [Theory(DisplayName = "15.Canvas/Panel 无本范围候选时回退 Global")]
    [InlineData(KeybindingScope.Canvas)]
    [InlineData(KeybindingScope.Panel)]
    public void Test015(KeybindingScope scope)
    {
        // Arrange
        var harness = new DispatcherHarness();
        harness.Keybindings.AddEffective("lyre.test.global", TestKeys.F5, KeybindingScope.Global);

        // Act
        KeybindingResolution resolution = harness.Resolve(TestKeys.F5, scope);

        // Assert
        resolution.Should().Be(new KeybindingResolution(
            true,
            KeybindingResolutionStatus.Ready,
            "lyre.test.global",
            KeybindingScope.Global,
            null));
        harness.Keybindings.FindCalls.Should().Equal(new FindCall(TestKeys.F5, scope));
    }

    [Fact(DisplayName = "16.Canvas 本范围有绑定但命令不可用时不回退 Global，保留本范围命令")]
    public void Test016()
    {
        // Arrange
        var harness = new DispatcherHarness();
        harness.Keybindings.AddEffective("lyre.test.local", TestKeys.F5, KeybindingScope.Canvas);
        harness.Keybindings.AddEffective("lyre.test.global", TestKeys.F5, KeybindingScope.Global);
        harness.Commands.CanExecuteHandler = (commandId, _) => commandId == "lyre.test.global";

        // Act
        KeybindingResolution resolution = harness.Resolve(TestKeys.F5, KeybindingScope.Canvas);

        // Assert
        resolution.Should().Be(new KeybindingResolution(
            false,
            KeybindingResolutionStatus.CommandUnavailable,
            "lyre.test.local",
            KeybindingScope.Canvas,
            null));
        harness.Keybindings.FindCalls.Should().Equal(new FindCall(TestKeys.F5, KeybindingScope.Canvas));
        harness.Commands.CanExecuteCalls.Should().Equal(("lyre.test.local", (object?)null));
        harness.Commands.ExecuteCalls.Should().BeEmpty();
    }

    [Fact(DisplayName = "17.Canvas 本范围默认冲突时不回退 Global，返回 Ambiguous 并携带本范围 Conflict")]
    public void Test017()
    {
        // Arrange
        var harness = new DispatcherHarness();
        harness.Keybindings.AddEffective("lyre.test.global", TestKeys.F5, KeybindingScope.Global);
        harness.Keybindings.AddConflict(TestKeys.F5, KeybindingScope.Canvas, "lyre.test.one", "lyre.test.two");
        KeybindingConflict conflict = harness.Keybindings.GetConflicts().Single();

        // Act
        KeybindingResolution resolution = harness.Resolve(TestKeys.F5, KeybindingScope.Canvas);

        // Assert
        resolution.Should().Be(new KeybindingResolution(
            false,
            KeybindingResolutionStatus.Ambiguous,
            null,
            null,
            conflict));
        resolution.Conflict.Should().BeSameAs(conflict);
        harness.Keybindings.FindCalls.Should().Equal(new FindCall(TestKeys.F5, KeybindingScope.Canvas));
        harness.Commands.CanExecuteCalls.Should().BeEmpty();
        harness.Commands.ExecuteCalls.Should().BeEmpty();
    }

    [Fact(DisplayName = "18.Canvas 无本范围候选但 Global 冲突时不消费并携带 Global Conflict")]
    public void Test018()
    {
        // Arrange
        var harness = new DispatcherHarness();
        harness.Keybindings.AddConflict(TestKeys.F5, KeybindingScope.Global, "lyre.test.one", "lyre.test.two");
        KeybindingConflict conflict = harness.Keybindings.GetConflicts().Single();

        // Act
        KeybindingResolution resolution = harness.Resolve(TestKeys.F5, KeybindingScope.Canvas);

        // Assert
        resolution.Should().Be(new KeybindingResolution(
            false,
            KeybindingResolutionStatus.Ambiguous,
            null,
            null,
            conflict));
        resolution.Conflict.Should().BeSameAs(conflict);
        harness.Commands.CanExecuteCalls.Should().BeEmpty();
    }

    [Theory(DisplayName = "19.Modal 与 CommandPalette 只查本范围，不回退 Global")]
    [InlineData(KeybindingScope.Modal)]
    [InlineData(KeybindingScope.CommandPalette)]
    public void Test019(KeybindingScope scope)
    {
        // Arrange
        var harness = new DispatcherHarness();
        harness.Keybindings.AddEffective("lyre.test.global", TestKeys.F5, KeybindingScope.Global);

        // Act
        KeybindingResolution resolution = harness.Resolve(TestKeys.F5, scope);

        // Assert
        resolution.Should().Be(new KeybindingResolution(
            false,
            KeybindingResolutionStatus.NoBinding,
            null,
            null,
            null));
        harness.Keybindings.FindCalls.Should().Equal(new FindCall(TestKeys.F5, scope));
        harness.Commands.CanExecuteCalls.Should().BeEmpty();
    }

    [Fact(DisplayName = "20.Global 默认冲突返回 Ambiguous、Handled=false 并携带完整 Conflict")]
    public void Test020()
    {
        // Arrange
        var harness = new DispatcherHarness();
        harness.Keybindings.AddConflict(TestKeys.F5, KeybindingScope.Global, "lyre.test.one", "lyre.test.two");
        KeybindingConflict conflict = harness.Keybindings.GetConflicts().Single();

        // Act
        KeybindingResolution resolution = harness.Resolve(TestKeys.F5);

        // Assert
        resolution.Should().Be(new KeybindingResolution(
            false,
            KeybindingResolutionStatus.Ambiguous,
            null,
            null,
            conflict));
        resolution.Conflict.Should().BeSameAs(conflict);
        resolution.Conflict!.CommandIds.Should().Equal("lyre.test.one", "lyre.test.two");
        harness.Commands.CanExecuteCalls.Should().BeEmpty();
        harness.Commands.ExecuteCalls.Should().BeEmpty();
    }

    [Fact(DisplayName = "21.Resolve 不缓存 CanExecute，可用性变化后下一次解析重新查询")]
    public void Test021()
    {
        // Arrange
        var harness = new DispatcherHarness();
        harness.Keybindings.AddEffective("lyre.test.alpha", TestKeys.F1);
        int calls = 0;
        harness.Commands.CanExecuteHandler = (_, _) => Interlocked.Increment(ref calls) == 1;
        KeybindingResolution first = harness.Resolve(TestKeys.F1);

        // Act
        KeybindingResolution second = harness.Resolve(TestKeys.F1);

        // Assert
        first.Status.Should().Be(KeybindingResolutionStatus.Ready);
        second.Should().Be(new KeybindingResolution(
            false,
            KeybindingResolutionStatus.CommandUnavailable,
            "lyre.test.alpha",
            KeybindingScope.Global,
            null));
        harness.Commands.CanExecuteCalls.Should().HaveCount(2);
    }

    [Fact(DisplayName = "22.Resolve 同步返回且不等待未完成的长命令，也不启动执行")]
    public async Task Test022()
    {
        // Arrange
        var harness = new DispatcherHarness();
        harness.Keybindings.AddEffective("lyre.test.long", TestKeys.F1);
        var blocked = new TaskCompletionSource<CommandResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        harness.Commands.ExecuteHandler = (_, _, _) => blocked.Task;

        // Act
        KeybindingResolution resolution = await Task.Run(() => harness.Resolve(TestKeys.F1))
            .WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        // Assert
        resolution.Should().Be(new KeybindingResolution(
            true,
            KeybindingResolutionStatus.Ready,
            "lyre.test.long",
            KeybindingScope.Global,
            null));
        harness.Commands.ExecuteCalls.Should().BeEmpty();
        blocked.Task.IsCompleted.Should().BeFalse();
    }

    [Fact(DisplayName = "23.CanExecute 抛异常时解析不抛出，按不可用返回 CommandUnavailable")]
    public void Test023()
    {
        // Arrange
        var harness = new DispatcherHarness();
        harness.Keybindings.AddEffective("lyre.test.alpha", TestKeys.F1);
        harness.Commands.CanExecuteException = new InvalidOperationException("can execute failed");

        // Act
        KeybindingResolution resolution = harness.Resolve(TestKeys.F1);

        // Assert
        resolution.Should().Be(new KeybindingResolution(
            false,
            KeybindingResolutionStatus.CommandUnavailable,
            "lyre.test.alpha",
            KeybindingScope.Global,
            null));
    }

    [Fact(DisplayName = "24.键表查找抛异常时解析不抛出，返回 NotHandled")]
    public void Test024()
    {
        // Arrange
        var harness = new DispatcherHarness();
        harness.Keybindings.FindException = new InvalidOperationException("find failed");

        // Act
        KeybindingResolution resolution = harness.Resolve(TestKeys.F1);

        // Assert
        resolution.Should().Be(new KeybindingResolution(
            false,
            KeybindingResolutionStatus.NotHandled,
            null,
            null,
            null));
        harness.Commands.CanExecuteCalls.Should().BeEmpty();
    }

    [Fact(DisplayName = "25.冲突查询抛异常时解析不抛出，返回 NotHandled")]
    public void Test025()
    {
        // Arrange
        var harness = new DispatcherHarness();
        harness.Keybindings.ConflictsException = new InvalidOperationException("conflict failed");

        // Act
        KeybindingResolution resolution = harness.Resolve(TestKeys.F1);

        // Assert
        resolution.Should().Be(new KeybindingResolution(
            false,
            KeybindingResolutionStatus.NotHandled,
            null,
            null,
            null));
    }

    [Fact(DisplayName = "26.默认构造的非法组合键按无绑定处理而不抛异常")]
    public void Test026()
    {
        // Arrange
        var harness = new DispatcherHarness();

        // Act
        KeybindingResolution resolution = harness.Resolve(default);

        // Assert
        resolution.Should().Be(new KeybindingResolution(
            false,
            KeybindingResolutionStatus.NoBinding,
            null,
            null,
            null));
    }
}
