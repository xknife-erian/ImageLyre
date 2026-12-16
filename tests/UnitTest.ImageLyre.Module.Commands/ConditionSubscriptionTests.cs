using FluentAssertions;
using ImageLyre.Contracts.ActionConditions;
using ImageLyre.Module.Commands.Internal;
using Xunit;

namespace ImageLyre.Module.Commands.Tests;

/// <summary>守住动作条件订阅的停止原子门、处理器 in-flight 等待与底层退订。</summary>
public sealed class ConditionSubscriptionTests
{
    [Fact(DisplayName = "1.收到事件调用处理器，Stop 退订底层流且后续事件不再进入处理器")]
    public void Test001()
    {
        // Arrange
        var stream = new ManualConditionStream();
        int calls = 0;
        ActionConditionChanged? seen = null;
        var subscription = new ConditionSubscription(
            stream,
            change =>
            {
                calls++;
                seen = change;
            });
        var change = new ActionConditionChanged("plugin.k", true, ActionConditionChangeKind.Set);

        // Act
        stream.Emit(change);
        subscription.Stop();
        stream.Emit(new ActionConditionChanged("plugin.k", false, ActionConditionChangeKind.Set));

        // Assert
        calls.Should().Be(1);
        seen.Should().Be(change);
        stream.DisposeCount.Should().Be(1);
        stream.SubscriptionCount.Should().Be(0);
    }

    [Fact(DisplayName = "2.Stop 幂等，重复 Stop 不重复释放底层订阅")]
    public void Test002()
    {
        // Arrange
        var stream = new ManualConditionStream();
        var subscription = new ConditionSubscription(stream, _ => { });

        // Act
        subscription.Stop();
        Action secondStop = () => subscription.Stop();

        // Assert
        secondStop.Should().NotThrow();
        stream.DisposeCount.Should().Be(1);
        stream.SubscriptionCount.Should().Be(0);
    }

    [Fact(DisplayName = "3.处理器阻塞时 Stop 立即置停止并退订，但 WhenIdle 等处理器返回后才完成")]
    public async Task Test003()
    {
        // Arrange
        var stream = new ManualConditionStream();
        var entered = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        int calls = 0;
        var subscription = new ConditionSubscription(
            stream,
            _ =>
            {
                Interlocked.Increment(ref calls);
                entered.TrySetResult(true);
                release.Task.GetAwaiter().GetResult();
            });
        var change = new ActionConditionChanged("plugin.k", true, ActionConditionChangeKind.Set);
        Task emit = Task.Run(() => stream.Emit(change), TestContext.Current.CancellationToken);
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        // Act
        subscription.Stop();
        bool idleWhileBlocked = subscription.WhenIdle.IsCompleted;
        subscription.OnNext(new ActionConditionChanged("plugin.k", false, ActionConditionChangeKind.Set));
        int callsWhileBlocked = Volatile.Read(ref calls);
        release.TrySetResult(true);
        await emit.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        await subscription.WhenIdle.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        // Assert
        idleWhileBlocked.Should().BeFalse();
        callsWhileBlocked.Should().Be(1);
        subscription.WhenIdle.IsCompleted.Should().BeTrue();
        stream.DisposeCount.Should().Be(1);
    }

    [Fact(DisplayName = "4.停止前没有处理器在飞时 WhenIdle 立即完成，OnNext 直接丢弃且不访问处理器")]
    public void Test004()
    {
        // Arrange
        var stream = new ManualConditionStream();
        int calls = 0;
        var subscription = new ConditionSubscription(stream, _ => calls++);

        // Act
        subscription.Stop();
        bool idle = subscription.WhenIdle.IsCompleted;
        subscription.OnNext(new ActionConditionChanged("plugin.k", true, ActionConditionChangeKind.Set));

        // Assert
        idle.Should().BeTrue();
        calls.Should().Be(0);
        stream.DisposeCount.Should().Be(1);
    }

    [Fact(DisplayName = "5.处理器抛出异常时 in-flight 仍归零，Stop 后 WhenIdle 完成")]
    public void Test005()
    {
        // Arrange
        var stream = new ManualConditionStream();
        var subscription = new ConditionSubscription(
            stream,
            _ => throw new InvalidOperationException("boom"));

        // Act
        Action emit = () => stream.Emit(
            new ActionConditionChanged("plugin.k", true, ActionConditionChangeKind.Set));
        Action stop = () => subscription.Stop();

        // Assert
        emit.Should().Throw<InvalidOperationException>();
        stop.Should().NotThrow();
        subscription.WhenIdle.IsCompleted.Should().BeTrue();
    }
}
