using FluentAssertions;
using ImageLyre.Contracts.Commands;
using ImageLyre.Contracts.Keyboard;
using ImageLyre.Module.Keybindings.Internal;
using ImageLyre.Shell.Contracts.Keybinding;
using Xunit;

namespace ImageLyre.Module.Keybindings.Tests;

/// <summary>守住默认装载、User 面过滤、预设与 ImageJ 映射回退、scope 查找回退、默认冲突与命令目录变化重载。</summary>
public sealed class KeybindingDefaultsTests
{
    private static async Task<KeybindingHarness> StartAsync(
        Action<FakeCommandRegistry>? seed = null,
        KeybindingPresetCatalog? presets = null)
    {
        var harness = new KeybindingHarness(seed, presets: presets);
        await harness.StartAsync();
        return harness;
    }

    [Fact(DisplayName = "1.只装载 User 面命令的默认绑定，保留声明范围与默认来源")]
    public async Task Test001()
    {
        // Arrange & Act
        using var harness = await StartAsync(registry =>
        {
            registry.RegisterCommand(TestCommands.Create("lyre.test.alpha", TestKeys.F1));
            registry.RegisterCommand(TestCommands.Create("lyre.test.beta", TestKeys.F2, KeybindingScope.Canvas));
            registry.RegisterCommand(TestCommands.Create("lyre.test.gamma", null));
            registry.RegisterCommand(TestCommands.Create(
                "lyre.test.automation",
                TestKeys.F3,
                surfaces: CommandSurface.Automation));
        });

        // Assert
        harness.Service.GetAll().Should().BeEquivalentTo(
        [
            new KeybindingEntry
            {
                CommandId = "lyre.test.alpha",
                Shortcut = TestKeys.F1,
                Scope = KeybindingScope.Global,
                Origin = KeybindingOrigin.Default,
                Status = KeybindingStatus.Effective,
            },
            new KeybindingEntry
            {
                CommandId = "lyre.test.beta",
                Shortcut = TestKeys.F2,
                Scope = KeybindingScope.Canvas,
                Origin = KeybindingOrigin.Default,
                Status = KeybindingStatus.Effective,
            },
        ]);
        harness.Service.FindByCommand("lyre.test.gamma").Should().BeNull();
        harness.Service.FindByCommand("lyre.test.automation").Should().BeNull();
        harness.Service.FindEffectiveByShortcut(TestKeys.F3).Should().BeNull();
    }

    [Fact(DisplayName = "2.FindByCommand 对空白与未知命令返回 null，FindEffectiveByShortcut 命中唯一生效条目")]
    public async Task Test002()
    {
        // Arrange
        using var harness = await StartAsync(registry =>
            registry.RegisterCommand(TestCommands.Create("lyre.test.alpha", TestKeys.F1)));

        // Act & Assert
        harness.Service.FindByCommand(null!).Should().BeNull();
        harness.Service.FindByCommand(" ").Should().BeNull();
        harness.Service.FindByCommand("lyre.test.missing").Should().BeNull();
        harness.Service.FindEffectiveByShortcut(TestKeys.F1)!.CommandId.Should().Be("lyre.test.alpha");
        harness.Service.FindEffectiveByShortcut(TestKeys.F1)!.Status.Should().Be(KeybindingStatus.Effective);
        harness.Service.FindEffectiveByShortcut(TestKeys.F2).Should().BeNull();
        harness.Service.FindEffectiveByShortcut(default).Should().BeNull();
    }

    [Fact(DisplayName = "3.Canvas 与 Panel 同 Chord 绑定优先于 Global 同 Chord 绑定")]
    public async Task Test003()
    {
        // Arrange
        using var harness = await StartAsync(registry =>
        {
            registry.RegisterCommand(TestCommands.Create("lyre.test.global", TestKeys.F1));
            registry.RegisterCommand(TestCommands.Create("lyre.test.canvas", TestKeys.F1, KeybindingScope.Canvas));
            registry.RegisterCommand(TestCommands.Create("lyre.test.panel", TestKeys.F1, KeybindingScope.Panel));
        });

        // Act & Assert
        harness.Service.FindEffectiveByShortcut(TestKeys.F1, KeybindingScope.Global)!.CommandId
            .Should().Be("lyre.test.global");
        harness.Service.FindEffectiveByShortcut(TestKeys.F1, KeybindingScope.Canvas)!.CommandId
            .Should().Be("lyre.test.canvas");
        harness.Service.FindEffectiveByShortcut(TestKeys.F1, KeybindingScope.Panel)!.CommandId
            .Should().Be("lyre.test.panel");
    }

