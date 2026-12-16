using FluentAssertions;
using ImageLyre.Contracts.ActionConditions;
using ImageLyre.Contracts.Commands;
using Xunit;

namespace ImageLyre.Module.Commands.Tests;

/// <summary>守住事件语法、条件过滤、合并与 Resync、并发 diff 一致、分发中嵌套与订阅边界。</summary>
public sealed class CommandRegistryEventTests
{
    #region 事件语法与条件变化

    [Fact(DisplayName = "1.注册可用命令依次发 Registered 与 AvailabilityChanged")]
    public async Task Test001()
    {
        // Arrange
        using var harness = new RegistryHarness();
        var recorder = new CommandEventRecorder();
        using IDisposable subscription = harness.Registry.AvailableCommandsChanged.Subscribe(recorder);

        // Act
        IDisposable handle = harness.Registry.RegisterCommand(TestCommands.Create());
        IReadOnlyList<CommandRegistryChange> events = await recorder.NextEventsAsync(2);

        // Assert
        events.Should().Equal(
            new CommandRegistryChange(CommandChangeKind.Registered, "lyre.test.alpha"),
            new CommandRegistryChange(CommandChangeKind.AvailabilityChanged, null));
        handle.Dispose();
    }

    [Fact(DisplayName = "2.注册不可用命令只发 Registered，不发 AvailabilityChanged")]
    public async Task Test002()
    {
        // Arrange
        using var harness = new RegistryHarness();
        var recorder = new CommandEventRecorder();
        using IDisposable subscription = harness.Registry.AvailableCommandsChanged.Subscribe(recorder);
        IDisposable baseline = harness.Registry.RegisterCommand(
            TestCommands.Create(commandId: "lyre.test.baseline"));
        await recorder.NextEventsAsync(2);
        IDisposable unavailable = harness.Registry.RegisterCommand(
            TestCommands.Create(commandId: "lyre.test.unavailable", canExecute: _ => false));
        await recorder.NextAsync();

        // Act
        IDisposable marker = harness.Registry.RegisterCommand(
            TestCommands.Create(commandId: "lyre.test.marker", canExecute: _ => false));
        CommandRegistryChange next = await recorder.NextAsync();

        // Assert
        next.Should().Be(new CommandRegistryChange(CommandChangeKind.Registered, "lyre.test.marker"));
        recorder.Received.Should().Equal(
            new CommandRegistryChange(CommandChangeKind.Registered, "lyre.test.baseline"),
            new CommandRegistryChange(CommandChangeKind.AvailabilityChanged, null),
            new CommandRegistryChange(CommandChangeKind.Registered, "lyre.test.unavailable"),
            new CommandRegistryChange(CommandChangeKind.Registered, "lyre.test.marker"));
        baseline.Dispose();
        unavailable.Dispose();
        marker.Dispose();
    }

    [Fact(DisplayName = "3.注销可用命令依次发 Unregistered 与 AvailabilityChanged")]
    public async Task Test003()
    {
        // Arrange
        using var harness = new RegistryHarness();
        var recorder = new CommandEventRecorder();
        using IDisposable subscription = harness.Registry.AvailableCommandsChanged.Subscribe(recorder);
        IDisposable handle = harness.Registry.RegisterCommand(TestCommands.Create());
        await recorder.NextEventsAsync(2);

        // Act
        handle.Dispose();
        IReadOnlyList<CommandRegistryChange> events = await recorder.NextEventsAsync(2);

        // Assert
        events.Should().Equal(
            new CommandRegistryChange(CommandChangeKind.Unregistered, "lyre.test.alpha"),
            new CommandRegistryChange(CommandChangeKind.AvailabilityChanged, null));
    }

