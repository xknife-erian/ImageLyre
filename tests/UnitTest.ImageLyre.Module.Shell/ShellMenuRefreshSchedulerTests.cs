using FluentAssertions;
using ImageLyre.Module.Shell.Internal;
using Xunit;

namespace ImageLyre.Module.Shell.Tests;

/// <summary>守住菜单刷新合并、顶层菜单打开时延后、关闭后恢复与停止丢弃待处理请求。</summary>
public sealed class ShellMenuRefreshSchedulerTests
{
    [Fact(DisplayName = "1.连续请求只投递一次，处理一次只刷新一次")]
    public void Test001()
    {
        // Arrange
        var harness = new SchedulerHarness();

        // Act
        harness.Scheduler.Request();
        harness.Scheduler.Request();
        harness.Scheduler.Request();
        int queuedBeforeRun = harness.Queue.Count;
        harness.RunQueued();

        // Assert
        queuedBeforeRun.Should().Be(1);
        harness.RefreshCount.Should().Be(1);
        harness.Scheduler.HasPending.Should().BeFalse();
        harness.Queue.Should().BeEmpty();
    }

    [Fact(DisplayName = "2.菜单打开期间刷新延后，关闭后恢复一次刷新")]
    public void Test002()
    {
        // Arrange
        var harness = new SchedulerHarness { IsMenuOpen = true };

        // Act
        harness.Scheduler.Request();
        harness.RunQueued();
        int queuedWhileOpen = harness.Queue.Count;
        bool pendingWhileOpen = harness.Scheduler.HasPending;
        int refreshWhileOpen = harness.RefreshCount;
        harness.IsMenuOpen = false;
        harness.Scheduler.ResumeIfPending();
        int queuedAfterResume = harness.Queue.Count;
        harness.RunQueued();

        // Assert
        queuedWhileOpen.Should().Be(0);
        pendingWhileOpen.Should().BeTrue();
        queuedAfterResume.Should().Be(1);
        refreshWhileOpen.Should().Be(0);
        harness.Scheduler.HasPending.Should().BeFalse();
        harness.RefreshCount.Should().Be(1);
    }

    [Fact(DisplayName = "3.Stop 丢弃待处理请求与已排队回调，停止后不再投递")]
    public void Test003()
    {
        // Arrange
        var harness = new SchedulerHarness();
        harness.Scheduler.Request();

        // Act
        harness.Scheduler.Stop();
        harness.RunQueued();
        harness.Scheduler.Request();

        // Assert
        harness.RefreshCount.Should().Be(0);
        harness.Queue.Should().BeEmpty();
        harness.Scheduler.HasPending.Should().BeFalse();
    }

    [Fact(DisplayName = "4.没有待处理请求时处理事件不刷新")]
    public void Test004()
    {
        // Arrange
        var harness = new SchedulerHarness();

        // Act
        harness.Scheduler.Process();

        // Assert
        harness.RefreshCount.Should().Be(0);
        harness.Queue.Should().BeEmpty();
    }

    [Fact(DisplayName = "5.刷新过程中收到的新事件再合并为下一次刷新")]
    public void Test005()
    {
        // Arrange
        var harness = new SchedulerHarness();
        harness.OnRefresh = () =>
        {
            if (harness.RefreshCount == 1)
                harness.Scheduler.Request();
        };

        // Act
        harness.Scheduler.Request();
        harness.RunOne();
        int queuedAfterFirstRefresh = harness.Queue.Count;
        harness.RunOne();

        // Assert
        queuedAfterFirstRefresh.Should().Be(1);
        harness.RefreshCount.Should().Be(2);
        harness.Scheduler.HasPending.Should().BeFalse();
    }

    private sealed class SchedulerHarness
    {
        public SchedulerHarness()
        {
            Scheduler = new ShellMenuRefreshScheduler(
                () =>
                {
                    RefreshCount++;
                    OnRefresh?.Invoke();
                },
                action => Queue.Enqueue(action),
                () => IsMenuOpen);
        }

        public Queue<Action> Queue { get; } = new();

        public ShellMenuRefreshScheduler Scheduler { get; }

        public bool IsMenuOpen { get; set; }

        public int RefreshCount { get; private set; }

        public Action? OnRefresh { get; set; }

        public void RunQueued()
        {
            while (Queue.Count > 0)
                Queue.Dequeue()();
        }

        public void RunOne() => Queue.Dequeue()();
    }
}
