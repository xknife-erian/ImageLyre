using FluentAssertions;
using ImageLyre.Module.Keybindings.Internal;
using ImageLyre.Shell.Contracts.Keybinding;
using Xunit;

namespace ImageLyre.Module.Keybindings.Tests;

/// <summary>守住停止等待在途提交与回调、停止预算与 LYRE-STOP-001、停止后查询快照与写入无操作、事件停止。</summary>
public sealed class KeybindingStopTests
{
    [Fact(DisplayName = "1.无在途工作时停止完成并释放资源、退订命令目录，重复停止幂等")]
    public async Task Test001()
    {
        // Arrange
        using var harness = new KeybindingHarness(
            seed: registry => registry.RegisterCommand(TestCommands.Create("lyre.test.alpha", TestKeys.F1)));
        await harness.StartAsync();
        IKeybindingService service = harness.Service;

        // Act
        bool stopped = await harness.StopAsync();
        bool stoppedAgain = await harness.StopAsync();

        // Assert
        stopped.Should().BeTrue();
        stoppedAgain.Should().BeTrue();
        harness.Context.Service!.WhenResourcesReleased.IsCompleted.Should().BeTrue();
        harness.Registry.SubscriptionCount.Should().Be(0);
        service.GetAll().Should().ContainSingle().Which.CommandId.Should().Be("lyre.test.alpha");
        service.FindEffectiveByShortcut(TestKeys.F1)!.CommandId.Should().Be("lyre.test.alpha");
    }

    [Fact(DisplayName = "2.停止后所有变更与预设切换安全无操作且不抛异常，参数校验也不再触发")]
    public async Task Test002()
    {
        // Arrange
        using var harness = new KeybindingHarness(
            seed: registry => registry.RegisterCommand(TestCommands.Create("lyre.test.alpha", TestKeys.F1)));
        await harness.StartAsync();
        IKeybindingService service = harness.Service;
        IReadOnlyList<KeybindingEntry> before = service.GetAll();
        string presetBefore = service.CurrentPresetId;
        await harness.StopAsync();

        // Act
        Action nullArguments = () =>
        {
            service.SetUserKeybinding(null!, TestKeys.CtrlB);
            service.UnbindUserKeybinding(null!);
            service.ResetUserKeybinding(null!);
            _ = service.ReplaceUserKeybinding(null!, default);
            service.SwitchPreset(null!);
        };
        Action validCalls = () =>
        {
            service.SetUserKeybinding("lyre.test.alpha", TestKeys.CtrlB);
            service.UnbindUserKeybinding("lyre.test.alpha");
            service.ResetUserKeybinding("lyre.test.alpha");
            service.ResetAllUserKeybindings();
            service.SwitchPreset(KeybindingPresetCatalog.ImageJPresetId);
        };
        KeybindingReplacement replacement = service.ReplaceUserKeybinding("lyre.test.alpha", TestKeys.CtrlB);

        // Assert
        nullArguments.Should().NotThrow();
        validCalls.Should().NotThrow();
        replacement.CommandId.Should().Be("lyre.test.alpha");
        replacement.ReplacedCommandIds.Should().BeEmpty();
        service.GetAll().Should().BeEquivalentTo(before);
        service.CurrentPresetId.Should().Be(presetBefore);
        File.Exists(harness.FilePath).Should().BeFalse();
    }