    [Fact(DisplayName = "4.注销不可用命令只发 Unregistered，重复注销不发事件")]
    public async Task Test004()
    {
        // Arrange
        using var harness = new RegistryHarness();
        var recorder = new CommandEventRecorder();
        using IDisposable subscription = harness.Registry.AvailableCommandsChanged.Subscribe(recorder);
        IDisposable handle = harness.Registry.RegisterCommand(
            TestCommands.Create(commandId: "lyre.test.unavailable", canExecute: _ => false));
        await recorder.NextAsync();
        handle.Dispose();
        await recorder.NextAsync();

        // Act
        harness.Registry.UnregisterCommand("lyre.test.unavailable");
        IDisposable marker = harness.Registry.RegisterCommand(
            TestCommands.Create(commandId: "lyre.test.marker", canExecute: _ => false));
        IReadOnlyList<CommandRegistryChange> events = await recorder.NextEventsAsync(1);

        // Assert
        recorder.Received.Should().Equal(
            new CommandRegistryChange(CommandChangeKind.Registered, "lyre.test.unavailable"),
            new CommandRegistryChange(CommandChangeKind.Unregistered, "lyre.test.unavailable"),
            new CommandRegistryChange(CommandChangeKind.Registered, "lyre.test.marker"));
        events.Should().Equal(
            new CommandRegistryChange(CommandChangeKind.Registered, "lyre.test.marker"));
        marker.Dispose();
    }

    [Fact(DisplayName = "5.条件变化只发 AvailabilityChanged，不补发 Registered 或 Unregistered")]
    public async Task Test005()
    {
        // Arrange
        using var harness = new RegistryHarness();
        var recorder = new CommandEventRecorder();
        using IDisposable subscription = harness.Registry.AvailableCommandsChanged.Subscribe(recorder);
        IDisposable handle = harness.Registry.RegisterCommand(
            TestCommands.Create(commandId: "lyre.test.when", when: "plugin.ready"));
        await recorder.NextAsync();
        harness.Conditions.SetActionCondition("plugin.ready", true);

        // Act
        harness.Registry.OnConditionChanged(
            new ActionConditionChanged("plugin.ready", true, ActionConditionChangeKind.Set));
        CommandRegistryChange change = await recorder.NextAsync();

        // Assert
        change.Should().Be(new CommandRegistryChange(CommandChangeKind.AvailabilityChanged, null));
        recorder.Received.Should().Equal(
            new CommandRegistryChange(CommandChangeKind.Registered, "lyre.test.when"),
            new CommandRegistryChange(CommandChangeKind.AvailabilityChanged, null));
        harness.Registry.CanExecute("lyre.test.when").Should().BeTrue();
        handle.Dispose();
    }

    [Fact(DisplayName = "6.条件变化未改变可用集合时不发事件")]
    public async Task Test006()
    {
        // Arrange
        using var harness = new RegistryHarness();
        var recorder = new CommandEventRecorder();
        using IDisposable subscription = harness.Registry.AvailableCommandsChanged.Subscribe(recorder);
        IDisposable handle = harness.Registry.RegisterCommand(
            TestCommands.Create(commandId: "lyre.test.when", when: "plugin.ready"));
        await recorder.NextAsync();
        harness.Conditions.SetActionCondition("plugin.other", true);
        harness.Registry.OnConditionChanged(
            new ActionConditionChanged("plugin.other", true, ActionConditionChangeKind.Set));
        harness.Conditions.SetActionCondition("plugin.ready", true);
        harness.Registry.OnConditionChanged(
            new ActionConditionChanged("plugin.ready", true, ActionConditionChangeKind.Set));
        CommandRegistryChange first = await recorder.NextAsync();

        // Act
        harness.Registry.OnConditionChanged(
            new ActionConditionChanged("plugin.ready", true, ActionConditionChangeKind.Set));
        IDisposable marker = harness.Registry.RegisterCommand(
            TestCommands.Create(commandId: "lyre.test.marker", canExecute: _ => false));
        CommandRegistryChange second = await recorder.NextAsync();

        // Assert
        first.Should().Be(new CommandRegistryChange(CommandChangeKind.AvailabilityChanged, null));
        second.Should().Be(new CommandRegistryChange(CommandChangeKind.Registered, "lyre.test.marker"));
        recorder.Received.Should().Equal(
            new CommandRegistryChange(CommandChangeKind.Registered, "lyre.test.when"),
            new CommandRegistryChange(CommandChangeKind.AvailabilityChanged, null),
            new CommandRegistryChange(CommandChangeKind.Registered, "lyre.test.marker"));
        marker.Dispose();
        handle.Dispose();
    }