    [Fact(DisplayName = "4.Canvas、Panel 与 TextInput 本范围无候选时回退 Global")]
    public async Task Test004()
    {
        // Arrange
        using var harness = await StartAsync(registry =>
            registry.RegisterCommand(TestCommands.Create("lyre.test.global", TestKeys.F1)));

        // Act & Assert
        harness.Service.FindEffectiveByShortcut(TestKeys.F1, KeybindingScope.Canvas)!.CommandId
            .Should().Be("lyre.test.global");
        harness.Service.FindEffectiveByShortcut(TestKeys.F1, KeybindingScope.Panel)!.CommandId
            .Should().Be("lyre.test.global");
        harness.Service.FindEffectiveByShortcut(TestKeys.F1, KeybindingScope.TextInput)!.CommandId
            .Should().Be("lyre.test.global");
    }

    [Fact(DisplayName = "5.Modal 与 CommandPalette 只查本范围，不回退 Global")]
    public async Task Test005()
    {
        // Arrange
        using var harness = await StartAsync(registry =>
            registry.RegisterCommand(TestCommands.Create("lyre.test.global", TestKeys.F1)));

        // Act & Assert
        harness.Service.FindEffectiveByShortcut(TestKeys.F1, KeybindingScope.Modal).Should().BeNull();
        harness.Service.FindEffectiveByShortcut(TestKeys.F1, KeybindingScope.CommandPalette).Should().BeNull();
    }

    [Fact(DisplayName = "6.TextInput 显式绑定优先于 Global 同 Chord 绑定")]
    public async Task Test006()
    {
        // Arrange
        using var harness = await StartAsync(registry =>
        {
            registry.RegisterCommand(TestCommands.Create("lyre.test.global", TestKeys.F1));
            registry.RegisterCommand(TestCommands.Create("lyre.test.text", TestKeys.F1, KeybindingScope.TextInput));
        });

        // Act & Assert
        harness.Service.FindEffectiveByShortcut(TestKeys.F1, KeybindingScope.TextInput)!.CommandId
            .Should().Be("lyre.test.text");
        harness.Service.FindEffectiveByShortcut(TestKeys.F1, KeybindingScope.Global)!.CommandId
            .Should().Be("lyre.test.global");
    }

    [Fact(DisplayName = "7.本范围存在默认冲突时不回退 Global，冲突经 GetConflicts 暴露并记 LYRE-KEY-001")]
    public async Task Test007()
    {
        // Arrange
        using var harness = await StartAsync(registry =>
        {
            registry.RegisterCommand(TestCommands.Create("lyre.test.global", TestKeys.F1));
            registry.RegisterCommand(TestCommands.Create("lyre.test.canvas.alpha", TestKeys.F1, KeybindingScope.Canvas));
            registry.RegisterCommand(TestCommands.Create("lyre.test.canvas.beta", TestKeys.F1, KeybindingScope.Canvas));
        });

        // Act
        KeybindingEntry? canvas = harness.Service.FindEffectiveByShortcut(TestKeys.F1, KeybindingScope.Canvas);
        IReadOnlyList<KeybindingConflict> conflicts = harness.Service.GetConflicts();

        // Assert
        canvas.Should().BeNull();
        harness.Service.FindEffectiveByShortcut(TestKeys.F1, KeybindingScope.Global)!.CommandId
            .Should().Be("lyre.test.global");
        harness.Service.FindEffectiveByShortcut(TestKeys.F1, KeybindingScope.Panel)!.CommandId
            .Should().Be("lyre.test.global");
        conflicts.Should().ContainSingle();
        conflicts[0].Shortcut.Should().Be(TestKeys.F1);
        conflicts[0].Scope.Should().Be(KeybindingScope.Canvas);
        conflicts[0].CommandIds.Should().BeEquivalentTo(["lyre.test.canvas.alpha", "lyre.test.canvas.beta"]);
        harness.Logger.Messages.Should().Contain(message => message.Contains("LYRE-KEY-001"));
    }

