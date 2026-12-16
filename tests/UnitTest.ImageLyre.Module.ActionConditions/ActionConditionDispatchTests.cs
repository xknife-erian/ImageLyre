using FluentAssertions;
using ImageLyre.Contracts.ActionConditions;
using ImageLyre.Module.ActionConditions.Internal;
using Xunit;

namespace ImageLyre.Module.ActionConditions.Tests;

/// <summary>守住队列合并、有界容量、Resync 基线、观察者隔离、分发中订阅退订与停止等待协议。</summary>
public sealed class ActionConditionDispatchTests
{
    [Fact(DisplayName = "1.同一 key 的连续写入按 key 合并，保留最后一次写入的 Kind 与最终态")]
    public async Task Test001()
    {
        using DefaultActionConditionStateService service = TestService.Create(out _, 16);
        var gateEntered = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var gateRelease = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var gateObserver = new DelegateObserver(
            value =>
            {
                if (value.Key == "gate")
                {
                    gateEntered.TrySetResult(true);
                    gateRelease.Task.GetAwaiter().GetResult();
                }
            });
        var recorder = new EventRecorder();
        using IDisposable gateSubscription = service.ActionConditionChanged.Subscribe(gateObserver);
        using IDisposable recorderSubscription = service.ActionConditionChanged.Subscribe(recorder);
        service.SetActionCondition("gate", true);
        await gateEntered.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        service.SetActionCondition("editor.a", true);
        service.SetActionCondition("editor.a", false);
        service.SetActionCondition("editor.b", false);
        service.SetActionCondition("editor.b", false);
        service.RemoveActionCondition("editor.b");
        service.SetActionCondition("editor.c", true);
        service.RemoveActionCondition("editor.c");
        service.SetActionCondition("editor.d", true);
        service.RemoveActionCondition("editor.d");
        service.SetActionCondition("editor.d", true);

        // Act
        gateRelease.TrySetResult(true);
        IReadOnlyList<ActionConditionChanged> events = await recorder.NextEventsAsync(3);

        // Assert
        events.Should().BeEquivalentTo(
            new[]
            {
                new ActionConditionChanged("gate", true, ActionConditionChangeKind.Set),
                new ActionConditionChanged("editor.a", false, ActionConditionChangeKind.Set),
                new ActionConditionChanged("editor.d", true, ActionConditionChangeKind.Set),
            },
            options => options.WithStrictOrdering());
        service.SetActionCondition("plugin.probe", true);
        ActionConditionChanged probe = await recorder.NextAsync();
        probe.Should().Be(new ActionConditionChanged("plugin.probe", true, ActionConditionChangeKind.Set));
        recorder.Received.Should().HaveCount(4);
    }

    [Fact(DisplayName = "2.队列容量内的不同 key 各自发事件，合并已有 key 不占新容量")]
    public async Task Test002()
    {
        using DefaultActionConditionStateService service = TestService.Create(out _, 2);
        var gateEntered = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var gateRelease = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var gateObserver = new DelegateObserver(
            value =>
            {
                if (value.Key == "gate")
                {
                    gateEntered.TrySetResult(true);
                    gateRelease.Task.GetAwaiter().GetResult();
                }
            });
        var recorder = new EventRecorder();
        using IDisposable gateSubscription = service.ActionConditionChanged.Subscribe(gateObserver);
        using IDisposable recorderSubscription = service.ActionConditionChanged.Subscribe(recorder);
        service.SetActionCondition("gate", true);
        await gateEntered.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        service.SetActionCondition("editor.k1", true);
        service.SetActionCondition("editor.k2", true);
        service.SetActionCondition("editor.k1", false);

        // Act
        gateRelease.TrySetResult(true);
        IReadOnlyList<ActionConditionChanged> events = await recorder.NextEventsAsync(3);

        // Assert
        events.Should().BeEquivalentTo(
            new[]
            {
                new ActionConditionChanged("gate", true, ActionConditionChangeKind.Set),
                new ActionConditionChanged("editor.k2", true, ActionConditionChangeKind.Set),
                new ActionConditionChanged("editor.k1", false, ActionConditionChangeKind.Set),
            },
            options => options.WithStrictOrdering());
        service.SetActionCondition("plugin.probe", true);
        recorder.Received.Should().NotContain(
            value => value.Kind == ActionConditionChangeKind.Resync);
        await recorder.NextAsync();
    }