    [Fact(DisplayName = "7.条件变化只重算引用键命中的命令，未命中的命令不调用谓词")]
    public async Task Test007()
    {
        // Arrange
        using var harness = new RegistryHarness();
        var recorder = new CommandEventRecorder();
        using IDisposable subscription = harness.Registry.AvailableCommandsChanged.Subscribe(recorder);
        int referencedCalls = 0;
        int unrelatedCalls = 0;
        IDisposable referenced = harness.Registry.RegisterCommand(
            TestCommands.Create(
                commandId: "lyre.test.referenced",
                when: "plugin.a",
                canExecute: _ =>
                {
                    Interlocked.Increment(ref referencedCalls);
                    return false;
                }));
        IDisposable unrelated = harness.Registry.RegisterCommand(
            TestCommands.Create(
                commandId: "lyre.test.unrelated",
                canExecute: _ =>
                {
                    Interlocked.Increment(ref unrelatedCalls);
                    return false;
                }));
        await recorder.NextEventsAsync(2);
        IDisposable barrier = harness.Registry.RegisterCommand(
            TestCommands.Create(commandId: "lyre.test.barrier", canExecute: _ => false));
        await recorder.NextAsync();
        referencedCalls = 0;
        unrelatedCalls = 0;
        harness.Conditions.SetActionCondition("plugin.a", true);

        // Act
        harness.Registry.OnConditionChanged(
            new ActionConditionChanged("plugin.a", true, ActionConditionChangeKind.Set));
        IDisposable marker = harness.Registry.RegisterCommand(
            TestCommands.Create(commandId: "lyre.test.marker", canExecute: _ => false));
        await recorder.NextAsync();

        // Assert
        referencedCalls.Should().Be(1);
        unrelatedCalls.Should().Be(0);
        referenced.Dispose();
        unrelated.Dispose();
        barrier.Dispose();
        marker.Dispose();
    }

    [Fact(DisplayName = "8.Resync 全量重算所有命令并补发可用集合变化")]
    public async Task Test008()
    {
        // Arrange
        using var harness = new RegistryHarness();
        var recorder = new CommandEventRecorder();
        int otherCalls = 0;
        using IDisposable subscription = harness.Registry.AvailableCommandsChanged.Subscribe(recorder);
        int whenCalls = 0;
        IDisposable whenHandle = harness.Registry.RegisterCommand(
            TestCommands.Create(
                commandId: "lyre.test.when",
                when: "plugin.a",
                canExecute: _ =>
                {
                    Interlocked.Increment(ref whenCalls);
                    return true;
                }));
        IDisposable otherHandle = harness.Registry.RegisterCommand(
            TestCommands.Create(
                commandId: "lyre.test.other",
                canExecute: _ =>
                {
                    Interlocked.Increment(ref otherCalls);
                    return false;
                }));
        await recorder.NextEventsAsync(2);
        IDisposable barrier = harness.Registry.RegisterCommand(
            TestCommands.Create(commandId: "lyre.test.barrier", canExecute: _ => false));
        await recorder.NextAsync();
        whenCalls = 0;
        otherCalls = 0;
        harness.Conditions.SetActionCondition("plugin.a", true);

        // Act
        harness.Registry.OnConditionChanged(
            new ActionConditionChanged(string.Empty, false, ActionConditionChangeKind.Resync));
        CommandRegistryChange availability = await recorder.NextAsync();
        IDisposable marker = harness.Registry.RegisterCommand(
            TestCommands.Create(commandId: "lyre.test.marker", canExecute: _ => false));
        await recorder.NextAsync();

        // Assert
        availability.Should().Be(new CommandRegistryChange(CommandChangeKind.AvailabilityChanged, null));
        whenCalls.Should().Be(1);
        otherCalls.Should().Be(1);
        harness.Registry.CanExecute("lyre.test.when").Should().BeTrue();
        whenHandle.Dispose();
        otherHandle.Dispose();
        barrier.Dispose();
        marker.Dispose();
    }