    [Fact(DisplayName = "3.零预算停止阻塞观察者时返回并记 LYRE-STOP-001，资源保持到回调结束，未派发事件丢弃")]
    public async Task Test003()
    {
        // Arrange
        using var harness = new KeybindingHarness(
            seed: registry =>
            {
                registry.RegisterCommand(TestCommands.Create("lyre.test.alpha", TestKeys.F1));
                registry.RegisterCommand(TestCommands.Create("lyre.test.beta", TestKeys.F2));
            },
            stopBudget: TimeSpan.Zero);
        await harness.StartAsync();
        IKeybindingService service = harness.Service;
        var entered = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var observer = new KeybindingDelegateObserver(change =>
        {
            if (change.CommandId == "lyre.test.alpha")
            {
                entered.TrySetResult(true);
                release.Task.GetAwaiter().GetResult();
            }
        });
        using IDisposable subscription = service.KeybindingsChanged.Subscribe(observer);
        service.SetUserKeybinding("lyre.test.alpha", TestKeys.CtrlB);
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        service.SetUserKeybinding("lyre.test.beta", TestKeys.CtrlC);

        // Act
        bool stopped = await harness.StopAsync();
        bool releasedWhileBlocked = harness.Context.Service!.WhenResourcesReleased.IsCompleted;
        release.TrySetResult(true);
        await harness.Context.Service!.WhenResourcesReleased.WaitAsync(
            TimeSpan.FromSeconds(10),
            TestContext.Current.CancellationToken);

        // Assert
        stopped.Should().BeTrue();
        releasedWhileBlocked.Should().BeFalse();
        harness.Logger.Messages.Should().Contain(message => message.Contains("LYRE-STOP-001"));
        observer.CallCount.Should().Be(1);
        harness.Context.Service!.WhenResourcesReleased.IsCompleted.Should().BeTrue();
    }

    [Fact(DisplayName = "4.零预算停止在途存储提交时返回并记 LYRE-STOP-001，提交结束后延迟释放资源")]
    public async Task Test004()
    {
        // Arrange
        using var harness = new KeybindingHarness(
            seed: registry => registry.RegisterCommand(TestCommands.Create("lyre.test.alpha", TestKeys.F1)),
            storeFactory: (path, presets, logger) => new TestKeybindingStore(
                new FileKeybindingStore(path, presets, logger)),
            stopBudget: TimeSpan.Zero);
        await harness.StartAsync();
        IKeybindingService service = harness.Service;
        var store = (TestKeybindingStore)harness.Context.Store!;
        var saveEntered = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var saveRelease = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        store.OnSave = () =>
        {
            saveEntered.TrySetResult(true);
            saveRelease.Task.GetAwaiter().GetResult();
        };

        // Act
        Task mutation = Task.Run(
            () => service.SetUserKeybinding("lyre.test.alpha", TestKeys.CtrlB),
            TestContext.Current.CancellationToken);
        await saveEntered.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        bool stopped = await harness.StopAsync();
        bool releasedWhileSaving = harness.Context.Service!.WhenResourcesReleased.IsCompleted;
        saveRelease.TrySetResult(true);
        await mutation.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        await harness.Context.Service!.WhenResourcesReleased.WaitAsync(
            TimeSpan.FromSeconds(10),
            TestContext.Current.CancellationToken);

        // Assert
        stopped.Should().BeTrue();
        releasedWhileSaving.Should().BeFalse();
        harness.Logger.Messages.Should().Contain(message => message.Contains("LYRE-STOP-001"));
        harness.Context.Service!.WhenResourcesReleased.IsCompleted.Should().BeTrue();
    }

    [Fact(DisplayName = "5.有预算停止会等待阻塞观察者返回后再完成")]
    public async Task Test005()
    {
        // Arrange
        using var harness = new KeybindingHarness(
            seed: registry => registry.RegisterCommand(TestCommands.Create("lyre.test.alpha", TestKeys.F1)),
            stopBudget: TimeSpan.FromSeconds(5));
        await harness.StartAsync();
        IKeybindingService service = harness.Service;
        var entered = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var observer = new KeybindingDelegateObserver(_ =>
        {
            entered.TrySetResult(true);
            release.Task.GetAwaiter().GetResult();
        });
        using IDisposable subscription = service.KeybindingsChanged.Subscribe(observer);
        service.SetUserKeybinding("lyre.test.alpha", TestKeys.CtrlB);
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        // Act
        Task<bool> stopTask = harness.StopAsync();
        await Task.Yield();
        bool completedWhileBlocked = stopTask.IsCompleted;
        release.TrySetResult(true);
        bool stopped = await stopTask.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        // Assert
        completedWhileBlocked.Should().BeFalse();
        stopped.Should().BeTrue();
        harness.Context.Service!.WhenResourcesReleased.IsCompleted.Should().BeTrue();
    }
}
