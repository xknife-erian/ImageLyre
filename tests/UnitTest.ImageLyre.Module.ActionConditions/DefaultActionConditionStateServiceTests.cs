using FluentAssertions;
using ImageLyre.Contracts.ActionConditions;
using ImageLyre.Module.ActionConditions.Internal;
using Xunit;

namespace ImageLyre.Module.ActionConditions.Tests;

/// <summary>守住条件状态三态、事件种类、热流语义、停止后的查询与编译行为以及参数校验。</summary>
public sealed class DefaultActionConditionStateServiceTests
{
    [Fact(DisplayName = "1.缺失键 Get 返回 false，TryGet 也无法区分出 present")]
    public void Test001()
    {
        using DefaultActionConditionStateService service = TestService.Create(out _);

        // Act
        bool present = service.TryGetActionCondition("editor.missing", out bool value);

        // Assert
        service.GetActionCondition("editor.missing").Should().BeFalse();
        present.Should().BeFalse();
        value.Should().BeFalse();
    }

    [Fact(DisplayName = "2.Set 对缺失键写入 true 产生 Set 事件且查询为 true")]
    public async Task Test002()
    {
        using DefaultActionConditionStateService service = TestService.Create(out _);
        var recorder = new EventRecorder();
        using IDisposable subscription = service.ActionConditionChanged.Subscribe(recorder);

        // Act
        service.SetActionCondition("editor.a", true);
        ActionConditionChanged received = await recorder.NextAsync();

        // Assert
        received.Should().Be(new ActionConditionChanged("editor.a", true, ActionConditionChangeKind.Set));
        service.GetActionCondition("editor.a").Should().BeTrue();
        service.TryGetActionCondition("editor.a", out bool value).Should().BeTrue();
        value.Should().BeTrue();
    }

    [Fact(DisplayName = "3.Set(false) 对缺失键变为 present 产生 Set，Remove 再产生 Removed，重复 Remove 无事件")]
    public async Task Test003()
    {
        using DefaultActionConditionStateService service = TestService.Create(out _);
        var recorder = new EventRecorder();
        using IDisposable subscription = service.ActionConditionChanged.Subscribe(recorder);

        // Act
        service.SetActionCondition("editor.a", false);
        ActionConditionChanged first = await recorder.NextAsync();
        bool presentAfterSet = service.TryGetActionCondition("editor.a", out bool valueAfterSet);
        service.RemoveActionCondition("editor.a");
        ActionConditionChanged second = await recorder.NextAsync();
        bool presentAfterRemove = service.TryGetActionCondition("editor.a", out bool valueAfterRemove);
        service.RemoveActionCondition("editor.a");
        service.SetActionCondition("plugin.probe", true);
        ActionConditionChanged probe = await recorder.NextAsync();

        // Assert
        first.Should().Be(new ActionConditionChanged("editor.a", false, ActionConditionChangeKind.Set));
        presentAfterSet.Should().BeTrue();
        valueAfterSet.Should().BeFalse();
        second.Should().Be(new ActionConditionChanged("editor.a", false, ActionConditionChangeKind.Removed));
        presentAfterRemove.Should().BeFalse();
        valueAfterRemove.Should().BeFalse();
        probe.Should().Be(new ActionConditionChanged("plugin.probe", true, ActionConditionChangeKind.Set));
        recorder.Received.Should().BeEquivalentTo(
            new[] { first, second, probe },
            options => options.WithStrictOrdering());
    }

    [Fact(DisplayName = "4.对 present 键写入相同值不产生事件")]
    public async Task Test004()
    {
        using DefaultActionConditionStateService service = TestService.Create(out _);
        var recorder = new EventRecorder();
        using IDisposable subscription = service.ActionConditionChanged.Subscribe(recorder);

        // Act
        service.SetActionCondition("editor.a", true);
        ActionConditionChanged first = await recorder.NextAsync();
        service.SetActionCondition("editor.a", true);
        service.SetActionCondition("plugin.probe", true);
        ActionConditionChanged probe = await recorder.NextAsync();

        // Assert
        first.Should().Be(new ActionConditionChanged("editor.a", true, ActionConditionChangeKind.Set));
        probe.Should().Be(new ActionConditionChanged("plugin.probe", true, ActionConditionChangeKind.Set));
        recorder.Received.Should().Equal(first, probe);
    }