    [Fact(DisplayName = "9.阻塞分发期间多次条件变化合并为一次 AvailabilityChanged")]
    public async Task Test009()
    {
        // Arrange
        using var harness = new RegistryHarness();
        var recorder = new CommandEventRecorder();
        var gateEntered = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var gateRelease = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var blocker = new CommandDelegateObserver(
            change =>
            {
                if (change.Kind == CommandChangeKind.Registered && change.CommandId == "lyre.test.gate")
                {
                    gateEntered.TrySetResult(true);
                    gateRelease.Task.GetAwaiter().GetResult();
                }
            });
        using IDisposable blockerSubscription = harness.Registry.AvailableCommandsChanged.Subscribe(blocker);
        using IDisposable recorderSubscription = harness.Registry.AvailableCommandsChanged.Subscribe(recorder);
        IDisposable whenHandle = harness.Registry.RegisterCommand(
            TestCommands.Create(commandId: "lyre.test.when", when: "plugin.x"));
        await recorder.NextAsync();
        IDisposable gate = harness.Registry.RegisterCommand(
            TestCommands.Create(commandId: "lyre.test.gate", canExecute: _ => false));
        await gateEntered.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        harness.Conditions.SetActionCondition("plugin.x", true);
        harness.Registry.OnConditionChanged(
            new ActionConditionChanged("plugin.x", true, ActionConditionChangeKind.Set));
        harness.Conditions.SetActionCondition("plugin.x", false);
        harness.Registry.OnConditionChanged(
            new ActionConditionChanged("plugin.x", false, ActionConditionChangeKind.Set));
        harness.Conditions.SetActionCondition("plugin.x", true);
        harness.Registry.OnConditionChanged(
            new ActionConditionChanged("plugin.x", true, ActionConditionChangeKind.Set));

        // Act
        gateRelease.TrySetResult(true);
        CommandRegistryChange gateEvent = await recorder.NextAsync();
        CommandRegistryChange availability = await recorder.NextAsync();
        IDisposable marker = harness.Registry.RegisterCommand(
            TestCommands.Create(commandId: "lyre.test.marker", canExecute: _ => false));
        CommandRegistryChange markerEvent = await recorder.NextAsync();

        // Assert
        gateEvent.Should().Be(new CommandRegistryChange(CommandChangeKind.Registered, "lyre.test.gate"));
        availability.Should().Be(new CommandRegistryChange(CommandChangeKind.AvailabilityChanged, null));
        markerEvent.Should().Be(new CommandRegistryChange(CommandChangeKind.Registered, "lyre.test.marker"));
        recorder.Received.Should().Equal(
            new CommandRegistryChange(CommandChangeKind.Registered, "lyre.test.when"),
            new CommandRegistryChange(CommandChangeKind.Registered, "lyre.test.gate"),
            new CommandRegistryChange(CommandChangeKind.AvailabilityChanged, null),
            new CommandRegistryChange(CommandChangeKind.Registered, "lyre.test.marker"));
        whenHandle.Dispose();
        gate.Dispose();
        marker.Dispose();
    }

    [Fact(DisplayName = "10.注册与注销事件各自保序不合并")]
    public async Task Test010()
    {
        // Arrange
        using var harness = new RegistryHarness();
        var recorder = new CommandEventRecorder();
        var gateEntered = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var gateRelease = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var blocker = new CommandDelegateObserver(
            change =>
            {
                if (change.Kind == CommandChangeKind.Registered && change.CommandId == "lyre.test.gate")
                {
                    gateEntered.TrySetResult(true);
                    gateRelease.Task.GetAwaiter().GetResult();
                }
            });
        using IDisposable blockerSubscription = harness.Registry.AvailableCommandsChanged.Subscribe(blocker);
        using IDisposable recorderSubscription = harness.Registry.AvailableCommandsChanged.Subscribe(recorder);
        IDisposable gate = harness.Registry.RegisterCommand(
            TestCommands.Create(commandId: "lyre.test.gate", canExecute: _ => false));
        await gateEntered.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        IDisposable transient = harness.Registry.RegisterCommand(
            TestCommands.Create(commandId: "lyre.test.transient", canExecute: _ => false));
        harness.Registry.UnregisterCommand("lyre.test.transient");

        // Act
        gateRelease.TrySetResult(true);
        IReadOnlyList<CommandRegistryChange> events = await recorder.NextEventsAsync(3);

        // Assert
        events.Should().Equal(
            new CommandRegistryChange(CommandChangeKind.Registered, "lyre.test.gate"),
            new CommandRegistryChange(CommandChangeKind.Registered, "lyre.test.transient"),
            new CommandRegistryChange(CommandChangeKind.Unregistered, "lyre.test.transient"));
        gate.Dispose();
        transient.Dispose();
    }

    #endregion

    #region 并发、嵌套与订阅边界

