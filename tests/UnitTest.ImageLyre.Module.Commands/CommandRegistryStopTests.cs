using FluentAssertions;
using ImageLyre.Contracts.ActionConditions;
using ImageLyre.Contracts.Commands;
using ImageLyre.Module.Commands.Internal;
using Xunit;

namespace ImageLyre.Module.Commands.Tests;

/// <summary>守住停止原子门、共享截止时间、停止优先于参数校验、延迟释放与订阅退订。</summary>
public sealed class CommandRegistryStopTests
{
    [Fact(DisplayName = "1.阻塞观察者进行中停止：等待回调返回，返回后不开始新回调并丢弃未派发事件")]
    public async Task Test001()
    {
        // Arrange
        using var harness = new RegistryHarness();
        var recorder = new CommandEventRecorder();
        using IDisposable recorderSubscription = harness.Registry.AvailableCommandsChanged.Subscribe(recorder);
        var gateEntered = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var gateRelease = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var blocker = new CommandDelegateObserver(
            change =>
            {
                if (change.Kind == CommandChangeKind.Registered && change.CommandId == "lyre.test.alpha")
                {
                    gateEntered.TrySetResult(true);
                    gateRelease.Task.GetAwaiter().GetResult();
                }
            });
        using IDisposable blockerSubscription = harness.Registry.AvailableCommandsChanged.Subscribe(blocker);
        IDisposable handle = harness.Registry.RegisterCommand(TestCommands.Create());
        await gateEntered.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        IDisposable queued = harness.Registry.RegisterCommand(
            TestCommands.Create(commandId: "lyre.test.queued"));

        // Act
        Task<bool> stopTask = harness.Registry.StopAsync(CancellationToken.None);
        bool completedWhileBlocked = stopTask.IsCompleted;
        gateRelease.TrySetResult(true);
        bool completed = await stopTask.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        // Assert
        completedWhileBlocked.Should().BeFalse();
        completed.Should().BeTrue();
        recorder.Received.Should().Equal(
            new CommandRegistryChange(CommandChangeKind.Registered, "lyre.test.alpha"));
        recorder.ErrorCount.Should().Be(0);
        handle.Dispose();
        queued.Dispose();
    }

    [Fact(DisplayName = "2.同一事件已登记未进入的观察者计入 active：停止等待其执行完才返回")]
    public async Task Test002()
    {
        // Arrange
        using var harness = new RegistryHarness();
        var gateEntered = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var gateRelease = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var first = new CommandDelegateObserver(
            _ =>
            {
                gateEntered.TrySetResult(true);
                gateRelease.Task.GetAwaiter().GetResult();
            });
        var second = new CommandEventRecorder();
        using IDisposable firstSubscription = harness.Registry.AvailableCommandsChanged.Subscribe(first);
        using IDisposable secondSubscription = harness.Registry.AvailableCommandsChanged.Subscribe(second);
        IDisposable handle = harness.Registry.RegisterCommand(TestCommands.Create());
        await gateEntered.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        // Act
        Task<bool> stopTask = harness.Registry.StopAsync(CancellationToken.None);
        gateRelease.TrySetResult(true);
        bool completed = await stopTask.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        // Assert
        completed.Should().BeTrue();
        second.Received.Should().Equal(
            new CommandRegistryChange(CommandChangeKind.Registered, "lyre.test.alpha"));
        handle.Dispose();
    }