    [Fact(DisplayName = "3.超过容量触发 Resync，Resync 后新写入仍按事件送达且记录 LYRE-COND-002")]
    public async Task Test003()
    {
        using DefaultActionConditionStateService service = TestService.Create(out RecordingLogger logger, 2);
        var gateEntered = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var gateRelease = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var gateObserver = new DelegateObserver(
            value =>
            {
                if (value.Key == "gate")
                {
                    gateEntered.TrySetResult(true);
                    gateRelease.Task.GetAwaiter().GetResult();
                }
            });
        var recorder = new EventRecorder();
        using IDisposable gateSubscription = service.ActionConditionChanged.Subscribe(gateObserver);
        using IDisposable recorderSubscription = service.ActionConditionChanged.Subscribe(recorder);
        service.SetActionCondition("gate", true);
        await gateEntered.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        service.SetActionCondition("editor.x1", true);
        service.SetActionCondition("editor.x2", true);
        service.SetActionCondition("editor.x3", true);
        service.SetActionCondition("editor.x4", true);

        // Act
        gateRelease.TrySetResult(true);
        IReadOnlyList<ActionConditionChanged> events = await recorder.NextEventsAsync(3);

        // Assert
        events.Should().BeEquivalentTo(
            new[]
            {
                new ActionConditionChanged("gate", true, ActionConditionChangeKind.Set),
                new ActionConditionChanged(string.Empty, false, ActionConditionChangeKind.Resync),
                new ActionConditionChanged("editor.x4", true, ActionConditionChangeKind.Set),
            },
            options => options.WithStrictOrdering());
        logger.Messages.Should().Contain(message => message.Contains("LYRE-COND-002"));
        service.GetActionCondition("editor.x1").Should().BeTrue();
        service.GetActionCondition("editor.x2").Should().BeTrue();
        service.GetActionCondition("editor.x3").Should().BeTrue();
        service.GetActionCondition("editor.x4").Should().BeTrue();
    }

    [Fact(DisplayName = "4.Resync 后基线取溢出版本快照，之后与基线相同的写入不补发、反向写入补发")]
    public async Task Test004()
    {
        using DefaultActionConditionStateService service = TestService.Create(out _, 2);
        var gateEntered = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var gateRelease = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var gateObserver = new DelegateObserver(
            value =>
            {
                if (value.Key == "gate")
                {
                    gateEntered.TrySetResult(true);
                    gateRelease.Task.GetAwaiter().GetResult();
                }
            });
        var recorder = new EventRecorder();
        using IDisposable gateSubscription = service.ActionConditionChanged.Subscribe(gateObserver);
        using IDisposable recorderSubscription = service.ActionConditionChanged.Subscribe(recorder);
        service.SetActionCondition("gate", true);
        await gateEntered.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        service.SetActionCondition("editor.a", true);
        service.SetActionCondition("editor.b", true);
        service.SetActionCondition("editor.c", true);
        gateRelease.TrySetResult(true);
        await recorder.NextEventsAsync(2);

        // Act
        service.SetActionCondition("editor.a", true);
        service.SetActionCondition("editor.b", false);
        service.SetActionCondition("plugin.probe", true);
        IReadOnlyList<ActionConditionChanged> events = await recorder.NextEventsAsync(2);

        // Assert
        events.Should().BeEquivalentTo(
            new[]
            {
                new ActionConditionChanged("editor.b", false, ActionConditionChangeKind.Set),
                new ActionConditionChanged("plugin.probe", true, ActionConditionChangeKind.Set),
            },
            options => options.WithStrictOrdering());
        recorder.Received.Should().NotContain(
            value => value.Key == "editor.a");
    }

