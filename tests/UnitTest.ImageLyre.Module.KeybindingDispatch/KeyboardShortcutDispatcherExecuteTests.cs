using FluentAssertions;
using ImageLyre.Contracts.Commands;
using ImageLyre.Contracts.Keyboard;
using ImageLyre.Shell.Contracts.Keybinding;
using Xunit;

namespace ImageLyre.Module.KeybindingDispatch.Tests;

/// <summary>守住异步执行的结果映射、非 Ready 不执行、取消与停止、竞态异常以及重复按键不合并。</summary>
public sealed class KeyboardShortcutDispatcherExecuteTests
{
    private static KeybindingResolution Ready(string commandId = "lyre.test.alpha")
        => new(
            true,
            KeybindingResolutionStatus.Ready,
            commandId,
            KeybindingScope.Global,
            null);

    [Fact(DisplayName = "1.Ready 成功执行返回 Executed 与命令结果，参数为 null 并传入调用方令牌")]
    public async Task Test001()
    {
        // Arrange
        var harness = new DispatcherHarness();
        CommandResult commandResult = CommandResult.Success("value");
        harness.Commands.ExecuteHandler = (_, _, _) => Task.FromResult(commandResult);
        using var cancellation = new CancellationTokenSource();

        // Act
        KeybindingDispatchResult result = await harness.Dispatcher.ExecuteAsync(Ready(), cancellation.Token);

        // Assert
        result.Status.Should().Be(KeybindingDispatchStatus.Executed);
        result.CommandId.Should().Be("lyre.test.alpha");
        result.Result.Should().BeSameAs(commandResult);
        harness.Commands.ExecuteCalls.Should().ContainSingle().Which.Should().Be(
            new ExecuteCall("lyre.test.alpha", null, cancellation.Token));
        harness.Commands.CanExecuteCalls.Should().BeEmpty();
        harness.Keybindings.FindCalls.Should().BeEmpty();
        harness.Keybindings.Mutations.Should().BeEmpty();
    }

    [Fact(DisplayName = "2.命令返回失败结果仍映射为 Executed，失败分类由 Result 原样承载")]
    public async Task Test002()
    {
        // Arrange
        var harness = new DispatcherHarness();
        CommandResult commandResult = CommandResult.Failed("command failed");
        harness.Commands.ExecuteHandler = (_, _, _) => Task.FromResult(commandResult);

        // Act
        KeybindingDispatchResult result = await harness.Dispatcher.ExecuteAsync(
            Ready(),
            TestContext.Current.CancellationToken);

        // Assert
        result.Status.Should().Be(KeybindingDispatchStatus.Executed);
        result.CommandId.Should().Be("lyre.test.alpha");
        result.Result.Should().BeSameAs(commandResult);
        result.Result!.ErrorMessage.Should().Be("command failed");
    }

    [Theory(DisplayName = "3.非 Ready 解析不执行命令，返回 CommandUnavailable 并沿用解析携带的命令 Id")]
    [InlineData(KeybindingResolutionStatus.NotHandled)]
    [InlineData(KeybindingResolutionStatus.Suppressed)]
    [InlineData(KeybindingResolutionStatus.NoBinding)]
    [InlineData(KeybindingResolutionStatus.Ambiguous)]
    [InlineData(KeybindingResolutionStatus.CommandUnavailable)]
    public async Task Test003(KeybindingResolutionStatus status)
    {
        // Arrange
        var harness = new DispatcherHarness();
        var resolution = new KeybindingResolution(
            false,
            status,
            "lyre.test.alpha",
            KeybindingScope.Global,
            null);

        // Act
        KeybindingDispatchResult result = await harness.Dispatcher.ExecuteAsync(
            resolution,
            TestContext.Current.CancellationToken);

        // Assert
        result.Should().Be(new KeybindingDispatchResult(
            KeybindingDispatchStatus.CommandUnavailable,
            "lyre.test.alpha",
            null));
        harness.Commands.ExecuteCalls.Should().BeEmpty();
        harness.Commands.CanExecuteCalls.Should().BeEmpty();
    }

    [Fact(DisplayName = "4.命令入口抛出非取消异常映射为 ExecutionFailed 且不向调用方抛出")]
    public async Task Test004()
    {
        // Arrange
        var harness = new DispatcherHarness();
        harness.Commands.ExecuteHandler = (_, _, _) => throw new InvalidCastException("unexpected");

        // Act
        KeybindingDispatchResult result = await harness.Dispatcher.ExecuteAsync(
            Ready(),
            TestContext.Current.CancellationToken);

        // Assert
        result.Should().Be(new KeybindingDispatchResult(
            KeybindingDispatchStatus.ExecutionFailed,
            "lyre.test.alpha",
            null));
        harness.Commands.ExecuteCalls.Should().ContainSingle();
    }

