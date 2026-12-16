using Avalonia.Input;
using FluentAssertions;
using ImageLyre.Contracts.Commands;
using ImageLyre.Contracts.Keyboard;
using ImageLyre.Module.Shell.Internal;
using ImageLyre.Shell.Contracts.Keybinding;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;
using AvaloniaTextBox = Avalonia.Controls.TextBox;

namespace ImageLyre.Module.Shell.Tests;

/// <summary>守住按键到分发器的转换、Handled 与异步执行时序、异常隔离与停止语义。</summary>
public sealed class ShellKeyboardShortcutHandlerTests
{
    [Fact(DisplayName = "1.组合键与焦点上下文传入 Resolve，Handled 时启动 ExecuteAsync 且不等待命令")]
    public async Task Test001()
    {
        // Arrange
        var dispatcher = new FakeDispatcher
        {
            Resolution = Ready("lyre.test.about"),
        };
        var input = new AvaloniaTextBox();
        var handler = CreateHandler(
            dispatcher,
            windowActive: true,
            focused: input,
            isImeComposing: false);

        // Act
        bool handled = handler.TryHandle(Key.F1, KeyModifiers.None);

        // Assert
        handled.Should().BeTrue();
        dispatcher.Resolved.Should().Equal((
            new KeyCombination(KeyCode.F1),
            new KeybindingInputContext(true, KeybindingScope.TextInput, false)));
        dispatcher.Executed.Should().Equal(Ready("lyre.test.about"));
        dispatcher.Completed.Should().BeFalse("Handled 后只启动执行，不等待命令完成");

        dispatcher.Complete(new KeybindingDispatchResult(
            KeybindingDispatchStatus.Executed,
            "lyre.test.about",
            CommandResult.Success()));
        await dispatcher.Completion;
    }

    [Fact(DisplayName = "2.Resolve 返回未处理时事件不消费也不调用 ExecuteAsync")]
    public void Test002()
    {
        // Arrange
        var dispatcher = new FakeDispatcher
        {
            Resolution = new KeybindingResolution(
                false,
                KeybindingResolutionStatus.NoBinding,
                null,
                null,
                null),
        };
        var handler = CreateHandler(dispatcher, windowActive: true, focused: null, isImeComposing: false);

        // Act
        bool handled = handler.TryHandle(Key.F1, KeyModifiers.None);

        // Assert
        handled.Should().BeFalse();
        dispatcher.Resolved.Should().HaveCount(1);
        dispatcher.Executed.Should().BeEmpty();
    }

    [Fact(DisplayName = "3.未映射的按键不调用 Resolve，也不消费事件")]
    public void Test003()
    {
        // Arrange
        var dispatcher = new FakeDispatcher { Resolution = Ready("lyre.test.about") };
        var handler = CreateHandler(dispatcher, windowActive: true, focused: null, isImeComposing: false);

        // Act
        bool handled = handler.TryHandle(Key.CapsLock, KeyModifiers.None);

        // Assert
        handled.Should().BeFalse();
        dispatcher.Resolved.Should().BeEmpty();
        dispatcher.Executed.Should().BeEmpty();
    }

    [Fact(DisplayName = "4.组合键按平台修饰键映射，Control+S 以 Control 修饰传给 Resolve")]
    public void Test004()
    {
        // Arrange
        var dispatcher = new FakeDispatcher { Resolution = Ready("lyre.test.save") };
        var handler = CreateHandler(dispatcher, windowActive: false, focused: null, isImeComposing: true);

        // Act
        bool handled = handler.TryHandle(Key.S, KeyModifiers.Control);

        // Assert
        handled.Should().BeTrue();
        dispatcher.Resolved.Should().Equal((
            new KeyCombination(KeyCode.S, ModifierKeys.Control),
            new KeybindingInputContext(false, KeybindingScope.Global, true)));
    }

    [Fact(DisplayName = "5.Resolve 抛出异常时隔离异常、不消费事件且后续按键仍可处理")]
    public void Test005()
    {
        // Arrange
        var dispatcher = new FakeDispatcher();
        dispatcher.ResolveHandler = (_, _) => throw new InvalidOperationException("resolve failed");
        var handler = CreateHandler(dispatcher, windowActive: true, focused: null, isImeComposing: false);

        // Act
        bool firstHandled = handler.TryHandle(Key.F1, KeyModifiers.None);
        dispatcher.ResolveHandler = (_, _) => Ready("lyre.test.about");
        bool secondHandled = handler.TryHandle(Key.F1, KeyModifiers.None);

        // Assert
        firstHandled.Should().BeFalse();
        secondHandled.Should().BeTrue();
        dispatcher.Resolved.Should().HaveCount(2);
        dispatcher.Executed.Should().HaveCount(1);
    }

