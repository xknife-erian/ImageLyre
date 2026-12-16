using FluentAssertions;
using ImageLyre.Module.Keybindings.Internal;
using ImageLyre.Shell.Contracts.Keybinding;
using Xunit;

namespace ImageLyre.Module.Keybindings.Tests;

/// <summary>守住 KeybindingsChanged 的事件种类与顺序、异常隔离、热流无回放、同流串行与失败无事件。</summary>
public sealed class KeybindingChangeEventTests
{
    private static async Task<KeybindingHarness> StartAsync(Action<FakeCommandRegistry>? seed = null)
    {
        var harness = new KeybindingHarness(seed);
        await harness.StartAsync();
        return harness;
    }

    [Fact(DisplayName = "1.设置用户绑定发出携带命令与当前预设的 UserBindingChanged")]
    public async Task Test001()
    {
        // Arrange
        using var harness = await StartAsync(registry =>
            registry.RegisterCommand(TestCommands.Create("lyre.test.alpha", TestKeys.F1)));
        var recorder = new KeybindingEventRecorder();
        using IDisposable subscription = harness.Service.KeybindingsChanged.Subscribe(recorder);

        // Act
        harness.Service.SetUserKeybinding("lyre.test.alpha", TestKeys.CtrlB);
        KeybindingChange change = await recorder.NextAsync();

        // Assert
        change.Should().Be(new KeybindingChange(
            KeybindingChangeKind.UserBindingChanged,
            "lyre.test.alpha",
            KeybindingPresetCatalog.DefaultPresetId));
    }

    [Fact(DisplayName = "2.解绑发 UserBindingRemoved，恢复默认发 BindingReset")]
    public async Task Test002()
    {
        // Arrange
        using var harness = await StartAsync(registry =>
            registry.RegisterCommand(TestCommands.Create("lyre.test.alpha", TestKeys.F1)));
        var recorder = new KeybindingEventRecorder();
        using IDisposable subscription = harness.Service.KeybindingsChanged.Subscribe(recorder);

        // Act
        harness.Service.UnbindUserKeybinding("lyre.test.alpha");
        KeybindingChange unbind = await recorder.NextAsync();
        harness.Service.ResetUserKeybinding("lyre.test.alpha");
        KeybindingChange reset = await recorder.NextAsync();

        // Assert
        unbind.Should().Be(new KeybindingChange(
            KeybindingChangeKind.UserBindingRemoved,
            "lyre.test.alpha",
            KeybindingPresetCatalog.DefaultPresetId));
        reset.Should().Be(new KeybindingChange(
            KeybindingChangeKind.BindingReset,
            "lyre.test.alpha",
            KeybindingPresetCatalog.DefaultPresetId));
    }

    [Fact(DisplayName = "3.整组重置发 AllUserBindingsReset 且 CommandId 为 null")]
    public async Task Test003()
    {
        // Arrange
        using var harness = await StartAsync(registry =>
            registry.RegisterCommand(TestCommands.Create("lyre.test.alpha", TestKeys.F1)));
        var recorder = new KeybindingEventRecorder();
        using IDisposable subscription = harness.Service.KeybindingsChanged.Subscribe(recorder);
        harness.Service.SetUserKeybinding("lyre.test.alpha", TestKeys.CtrlB);
        await recorder.NextAsync();

        // Act
        harness.Service.ResetAllUserKeybindings();
        KeybindingChange change = await recorder.NextAsync();

        // Assert
        change.Should().Be(new KeybindingChange(
            KeybindingChangeKind.AllUserBindingsReset,
            null,
            KeybindingPresetCatalog.DefaultPresetId));
    }

    [Fact(DisplayName = "4.切换预设发 PresetChanged，携带新预设且 CommandId 为 null")]
    public async Task Test004()
    {
        // Arrange
        using var harness = await StartAsync();
        var recorder = new KeybindingEventRecorder();
        using IDisposable subscription = harness.Service.KeybindingsChanged.Subscribe(recorder);

        // Act
        harness.Service.SwitchPreset(KeybindingPresetCatalog.ImageJPresetId);
        KeybindingChange change = await recorder.NextAsync();

        // Assert
        change.Should().Be(new KeybindingChange(
            KeybindingChangeKind.PresetChanged,
            null,
            KeybindingPresetCatalog.ImageJPresetId));
    }

    [Fact(DisplayName = "5.ReplaceUserKeybinding 先发目标命令 UserBindingChanged，再发被解绑命令 UserBindingRemoved")]
    public async Task Test005()
    {
        // Arrange
        using var harness = await StartAsync(registry =>
        {
            registry.RegisterCommand(TestCommands.Create("lyre.test.alpha", TestKeys.F1));
            registry.RegisterCommand(TestCommands.Create("lyre.test.beta", TestKeys.F2));
        });
        var recorder = new KeybindingEventRecorder();
        using IDisposable subscription = harness.Service.KeybindingsChanged.Subscribe(recorder);

        // Act
        harness.Service.ReplaceUserKeybinding("lyre.test.beta", TestKeys.F1);
        IReadOnlyList<KeybindingChange> events = await recorder.NextEventsAsync(2);

        // Assert
        events.Should().Equal(
            new KeybindingChange(
                KeybindingChangeKind.UserBindingChanged,
                "lyre.test.beta",
                KeybindingPresetCatalog.DefaultPresetId),
            new KeybindingChange(
                KeybindingChangeKind.UserBindingRemoved,
                "lyre.test.alpha",
                KeybindingPresetCatalog.DefaultPresetId));
    }

