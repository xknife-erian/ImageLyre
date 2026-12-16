using FluentAssertions;
using ImageLyre.Contracts.ActionConditions;
using ImageLyre.Contracts.Commands;
using Xunit;

namespace ImageLyre.Module.Commands.Tests;

/// <summary>守住执行失败表、参数与令牌传递、执行体异常分类、执行中注销与条件变化快照。</summary>
public sealed class CommandRegistryExecutionTests
{
    [Fact(DisplayName = "1.执行成功透传结果并把参数与调用方令牌交给执行体")]
    public async Task Test001()
    {
        // Arrange
        using var harness = new RegistryHarness();
        object parameter = new();
        object? seenParameter = null;
        CancellationToken seenToken = default;
        using var cancellation = new CancellationTokenSource();
        IDisposable handle = harness.Registry.RegisterCommand(
            TestCommands.Create(
                executeAsync: (value, token) =>
                {
                    seenParameter = value;
                    seenToken = token;
                    return Task.FromResult(CommandResult.Success("ok"));
                }));

        // Act
        CommandResult result = await harness.Registry.ExecuteAsync(
            "lyre.test.alpha",
            parameter,
            cancellation.Token);

        // Assert
        result.Should().Be(CommandResult.Success("ok"));
        seenParameter.Should().BeSameAs(parameter);
        seenToken.Should().Be(cancellation.Token);
        handle.Dispose();
    }

    [Fact(DisplayName = "2.服务停止后新执行抛 InvalidOperationException，且停止判断先于参数与 Id 校验")]
    public async Task Test002()
    {
        // Arrange
        using var harness = new RegistryHarness();
        IDisposable handle = harness.Registry.RegisterCommand(TestCommands.Create());
        harness.Registry.Dispose();

        // Act
        Func<Task> nullId = () => harness.Registry.ExecuteAsync(null!);
        Func<Task> existing = () => harness.Registry.ExecuteAsync("lyre.test.alpha");

        // Assert
        await nullId.Should().ThrowAsync<InvalidOperationException>();
        await existing.Should().ThrowAsync<InvalidOperationException>();
        handle.Dispose();
    }

    [Fact(DisplayName = "3.commandId 为 null、空白或未注册时抛 ArgumentException，参数名为 commandId 且不调用执行体")]
    public async Task Test003()
    {
        // Arrange
        using var harness = new RegistryHarness();
        int bodyCalls = 0;

        // Act
        Func<Task> nullId = () => harness.Registry.ExecuteAsync(null!);
        Func<Task> blankId = () => harness.Registry.ExecuteAsync(" ");
        Func<Task> missingId = () => harness.Registry.ExecuteAsync("lyre.test.absent");

        // Assert
        await nullId.Should().ThrowAsync<ArgumentException>().WithParameterName("commandId");
        await blankId.Should().ThrowAsync<ArgumentException>().WithParameterName("commandId");
        await missingId.Should().ThrowAsync<ArgumentException>().WithParameterName("commandId");
        bodyCalls.Should().Be(0);
    }

    [Fact(DisplayName = "4.调用方令牌已取消时重抛 OperationCanceledException 且不进入执行体")]
    public async Task Test004()
    {
        // Arrange
        using var harness = new RegistryHarness();
        int bodyCalls = 0;
        IDisposable handle = harness.Registry.RegisterCommand(
            TestCommands.Create(
                executeAsync: (_, _) =>
                {
                    Interlocked.Increment(ref bodyCalls);
                    return Task.FromResult(CommandResult.Success());
                }));
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        // Act
        Func<Task> act = () => harness.Registry.ExecuteAsync("lyre.test.alpha", null, cancellation.Token);

        // Assert
        await act.Should().ThrowAsync<OperationCanceledException>()
            .Where(exception => exception.CancellationToken == cancellation.Token);
        bodyCalls.Should().Be(0);
        handle.Dispose();
    }

    [Fact(DisplayName = "5.失败分类顺序：Id 校验先于已取消令牌，已取消令牌先于不可执行判断")]
    public async Task Test005()
    {
        // Arrange
        using var harness = new RegistryHarness();
        IDisposable handle = harness.Registry.RegisterCommand(
            TestCommands.Create(canExecute: _ => false));
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        // Act
        Func<Task> missingWithCanceledToken = () =>
            harness.Registry.ExecuteAsync("lyre.test.absent", null, cancellation.Token);
        Func<Task> unavailableWithCanceledToken = () =>
            harness.Registry.ExecuteAsync("lyre.test.alpha", null, cancellation.Token);

        // Assert
        await missingWithCanceledToken.Should().ThrowAsync<ArgumentException>()
            .WithParameterName("commandId");
        await unavailableWithCanceledToken.Should().ThrowAsync<OperationCanceledException>();
        handle.Dispose();
    }