    [Fact(DisplayName = "5.Resync 尚未发送时连续溢出合并为一次 Resync，基线推进到最新版本")]
    public async Task Test005()
    {
        using DefaultActionConditionStateService service = TestService.Create(out _, 2);
        var gateEntered = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var gateRelease = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var gateObserver = new DelegateObserver(
            value =>
            {
                if (value.Key == "gate")
                {
                    gateEntered.TrySetResult(true);
                    gateRelease.Task.GetAwaiter().GetResult();
                }
            });
        var recorder = new EventRecorder();
        using IDisposable gateSubscription = service.ActionConditionChanged.Subscribe(gateObserver);
        using IDisposable recorderSubscription = service.ActionConditionChanged.Subscribe(recorder);
        service.SetActionCondition("gate", true);
        await gateEntered.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        service.SetActionCondition("editor.a", true);
        service.SetActionCondition("editor.b", true);
        service.SetActionCondition("editor.c", true);
        service.SetActionCondition("editor.d", true);
        service.SetActionCondition("editor.e", true);
        service.SetActionCondition("editor.f", true);
        service.SetActionCondition("editor.g", true);

        // Act
        gateRelease.TrySetResult(true);
        IReadOnlyList<ActionConditionChanged> events = await recorder.NextEventsAsync(3);

        // Assert
        events.Should().BeEquivalentTo(
            new[]
            {
                new ActionConditionChanged("gate", true, ActionConditionChangeKind.Set),
                new ActionConditionChanged(string.Empty, false, ActionConditionChangeKind.Resync),
                new ActionConditionChanged("editor.g", true, ActionConditionChangeKind.Set),
            },
            options => options.WithStrictOrdering());
        recorder.Received.Count(value => value.Kind == ActionConditionChangeKind.Resync).Should().Be(1);
        service.SetActionCondition("plugin.probe", true);
        ActionConditionChanged probe = await recorder.NextAsync();
        probe.Should().Be(new ActionConditionChanged("plugin.probe", true, ActionConditionChangeKind.Set));
    }

    [Fact(DisplayName = "6.Resync 分发过程中再次溢出排队为下一次 Resync")]
    public async Task Test006()
    {
        using DefaultActionConditionStateService service = TestService.Create(out _, 2);
        var gateEntered = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var gateRelease = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var resyncEntered = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var resyncRelease = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        int gateBlocked = 0;
        int resyncBlocked = 0;
        var blockingObserver = new DelegateObserver(
            value =>
            {
                if (value.Key == "gate" && Interlocked.Exchange(ref gateBlocked, 1) == 0)
                {
                    gateEntered.TrySetResult(true);
                    gateRelease.Task.GetAwaiter().GetResult();
                }

                if (value.Kind == ActionConditionChangeKind.Resync
                    && Interlocked.Exchange(ref resyncBlocked, 1) == 0)
                {
                    resyncEntered.TrySetResult(true);
                    resyncRelease.Task.GetAwaiter().GetResult();
                }
            });
        var recorder = new EventRecorder();
        using IDisposable blockingSubscription = service.ActionConditionChanged.Subscribe(blockingObserver);
        using IDisposable recorderSubscription = service.ActionConditionChanged.Subscribe(recorder);
        service.SetActionCondition("gate", true);
        await gateEntered.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        service.SetActionCondition("editor.a", true);
        service.SetActionCondition("editor.b", true);
        service.SetActionCondition("editor.c", true);
        gateRelease.TrySetResult(true);
        await resyncEntered.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        service.SetActionCondition("editor.d", true);
        service.SetActionCondition("editor.e", true);
        service.SetActionCondition("editor.f", true);
        service.SetActionCondition("editor.g", true);

        // Act
        resyncRelease.TrySetResult(true);
        IReadOnlyList<ActionConditionChanged> events = await recorder.NextEventsAsync(4);

        // Assert
        events.Should().BeEquivalentTo(
            new[]
            {
                new ActionConditionChanged("gate", true, ActionConditionChangeKind.Set),
                new ActionConditionChanged(string.Empty, false, ActionConditionChangeKind.Resync),
                new ActionConditionChanged(string.Empty, false, ActionConditionChangeKind.Resync),
                new ActionConditionChanged("editor.g", true, ActionConditionChangeKind.Set),
            },
            options => options.WithStrictOrdering());
    }

