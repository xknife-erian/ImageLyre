using FluentAssertions;
using ImageLyre.Contracts.Keyboard;
using ImageLyre.Module.Keybindings.Internal;
using ImageLyre.Shell.Contracts.Keybinding;
using Xunit;

namespace ImageLyre.Module.Keybindings.Tests;

/// <summary>守住用户覆盖/解绑/恢复默认/整组重置/预设隔离、冲突、Shadowed、原子替换、孤儿覆盖与默认重载保留。</summary>
public sealed class KeybindingOverrideTests
{
    private static async Task<KeybindingHarness> StartAsync(Action<FakeCommandRegistry> seed)
    {
        var harness = new KeybindingHarness(seed);
        await harness.StartAsync();
        return harness;
    }

    [Fact(DisplayName = "1.设置用户绑定后条目变为 UserBound，旧默认与旧 Chord 不再生效")]
    public async Task Test001()
    {
        // Arrange
        using var harness = await StartAsync(registry =>
        {
            registry.RegisterCommand(TestCommands.Create("lyre.test.alpha", TestKeys.F1));
            registry.RegisterCommand(TestCommands.Create("lyre.test.beta", TestKeys.F2));
        });

        // Act
        harness.Service.SetUserKeybinding("lyre.test.alpha", TestKeys.CtrlB);

        // Assert
        harness.Service.FindByCommand("lyre.test.alpha").Should().BeEquivalentTo(new KeybindingEntry
        {
            CommandId = "lyre.test.alpha",
            Shortcut = TestKeys.CtrlB,
            Scope = KeybindingScope.Global,
            Origin = KeybindingOrigin.UserBound,
            Status = KeybindingStatus.Effective,
        });
        harness.Service.FindEffectiveByShortcut(TestKeys.CtrlB)!.CommandId.Should().Be("lyre.test.alpha");
        harness.Service.FindEffectiveByShortcut(TestKeys.F1).Should().BeNull();
        harness.Service.FindByCommand("lyre.test.beta")!.Shortcut.Should().Be(TestKeys.F2);
        File.Exists(harness.FilePath).Should().BeTrue();
    }

    [Fact(DisplayName = "2.设置用户绑定与同范围其他命令生效绑定冲突时抛 KeybindingConflictException，不修改任何条目")]
    public async Task Test002()
    {
        // Arrange
        using var harness = await StartAsync(registry =>
        {
            registry.RegisterCommand(TestCommands.Create("lyre.test.alpha", TestKeys.F1));
            registry.RegisterCommand(TestCommands.Create("lyre.test.beta", TestKeys.F2));
        });

        // Act
        Action act = () => harness.Service.SetUserKeybinding("lyre.test.beta", TestKeys.F1);

        // Assert
        KeybindingConflictException exception = act.Should().Throw<KeybindingConflictException>().Which;
        exception.Conflict.Shortcut.Should().Be(TestKeys.F1);
        exception.Conflict.Scope.Should().Be(KeybindingScope.Global);
        exception.Conflict.CommandIds.Should().BeEquivalentTo(["lyre.test.beta", "lyre.test.alpha"]);
        harness.Service.FindByCommand("lyre.test.beta")!.Shortcut.Should().Be(TestKeys.F2);
        harness.Service.FindByCommand("lyre.test.beta")!.Origin.Should().Be(KeybindingOrigin.Default);
        harness.Service.FindByCommand("lyre.test.alpha")!.Origin.Should().Be(KeybindingOrigin.Default);
        File.Exists(harness.FilePath).Should().BeFalse();
        harness.Logger.Messages.Should().Contain(message => message.Contains("LYRE-KEY-002"));
    }

    [Fact(DisplayName = "3.目标命令为空、空白或未知，以及非法快捷键，抛参数名正确的 ArgumentException 且不写文件")]
    public async Task Test003()
    {
        // Arrange
        using var harness = await StartAsync(registry =>
            registry.RegisterCommand(TestCommands.Create("lyre.test.alpha", TestKeys.F1)));

        // Act
        Action nullCommand = () => harness.Service.SetUserKeybinding(null!, TestKeys.CtrlA);
        Action blankCommand = () => harness.Service.SetUserKeybinding(" ", TestKeys.CtrlA);
        Action unknownCommand = () => harness.Service.SetUserKeybinding("lyre.test.missing", TestKeys.CtrlA);
        Action defaultShortcut = () => harness.Service.SetUserKeybinding("lyre.test.alpha", default);

        // Assert
        nullCommand.Should().Throw<ArgumentException>().WithParameterName("commandId");
        blankCommand.Should().Throw<ArgumentException>().WithParameterName("commandId");
        unknownCommand.Should().Throw<ArgumentException>().WithParameterName("commandId");
        defaultShortcut.Should().Throw<ArgumentException>().WithParameterName("shortcut");
        harness.Service.FindByCommand("lyre.test.alpha")!.Origin.Should().Be(KeybindingOrigin.Default);
        File.Exists(harness.FilePath).Should().BeFalse();
    }