    [Fact(DisplayName = "6.ExecuteAsync 抛出异常时隔离异常且不把失败抛给按键调用方")]
    public void Test006()
    {
        // Arrange
        var dispatcher = new FakeDispatcher { Resolution = Ready("lyre.test.about") };
        dispatcher.ExecuteHandler = (_, _) => throw new InvalidOperationException("execute failed");
        var handler = CreateHandler(dispatcher, windowActive: true, focused: null, isImeComposing: false);

        // Act
        Action handle = () => handler.TryHandle(Key.F1, KeyModifiers.None);

        // Assert
        handle.Should().NotThrow();
        dispatcher.Executed.Should().HaveCount(1);
    }

    [Fact(DisplayName = "7.Stop 后不再调用 Resolve 与 ExecuteAsync，重复停止幂等")]
    public void Test007()
    {
        // Arrange
        var dispatcher = new FakeDispatcher { Resolution = Ready("lyre.test.about") };
        var handler = CreateHandler(dispatcher, windowActive: true, focused: null, isImeComposing: false);

        // Act
        handler.Stop();
        handler.Stop();
        bool handled = handler.TryHandle(Key.F1, KeyModifiers.None);

        // Assert
        handler.IsStopped.Should().BeTrue();
        handled.Should().BeFalse();
        dispatcher.Resolved.Should().BeEmpty();
        dispatcher.Executed.Should().BeEmpty();
    }

    [Fact(DisplayName = "8.未提供 IME 读取委托时输入上下文按未组合构造")]
    public void Test008()
    {
        // Arrange
        var dispatcher = new FakeDispatcher { Resolution = Ready("lyre.test.about") };
        var handler = new ShellKeyboardShortcutHandler(
            dispatcher,
            isWindowActive: () => true,
            getFocusedElement: () => null,
            isImeComposing: null,
            NullLogger.Instance);

        // Act
        handler.TryHandle(Key.F1, KeyModifiers.None).Should().BeTrue();

        // Assert
        dispatcher.Resolved.Select(pair => pair.Context.IsImeComposing)
            .Should().Equal(false);
    }

    private static ShellKeyboardShortcutHandler CreateHandler(
        FakeDispatcher dispatcher,
        bool windowActive,
        IInputElement? focused,
        bool isImeComposing) =>
        new(
            dispatcher,
            () => windowActive,
            () => focused,
            () => isImeComposing,
            NullLogger.Instance);

    private static KeybindingResolution Ready(string commandId) =>
        new(true, KeybindingResolutionStatus.Ready, commandId, KeybindingScope.Global, null);

    private sealed class FakeDispatcher : IKeyboardShortcutDispatcher
    {
        private readonly TaskCompletionSource<KeybindingDispatchResult> _completion =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        public KeybindingResolution Resolution { get; set; }

        public Func<KeyCombination, KeybindingInputContext, KeybindingResolution>? ResolveHandler { get; set; }

        public Func<KeybindingResolution, CancellationToken, Task<KeybindingDispatchResult>>? ExecuteHandler { get; set; }

        public List<(KeyCombination Shortcut, KeybindingInputContext Context)> Resolved { get; } = [];

        public List<KeybindingResolution> Executed { get; } = [];

        public bool Completed => _completion.Task.IsCompleted;

        public Task<KeybindingDispatchResult> Completion => _completion.Task;

        public void Complete(KeybindingDispatchResult result) => _completion.SetResult(result);

        public KeybindingResolution Resolve(KeyCombination shortcut, KeybindingInputContext context)
        {
            Resolved.Add((shortcut, context));
            return ResolveHandler?.Invoke(shortcut, context) ?? Resolution;
        }

        public Task<KeybindingDispatchResult> ExecuteAsync(
            KeybindingResolution resolution,
            CancellationToken cancellationToken = default)
        {
            Executed.Add(resolution);
            if (ExecuteHandler is not null)
                return ExecuteHandler(resolution, cancellationToken);

            return _completion.Task;
        }
    }
}