    [Fact(DisplayName = "11.并发写者完成后可用集合 diff 与最终快照一致且事件无重复无丢失")]
    public async Task Test011()
    {
        // Arrange
        using var harness = new RegistryHarness();
        var recorder = new CommandEventRecorder();
        var snapshots = new List<string[]>();
        var gateEntered = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var gateRelease = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var blocker = new CommandDelegateObserver(
            change =>
            {
                if (change.Kind == CommandChangeKind.Registered && change.CommandId == "lyre.test.gate")
                {
                    gateEntered.TrySetResult(true);
                    gateRelease.Task.GetAwaiter().GetResult();
                }
            });
        var snapshotObserver = new CommandDelegateObserver(
            change =>
            {
                if (change.Kind == CommandChangeKind.AvailabilityChanged)
                {
                    snapshots.Add(harness.Registry.GetAvailableCommands(CommandSurface.All)
                        .Select(descriptor => descriptor.CommandId)
                        .ToArray());
                }
            });
        using IDisposable blockerSubscription = harness.Registry.AvailableCommandsChanged.Subscribe(blocker);
        using IDisposable recorderSubscription = harness.Registry.AvailableCommandsChanged.Subscribe(recorder);
        using IDisposable snapshotSubscription = harness.Registry.AvailableCommandsChanged.Subscribe(snapshotObserver);
        const int workerCount = 8;
        IDisposable gate = harness.Registry.RegisterCommand(
            TestCommands.Create(commandId: "lyre.test.gate", canExecute: _ => false));
        await gateEntered.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        using var barrier = new Barrier(workerCount);
        Task<IDisposable>[] writers = Enumerable.Range(0, workerCount)
            .Select(index => Task.Run(() =>
            {
                barrier.SignalAndWait();
                return harness.Registry.RegisterCommand(
                    TestCommands.Create(commandId: $"lyre.test.worker{index}"));
            }))
            .ToArray();

        // Act
        IDisposable[] handles = await Task.WhenAll(writers)
            .WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        string[] expected = Enumerable.Range(0, workerCount)
            .Select(index => $"lyre.test.worker{index}")
            .OrderBy(id => id, StringComparer.Ordinal)
            .ToArray();
        gateRelease.TrySetResult(true);
        IReadOnlyList<CommandRegistryChange> events = await recorder.NextEventsAsync(workerCount + 2);
        string[] finalAvailable = harness.Registry.GetAvailableCommands(CommandSurface.All)
            .Select(descriptor => descriptor.CommandId)
            .ToArray();

        // Assert
        events[0].Should().Be(new CommandRegistryChange(CommandChangeKind.Registered, "lyre.test.gate"));
        events[1].Should().Be(new CommandRegistryChange(CommandChangeKind.AvailabilityChanged, null));
        events.Skip(2).Select(change => change.CommandId).Should().BeEquivalentTo(expected);
        events.Skip(2).Should().OnlyContain(change => change.Kind == CommandChangeKind.Registered);
        events.Count(change => change.Kind == CommandChangeKind.AvailabilityChanged).Should().Be(1);
        snapshots.Should().ContainSingle();
        snapshots[0].Should().Equal(expected);
        finalAvailable.Should().Equal(expected);
        gate.Dispose();
        foreach (IDisposable handle in handles)
        {
            handle.Dispose();
        }
    }

    [Fact(DisplayName = "12.分发中嵌套注册不阻塞，后续事件按队列顺序送达")]
    public async Task Test012()
    {
        // Arrange
        using var harness = new RegistryHarness();
        var recorder = new CommandEventRecorder();
        using IDisposable recorderSubscription = harness.Registry.AvailableCommandsChanged.Subscribe(recorder);
        IDisposable? nested = null;
        int registered = 0;
        var observer = new CommandDelegateObserver(
            change =>
            {
                if (change.Kind == CommandChangeKind.Registered
                    && change.CommandId == "lyre.test.alpha"
                    && Interlocked.Exchange(ref registered, 1) == 0)
                {
                    nested = harness.Registry.RegisterCommand(
                        TestCommands.Create(commandId: "lyre.test.nested"));
                }
            });
        using IDisposable observerSubscription = harness.Registry.AvailableCommandsChanged.Subscribe(observer);

        // Act
        IDisposable handle = harness.Registry.RegisterCommand(TestCommands.Create());
        IReadOnlyList<CommandRegistryChange> events = await recorder.NextEventsAsync(3);

        // Assert
        events.Should().Equal(
            new CommandRegistryChange(CommandChangeKind.Registered, "lyre.test.alpha"),
            new CommandRegistryChange(CommandChangeKind.AvailabilityChanged, null),
            new CommandRegistryChange(CommandChangeKind.Registered, "lyre.test.nested"));
        handle.Dispose();
        nested?.Dispose();
    }

