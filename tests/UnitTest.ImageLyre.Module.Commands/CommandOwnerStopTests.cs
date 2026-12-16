using FluentAssertions;
using ImageLyre.Contracts.Commands;
using Xunit;

namespace ImageLyre.Module.Commands.Tests;

/// <summary>守住命令执行在飞时的 owner 停止预算、注册表不取消在飞命令与资源延迟释放。</summary>
public sealed class CommandOwnerStopTests
{
    [Fact(DisplayName = "1.零预算 owner 停止超时记 LYRE-STOP-001，资源保持到在飞命令完成后释放")]
    public async Task Test001()
    {
        // Arrange
        using var harness = new RegistryHarness();
        var owner = new TestCommandOwner(harness.Registry, harness.Logger);
        var gateEntered = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var gateRelease = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        owner.Register(
            TestCommands.Create(
                executeAsync: async (_, _) =>
                {
                    gateEntered.TrySetResult(true);
                    await gateRelease.Task;
                    return CommandResult.Success("done");
                }));
        Task<CommandResult> inFlight = owner.ExecuteAsync(
            "lyre.test.alpha",
            TestContext.Current.CancellationToken);
        await gateEntered.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        using var deadline = new CancellationTokenSource();
        deadline.Cancel();

        // Act
        bool stopped = await owner.StopAsync(deadline.Token);
        bool releasedWhileInFlight = owner.WhenResourceReleased.IsCompleted;
        Func<Task> executeAfterStop = () => harness.Registry.ExecuteAsync(
            "lyre.test.alpha",
            null,
            TestContext.Current.CancellationToken);
        gateRelease.TrySetResult(true);
        CommandResult result = await inFlight.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        await owner.WhenResourceReleased.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        // Assert
        stopped.Should().BeFalse();
        releasedWhileInFlight.Should().BeFalse();
        harness.Logger.Messages.Should().Contain(message => message.Contains("LYRE-STOP-001"));
        await executeAfterStop.Should().ThrowAsync<InvalidOperationException>();
        result.Should().Be(CommandResult.Success("done"));
        owner.WhenResourceReleased.IsCompleted.Should().BeTrue();
    }

    [Fact(DisplayName = "2.命令执行在飞时注册表停止不等待也不取消本次执行，新调用被拒绝")]
    public async Task Test002()
    {
        // Arrange
        using var harness = new RegistryHarness();
        var gateEntered = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var gateRelease = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        IDisposable handle = harness.Registry.RegisterCommand(
            TestCommands.Create(
                executeAsync: async (_, _) =>
                {
                    gateEntered.TrySetResult(true);
                    await gateRelease.Task;
                    return CommandResult.Success("done");
                }));
        Task<CommandResult> inFlight = harness.Registry.ExecuteAsync(
            "lyre.test.alpha",
            null,
            TestContext.Current.CancellationToken);
        await gateEntered.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        // Act
        bool stopped = await harness.Registry.StopAsync(TestContext.Current.CancellationToken);
        bool completedWhileInFlight = inFlight.IsCompleted;
        Func<Task> secondCall = () => harness.Registry.ExecuteAsync(
            "lyre.test.alpha",
            null,
            TestContext.Current.CancellationToken);
        gateRelease.TrySetResult(true);
        CommandResult result = await inFlight.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        // Assert
        stopped.Should().BeTrue();
        completedWhileInFlight.Should().BeFalse();
        await secondCall.Should().ThrowAsync<InvalidOperationException>();
        result.Should().Be(CommandResult.Success("done"));
        handle.Dispose();
    }
}