    [Fact(DisplayName = "8.同范围同 Chord 的默认绑定双方标记 Conflict，FindEffectiveByShortcut 不返回")]
    public async Task Test008()
    {
        // Arrange
        using var harness = await StartAsync(registry =>
        {
            registry.RegisterCommand(TestCommands.Create("lyre.test.alpha", TestKeys.F1));
            registry.RegisterCommand(TestCommands.Create("lyre.test.beta", TestKeys.F1));
        });

        // Act
        IReadOnlyList<KeybindingEntry> entries = harness.Service.GetAll();
        IReadOnlyList<KeybindingConflict> conflicts = harness.Service.GetConflicts();

        // Assert
        entries.Should().HaveCount(2);
        entries.Should().OnlyContain(entry => entry.Status == KeybindingStatus.Conflict);
        entries.Should().OnlyContain(entry => entry.Origin == KeybindingOrigin.Default);
        harness.Service.FindEffectiveByShortcut(TestKeys.F1).Should().BeNull();
        harness.Service.FindByCommand("lyre.test.alpha")!.Status.Should().Be(KeybindingStatus.Conflict);
        conflicts.Should().ContainSingle();
        conflicts[0].CommandIds.Should().BeEquivalentTo(["lyre.test.alpha", "lyre.test.beta"]);
    }

    [Fact(DisplayName = "9.内建预设为 lyre.default 与 lyre.imagej，未知预设切换抛 ArgumentException 并记 LYRE-KEY-007")]
    public async Task Test009()
    {
        // Arrange
        using var harness = await StartAsync();

        // Act
        IReadOnlyList<KeybindingPreset> presets = harness.Service.GetPresets();
        Action act = () => harness.Service.SwitchPreset("lyre.missing");

        // Assert
        presets.Should().BeEquivalentTo(
        [
            new KeybindingPreset(
                KeybindingPresetCatalog.DefaultPresetId,
                KeybindingPresetCatalog.DefaultPresetTitleKey,
                true),
            new KeybindingPreset(
                KeybindingPresetCatalog.ImageJPresetId,
                KeybindingPresetCatalog.ImageJPresetTitleKey,
                true),
        ]);
        harness.Service.CurrentPresetId.Should().Be(KeybindingPresetCatalog.DefaultPresetId);
        act.Should().Throw<ArgumentException>().WithParameterName("presetId");
        harness.Service.CurrentPresetId.Should().Be(KeybindingPresetCatalog.DefaultPresetId);
        harness.Logger.Messages.Should().Contain(message => message.Contains("LYRE-KEY-007"));
    }

    [Fact(DisplayName = "10.lyre.imagej 映射覆盖有映射命令、无映射命令回退 DefaultShortcut、两者皆无则不绑定")]
    public async Task Test010()
    {
        // Arrange
        var presets = new KeybindingPresetCatalog(new Dictionary<string, KeyCombination>
        {
            ["lyre.test.alpha"] = TestKeys.CtrlB,
        });
        using var harness = await StartAsync(registry =>
        {
            registry.RegisterCommand(TestCommands.Create("lyre.test.alpha", TestKeys.F1));
            registry.RegisterCommand(TestCommands.Create("lyre.test.beta", TestKeys.F2));
            registry.RegisterCommand(TestCommands.Create("lyre.test.gamma", null));
        }, presets);

        // Act
        harness.Service.FindEffectiveByShortcut(TestKeys.F1)!.CommandId.Should().Be("lyre.test.alpha");
        harness.Service.SwitchPreset(KeybindingPresetCatalog.ImageJPresetId);

        // Assert
        harness.Service.CurrentPresetId.Should().Be(KeybindingPresetCatalog.ImageJPresetId);
        harness.Service.GetAll().Should().BeEquivalentTo(
        [
            new KeybindingEntry
            {
                CommandId = "lyre.test.alpha",
                Shortcut = TestKeys.CtrlB,
                Scope = KeybindingScope.Global,
                Origin = KeybindingOrigin.Default,
                Status = KeybindingStatus.Effective,
            },
            new KeybindingEntry
            {
                CommandId = "lyre.test.beta",
                Shortcut = TestKeys.F2,
                Scope = KeybindingScope.Global,
                Origin = KeybindingOrigin.Default,
                Status = KeybindingStatus.Effective,
            },
        ]);
        harness.Service.FindEffectiveByShortcut(TestKeys.F1).Should().BeNull();
        harness.Service.FindEffectiveByShortcut(TestKeys.CtrlB)!.CommandId.Should().Be("lyre.test.alpha");
        harness.Service.FindEffectiveByShortcut(TestKeys.F2)!.CommandId.Should().Be("lyre.test.beta");
    }