    [Fact(DisplayName = "5.命令停止或不可用竞态抛 InvalidOperationException 时映射为 CommandUnavailable")]
    public async Task Test005()
    {
        // Arrange
        var harness = new DispatcherHarness();
        harness.Commands.ExecuteHandler = (_, _, _) =>
            throw new InvalidOperationException("service stopped");

        // Act
        KeybindingDispatchResult result = await harness.Dispatcher.ExecuteAsync(
            Ready(),
            TestContext.Current.CancellationToken);

        // Assert
        result.Should().Be(new KeybindingDispatchResult(
            KeybindingDispatchStatus.CommandUnavailable,
            "lyre.test.alpha",
            null));
    }

    [Fact(DisplayName = "6.命令已注销竞态抛 ArgumentException 时映射为 CommandUnavailable")]
    public async Task Test006()
    {
        // Arrange
        var harness = new DispatcherHarness();
        harness.Commands.ExecuteHandler = (_, _, _) =>
            throw new ArgumentException("command unregistered", "commandId");

        // Act
        KeybindingDispatchResult result = await harness.Dispatcher.ExecuteAsync(
            Ready(),
            TestContext.Current.CancellationToken);

        // Assert
        result.Should().Be(new KeybindingDispatchResult(
            KeybindingDispatchStatus.CommandUnavailable,
            "lyre.test.alpha",
            null));
    }

    [Fact(DisplayName = "7.调用方令牌未取消的命令取消异常不当作 Canceled，映射为 ExecutionFailed")]
    public async Task Test007()
    {
        // Arrange
        var harness = new DispatcherHarness();
        harness.Commands.ExecuteHandler = (_, _, _) =>
            throw new OperationCanceledException("internal cancellation");

        // Act
        KeybindingDispatchResult result = await harness.Dispatcher.ExecuteAsync(
            Ready(),
            TestContext.Current.CancellationToken);

        // Assert
        result.Should().Be(new KeybindingDispatchResult(
            KeybindingDispatchStatus.ExecutionFailed,
            "lyre.test.alpha",
            null));
    }

    [Fact(DisplayName = "8.执行期间调用方令牌取消映射为 Canceled 且不向调用方抛出")]
    public async Task Test008()
    {
        // Arrange
        var harness = new DispatcherHarness();
        using var cancellation = new CancellationTokenSource();
        var started = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var canceled = new TaskCompletionSource<CommandResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        harness.Commands.ExecuteHandler = async (_, _, token) =>
        {
            started.TrySetResult(true);
            using (token.Register(() => canceled.TrySetCanceled(token)))
            {
                return await canceled.Task.ConfigureAwait(false);
            }
        };
        Task<KeybindingDispatchResult> execution = harness.Dispatcher.ExecuteAsync(Ready(), cancellation.Token);
        await started.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        // Act
        cancellation.Cancel();
        KeybindingDispatchResult result = await execution.WaitAsync(
            TimeSpan.FromSeconds(10),
            TestContext.Current.CancellationToken);

        // Assert
        result.Should().Be(new KeybindingDispatchResult(
            KeybindingDispatchStatus.Canceled,
            "lyre.test.alpha",
            null));
        harness.Commands.ExecuteCalls.Should().ContainSingle()
            .Which.CancellationToken.Should().Be(cancellation.Token);
    }

    [Fact(DisplayName = "9.预取消令牌不调用命令入口并返回 Canceled")]
    public async Task Test009()
    {
        // Arrange
        var harness = new DispatcherHarness();
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        // Act
        KeybindingDispatchResult result = await harness.Dispatcher.ExecuteAsync(Ready(), cancellation.Token);

        // Assert
        result.Should().Be(new KeybindingDispatchResult(
            KeybindingDispatchStatus.Canceled,
            "lyre.test.alpha",
            null));
        harness.Commands.ExecuteCalls.Should().BeEmpty();
    }

    [Fact(DisplayName = "10.分发器停止后 Ready 解析也不再执行命令并返回 CommandUnavailable")]
    public async Task Test010()
    {
        // Arrange
        var harness = new DispatcherHarness();
        harness.Dispatcher.Stop();

        // Act
        KeybindingDispatchResult result = await harness.Dispatcher.ExecuteAsync(
            Ready(),
            TestContext.Current.CancellationToken);

        // Assert
        result.Should().Be(new KeybindingDispatchResult(
            KeybindingDispatchStatus.CommandUnavailable,
            "lyre.test.alpha",
            null));
        harness.Commands.ExecuteCalls.Should().BeEmpty();
    }

    [Fact(DisplayName = "11.停止前已开始的命令执行继续到完成并返回 Executed，不因停止被取消")]
    public async Task Test011()
    {
        // Arrange
        var harness = new DispatcherHarness();
        var started = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource<CommandResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        CommandResult commandResult = CommandResult.Success("done");
        harness.Commands.ExecuteHandler = async (_, _, _) =>
        {
            started.TrySetResult(true);
            return await release.Task.ConfigureAwait(false);
        };
        Task<KeybindingDispatchResult> execution = harness.Dispatcher.ExecuteAsync(
            Ready(),
            TestContext.Current.CancellationToken);
        await started.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        // Act
        harness.Dispatcher.Stop();
        bool completedWhileBlocked = execution.IsCompleted;
        release.TrySetResult(commandResult);
        KeybindingDispatchResult result = await execution.WaitAsync(
            TimeSpan.FromSeconds(10),
            TestContext.Current.CancellationToken);

        // Assert
        completedWhileBlocked.Should().BeFalse();
        result.Status.Should().Be(KeybindingDispatchStatus.Executed);
        result.CommandId.Should().Be("lyre.test.alpha");
        result.Result.Should().BeSameAs(commandResult);
    }