    [Fact(DisplayName = "4.显式解绑写为 UserUnbound，恢复默认删除覆盖并回到 Default，重复恢复无操作")]
    public async Task Test004()
    {
        // Arrange
        using var harness = await StartAsync(registry =>
            registry.RegisterCommand(TestCommands.Create("lyre.test.alpha", TestKeys.F1)));

        // Act
        harness.Service.UnbindUserKeybinding("lyre.test.alpha");
        KeybindingEntry unbound = harness.Service.FindByCommand("lyre.test.alpha")!;
        KeybindingEntry? effectiveWhileUnbound = harness.Service.FindEffectiveByShortcut(TestKeys.F1);
        harness.Service.ResetUserKeybinding("lyre.test.alpha");
        KeybindingEntry restored = harness.Service.FindByCommand("lyre.test.alpha")!;
        Action resetAgain = () => harness.Service.ResetUserKeybinding("lyre.test.alpha");

        // Assert
        unbound.Origin.Should().Be(KeybindingOrigin.UserUnbound);
        unbound.Status.Should().Be(KeybindingStatus.Unbound);
        unbound.Shortcut.Should().BeNull();
        unbound.Scope.Should().Be(KeybindingScope.Global);
        effectiveWhileUnbound.Should().BeNull();
        restored.Origin.Should().Be(KeybindingOrigin.Default);
        restored.Status.Should().Be(KeybindingStatus.Effective);
        restored.Shortcut.Should().Be(TestKeys.F1);
        harness.Service.FindEffectiveByShortcut(TestKeys.F1)!.CommandId.Should().Be("lyre.test.alpha");
        resetAgain.Should().NotThrow();
    }

    [Fact(DisplayName = "5.显式解绑在命令注销并按新默认重注册后仍保持 Unbound")]
    public async Task Test005()
    {
        // Arrange
        using var harness = await StartAsync(registry =>
            registry.RegisterCommand(TestCommands.Create("lyre.test.alpha", TestKeys.F1)));
        var recorder = new KeybindingEventRecorder();
        using IDisposable subscription = harness.Service.KeybindingsChanged.Subscribe(recorder);
        harness.Service.UnbindUserKeybinding("lyre.test.alpha");
        await recorder.NextAsync();

        // Act
        harness.Registry.UnregisterCommand("lyre.test.alpha");
        await recorder.NextAsync();
        IDisposable handle = harness.Registry.RegisterCommand(TestCommands.Create("lyre.test.alpha", TestKeys.F5));
        await recorder.NextAsync();

        // Assert
        KeybindingEntry entry = harness.Service.FindByCommand("lyre.test.alpha")!;
        entry.Status.Should().Be(KeybindingStatus.Unbound);
        entry.Origin.Should().Be(KeybindingOrigin.UserUnbound);
        entry.Shortcut.Should().BeNull();
        harness.Service.FindEffectiveByShortcut(TestKeys.F5).Should().BeNull();
        handle.Dispose();
    }

    [Fact(DisplayName = "6.用户覆盖按预设隔离：在 default 与 imagej 下设置互不影响")]
    public async Task Test006()
    {
        // Arrange
        using var harness = await StartAsync(registry =>
            registry.RegisterCommand(TestCommands.Create("lyre.test.alpha", TestKeys.F1)));

        // Act
        harness.Service.SetUserKeybinding("lyre.test.alpha", TestKeys.CtrlB);
        harness.Service.SwitchPreset(KeybindingPresetCatalog.ImageJPresetId);
        KeybindingEntry inImageJ = harness.Service.FindByCommand("lyre.test.alpha")!;
        harness.Service.SetUserKeybinding("lyre.test.alpha", TestKeys.CtrlC);
        harness.Service.SwitchPreset(KeybindingPresetCatalog.DefaultPresetId);
        KeybindingEntry backInDefault = harness.Service.FindByCommand("lyre.test.alpha")!;
        harness.Service.SwitchPreset(KeybindingPresetCatalog.ImageJPresetId);
        KeybindingEntry backInImageJ = harness.Service.FindByCommand("lyre.test.alpha")!;

        // Assert
        inImageJ.Origin.Should().Be(KeybindingOrigin.Default);
        inImageJ.Shortcut.Should().Be(TestKeys.F1);
        backInDefault.Origin.Should().Be(KeybindingOrigin.UserBound);
        backInDefault.Shortcut.Should().Be(TestKeys.CtrlB);
        backInImageJ.Origin.Should().Be(KeybindingOrigin.UserBound);
        backInImageJ.Shortcut.Should().Be(TestKeys.CtrlC);
    }