    [Fact(DisplayName = "13.观察者异常被隔离并记录日志，其他观察者仍收到事件且流不 OnError")]
    public async Task Test013()
    {
        // Arrange
        using var harness = new RegistryHarness();
        var throwing = new CommandDelegateObserver(_ => throw new InvalidOperationException("boom"));
        var recorder = new CommandEventRecorder();
        using IDisposable throwingSubscription = harness.Registry.AvailableCommandsChanged.Subscribe(throwing);
        using IDisposable recorderSubscription = harness.Registry.AvailableCommandsChanged.Subscribe(recorder);

        // Act
        IDisposable handle = harness.Registry.RegisterCommand(TestCommands.Create());
        IReadOnlyList<CommandRegistryChange> events = await recorder.NextEventsAsync(2);

        // Assert
        events.Should().Equal(
            new CommandRegistryChange(CommandChangeKind.Registered, "lyre.test.alpha"),
            new CommandRegistryChange(CommandChangeKind.AvailabilityChanged, null));
        throwing.CallCount.Should().Be(2);
        throwing.ErrorCount.Should().Be(0);
        recorder.ErrorCount.Should().Be(0);
        harness.Logger.Messages.Should().Contain(message => message.Contains("观察者"));
        handle.Dispose();
    }

    [Fact(DisplayName = "14.分发中新增的订阅下一次事件生效，不收到当前事件")]
    public async Task Test014()
    {
        // Arrange
        using var harness = new RegistryHarness();
        CommandEventRecorder? added = null;
        IDisposable? addedSubscription = null;
        var addedSeen = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var first = new CommandDelegateObserver(
            change =>
            {
                if (change.CommandId == "lyre.test.alpha" && added is null)
                {
                    added = new CommandEventRecorder();
                    addedSubscription = harness.Registry.AvailableCommandsChanged.Subscribe(added);
                    addedSeen.TrySetResult(true);
                }
            });
        using IDisposable firstSubscription = harness.Registry.AvailableCommandsChanged.Subscribe(first);
        IDisposable handle = harness.Registry.RegisterCommand(
            TestCommands.Create(commandId: "lyre.test.alpha"));
        await addedSeen.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        // Act
        CommandRegistryChange next = await added!.NextAsync();
        IDisposable second = harness.Registry.RegisterCommand(TestCommands.Create(commandId: "lyre.test.beta"));
        IReadOnlyList<CommandRegistryChange> later = await added.NextEventsAsync(2);

        // Assert
        next.Should().Be(new CommandRegistryChange(CommandChangeKind.AvailabilityChanged, null));
        later.Should().Equal(
            new CommandRegistryChange(CommandChangeKind.Registered, "lyre.test.beta"),
            new CommandRegistryChange(CommandChangeKind.AvailabilityChanged, null));
        handle.Dispose();
        second.Dispose();
        addedSubscription?.Dispose();
    }

    [Fact(DisplayName = "15.分发中退订的订阅后续事件不再送达")]
    public async Task Test015()
    {
        // Arrange
        using var harness = new RegistryHarness();
        var second = new CommandEventRecorder();
        IDisposable secondSubscription = harness.Registry.AvailableCommandsChanged.Subscribe(second);
        var first = new CommandDelegateObserver(
            change =>
            {
                if (change.Kind == CommandChangeKind.Registered && change.CommandId == "lyre.test.alpha")
                {
                    secondSubscription.Dispose();
                }
            });
        using IDisposable firstSubscription = harness.Registry.AvailableCommandsChanged.Subscribe(first);
        var mainRecorder = new CommandEventRecorder();
        using IDisposable mainSubscription = harness.Registry.AvailableCommandsChanged.Subscribe(mainRecorder);
        IDisposable handle = harness.Registry.RegisterCommand(TestCommands.Create());

        // Act
        await mainRecorder.NextEventsAsync(2);
        IDisposable secondHandle = harness.Registry.RegisterCommand(TestCommands.Create(commandId: "lyre.test.beta"));
        await mainRecorder.NextEventsAsync(2);

        // Assert
        second.Received.Should().Contain(
            change => change.Kind == CommandChangeKind.Registered && change.CommandId == "lyre.test.alpha");
        second.Received.Should().NotContain(
            change => change.Kind == CommandChangeKind.Registered && change.CommandId == "lyre.test.beta");
        second.Received.Should().NotContain(
            change => change.Kind == CommandChangeKind.AvailabilityChanged);
        handle.Dispose();
        secondHandle.Dispose();
    }