    [Fact(DisplayName = "7.默认队列上限为 1024 个待派发 key，第 1025 个新 key 触发 Resync")]
    public async Task Test007()
    {
        using DefaultActionConditionStateService service = TestService.Create(out _);
        var gateEntered = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var gateRelease = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var gateObserver = new DelegateObserver(
            value =>
            {
                if (value.Key == "gate")
                {
                    gateEntered.TrySetResult(true);
                    gateRelease.Task.GetAwaiter().GetResult();
                }
            });
        var recorder = new EventRecorder();
        using IDisposable gateSubscription = service.ActionConditionChanged.Subscribe(gateObserver);
        using IDisposable recorderSubscription = service.ActionConditionChanged.Subscribe(recorder);
        service.SetActionCondition("gate", true);
        await gateEntered.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        for (int i = 0; i < 1024; i++)
        {
            service.SetActionCondition($"editor.key{i}", true);
        }

        // Act
        service.SetActionCondition("editor.key1024", true);
        service.SetActionCondition("plugin.probe", true);
        gateRelease.TrySetResult(true);
        IReadOnlyList<ActionConditionChanged> events = await recorder.NextEventsAsync(3);

        // Assert
        events.Should().BeEquivalentTo(
            new[]
            {
                new ActionConditionChanged("gate", true, ActionConditionChangeKind.Set),
                new ActionConditionChanged(string.Empty, false, ActionConditionChangeKind.Resync),
                new ActionConditionChanged("plugin.probe", true, ActionConditionChangeKind.Set),
            },
            options => options.WithStrictOrdering());
    }

    [Fact(DisplayName = "8.观察者异常被隔离并记录日志，其他观察者仍收到事件且流不 OnError")]
    public async Task Test008()
    {
        using DefaultActionConditionStateService service = TestService.Create(out RecordingLogger logger);
        var throwing = new DelegateObserver(_ => throw new InvalidOperationException("boom"));
        var recorder = new EventRecorder();
        using IDisposable throwingSubscription = service.ActionConditionChanged.Subscribe(throwing);
        using IDisposable recorderSubscription = service.ActionConditionChanged.Subscribe(recorder);

        // Act
        service.SetActionCondition("editor.a", true);
        ActionConditionChanged first = await recorder.NextAsync();
        service.SetActionCondition("editor.b", true);
        ActionConditionChanged second = await recorder.NextAsync();

        // Assert
        first.Should().Be(new ActionConditionChanged("editor.a", true, ActionConditionChangeKind.Set));
        second.Should().Be(new ActionConditionChanged("editor.b", true, ActionConditionChangeKind.Set));
        throwing.CallCount.Should().Be(2);
        throwing.ErrorCount.Should().Be(0);
        recorder.ErrorCount.Should().Be(0);
        logger.Messages.Should().Contain(message => message.Contains("观察者"));
    }

    [Fact(DisplayName = "9.分发中新增的订阅当前事件不送达，下一次事件生效")]
    public async Task Test009()
    {
        using DefaultActionConditionStateService service = TestService.Create(out _);
        EventRecorder? added = null;
        IDisposable? addedSubscription = null;
        var xSeen = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var first = new DelegateObserver(
            value =>
            {
                if (value.Key == "editor.x" && added is null)
                {
                    added = new EventRecorder();
                    addedSubscription = service.ActionConditionChanged.Subscribe(added);
                    xSeen.TrySetResult(true);
                }
            });
        using IDisposable firstSubscription = service.ActionConditionChanged.Subscribe(first);

        // Act
        service.SetActionCondition("editor.x", true);
        await xSeen.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        service.SetActionCondition("editor.y", true);
        ActionConditionChanged received = await added!.NextAsync();

        // Assert
        received.Should().Be(new ActionConditionChanged("editor.y", true, ActionConditionChangeKind.Set));
        added.Received.Should().Equal(received);
        addedSubscription?.Dispose();
    }