    [Fact(DisplayName = "7.ResetAllUserKeybindings 只清除当前预设用户覆盖，其他预设覆盖保留")]
    public async Task Test007()
    {
        // Arrange
        using var harness = await StartAsync(registry =>
        {
            registry.RegisterCommand(TestCommands.Create("lyre.test.alpha", TestKeys.F1));
            registry.RegisterCommand(TestCommands.Create("lyre.test.beta", TestKeys.F2));
        });
        harness.Service.SetUserKeybinding("lyre.test.alpha", TestKeys.CtrlB);
        harness.Service.SwitchPreset(KeybindingPresetCatalog.ImageJPresetId);
        harness.Service.SetUserKeybinding("lyre.test.alpha", TestKeys.CtrlC);
        harness.Service.SwitchPreset(KeybindingPresetCatalog.DefaultPresetId);
        harness.Service.SetUserKeybinding("lyre.test.beta", TestKeys.CtrlD);

        // Act
        harness.Service.ResetAllUserKeybindings();
        KeybindingEntry alphaInDefault = harness.Service.FindByCommand("lyre.test.alpha")!;
        KeybindingEntry betaInDefault = harness.Service.FindByCommand("lyre.test.beta")!;
        harness.Service.SwitchPreset(KeybindingPresetCatalog.ImageJPresetId);
        KeybindingEntry alphaInImageJ = harness.Service.FindByCommand("lyre.test.alpha")!;

        // Assert
        alphaInDefault.Origin.Should().Be(KeybindingOrigin.Default);
        alphaInDefault.Shortcut.Should().Be(TestKeys.F1);
        betaInDefault.Origin.Should().Be(KeybindingOrigin.Default);
        betaInDefault.Shortcut.Should().Be(TestKeys.F2);
        alphaInImageJ.Origin.Should().Be(KeybindingOrigin.UserBound);
        alphaInImageJ.Shortcut.Should().Be(TestKeys.CtrlC);
    }

    [Fact(DisplayName = "8.默认绑定被其他命令的用户绑定压制时标为 Shadowed，冲突列表不含该项，记 LYRE-KEY-003")]
    public async Task Test008()
    {
        // Arrange
        using var harness = await StartAsync(registry =>
            registry.RegisterCommand(TestCommands.Create("lyre.test.beta", TestKeys.F2)));
        var recorder = new KeybindingEventRecorder();
        using IDisposable subscription = harness.Service.KeybindingsChanged.Subscribe(recorder);
        harness.Service.SetUserKeybinding("lyre.test.beta", TestKeys.F1);
        await recorder.NextAsync();

        // Act
        IDisposable alphaHandle = harness.Registry.RegisterCommand(
            TestCommands.Create("lyre.test.alpha", TestKeys.F1));
        await recorder.NextAsync();

        // Assert
        KeybindingEntry alpha = harness.Service.FindByCommand("lyre.test.alpha")!;
        alpha.Status.Should().Be(KeybindingStatus.Shadowed);
        alpha.Origin.Should().Be(KeybindingOrigin.Default);
        alpha.Shortcut.Should().Be(TestKeys.F1);
        alpha.ShadowedByCommandId.Should().Be("lyre.test.beta");
        harness.Service.FindByCommand("lyre.test.beta")!.Shortcut.Should().Be(TestKeys.F1);
        harness.Service.GetConflicts().Should().BeEmpty();
        harness.Service.FindEffectiveByShortcut(TestKeys.F1)!.CommandId.Should().Be("lyre.test.beta");
        harness.Logger.Messages.Should().Contain(message => message.Contains("LYRE-KEY-003"));
        alphaHandle.Dispose();
    }

    [Fact(DisplayName = "9.命令注销后孤儿覆盖不进执行面但保留在存储，重注册后重新生效并记 LYRE-KEY-004")]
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
        harness.Service.SetUserKeybinding("lyre.test.beta", TestKeys.CtrlB);
        await recorder.NextAsync();