    [Fact(DisplayName = "5.移除缺失键不产生事件")]
    public async Task Test005()
    {
        using DefaultActionConditionStateService service = TestService.Create(out _);
        var recorder = new EventRecorder();
        using IDisposable subscription = service.ActionConditionChanged.Subscribe(recorder);

        // Act
        service.RemoveActionCondition("editor.missing");
        service.SetActionCondition("plugin.probe", true);
        ActionConditionChanged probe = await recorder.NextAsync();

        // Assert
        probe.Should().Be(new ActionConditionChanged("plugin.probe", true, ActionConditionChangeKind.Set));
        recorder.Received.Should().Equal(probe);
    }

    [Fact(DisplayName = "6.空值或空白键在 Set、Get、TryGet、Remove 上按契约抛异常")]
    public void Test006()
    {
        using DefaultActionConditionStateService service = TestService.Create(out _);

        // Act & Assert
        Action setNull = () => service.SetActionCondition(null!, true);
        Action setBlank = () => service.SetActionCondition(" ", true);
        Action getNull = () => _ = service.GetActionCondition(null!);
        Action getBlank = () => _ = service.GetActionCondition(" ");
        Action tryGetNull = () => _ = service.TryGetActionCondition(null!, out _);
        Action tryGetBlank = () => _ = service.TryGetActionCondition(" ", out _);
        Action removeNull = () => service.RemoveActionCondition(null!);
        Action removeBlank = () => service.RemoveActionCondition(" ");

        setNull.Should().Throw<ArgumentNullException>().WithParameterName("key");
        setBlank.Should().Throw<ArgumentException>().WithParameterName("key");
        getNull.Should().Throw<ArgumentNullException>().WithParameterName("key");
        getBlank.Should().Throw<ArgumentException>().WithParameterName("key");
        tryGetNull.Should().Throw<ArgumentNullException>().WithParameterName("key");
        tryGetBlank.Should().Throw<ArgumentException>().WithParameterName("key");
        removeNull.Should().Throw<ArgumentNullException>().WithParameterName("key");
        removeBlank.Should().Throw<ArgumentException>().WithParameterName("key");
    }

    [Fact(DisplayName = "7.条件流热且无回放，订阅前已分发的事件不再送达新订阅")]
    public async Task Test007()
    {
        using DefaultActionConditionStateService service = TestService.Create(out _);
        var first = new EventRecorder();
        using IDisposable firstSubscription = service.ActionConditionChanged.Subscribe(first);
        service.SetActionCondition("editor.a", true);
        await first.NextAsync();
        var second = new EventRecorder();
        using IDisposable secondSubscription = service.ActionConditionChanged.Subscribe(second);

        // Act
        service.SetActionCondition("editor.b", true);
        ActionConditionChanged received = await second.NextAsync();

        // Assert
        received.Should().Be(new ActionConditionChanged("editor.b", true, ActionConditionChangeKind.Set));
        second.Received.Should().Equal(received);
    }

    [Fact(DisplayName = "8.停止后写入与移除安全无操作，查询返回最后快照")]
    public async Task Test008()
    {
        using DefaultActionConditionStateService service = TestService.Create(out _);
        service.SetActionCondition("editor.a", true);
        bool stopped = await service.StopAsync(CancellationToken.None);

        // Act
        service.SetActionCondition("editor.a", false);
        service.RemoveActionCondition("editor.a");
        service.SetActionCondition("editor.b", true);

        // Assert
        stopped.Should().BeTrue();
        service.GetActionCondition("editor.a").Should().BeTrue();
        service.TryGetActionCondition("editor.a", out bool presentValue).Should().BeTrue();
        presentValue.Should().BeTrue();
        service.GetActionCondition("editor.b").Should().BeFalse();
        service.TryGetActionCondition("editor.b", out bool missingValue).Should().BeFalse();
        missingValue.Should().BeFalse();
    }