    [Fact(DisplayName = "6.CanExecute 为 false 时抛 InvalidOperationException 且不进入执行体")]
    public async Task Test006()
    {
        // Arrange
        using var harness = new RegistryHarness();
        int bodyCalls = 0;
        IDisposable handle = harness.Registry.RegisterCommand(
            TestCommands.Create(
                when: "plugin.flag",
                executeAsync: (_, _) =>
                {
                    Interlocked.Increment(ref bodyCalls);
                    return Task.FromResult(CommandResult.Success());
                }));

        // Act
        Func<Task> act = () => harness.Registry.ExecuteAsync("lyre.test.alpha");

        // Assert
        await act.Should().ThrowAsync<InvalidOperationException>();
        bodyCalls.Should().Be(0);
        handle.Dispose();
    }

    [Fact(DisplayName = "7.进入执行体前二次可用性检查为 false 时抛 InvalidOperationException 且不进入执行体")]
    public async Task Test007()
    {
        // Arrange
        using var harness = new RegistryHarness();
        var recorder = new CommandEventRecorder();
        using IDisposable subscription = harness.Registry.AvailableCommandsChanged.Subscribe(recorder);
        int predicateCalls = 0;
        int bodyCalls = 0;
        IDisposable handle = harness.Registry.RegisterCommand(
            TestCommands.Create(
                canExecute: _ =>
                {
                    int call = Interlocked.Increment(ref predicateCalls);
                    return call < 2;
                },
                executeAsync: (_, _) =>
                {
                    Interlocked.Increment(ref bodyCalls);
                    return Task.FromResult(CommandResult.Success());
                }));
        await recorder.NextEventsAsync(2);
        predicateCalls = 0;

        // Act
        Func<Task> act = () => harness.Registry.ExecuteAsync("lyre.test.alpha");

        // Assert
        await act.Should().ThrowAsync<InvalidOperationException>();
        predicateCalls.Should().Be(2);
        bodyCalls.Should().Be(0);
        handle.Dispose();
    }

    [Fact(DisplayName = "8.调用方令牌在执行期间取消引起执行体抛 OperationCanceledException 时重抛")]
    public async Task Test008()
    {
        // Arrange
        using var harness = new RegistryHarness();
        var entered = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var cancellation = new CancellationTokenSource();
        IDisposable handle = harness.Registry.RegisterCommand(
            TestCommands.Create(
                executeAsync: async (_, token) =>
                {
                    entered.TrySetResult(true);
                    await Task.Delay(Timeout.Infinite, token);
                    return CommandResult.Success();
                }));

        // Act
        Task<CommandResult> execution = harness.Registry.ExecuteAsync(
            "lyre.test.alpha",
            null,
            cancellation.Token);
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        cancellation.Cancel();
        Func<Task> act = () => execution;

        // Assert
        await act.Should().ThrowAsync<OperationCanceledException>()
            .Where(exception => exception.CancellationToken == cancellation.Token);
        handle.Dispose();
    }

    [Fact(DisplayName = "9.执行体抛出其他异常时包装为 Failed，异常详情只进日志")]
    public async Task Test009()
    {
        // Arrange
        using var harness = new RegistryHarness();
        IDisposable handle = harness.Registry.RegisterCommand(
            TestCommands.Create(
                executeAsync: (_, _) => throw new InvalidOperationException("内部细节")));

        // Act
        CommandResult result = await harness.Registry.ExecuteAsync(
            "lyre.test.alpha",
            null,
            TestContext.Current.CancellationToken);

        // Assert
        result.Should().Be(CommandResult.Failed("命令执行失败。"));
        result.IsSuccess.Should().BeFalse();
        result.IsCanceled.Should().BeFalse();
        result.IsTimedOut.Should().BeFalse();
        result.ErrorMessage.Should().NotContain("内部细节");
        harness.Logger.Messages.Should().Contain(message => message.Contains("lyre.test.alpha"));
        handle.Dispose();
    }

    [Fact(DisplayName = "10.执行体抛出调用方未取消的 OperationCanceledException 时按 Failed 包装")]
    public async Task Test010()
    {
        // Arrange
        using var harness = new RegistryHarness();
        IDisposable handle = harness.Registry.RegisterCommand(
            TestCommands.Create(
                executeAsync: (_, _) => throw new OperationCanceledException("内部取消")));

        // Act
        CommandResult result = await harness.Registry.ExecuteAsync(
            "lyre.test.alpha",
            null,
            TestContext.Current.CancellationToken);

        // Assert
        result.Should().Be(CommandResult.Failed("命令执行失败。"));
        handle.Dispose();
    }