    [Fact(DisplayName = "12.重复按键与重复执行都进入命令，不合并、不忽略，也不新增重复标记")]
    public async Task Test012()
    {
        // Arrange
        var harness = new DispatcherHarness();
        harness.Keybindings.AddEffective("lyre.test.alpha", TestKeys.F1);
        harness.Commands.CanExecuteHandler = (_, _) => true;
        KeybindingResolution first = harness.Resolve(TestKeys.F1);
        KeybindingResolution second = harness.Resolve(TestKeys.F1);
        first.Should().Be(second);

        // Act
        CancellationToken token = TestContext.Current.CancellationToken;
        KeybindingDispatchResult firstResult = await harness.Dispatcher.ExecuteAsync(first, token);
        KeybindingDispatchResult secondResult = await harness.Dispatcher.ExecuteAsync(second, token);

        // Assert
        firstResult.Status.Should().Be(KeybindingDispatchStatus.Executed);
        secondResult.Status.Should().Be(KeybindingDispatchStatus.Executed);
        harness.Commands.CanExecuteCalls.Should().HaveCount(2);
        harness.Commands.ExecuteCalls.Should().HaveCount(2);
        harness.Commands.ExecuteCalls.Should().OnlyContain(call =>
            call.CommandId == "lyre.test.alpha"
            && call.Parameter == null
            && call.CancellationToken == token);
        harness.Keybindings.Mutations.Should().BeEmpty();
    }

    [Fact(DisplayName = "13.Resolve 产出的 Ready 解析可交给 ExecuteAsync 成功执行")]
    public async Task Test013()
    {
        // Arrange
        var harness = new DispatcherHarness();
        harness.Keybindings.AddEffective("lyre.test.alpha", TestKeys.F1);
        harness.Commands.CanExecuteHandler = (_, _) => true;
        KeybindingResolution resolution = harness.Resolve(TestKeys.F1);
        resolution.Status.Should().Be(KeybindingResolutionStatus.Ready);

        // Act
        KeybindingDispatchResult result = await harness.Dispatcher.ExecuteAsync(
            resolution,
            TestContext.Current.CancellationToken);

        // Assert
        result.Status.Should().Be(KeybindingDispatchStatus.Executed);
        result.CommandId.Should().Be("lyre.test.alpha");
        result.Result!.IsSuccess.Should().BeTrue();
    }

    [Fact(DisplayName = "14.停止时命令入口的停止异常映射为 CommandUnavailable 而不抛出")]
    public async Task Test014()
    {
        // Arrange
        var harness = new DispatcherHarness();
        harness.Dispatcher.Stop();
        harness.Dispatcher.Stop();

        // Act
        KeybindingDispatchResult result = await harness.Dispatcher.ExecuteAsync(
            Ready(),
            TestContext.Current.CancellationToken);

        // Assert
        result.Should().Be(new KeybindingDispatchResult(
            KeybindingDispatchStatus.CommandUnavailable,
            "lyre.test.alpha",
            null));
        harness.Commands.ExecuteCalls.Should().BeEmpty();
    }

    [Fact(DisplayName = "15.长命令执行期间再次 Resolve 仍同步返回 Ready，任务未完成，释放后异步完成")]
    public async Task Test015()
    {
        // Arrange
        var harness = new DispatcherHarness();
        harness.Keybindings.AddEffective("lyre.test.long", TestKeys.F1);
        harness.Commands.CanExecuteHandler = (_, _) => true;
        var started = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource<CommandResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        harness.Commands.ExecuteHandler = async (_, _, _) =>
        {
            started.TrySetResult(true);
            return await release.Task.ConfigureAwait(false);
        };
        KeybindingResolution ready = harness.Resolve(TestKeys.F1);
        Task<KeybindingDispatchResult> execution = harness.Dispatcher.ExecuteAsync(
            ready,
            TestContext.Current.CancellationToken);
        await started.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        // Act
        KeybindingResolution whileRunning = harness.Resolve(TestKeys.F1);
        bool completedWhileBlocked = execution.IsCompleted;
        release.TrySetResult(CommandResult.Success());
        KeybindingDispatchResult result = await execution.WaitAsync(
            TimeSpan.FromSeconds(10),
            TestContext.Current.CancellationToken);

        // Assert
        whileRunning.Should().Be(ready);
        whileRunning.Status.Should().Be(KeybindingResolutionStatus.Ready);
        completedWhileBlocked.Should().BeFalse();
        result.Status.Should().Be(KeybindingDispatchStatus.Executed);
        result.CommandId.Should().Be("lyre.test.long");
    }
}