    [Fact(DisplayName = "3.停止截止时间已到：记 LYRE-STOP-001、停止调度且资源保持到阻塞回调结束后释放")]
    public async Task Test003()
    {
        // Arrange
        using var harness = new RegistryHarness();
        CommandDescriptor descriptor = TestCommands.Create();
        var gateEntered = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var gateRelease = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var blocker = new CommandDelegateObserver(
            _ =>
            {
                gateEntered.TrySetResult(true);
                gateRelease.Task.GetAwaiter().GetResult();
            });
        using IDisposable blockerSubscription = harness.Registry.AvailableCommandsChanged.Subscribe(blocker);
        IDisposable handle = harness.Registry.RegisterCommand(descriptor);
        await gateEntered.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        using var deadline = new CancellationTokenSource();
        deadline.Cancel();

        // Act
        bool completedWithinDeadline = await harness.Registry.StopAsync(deadline.Token);
        bool releasedWhileBlocked = harness.Registry.WhenResourcesReleased.IsCompleted;
        handle.Dispose();
        Action registerAfterStop = () => harness.Registry.RegisterCommand(null!);
        Action unregisterAfterStop = () => harness.Registry.UnregisterCommand(null!);
        Func<Task> executeAfterStop = () => harness.Registry.ExecuteAsync(
            "lyre.test.alpha",
            null,
            TestContext.Current.CancellationToken);
        gateRelease.TrySetResult(true);
        await harness.Registry.WhenResourcesReleased
            .WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        // Assert
        completedWithinDeadline.Should().BeFalse();
        releasedWhileBlocked.Should().BeFalse();
        harness.Logger.Messages.Should().Contain(message => message.Contains("LYRE-STOP-001"));
        registerAfterStop.Should().NotThrow();
        unregisterAfterStop.Should().NotThrow();
        await executeAfterStop.Should().ThrowAsync<InvalidOperationException>();
        harness.Registry.GetCommand("lyre.test.alpha").Should().BeSameAs(descriptor);
        harness.Registry.WhenResourcesReleased.IsCompleted.Should().BeTrue();
    }

    [Fact(DisplayName = "4.停止后 Register、注销与句柄释放先于参数校验安全无操作，查询返回最后快照")]
    public async Task Test004()
    {
        // Arrange
        using var harness = new RegistryHarness();
        CommandDescriptor descriptor = TestCommands.Create();
        IDisposable handle = harness.Registry.RegisterCommand(descriptor);
        bool stopped = await harness.Registry.StopAsync(CancellationToken.None);

        // Act
        Action registerNull = () =>
        {
            IDisposable noop = harness.Registry.RegisterCommand(null!);
            noop.Dispose();
        };
        Action registerInvalid = () =>
        {
            IDisposable noop = harness.Registry.RegisterCommand(
                TestCommands.Create(commandId: "lyre.test.invalid", surfaces: CommandSurface.None));
            noop.Dispose();
        };
        Action unregisterNull = () => harness.Registry.UnregisterCommand(null!);
        Action unregisterBlank = () => harness.Registry.UnregisterCommand(" ");
        handle.Dispose();

        // Assert
        stopped.Should().BeTrue();
        registerNull.Should().NotThrow();
        registerInvalid.Should().NotThrow();
        unregisterNull.Should().NotThrow();
        unregisterBlank.Should().NotThrow();
        harness.Registry.GetCommand("lyre.test.alpha").Should().BeSameAs(descriptor);
        harness.Registry.GetAllCommands(CommandSurface.All).Should().Equal(descriptor);
        harness.Registry.GetAvailableCommands().Should().Equal(descriptor);
        harness.Registry.CanExecute("lyre.test.alpha").Should().BeTrue();
    }

    [Fact(DisplayName = "5.Start 订阅条件流且重复调用幂等，StopAsync 退订底层流且停止后 Start 不再订阅")]
    public async Task Test005()
    {
        // Arrange
        var conditions = new FakeConditionService();
        var logger = new RecordingLogger();
        using var registry = new DefaultCommandRegistry(
            new Lazy<IActionConditionStateService>(() => conditions),
            logger);

        // Act
        registry.Start();
        registry.Start();
        int subscribed = conditions.Stream.SubscriptionCount;
        bool stopped = await registry.StopAsync(CancellationToken.None);
        int disposed = conditions.Stream.DisposeCount;
        registry.Start();

        // Assert
        subscribed.Should().Be(1);
        stopped.Should().BeTrue();
        disposed.Should().Be(1);
        conditions.Stream.SubscriptionCount.Should().Be(0);
    }