    [Fact(DisplayName = "11.执行体返回的内部超时与用户取消结果原样透传")]
    public async Task Test011()
    {
        // Arrange
        using var harness = new RegistryHarness();
        CommandResult timedOut = CommandResult.TimedOut("执行超时");
        CommandResult canceled = CommandResult.Canceled("用户取消");
        IDisposable timedOutHandle = harness.Registry.RegisterCommand(
            TestCommands.Create(
                commandId: "lyre.test.timeout",
                executeAsync: (_, _) => Task.FromResult(timedOut)));
        IDisposable canceledHandle = harness.Registry.RegisterCommand(
            TestCommands.Create(
                commandId: "lyre.test.canceled",
                executeAsync: (_, _) => Task.FromResult(canceled)));

        // Act
        CommandResult timeoutResult = await harness.Registry.ExecuteAsync(
            "lyre.test.timeout",
            null,
            TestContext.Current.CancellationToken);
        CommandResult cancelResult = await harness.Registry.ExecuteAsync(
            "lyre.test.canceled",
            null,
            TestContext.Current.CancellationToken);

        // Assert
        timeoutResult.Should().Be(timedOut);
        timeoutResult.IsTimedOut.Should().BeTrue();
        timeoutResult.ErrorMessage.Should().Be("执行超时");
        cancelResult.Should().Be(canceled);
        cancelResult.IsCanceled.Should().BeTrue();
        cancelResult.ErrorMessage.Should().Be("用户取消");
        timedOutHandle.Dispose();
        canceledHandle.Dispose();
    }

    [Fact(DisplayName = "12.执行体开始后注销命令不取消本次执行，执行持有描述符快照直到完成")]
    public async Task Test012()
    {
        // Arrange
        using var harness = new RegistryHarness();
        var entered = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        IDisposable handle = harness.Registry.RegisterCommand(
            TestCommands.Create(
                executeAsync: async (_, _) =>
                {
                    entered.TrySetResult(true);
                    await release.Task;
                    return CommandResult.Success("done");
                }));

        // Act
        Task<CommandResult> execution = harness.Registry.ExecuteAsync(
            "lyre.test.alpha",
            null,
            TestContext.Current.CancellationToken);
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        harness.Registry.UnregisterCommand("lyre.test.alpha");
        bool removed = harness.Registry.GetCommand("lyre.test.alpha") is null;
        release.TrySetResult(true);
        CommandResult result = await execution.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        // Assert
        removed.Should().BeTrue();
        result.Should().Be(CommandResult.Success("done"));
        handle.Dispose();
    }

    [Fact(DisplayName = "13.执行体开始后条件变化使其不可执行也不取消本次执行")]
    public async Task Test013()
    {
        // Arrange
        using var harness = new RegistryHarness();
        harness.Conditions.SetActionCondition("plugin.flag", true);
        var entered = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        IDisposable handle = harness.Registry.RegisterCommand(
            TestCommands.Create(
                when: "plugin.flag",
                executeAsync: async (_, _) =>
                {
                    entered.TrySetResult(true);
                    await release.Task;
                    return CommandResult.Success("done");
                }));

        // Act
        Task<CommandResult> execution = harness.Registry.ExecuteAsync(
            "lyre.test.alpha",
            null,
            TestContext.Current.CancellationToken);
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        harness.Conditions.SetActionCondition("plugin.flag", false);
        harness.Registry.OnConditionChanged(
            new ActionConditionChanged("plugin.flag", false, ActionConditionChangeKind.Set));
        bool availableAfterChange = harness.Registry.CanExecute("lyre.test.alpha");
        release.TrySetResult(true);
        CommandResult result = await execution.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        // Assert
        availableAfterChange.Should().BeFalse();
        result.Should().Be(CommandResult.Success("done"));
        handle.Dispose();
    }

    [Fact(DisplayName = "14.公共无参命令以默认 null 参数执行时执行体收到 null")]
    public async Task Test014()
    {
        // Arrange
        using var harness = new RegistryHarness();
        object? seenParameter = new object();
        IDisposable handle = harness.Registry.RegisterCommand(
            TestCommands.Create(
                executeAsync: (value, _) =>
                {
                    seenParameter = value;
                    return Task.FromResult(CommandResult.Success());
                }));

        // Act
        CommandResult result = await harness.Registry.ExecuteAsync(
            "lyre.test.alpha",
            null,
            TestContext.Current.CancellationToken);

        // Assert
        result.IsSuccess.Should().BeTrue();
        seenParameter.Should().BeNull();
        handle.Dispose();
    }
}
