using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using FluentAssertions;
using ImageLyre.Contracts.Commands;
using ImageLyre.Contracts.Keyboard;
using ImageLyre.Shell.Contracts.Keybinding;
using Xunit;

namespace ImageLyre.Module.Shell.Tests;

/// <summary>真实 <see cref="ShellWindow"/> 的按键挂接、事件处理、上下文与释放路径 headless 测试。</summary>
[Collection("HeadlessUi")]
public sealed class ShellWindowKeyboardShortcutTests : ShellHeadlessUiTestBase
{
    [Fact(DisplayName = "1.分发器提供者缺席时窗口不挂接键盘事件处理器，F1 不被消费")]
    public async Task Test001()
    {
        await RunOnHeadlessUiAsync(() =>
        {
            using var harness = ShellKeyboardHarness.Create();
            KeyEventArgs args = CreateKeyDown(Key.F1);

            harness.Window.HasKeyboardShortcutHandler.Should().BeFalse();
            harness.Window.RaiseEvent(args);

            args.Handled.Should().BeFalse();
        });
    }

    [Fact(DisplayName = "2.提供分发器时 F1 解析为 Handled，事件立即置为已处理并异步执行")]
    public async Task Test002()
    {
        await RunOnHeadlessUiAsync(() =>
        {
            var dispatcher = new FakeKeyboardShortcutDispatcher
            {
                Resolution = Ready("lyre.help.about"),
            };
            using var harness = ShellKeyboardHarness.Create(dispatcher);
            KeyEventArgs args = CreateKeyDown(Key.F1);

            harness.Window.HasKeyboardShortcutHandler.Should().BeTrue();
            harness.Window.RaiseEvent(args);

            args.Handled.Should().BeTrue();
            dispatcher.Resolved.Should().Equal((
                new KeyCombination(KeyCode.F1),
                new KeybindingInputContext(harness.Window.IsActive, KeybindingScope.Global, false)));
            dispatcher.Executed.Should().Equal(Ready("lyre.help.about"));
            dispatcher.Completed.Should().BeFalse("事件处理不等待命令执行完成");

            dispatcher.Complete(new KeybindingDispatchResult(
                KeybindingDispatchStatus.Executed,
                "lyre.help.about",
                CommandResult.Success()));
        });
    }

    [Fact(DisplayName = "3.Resolve 未处理时不设置事件已处理且不调用 ExecuteAsync")]
    public async Task Test003()
    {
        await RunOnHeadlessUiAsync(() =>
        {
            var dispatcher = new FakeKeyboardShortcutDispatcher
            {
                Resolution = new KeybindingResolution(
                    false,
                    KeybindingResolutionStatus.NoBinding,
                    null,
                    null,
                    null),
            };
            using var harness = ShellKeyboardHarness.Create(dispatcher);
            KeyEventArgs args = CreateKeyDown(Key.F1);

            harness.Window.RaiseEvent(args);

            args.Handled.Should().BeFalse();
            dispatcher.Resolved.Should().HaveCount(1);
            dispatcher.Executed.Should().BeEmpty();
        });
    }

    [Fact(DisplayName = "4.Resolve 抛出异常时窗口隔离异常且事件保持未处理")]
    public async Task Test004()
    {
        await RunOnHeadlessUiAsync(() =>
        {
            var dispatcher = new FakeKeyboardShortcutDispatcher();
            dispatcher.ResolveHandler = (_, _) => throw new InvalidOperationException("resolve failed");
            using var harness = ShellKeyboardHarness.Create(dispatcher);
            KeyEventArgs args = CreateKeyDown(Key.F1);

            Action raise = () => harness.Window.RaiseEvent(args);

            raise.Should().NotThrow();
            args.Handled.Should().BeFalse();
            dispatcher.Executed.Should().BeEmpty();
        });
    }

    [Fact(DisplayName = "5.窗口 Dispose 后退订 KeyDown，后续按键不再调用分发器")]
    public async Task Test005()
    {
        await RunOnHeadlessUiAsync(() =>
        {
            var dispatcher = new FakeKeyboardShortcutDispatcher
            {
                Resolution = Ready("lyre.help.about"),
            };
            using var harness = ShellKeyboardHarness.Create(dispatcher);
            harness.Window.RaiseEvent(CreateKeyDown(Key.F1));
            int resolvedBeforeDispose = dispatcher.Resolved.Count;

            harness.Window.Dispose();
            harness.Window.RaiseEvent(CreateKeyDown(Key.F1));

            resolvedBeforeDispose.Should().Be(1);
            dispatcher.Resolved.Should().HaveCount(1);
            dispatcher.Executed.Should().HaveCount(1);
            dispatcher.Complete(new KeybindingDispatchResult(
                KeybindingDispatchStatus.Executed,
                "lyre.help.about",
                CommandResult.Success()));
        });
    }