    [Fact(DisplayName = "9.停止后已有句柄固定最后快照，新编译与一次性求值返回 false 且 error 为 service stopped")]
    public async Task Test009()
    {
        using DefaultActionConditionStateService service = TestService.Create(out _);
        bool compiledBeforeStop = service.TryCompileCondition(
            "editor.a",
            out IActionConditionExpression? expression,
            out string? compileErrorBeforeStop);
        service.SetActionCondition("editor.a", true);
        bool stopped = await service.StopAsync(CancellationToken.None);

        // Act
        service.SetActionCondition("editor.a", false);
        bool evaluatedAfterStop = expression!.Evaluate();
        bool compiledAfterStop = service.TryCompileCondition(
            "editor.a",
            out IActionConditionExpression? newExpression,
            out string? errorAfterStop);
        bool oneShotAfterStop = service.EvaluateCondition("editor.a");
        bool constantAfterStop = service.EvaluateCondition("true");

        // Assert
        compiledBeforeStop.Should().BeTrue();
        compileErrorBeforeStop.Should().BeNull();
        stopped.Should().BeTrue();
        evaluatedAfterStop.Should().BeTrue();
        compiledAfterStop.Should().BeFalse();
        newExpression.Should().BeNull();
        errorAfterStop.Should().Be("service stopped");
        oneShotAfterStop.Should().BeFalse();
        constantAfterStop.Should().BeFalse();
    }

    [Fact(DisplayName = "10.停止后流不再推送且不调用 OnError，停止后订阅也不收到事件")]
    public async Task Test010()
    {
        using DefaultActionConditionStateService service = TestService.Create(out _);
        var subscribed = new EventRecorder();
        using IDisposable subscription = service.ActionConditionChanged.Subscribe(subscribed);
        bool stopped = await service.StopAsync(CancellationToken.None);
        var late = new EventRecorder();
        using IDisposable lateSubscription = service.ActionConditionChanged.Subscribe(late);

        // Act
        service.SetActionCondition("editor.a", true);

        // Assert
        stopped.Should().BeTrue();
        subscribed.Received.Should().BeEmpty();
        subscribed.ErrorCount.Should().Be(0);
        late.Received.Should().BeEmpty();
        late.ErrorCount.Should().Be(0);
    }

    [Fact(DisplayName = "11.StopAsync 重复调用幂等且都成功")]
    public async Task Test011()
    {
        using DefaultActionConditionStateService service = TestService.Create(out _);

        // Act
        bool first = await service.StopAsync(CancellationToken.None);
        bool second = await service.StopAsync(CancellationToken.None);

        // Assert
        first.Should().BeTrue();
        second.Should().BeTrue();
    }

    [Fact(DisplayName = "12.队列容量不大于零时构造抛 ArgumentOutOfRangeException")]
    public void Test012()
    {
        // Act
        Action zero = () => _ = new DefaultActionConditionStateService(0, new RecordingLogger());
        Action negative = () => _ = new DefaultActionConditionStateService(-1, new RecordingLogger());

        // Assert
        zero.Should().Throw<ArgumentOutOfRangeException>().WithParameterName("queueCapacity");
        negative.Should().Throw<ArgumentOutOfRangeException>().WithParameterName("queueCapacity");
    }

    [Fact(DisplayName = "13.向条件流订阅空观察者抛 ArgumentNullException")]
    public void Test013()
    {
        using DefaultActionConditionStateService service = TestService.Create(out _);

        // Act
        Action act = () => _ = service.ActionConditionChanged.Subscribe(null!);

        // Assert
        act.Should().Throw<ArgumentNullException>().WithParameterName("observer");
    }
}