    [Fact(DisplayName = "6.观察者异常被隔离，不影响其他观察者与后续事件")]
    public async Task Test006()
    {
        // Arrange
        using var harness = await StartAsync(registry =>
            registry.RegisterCommand(TestCommands.Create("lyre.test.alpha", TestKeys.F1)));
        var throwing = new KeybindingDelegateObserver(_ => throw new InvalidOperationException("boom"));
        var recorder = new KeybindingEventRecorder();
        using IDisposable throwingSubscription = harness.Service.KeybindingsChanged.Subscribe(throwing);
        using IDisposable recorderSubscription = harness.Service.KeybindingsChanged.Subscribe(recorder);

        // Act
        harness.Service.SetUserKeybinding("lyre.test.alpha", TestKeys.CtrlB);
        KeybindingChange first = await recorder.NextAsync();
        harness.Service.SetUserKeybinding("lyre.test.alpha", TestKeys.CtrlC);
        KeybindingChange second = await recorder.NextAsync();

        // Assert
        first.CommandId.Should().Be("lyre.test.alpha");
        second.Kind.Should().Be(KeybindingChangeKind.UserBindingChanged);
        throwing.CallCount.Should().Be(2);
        throwing.ErrorCount.Should().Be(0);
    }

    [Fact(DisplayName = "7.事件流为热流不回放，后订阅者只收到之后的事件")]
    public async Task Test007()
    {
        // Arrange
        using var harness = await StartAsync(registry =>
            registry.RegisterCommand(TestCommands.Create("lyre.test.alpha", TestKeys.F1)));
        var firstRecorder = new KeybindingEventRecorder();
        using IDisposable firstSubscription = harness.Service.KeybindingsChanged.Subscribe(firstRecorder);
        harness.Service.SetUserKeybinding("lyre.test.alpha", TestKeys.CtrlB);
        await firstRecorder.NextAsync();
        var secondRecorder = new KeybindingEventRecorder();
        using IDisposable secondSubscription = harness.Service.KeybindingsChanged.Subscribe(secondRecorder);

        // Act
        harness.Service.SetUserKeybinding("lyre.test.alpha", TestKeys.CtrlC);
        KeybindingChange second = await secondRecorder.NextAsync();

        // Assert
        second.Kind.Should().Be(KeybindingChangeKind.UserBindingChanged);
        secondRecorder.Received.Should().ContainSingle();
        firstRecorder.Received.Should().HaveCount(2);
    }

    [Fact(DisplayName = "8.同一条流回调按序且不并发，阻塞回调期间写操作不等待观察者")]
    public async Task Test008()
    {
        // Arrange
        using var harness = await StartAsync(registry =>
        {
            registry.RegisterCommand(TestCommands.Create("lyre.test.alpha", TestKeys.F1));
            registry.RegisterCommand(TestCommands.Create("lyre.test.beta", TestKeys.F2));
        });
        var firstEntered = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var secondEntered = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseFirst = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        int active = 0;
        int maxActive = 0;
        var observer = new KeybindingDelegateObserver(change =>
        {
            int current = Interlocked.Increment(ref active);
            int observed;
            do
            {
                observed = Volatile.Read(ref maxActive);
            }
            while (current > observed && Interlocked.CompareExchange(ref maxActive, current, observed) != observed);

            if (change.CommandId == "lyre.test.alpha" && change.Kind == KeybindingChangeKind.UserBindingChanged)
            {
                firstEntered.TrySetResult(true);
                releaseFirst.Task.GetAwaiter().GetResult();
            }

            if (change.CommandId == "lyre.test.beta" && change.Kind == KeybindingChangeKind.UserBindingChanged)
            {
                secondEntered.TrySetResult(true);
            }

            Interlocked.Decrement(ref active);
        });
        using IDisposable subscription = harness.Service.KeybindingsChanged.Subscribe(observer);

        // Act
        harness.Service.SetUserKeybinding("lyre.test.alpha", TestKeys.CtrlB);
        await firstEntered.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        harness.Service.SetUserKeybinding("lyre.test.beta", TestKeys.CtrlC);
        observer.CallCount.Should().Be(1);
        secondEntered.Task.IsCompleted.Should().BeFalse();
        releaseFirst.TrySetResult(true);
        await secondEntered.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        // Assert
        maxActive.Should().Be(1);
        observer.CallCount.Should().Be(2);
    }

    [Fact(DisplayName = "9.用户冲突失败不发出事件，之后成功变更只产生一条事件")]
    public async Task Test009()
    {
        // Arrange
        using var harness = await StartAsync(registry =>
        {
            registry.RegisterCommand(TestCommands.Create("lyre.test.alpha", TestKeys.F1));
            registry.RegisterCommand(TestCommands.Create("lyre.test.beta", TestKeys.F2));
        });
        var recorder = new KeybindingEventRecorder();
        using IDisposable subscription = harness.Service.KeybindingsChanged.Subscribe(recorder);

        // Act
        Action failed = () => harness.Service.SetUserKeybinding("lyre.test.beta", TestKeys.F1);
        failed.Should().Throw<KeybindingConflictException>();
        harness.Service.SetUserKeybinding("lyre.test.alpha", TestKeys.CtrlD);
        KeybindingChange marker = await recorder.NextAsync();

        // Assert
        marker.Should().Be(new KeybindingChange(
            KeybindingChangeKind.UserBindingChanged,
            "lyre.test.alpha",
            KeybindingPresetCatalog.DefaultPresetId));
        recorder.Received.Should().ContainSingle();
    }
}