    [Fact(DisplayName = "6.模块停止路径释放窗口并退订 KeyDown，停止幂等")]
    public async Task Test006()
    {
        await RunOnHeadlessUiAsync(() =>
        {
            var dispatcher = new FakeKeyboardShortcutDispatcher
            {
                Resolution = Ready("lyre.help.about"),
            };
            using var harness = ShellKeyboardHarness.Create(dispatcher);
            harness.Window.RaiseEvent(CreateKeyDown(Key.F1));

            bool firstStop = harness.StopAsync().GetAwaiter().GetResult();
            bool secondStop = harness.StopAsync().GetAwaiter().GetResult();
            harness.Window.RaiseEvent(CreateKeyDown(Key.F1));

            firstStop.Should().BeTrue();
            secondStop.Should().BeTrue();
            dispatcher.Resolved.Should().HaveCount(1);
            dispatcher.Executed.Should().HaveCount(1);
            dispatcher.Complete(new KeybindingDispatchResult(
                KeybindingDispatchStatus.Executed,
                "lyre.help.about",
                CommandResult.Success()));
        });
    }

    [Fact(DisplayName = "7.焦点文本框按 TextInput 构造上下文，控件已处理的按键不再进入分发器")]
    public async Task Test007()
    {
        await RunOnHeadlessUiAsync(() =>
        {
            var dispatcher = new FakeKeyboardShortcutDispatcher
            {
                Resolution = Ready("lyre.help.about"),
            };
            using var harness = ShellKeyboardHarness.Create(dispatcher);
            var textBox = new Avalonia.Controls.TextBox();
            harness.Window.Content = textBox;
            harness.Window.Show();
            Dispatcher.UIThread.RunJobs();
            textBox.Focus().Should().BeTrue();

            harness.Window.KeyPress(Key.F1, RawInputModifiers.None, PhysicalKey.F1, null);
            int resolvedAfterF1 = dispatcher.Resolved.Count;
            textBox.KeyDown += (_, e) => e.Handled = true;
            harness.Window.KeyPress(Key.F1, RawInputModifiers.None, PhysicalKey.F1, null);

            resolvedAfterF1.Should().Be(1);
            dispatcher.Resolved.Should().HaveCount(1, "焦点控件已处理的按键不应再进入分发器");
            dispatcher.Resolved[0].Context.FocusScope.Should().Be(KeybindingScope.TextInput);
            dispatcher.Complete(new KeybindingDispatchResult(
                KeybindingDispatchStatus.Executed,
                "lyre.help.about",
                CommandResult.Success()));
        });
    }

    [Fact(DisplayName = "8.事件在 ExecuteAsync 启动前已被标记为已处理")]
    public async Task Test008()
    {
        await RunOnHeadlessUiAsync(() =>
        {
            KeyEventArgs? args = null;
            bool handledWhenExecuteStarted = false;
            var dispatcher = new FakeKeyboardShortcutDispatcher
            {
                Resolution = Ready("lyre.help.about"),
            };
            dispatcher.ExecuteHandler = (_, _) =>
            {
                handledWhenExecuteStarted = args!.Handled;
                return Task.FromResult(new KeybindingDispatchResult(
                    KeybindingDispatchStatus.Executed,
                    "lyre.help.about",
                    CommandResult.Success()));
            };
            using var harness = ShellKeyboardHarness.Create(dispatcher);
            args = CreateKeyDown(Key.F1);

            harness.Window.RaiseEvent(args);

            args.Handled.Should().BeTrue();
            handledWhenExecuteStarted.Should().BeTrue("事件必须在异步执行启动前已完成处理标记");
        });
    }

    private static KeyEventArgs CreateKeyDown(Key key, KeyModifiers modifiers = KeyModifiers.None) =>
        new()
        {
            RoutedEvent = InputElement.KeyDownEvent,
            Key = key,
            KeyModifiers = modifiers,
        };

    private static KeybindingResolution Ready(string commandId) =>
        new(true, KeybindingResolutionStatus.Ready, commandId, KeybindingScope.Global, null);
}