    [Fact(DisplayName = "16.Start 订阅真实动作条件流，条件变化驱动唯一 AvailabilityChanged")]
    public async Task Test016()
    {
        // Arrange
        using var harness = new RegistryHarness();
        var recorder = new CommandEventRecorder();
        using IDisposable subscription = harness.Registry.AvailableCommandsChanged.Subscribe(recorder);
        IDisposable handle = harness.Registry.RegisterCommand(
            TestCommands.Create(commandId: "lyre.test.when", when: "plugin.ready"));
        await recorder.NextAsync();
        harness.Registry.Start();

        // Act
        harness.Conditions.SetActionCondition("plugin.ready", true);
        CommandRegistryChange change = await recorder.NextAsync();

        // Assert
        change.Should().Be(new CommandRegistryChange(CommandChangeKind.AvailabilityChanged, null));
        harness.Registry.CanExecute("lyre.test.when").Should().BeTrue();
        handle.Dispose();
    }

    [Fact(DisplayName = "17.运行期缺失条件键按 CommandId 加 Key 去重记 LYRE-CMD-004，present false 不记")]
    public void Test017()
    {
        // Arrange
        using var harness = new RegistryHarness();
        IDisposable missing = harness.Registry.RegisterCommand(
            TestCommands.Create(commandId: "lyre.test.missing", when: "plugin.missing"));
        IDisposable negated = harness.Registry.RegisterCommand(
            TestCommands.Create(commandId: "lyre.test.negated", when: "!plugin.missing"));
        harness.Conditions.SetActionCondition("plugin.presentfalse", false);
        IDisposable presentFalse = harness.Registry.RegisterCommand(
            TestCommands.Create(commandId: "lyre.test.presentfalse", when: "plugin.presentfalse"));

        // Act
        bool missingResult = harness.Registry.CanExecute("lyre.test.missing");
        harness.Registry.CanExecute("lyre.test.missing");
        harness.Registry.CanExecute("lyre.test.missing");
        bool negatedResult = harness.Registry.CanExecute("lyre.test.negated");
        bool presentFalseResult = harness.Registry.CanExecute("lyre.test.presentfalse");

        // Assert
        missingResult.Should().BeFalse();
        negatedResult.Should().BeTrue();
        presentFalseResult.Should().BeFalse();
        harness.Logger.Messages.Where(message => message.Contains("LYRE-CMD-004"))
            .Should().HaveCount(2);
        harness.Logger.Messages.Should().Contain(message => message.Contains("lyre.test.missing"));
        harness.Logger.Messages.Should().Contain(message => message.Contains("lyre.test.negated"));
        missing.Dispose();
        negated.Dispose();
        presentFalse.Dispose();
    }