        // Act
        harness.Registry.UnregisterCommand("lyre.test.beta");
        await recorder.NextAsync();

        // Assert
        harness.Service.FindByCommand("lyre.test.beta").Should().BeNull();
        harness.Service.FindEffectiveByShortcut(TestKeys.CtrlB).Should().BeNull();
        File.ReadAllText(harness.FilePath).Should().Contain("lyre.test.beta");
        harness.Logger.Messages.Should().Contain(message => message.Contains("LYRE-KEY-004"));

        // Act 2：重新注册后覆盖重新生效。
        IDisposable handle = harness.Registry.RegisterCommand(TestCommands.Create("lyre.test.beta", TestKeys.F2));
        await recorder.NextAsync();

        // Assert 2
        KeybindingEntry restored = harness.Service.FindByCommand("lyre.test.beta")!;
        restored.Origin.Should().Be(KeybindingOrigin.UserBound);
        restored.Status.Should().Be(KeybindingStatus.Effective);
        restored.Shortcut.Should().Be(TestKeys.CtrlB);
        handle.Dispose();
    }

    [Fact(DisplayName = "10.无默认绑定的命令可以由用户绑定并生效")]
    public async Task Test010()
    {
        // Arrange
        using var harness = await StartAsync(registry =>
            registry.RegisterCommand(TestCommands.Create("lyre.test.gamma", null)));

        // Act
        harness.Service.SetUserKeybinding("lyre.test.gamma", TestKeys.F5);

        // Assert
        harness.Service.FindByCommand("lyre.test.gamma").Should().BeEquivalentTo(new KeybindingEntry
        {
            CommandId = "lyre.test.gamma",
            Shortcut = TestKeys.F5,
            Scope = KeybindingScope.Global,
            Origin = KeybindingOrigin.UserBound,
            Status = KeybindingStatus.Effective,
        });
        harness.Service.FindEffectiveByShortcut(TestKeys.F5)!.CommandId.Should().Be("lyre.test.gamma");
    }

    [Fact(DisplayName = "11.ReplaceUserKeybinding 原子设置目标并解绑占用者，返回被替换命令列表")]
    public async Task Test011()
    {
        // Arrange
        using var harness = await StartAsync(registry =>
        {
            registry.RegisterCommand(TestCommands.Create("lyre.test.alpha", TestKeys.F1));
            registry.RegisterCommand(TestCommands.Create("lyre.test.beta", TestKeys.F2));
        });

        // Act
        KeybindingReplacement replacement = harness.Service.ReplaceUserKeybinding("lyre.test.beta", TestKeys.F1);

        // Assert
        replacement.CommandId.Should().Be("lyre.test.beta");
        replacement.Shortcut.Should().Be(TestKeys.F1);
        replacement.ReplacedCommandIds.Should().BeEquivalentTo(["lyre.test.alpha"]);
        KeybindingEntry beta = harness.Service.FindByCommand("lyre.test.beta")!;
        beta.Origin.Should().Be(KeybindingOrigin.UserBound);
        beta.Status.Should().Be(KeybindingStatus.Effective);
        beta.Shortcut.Should().Be(TestKeys.F1);
        KeybindingEntry alpha = harness.Service.FindByCommand("lyre.test.alpha")!;
        alpha.Origin.Should().Be(KeybindingOrigin.UserUnbound);
        alpha.Status.Should().Be(KeybindingStatus.Unbound);
        alpha.Shortcut.Should().BeNull();
        harness.Service.FindEffectiveByShortcut(TestKeys.F1)!.CommandId.Should().Be("lyre.test.beta");
        harness.Service.FindEffectiveByShortcut(TestKeys.F2).Should().BeNull();
        string fileText = File.ReadAllText(harness.FilePath);
        fileText.Should().Contain("lyre.test.beta");
        fileText.Should().Contain("lyre.test.alpha");
        fileText.Should().Contain("Unbound");
    }

    [Fact(DisplayName = "12.ReplaceUserKeybinding 在无占用命令时返回空替换列表")]
    public async Task Test012()
    {
        // Arrange
        using var harness = await StartAsync(registry =>
        {
            registry.RegisterCommand(TestCommands.Create("lyre.test.alpha", TestKeys.F1));
            registry.RegisterCommand(TestCommands.Create("lyre.test.beta", TestKeys.F2));
        });

        // Act
        KeybindingReplacement replacement = harness.Service.ReplaceUserKeybinding("lyre.test.alpha", TestKeys.F3);

        // Assert
        replacement.ReplacedCommandIds.Should().BeEmpty();
        harness.Service.FindByCommand("lyre.test.alpha")!.Shortcut.Should().Be(TestKeys.F3);
        harness.Service.FindEffectiveByShortcut(TestKeys.F1).Should().BeNull();
        harness.Service.FindEffectiveByShortcut(TestKeys.F3)!.CommandId.Should().Be("lyre.test.alpha");
    }

    [Fact(DisplayName = "13.ReplaceUserKeybinding 对非法命令或非法快捷键抛 ArgumentException 且不修改状态")]
    public async Task Test013()
    {
        // Arrange
        using var harness = await StartAsync(registry =>
            registry.RegisterCommand(TestCommands.Create("lyre.test.alpha", TestKeys.F1)));

        // Act
        Action unknown = () => harness.Service.ReplaceUserKeybinding("lyre.test.missing", TestKeys.F2);
        Action invalidShortcut = () => harness.Service.ReplaceUserKeybinding("lyre.test.alpha", default);

        // Assert
        unknown.Should().Throw<ArgumentException>().WithParameterName("commandId");
        invalidShortcut.Should().Throw<ArgumentException>().WithParameterName("shortcut");
        harness.Service.FindByCommand("lyre.test.alpha")!.Origin.Should().Be(KeybindingOrigin.Default);
        File.Exists(harness.FilePath).Should().BeFalse();
    }

    [Fact(DisplayName = "14.ReplaceUserKeybinding 写盘失败时目标设置与占用者解绑均不生效")]
    public async Task Test014()
    {
        // Arrange
        using var harness = new KeybindingHarness(
            seed: registry =>
            {
                registry.RegisterCommand(TestCommands.Create("lyre.test.alpha", TestKeys.F1));
                registry.RegisterCommand(TestCommands.Create("lyre.test.beta", TestKeys.F2));
            },
            storeFactory: (path, presets, logger) => new TestKeybindingStore(
                new FileKeybindingStore(path, presets, logger)));
        await harness.StartAsync();
        var store = (TestKeybindingStore)harness.Context.Store!;
        store.SaveException = new KeybindingStoreException("写盘失败。", "LYRE-KEY-006");

        // Act
        Action act = () => harness.Service.ReplaceUserKeybinding("lyre.test.beta", TestKeys.F1);

        // Assert
        act.Should().Throw<KeybindingStoreException>().Which.DiagnosticCode.Should().Be("LYRE-KEY-006");
        harness.Service.FindByCommand("lyre.test.beta")!.Origin.Should().Be(KeybindingOrigin.Default);
        harness.Service.FindByCommand("lyre.test.beta")!.Shortcut.Should().Be(TestKeys.F2);
        harness.Service.FindByCommand("lyre.test.alpha")!.Origin.Should().Be(KeybindingOrigin.Default);
        harness.Service.FindByCommand("lyre.test.alpha")!.Shortcut.Should().Be(TestKeys.F1);
        File.Exists(harness.FilePath).Should().BeFalse();
    }

    [Fact(DisplayName = "15.默认值更新不清除用户覆盖，重新注册的命令继续使用用户绑定")]
    public async Task Test015()
    {
        // Arrange
        using var harness = await StartAsync(registry =>
            registry.RegisterCommand(TestCommands.Create("lyre.test.alpha", TestKeys.F1)));
        var recorder = new KeybindingEventRecorder();
        using IDisposable subscription = harness.Service.KeybindingsChanged.Subscribe(recorder);
        harness.Service.SetUserKeybinding("lyre.test.alpha", TestKeys.CtrlB);
        await recorder.NextAsync();

        // Act
        harness.Registry.UnregisterCommand("lyre.test.alpha");
        await recorder.NextAsync();
        IDisposable handle = harness.Registry.RegisterCommand(TestCommands.Create("lyre.test.alpha", TestKeys.F5));
        await recorder.NextAsync();

        // Assert
        KeybindingEntry entry = harness.Service.FindByCommand("lyre.test.alpha")!;
        entry.Origin.Should().Be(KeybindingOrigin.UserBound);
        entry.Shortcut.Should().Be(TestKeys.CtrlB);
        harness.Service.FindEffectiveByShortcut(TestKeys.CtrlB)!.CommandId.Should().Be("lyre.test.alpha");
        harness.Service.FindEffectiveByShortcut(TestKeys.F5).Should().BeNull();
        handle.Dispose();
    }
}