    [Fact(DisplayName = "11.命令注册与注销驱动默认重载并发出 DefaultsReloaded，条目随目录变化")]
    public async Task Test011()
    {
        // Arrange
        using var harness = await StartAsync(registry =>
            registry.RegisterCommand(TestCommands.Create("lyre.test.alpha", TestKeys.F1)));
        var recorder = new KeybindingEventRecorder();
        using IDisposable subscription = harness.Service.KeybindingsChanged.Subscribe(recorder);

        // Act
        IDisposable betaHandle = harness.Registry.RegisterCommand(
            TestCommands.Create("lyre.test.beta", TestKeys.F2));
        KeybindingChange registered = await recorder.NextAsync();
        harness.Registry.UnregisterCommand("lyre.test.alpha");
        KeybindingChange unregistered = await recorder.NextAsync();

        // Assert
        registered.Should().Be(new KeybindingChange(
            KeybindingChangeKind.DefaultsReloaded,
            null,
            KeybindingPresetCatalog.DefaultPresetId));
        unregistered.Should().Be(new KeybindingChange(
            KeybindingChangeKind.DefaultsReloaded,
            null,
            KeybindingPresetCatalog.DefaultPresetId));
        harness.Service.FindByCommand("lyre.test.alpha").Should().BeNull();
        harness.Service.FindByCommand("lyre.test.beta")!.Shortcut.Should().Be(TestKeys.F2);
        betaHandle.Dispose();
    }

    [Fact(DisplayName = "12.仅可用性变化不产生键表事件")]
    public async Task Test012()
    {
        // Arrange
        using var harness = await StartAsync(registry =>
            registry.RegisterCommand(TestCommands.Create("lyre.test.alpha", TestKeys.F1)));
        var recorder = new KeybindingEventRecorder();
        using IDisposable subscription = harness.Service.KeybindingsChanged.Subscribe(recorder);

        // Act
        harness.Registry.RaiseAvailabilityChanged();
        harness.Service.SwitchPreset(KeybindingPresetCatalog.ImageJPresetId);
        KeybindingChange received = await recorder.NextAsync();

        // Assert
        received.Should().Be(new KeybindingChange(
            KeybindingChangeKind.PresetChanged,
            null,
            KeybindingPresetCatalog.ImageJPresetId));
        recorder.Received.Should().ContainSingle();
    }

    [Fact(DisplayName = "13.预设切换导致默认冲突时冲突进入 GetConflicts 并记录 LYRE-KEY-001")]
    public async Task Test013()
    {
        // Arrange
        var presets = new KeybindingPresetCatalog(new Dictionary<string, KeyCombination>
        {
            ["lyre.test.alpha"] = TestKeys.F1,
            ["lyre.test.beta"] = TestKeys.F1,
        });
        using var harness = await StartAsync(registry =>
        {
            registry.RegisterCommand(TestCommands.Create("lyre.test.alpha", TestKeys.F1));
            registry.RegisterCommand(TestCommands.Create("lyre.test.beta", TestKeys.F2));
        }, presets);

        // Act
        harness.Service.SwitchPreset(KeybindingPresetCatalog.ImageJPresetId);

        // Assert
        harness.Service.FindEffectiveByShortcut(TestKeys.F1).Should().BeNull();
        harness.Service.GetConflicts().Should().ContainSingle()
            .Which.CommandIds.Should().BeEquivalentTo(["lyre.test.alpha", "lyre.test.beta"]);
        harness.Logger.Messages.Should().Contain(message => message.Contains("LYRE-KEY-001"));
    }

    [Fact(DisplayName = "14.订阅命令目录期间发生的注册在启动对账后不丢失默认绑定")]
    public async Task Test014()
    {
        // Arrange
        using var harness = new KeybindingHarness();
        harness.Registry.OnSubscribed = () =>
            harness.Registry.RegisterCommand(TestCommands.Create("lyre.test.race", TestKeys.F1));

        // Act
        await harness.StartAsync();

        // Assert
        harness.Registry.SubscriptionCount.Should().Be(1);
        harness.Service.FindByCommand("lyre.test.race")!.Shortcut.Should().Be(TestKeys.F1);
        harness.Service.FindEffectiveByShortcut(TestKeys.F1)!.CommandId.Should().Be("lyre.test.race");
    }
}