    [Fact(DisplayName = "18.并发注册、注销与条件变化后事件无重复无丢失且可用性 diff 与最终快照一致")]
    public async Task Test018()
    {
        // Arrange
        using var harness = new RegistryHarness();
        var recorder = new CommandEventRecorder();
        var snapshots = new List<string[]>();
        var gateEntered = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var gateRelease = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var blocker = new CommandDelegateObserver(
            change =>
            {
                if (change.Kind == CommandChangeKind.Registered && change.CommandId == "lyre.test.gate")
                {
                    gateEntered.TrySetResult(true);
                    gateRelease.Task.GetAwaiter().GetResult();
                }
            });
        var snapshotObserver = new CommandDelegateObserver(
            change =>
            {
                if (change.Kind == CommandChangeKind.AvailabilityChanged)
                {
                    snapshots.Add(harness.Registry.GetAvailableCommands(CommandSurface.All)
                        .Select(descriptor => descriptor.CommandId)
                        .ToArray());
                }
            });
        using IDisposable blockerSubscription = harness.Registry.AvailableCommandsChanged.Subscribe(blocker);
        using IDisposable recorderSubscription = harness.Registry.AvailableCommandsChanged.Subscribe(recorder);
        using IDisposable snapshotSubscription = harness.Registry.AvailableCommandsChanged.Subscribe(snapshotObserver);
        const int workerCount = 6;
        const int stableCount = 4;
        harness.Conditions.SetActionCondition("plugin.flag", true);
        IDisposable gate = harness.Registry.RegisterCommand(
            TestCommands.Create(commandId: "lyre.test.gate", canExecute: _ => false));
        await gateEntered.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        using var barrier = new Barrier(3);
        Task writeWorkers = Task.Run(
            () =>
            {
                barrier.SignalAndWait();
                for (int i = 0; i < workerCount; i++)
                {
                    _ = harness.Registry.RegisterCommand(
                        TestCommands.Create(commandId: $"lyre.test.worker{i}"));
                }
            },
            TestContext.Current.CancellationToken);
        Task writeStables = Task.Run(
            () =>
            {
                barrier.SignalAndWait();
                for (int i = 0; i < stableCount; i++)
                {
                    IDisposable stable = harness.Registry.RegisterCommand(
                        TestCommands.Create(commandId: $"lyre.test.stable{i}"));
                    if (i % 2 == 1)
                    {
                        stable.Dispose();
                    }
                }
            },
            TestContext.Current.CancellationToken);
        Task writeCondition = Task.Run(
            () =>
            {
                barrier.SignalAndWait();
                harness.Registry.OnConditionChanged(
                    new ActionConditionChanged("plugin.flag", true, ActionConditionChangeKind.Set));
            },
            TestContext.Current.CancellationToken);
        await Task.WhenAll(writeWorkers, writeStables, writeCondition)
            .WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        IDisposable conditional = harness.Registry.RegisterCommand(
            TestCommands.Create(commandId: "lyre.test.conditional", when: "plugin.flag"));
        IDisposable marker = harness.Registry.RegisterCommand(
            TestCommands.Create(commandId: "lyre.test.marker", canExecute: _ => false));
        string[] expected = new[] { "lyre.test.conditional" }
            .Concat(Enumerable.Range(0, workerCount).Select(index => $"lyre.test.worker{index}"))
            .Concat(Enumerable.Range(0, stableCount)
                .Where(index => index % 2 == 0)
                .Select(index => $"lyre.test.stable{index}"))
            .OrderBy(id => id, StringComparer.Ordinal)
            .ToArray();
        string[] expectedRegistered = new[]
            {
                "lyre.test.gate",
                "lyre.test.conditional",
                "lyre.test.marker",
            }
            .Concat(Enumerable.Range(0, workerCount).Select(index => $"lyre.test.worker{index}"))
            .Concat(Enumerable.Range(0, stableCount).Select(index => $"lyre.test.stable{index}"))
            .ToArray();
        string[] expectedUnregistered = Enumerable.Range(0, stableCount)
            .Where(index => index % 2 == 1)
            .Select(index => $"lyre.test.stable{index}")
            .ToArray();

        // Act
        gateRelease.TrySetResult(true);
        CommandRegistryChange? markerRegistered = null;
        while (markerRegistered is null)
        {
            CommandRegistryChange change = await recorder.NextAsync();
            if (change.Kind == CommandChangeKind.Registered && change.CommandId == "lyre.test.marker")
            {
                markerRegistered = change;
            }
        }

        string[] finalAvailable = harness.Registry.GetAvailableCommands(CommandSurface.All)
            .Select(descriptor => descriptor.CommandId)
            .ToArray();

        // Assert
        finalAvailable.Should().Equal(expected);
        snapshots.Should().NotBeEmpty();
        snapshots.Should().OnlyContain(snapshot => snapshot.SequenceEqual(expected));
        var registeredIds = recorder.Received
            .Where(change => change.Kind == CommandChangeKind.Registered)
            .Select(change => change.CommandId)
            .ToArray();
        registeredIds.Should().OnlyHaveUniqueItems();
        registeredIds.Should().BeEquivalentTo(expectedRegistered);
        var unregisteredIds = recorder.Received
            .Where(change => change.Kind == CommandChangeKind.Unregistered)
            .Select(change => change.CommandId)
            .ToArray();
        unregisteredIds.Should().BeEquivalentTo(expectedUnregistered);
        recorder.ErrorCount.Should().Be(0);
        gate.Dispose();
        conditional.Dispose();
        marker.Dispose();
    }

    #endregion
}