    [Fact(DisplayName = "6.同一条流内回调不并发，前一个阻塞时后一个不开始")]
    public async Task Test006()
    {
        // Arrange
        using var harness = new RegistryHarness();
        var counterGate = new object();
        int active = 0;
        int maxActive = 0;
        int count = 0;
        var firstEntered = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var secondEntered = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var observer = new CommandDelegateObserver(
            _ =>
            {
                lock (counterGate)
                {
                    active++;
                    count++;
                    maxActive = Math.Max(maxActive, active);
                }

                int current = Volatile.Read(ref count);
                if (current == 1)
                {
                    firstEntered.TrySetResult(true);
                    release.Task.GetAwaiter().GetResult();
                }
                else if (current == 2)
                {
                    secondEntered.TrySetResult(true);
                }

                lock (counterGate)
                {
                    active--;
                }
            });
        using IDisposable subscription = harness.Registry.AvailableCommandsChanged.Subscribe(observer);
        IDisposable first = harness.Registry.RegisterCommand(
            TestCommands.Create(commandId: "lyre.test.alpha", canExecute: _ => false));
        await firstEntered.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        IDisposable second = harness.Registry.RegisterCommand(
            TestCommands.Create(commandId: "lyre.test.beta", canExecute: _ => false));

        // Act
        int countWhileBlocked = Volatile.Read(ref count);
        release.TrySetResult(true);
        await secondEntered.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        // Assert
        countWhileBlocked.Should().Be(1);
        maxActive.Should().Be(1);
        Volatile.Read(ref count).Should().Be(2);
        first.Dispose();
        second.Dispose();
    }

    [Fact(DisplayName = "7.Dispose 非阻塞停止注册表并在阻塞回调结束后释放资源")]
    public async Task Test007()
    {
        // Arrange
        using var harness = new RegistryHarness();
        var gateEntered = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var gateRelease = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var blocker = new CommandDelegateObserver(
            _ =>
            {
                gateEntered.TrySetResult(true);
                gateRelease.Task.GetAwaiter().GetResult();
            });
        harness.Registry.AvailableCommandsChanged.Subscribe(blocker);
        harness.Registry.RegisterCommand(TestCommands.Create());
        await gateEntered.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        // Act
        harness.Registry.Dispose();
        bool releasedWhileBlocked = harness.Registry.WhenResourcesReleased.IsCompleted;
        gateRelease.TrySetResult(true);
        await harness.Registry.WhenResourcesReleased
            .WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        // Assert
        releasedWhileBlocked.Should().BeFalse();
        harness.Registry.WhenResourcesReleased.IsCompleted.Should().BeTrue();
        Action registerAfterDispose = () => harness.Registry.RegisterCommand(null!);
        registerAfterDispose.Should().NotThrow();
    }

    [Fact(DisplayName = "8.StopAsync 幂等，停止后流不再推送、不 OnError，晚订阅不抛异常")]
    public async Task Test008()
    {
        // Arrange
        using var harness = new RegistryHarness();
        var recorder = new CommandEventRecorder();
        using IDisposable subscription = harness.Registry.AvailableCommandsChanged.Subscribe(recorder);
        IDisposable handle = harness.Registry.RegisterCommand(TestCommands.Create());
        await recorder.NextEventsAsync(2);

        // Act
        bool firstStop = await harness.Registry.StopAsync(CancellationToken.None);
        bool secondStop = await harness.Registry.StopAsync(CancellationToken.None);
        var late = new CommandEventRecorder();
        using IDisposable lateSubscription = harness.Registry.AvailableCommandsChanged.Subscribe(late);
        IDisposable noop = harness.Registry.RegisterCommand(TestCommands.Create(commandId: "lyre.test.late"));
        harness.Registry.OnConditionChanged(
            new ActionConditionChanged("plugin.k", true, ActionConditionChangeKind.Set));

        // Assert
        firstStop.Should().BeTrue();
        secondStop.Should().BeTrue();
        recorder.Received.Should().Equal(
            new CommandRegistryChange(CommandChangeKind.Registered, "lyre.test.alpha"),
            new CommandRegistryChange(CommandChangeKind.AvailabilityChanged, null));
        recorder.ErrorCount.Should().Be(0);
        late.Received.Should().BeEmpty();
        late.ErrorCount.Should().Be(0);
        handle.Dispose();
        noop.Dispose();
    }
}