    [Fact(DisplayName = "10.分发中退订的订阅后续事件不再送达")]
    public async Task Test010()
    {
        using DefaultActionConditionStateService service = TestService.Create(out _);
        var second = new EventRecorder();
        IDisposable secondSubscription = service.ActionConditionChanged.Subscribe(second);
        var xSeen = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var ySeen = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var first = new DelegateObserver(
            value =>
            {
                if (value.Key == "editor.x")
                {
                    secondSubscription.Dispose();
                    xSeen.TrySetResult(true);
                }

                if (value.Key == "editor.y")
                {
                    ySeen.TrySetResult(true);
                }
            });
        using IDisposable firstSubscription = service.ActionConditionChanged.Subscribe(first);
        service.SetActionCondition("editor.warm", true);
        await second.NextAsync();

        // Act
        service.SetActionCondition("editor.x", true);
        await xSeen.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        service.SetActionCondition("editor.y", true);
        await ySeen.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        // Assert
        second.Received.Should().Contain(
            value => value.Key == "editor.warm");
        second.Received.Should().NotContain(
            value => value.Key == "editor.y");
    }

    [Fact(DisplayName = "11.同一条流内的回调不并发，前一个阻塞时后一个不开始")]
    public async Task Test011()
    {
        using DefaultActionConditionStateService service = TestService.Create(out _);
        var counterGate = new object();
        int active = 0;
        int maxActive = 0;
        int count = 0;
        var firstEntered = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var secondEntered = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var observer = new DelegateObserver(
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
        using IDisposable subscription = service.ActionConditionChanged.Subscribe(observer);
        service.SetActionCondition("editor.a", true);
        await firstEntered.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        service.SetActionCondition("editor.b", true);

        // Act
        int countWhileBlocked = Volatile.Read(ref count);
        release.TrySetResult(true);
        await secondEntered.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        // Assert
        countWhileBlocked.Should().Be(1);
        maxActive.Should().Be(1);
        Volatile.Read(ref count).Should().Be(2);
    }

    [Fact(DisplayName = "12.阻塞回调进行中调用 OnStop，停止等待回调返回，返回后不再开始新回调")]
    public async Task Test012()
    {
        using DefaultActionConditionStateService service = TestService.Create(out _);
        var gateEntered = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var gateRelease = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var blockingObserver = new DelegateObserver(
            _ =>
            {
                gateEntered.TrySetResult(true);
                gateRelease.Task.GetAwaiter().GetResult();
            });
        var recorder = new EventRecorder();
        using IDisposable blockingSubscription = service.ActionConditionChanged.Subscribe(blockingObserver);
        using IDisposable recorderSubscription = service.ActionConditionChanged.Subscribe(recorder);
        service.SetActionCondition("editor.a", true);
        await gateEntered.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        // Act
        Task<bool> stopTask = service.StopAsync(CancellationToken.None);
        bool completedBeforeRelease = stopTask.IsCompleted;
        service.SetActionCondition("editor.b", true);
        gateRelease.TrySetResult(true);
        bool completed = await stopTask.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        // Assert
        completedBeforeRelease.Should().BeFalse();
        completed.Should().BeTrue();
        recorder.Received.Should().BeEquivalentTo(
            new[] { new ActionConditionChanged("editor.a", true, ActionConditionChangeKind.Set) },
            options => options.WithStrictOrdering());
        service.GetActionCondition("editor.b").Should().BeFalse();
    }

    [Fact(DisplayName = "13.停止等待截止时间已到时记录 LYRE-STOP-001、停止调度但不释放阻塞回调资源")]
    public async Task Test013()
    {
        using DefaultActionConditionStateService service = TestService.Create(out RecordingLogger logger);
        var gateEntered = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var gateRelease = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var blockingObserver = new DelegateObserver(
            _ =>
            {
                gateEntered.TrySetResult(true);
                gateRelease.Task.GetAwaiter().GetResult();
            });
        using IDisposable subscription = service.ActionConditionChanged.Subscribe(blockingObserver);
        service.SetActionCondition("editor.a", true);
        await gateEntered.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        using var deadline = new CancellationTokenSource();
        deadline.Cancel();

        // Act
        bool completedWithinDeadline = await service.StopAsync(deadline.Token);
        bool releasedWhileBlocked = service.WhenResourcesReleased.IsCompleted;
        service.SetActionCondition("editor.b", true);
        bool compiledAfterStop = service.TryCompileCondition(
            "editor.a",
            out _,
            out string? error);
        gateRelease.TrySetResult(true);
        await service.WhenResourcesReleased.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        // Assert
        completedWithinDeadline.Should().BeFalse();
        releasedWhileBlocked.Should().BeFalse();
        logger.Messages.Should().Contain(message => message.Contains("LYRE-STOP-001"));
        service.GetActionCondition("editor.b").Should().BeFalse();
        compiledAfterStop.Should().BeFalse();
        error.Should().Be("service stopped");
        service.WhenResourcesReleased.IsCompleted.Should().BeTrue();
    }

    [Fact(DisplayName = "14.Dispose 非阻塞停止服务，阻塞回调结束后才释放资源")]
    public async Task Test014()
    {
        DefaultActionConditionStateService service = TestService.Create(out _);
        var gateEntered = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var gateRelease = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var blockingObserver = new DelegateObserver(
            _ =>
            {
                gateEntered.TrySetResult(true);
                gateRelease.Task.GetAwaiter().GetResult();
            });
        service.ActionConditionChanged.Subscribe(blockingObserver);
        service.SetActionCondition("editor.a", true);
        await gateEntered.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        // Act
        service.Dispose();
        bool releasedWhileBlocked = service.WhenResourcesReleased.IsCompleted;
        service.SetActionCondition("editor.b", true);
        gateRelease.TrySetResult(true);
        await service.WhenResourcesReleased.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        // Assert
        releasedWhileBlocked.Should().BeFalse();
        service.GetActionCondition("editor.b").Should().BeFalse();
        service.WhenResourcesReleased.IsCompleted.Should().BeTrue();
    }

    [Fact(DisplayName = "15.停止门在每次调用观察者前生效，同一批中尚未调用的事件在停止后丢弃")]
    public async Task Test015()
    {
        using DefaultActionConditionStateService service = TestService.Create(out _);
        var gateEntered = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var gateRelease = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var aEntered = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var aRelease = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var blockingObserver = new DelegateObserver(
            value =>
            {
                if (value.Key == "gate")
                {
                    gateEntered.TrySetResult(true);
                    gateRelease.Task.GetAwaiter().GetResult();
                }

                if (value.Key == "editor.a")
                {
                    aEntered.TrySetResult(true);
                    aRelease.Task.GetAwaiter().GetResult();
                }
            });
        var recorder = new EventRecorder();
        using IDisposable blockingSubscription = service.ActionConditionChanged.Subscribe(blockingObserver);
        using IDisposable recorderSubscription = service.ActionConditionChanged.Subscribe(recorder);
        service.SetActionCondition("gate", true);
        await gateEntered.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        service.SetActionCondition("editor.a", true);
        service.SetActionCondition("editor.b", true);
        gateRelease.TrySetResult(true);
        await aEntered.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        // Act
        Task<bool> stopTask = service.StopAsync(CancellationToken.None);
        aRelease.TrySetResult(true);
        bool completed = await stopTask.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        // Assert
        completed.Should().BeTrue();
        recorder.Received.Should().BeEquivalentTo(
            new[]
            {
                new ActionConditionChanged("gate", true, ActionConditionChangeKind.Set),
                new ActionConditionChanged("editor.a", true, ActionConditionChangeKind.Set),
            },
            options => options.WithStrictOrdering());
        service.GetActionCondition("editor.b").Should().BeTrue();
    }
}
