using FluentAssertions;
using ImageLyre.Contracts.Keyboard;
using ImageLyre.Module.Keybindings.Internal;
using ImageLyre.Shell.Contracts.Keybinding;
using Xunit;

namespace ImageLyre.Module.Keybindings.Tests;

/// <summary>守住 shortcuts.toml 的结构化往返、原子写、版本/解析/语义/读取失败只读降级、备份、跨重启与写失败回滚。</summary>
public sealed class KeybindingStoreTests
{
    private static KeybindingStoreSnapshot CreateSnapshot()
        => new(
            KeybindingPresetCatalog.DefaultPresetId,
            new Dictionary<string, IReadOnlyDictionary<string, StoredUserBinding>>
            {
                [KeybindingPresetCatalog.DefaultPresetId] = new Dictionary<string, StoredUserBinding>
                {
                    ["lyre.test.alpha"] = new(
                        KeybindingPresetCatalog.DefaultPresetId,
                        "lyre.test.alpha",
                        TestKeys.CtrlB,
                        KeybindingScope.Global,
                        StoredBindingStatus.Bound),
                    ["lyre.test.beta"] = new(
                        KeybindingPresetCatalog.DefaultPresetId,
                        "lyre.test.beta",
                        null,
                        KeybindingScope.Global,
                        StoredBindingStatus.Unbound),
                },
                [KeybindingPresetCatalog.ImageJPresetId] = new Dictionary<string, StoredUserBinding>
                {
                    ["lyre.test.alpha"] = new(
                        KeybindingPresetCatalog.ImageJPresetId,
                        "lyre.test.alpha",
                        TestKeys.CtrlShiftS,
                        KeybindingScope.Canvas,
                        StoredBindingStatus.Bound),
                },
            });

    [Fact(DisplayName = "1.文件缺失时返回可写空覆盖与 lyre.default，且不创建文件")]
    public void Test001()
    {
        // Arrange
        using var temp = new TempDirectory();
        var store = new FileKeybindingStore(
            Path.Combine(temp.Path, "shortcuts.toml"),
            new KeybindingPresetCatalog(),
            new RecordingLogger());

        // Act
        KeybindingStoreLoadResult result = store.Load();

        // Assert
        result.State.Should().Be(KeybindingStoreState.Writable);
        result.Snapshot.Should().NotBeNull();
        result.Snapshot!.CurrentPresetId.Should().Be(KeybindingPresetCatalog.DefaultPresetId);
        result.Snapshot.OverridesByPreset.Should().BeEmpty();
        result.DiagnosticCode.Should().BeNull();
        result.BackupPath.Should().BeNull();
        File.Exists(store.FilePath).Should().BeFalse();
    }

    [Fact(DisplayName = "2.保存后再装载保持结构化字段与全部预设覆盖，使用键/修饰键枚举名而非 KeyCombination 文本")]
    public void Test002()
    {
        // Arrange
        using var temp = new TempDirectory();
        var store = new FileKeybindingStore(
            Path.Combine(temp.Path, "shortcuts.toml"),
            new KeybindingPresetCatalog(),
            new RecordingLogger());
        KeybindingStoreSnapshot snapshot = CreateSnapshot();

        // Act
        store.Save(snapshot);
        string text = File.ReadAllText(store.FilePath);
        KeybindingStoreLoadResult result = store.Load();

        // Assert
        File.Exists(store.FilePath).Should().BeTrue();
        text.Should().Contain("version = 1");
        text.Should().Contain("current_preset = \"lyre.default\"");
        text.Should().Contain("command_id = \"lyre.test.alpha\"");
        text.Should().Contain("status = \"Bound\"");
        text.Should().Contain("status = \"Unbound\"");
        text.Should().Contain("key = \"B\"");
        text.Should().Contain("modifiers");
        text.Should().Contain("scope = \"Global\"");
        text.Should().Contain("scope = \"Canvas\"");
        text.Should().Contain("preset = \"lyre.imagej\"");
        text.Should().NotContain("Ctrl+B");
        text.Should().NotContain("Ctrl+Shift+S");
        result.State.Should().Be(KeybindingStoreState.Writable);
        result.Snapshot!.CurrentPresetId.Should().Be(KeybindingPresetCatalog.DefaultPresetId);
        result.Snapshot.OverridesByPreset.Should().BeEquivalentTo(snapshot.OverridesByPreset);
        Directory.GetFiles(temp.Path).Should().ContainSingle().Which.Should().Be(store.FilePath);
    }

    [Fact(DisplayName = "3.TOML 解析失败进入只读降级，保留原文件、可生成备份并记录 LYRE-KEY-005")]
    public void Test003()
    {
        // Arrange
        using var temp = new TempDirectory();
        string path = Path.Combine(temp.Path, "shortcuts.toml");
        const string corrupt = "[overrides\nversion = 1";
        File.WriteAllText(path, corrupt);
        var logger = new RecordingLogger();
        var store = new FileKeybindingStore(path, new KeybindingPresetCatalog(), logger);

        // Act
        KeybindingStoreLoadResult result = store.Load();

        // Assert
        result.State.Should().Be(KeybindingStoreState.ReadOnly);
        result.Snapshot.Should().BeNull();
        result.DiagnosticCode.Should().Be("LYRE-KEY-005");
        result.BackupPath.Should().NotBeNull();
        File.Exists(result.BackupPath!).Should().BeTrue();
        File.ReadAllText(result.BackupPath!).Should().Be(corrupt);
        File.ReadAllText(path).Should().Be(corrupt);
        logger.Messages.Should().Contain(message => message.Contains("LYRE-KEY-005"));
    }

    [Fact(DisplayName = "4.未知版本进入只读降级并保留原文件与备份")]
    public void Test004()
    {
        // Arrange
        using var temp = new TempDirectory();
        string path = Path.Combine(temp.Path, "shortcuts.toml");
        const string unknownVersion = "version = 999\ncurrent_preset = \"lyre.default\"\n";
        File.WriteAllText(path, unknownVersion);
        var logger = new RecordingLogger();
        var store = new FileKeybindingStore(path, new KeybindingPresetCatalog(), logger);

        // Act
        KeybindingStoreLoadResult result = store.Load();

        // Assert
        result.State.Should().Be(KeybindingStoreState.ReadOnly);
        result.DiagnosticCode.Should().Be("LYRE-KEY-005");
        result.BackupPath.Should().NotBeNull();
        File.Exists(result.BackupPath!).Should().BeTrue();
        File.ReadAllText(path).Should().Be(unknownVersion);
        logger.Messages.Should().Contain(message => message.Contains("LYRE-KEY-005"));
    }

    [Fact(DisplayName = "5.重复记录视为语义无效，整份文件不加载并进入只读降级")]
    public void Test005()
    {
        // Arrange
        using var temp = new TempDirectory();
        string path = Path.Combine(temp.Path, "shortcuts.toml");
        const string duplicate = """
            version = 1
            current_preset = "lyre.default"

            [[overrides]]
            preset = "lyre.default"
            command_id = "lyre.test.alpha"
            status = "Bound"
            key = "B"
            modifiers = ["Control"]
            scope = "Global"

            [[overrides]]
            preset = "lyre.default"
            command_id = "lyre.test.alpha"
            status = "Unbound"
            scope = "Global"
            """;
        File.WriteAllText(path, duplicate);
        var logger = new RecordingLogger();
        var store = new FileKeybindingStore(path, new KeybindingPresetCatalog(), logger);

        // Act
        KeybindingStoreLoadResult result = store.Load();

        // Assert
        result.State.Should().Be(KeybindingStoreState.ReadOnly);
        result.Snapshot.Should().BeNull();
        result.DiagnosticCode.Should().Be("LYRE-KEY-005");
        result.BackupPath.Should().NotBeNull();
        logger.Messages.Should().Contain(message => message.Contains("LYRE-KEY-008"));
        logger.Messages.Should().Contain(message => message.Contains("LYRE-KEY-005"));
    }

    [Fact(DisplayName = "6.同预设同 scope 同 Chord 的用户覆盖冲突视为语义无效并进入只读降级")]
    public void Test006()
    {
        // Arrange
        using var temp = new TempDirectory();
        string path = Path.Combine(temp.Path, "shortcuts.toml");
        const string conflict = """
            version = 1
            current_preset = "lyre.default"

            [[overrides]]
            preset = "lyre.default"
            command_id = "lyre.test.alpha"
            status = "Bound"
            key = "B"
            modifiers = ["Control"]
            scope = "Global"

            [[overrides]]
            preset = "lyre.default"
            command_id = "lyre.test.beta"
            status = "Bound"
            key = "B"
            modifiers = ["Control"]
            scope = "Global"
            """;
        File.WriteAllText(path, conflict);
        var logger = new RecordingLogger();
        var store = new FileKeybindingStore(path, new KeybindingPresetCatalog(), logger);

        // Act
        KeybindingStoreLoadResult result = store.Load();

        // Assert
        result.State.Should().Be(KeybindingStoreState.ReadOnly);
        result.Snapshot.Should().BeNull();
        logger.Messages.Should().Contain(message => message.Contains("LYRE-KEY-008"));
    }

    [Fact(DisplayName = "7.Bound 覆盖的 key 为 None 或未知名称视为语义无效")]
    public void Test007()
    {
        // Arrange
        using var temp = new TempDirectory();
        string path = Path.Combine(temp.Path, "shortcuts.toml");
        const string invalid = """
            version = 1
            current_preset = "lyre.default"

            [[overrides]]
            preset = "lyre.default"
            command_id = "lyre.test.alpha"
            status = "Bound"
            key = "None"
            modifiers = []
            scope = "Global"
            """;
        File.WriteAllText(path, invalid);
        var logger = new RecordingLogger();
        var store = new FileKeybindingStore(path, new KeybindingPresetCatalog(), logger);

        // Act
        KeybindingStoreLoadResult result = store.Load();

        // Assert
        result.State.Should().Be(KeybindingStoreState.ReadOnly);
        result.DiagnosticCode.Should().Be("LYRE-KEY-005");
        logger.Messages.Should().Contain(message => message.Contains("LYRE-KEY-008"));
    }

    [Fact(DisplayName = "8.未知当前预设视为语义无效并进入只读降级")]
    public void Test008()
    {
        // Arrange
        using var temp = new TempDirectory();
        string path = Path.Combine(temp.Path, "shortcuts.toml");
        const string unknownPreset = "version = 1\ncurrent_preset = \"lyre.missing\"\n";
        File.WriteAllText(path, unknownPreset);
        var logger = new RecordingLogger();
        var store = new FileKeybindingStore(path, new KeybindingPresetCatalog(), logger);

        // Act
        KeybindingStoreLoadResult result = store.Load();

        // Assert
        result.State.Should().Be(KeybindingStoreState.ReadOnly);
        result.DiagnosticCode.Should().Be("LYRE-KEY-005");
        logger.Messages.Should().Contain(message => message.Contains("LYRE-KEY-008"));
    }

    [Fact(DisplayName = "9.路径被目录占用时按读取失败进入只读降级且不崩溃")]
    public void Test009()
    {
        // Arrange
        using var temp = new TempDirectory();
        string path = Path.Combine(temp.Path, "shortcuts.toml");
        Directory.CreateDirectory(path);
        var logger = new RecordingLogger();
        var store = new FileKeybindingStore(path, new KeybindingPresetCatalog(), logger);

        // Act
        KeybindingStoreLoadResult result = store.Load();

        // Assert
        result.State.Should().Be(KeybindingStoreState.ReadOnly);
        result.Snapshot.Should().BeNull();
        result.DiagnosticCode.Should().Be("LYRE-KEY-005");
        result.BackupPath.Should().BeNull();
        logger.Messages.Should().Contain(message => message.Contains("LYRE-KEY-005"));
    }

    [Fact(DisplayName = "10.写入失败抛带 LYRE-KEY-006 的 KeybindingStoreException 且不留下目标文件")]
    public void Test010()
    {
        // Arrange
        using var temp = new TempDirectory();
        string blocker = Path.Combine(temp.Path, "blocker");
        File.WriteAllText(blocker, "x");
        string path = Path.Combine(blocker, "shortcuts.toml");
        var logger = new RecordingLogger();
        var store = new FileKeybindingStore(path, new KeybindingPresetCatalog(), logger);

        // Act
        Action act = () => store.Save(CreateSnapshot());

        // Assert
        KeybindingStoreException exception = act.Should().Throw<KeybindingStoreException>().Which;
        exception.DiagnosticCode.Should().Be("LYRE-KEY-006");
        exception.Message.Should().Contain("写盘失败");
        logger.Messages.Should().Contain(message => message.Contains("LYRE-KEY-006"));
        File.Exists(path).Should().BeFalse();
        Directory.GetFiles(temp.Path).Should().ContainSingle().Which.Should().Be(blocker);
    }

    [Fact(DisplayName = "11.当前预设与按预设覆盖跨重启保留，切换预设后各自覆盖不互相覆盖")]
    public async Task Test011()
    {
        // Arrange
        using var temp = new TempDirectory();
        Action<FakeCommandRegistry> seed = registry =>
        {
            registry.RegisterCommand(TestCommands.Create("lyre.test.alpha", TestKeys.F1));
            registry.RegisterCommand(TestCommands.Create("lyre.test.beta", TestKeys.F2));
        };
        var first = new KeybindingHarness(seed, configDirectory: temp.Path);
        await first.StartAsync();
        first.Service.SetUserKeybinding("lyre.test.alpha", TestKeys.CtrlB);
        first.Service.SwitchPreset(KeybindingPresetCatalog.ImageJPresetId);
        first.Service.SetUserKeybinding("lyre.test.beta", TestKeys.CtrlC);

        // Act
        await first.StopAsync();
        first.Dispose();
        var second = new KeybindingHarness(seed, configDirectory: temp.Path);
        await second.StartAsync();
        string restoredPreset = second.Service.CurrentPresetId;
        KeybindingEntry betaInImageJ = second.Service.FindByCommand("lyre.test.beta")!;
        second.Service.SwitchPreset(KeybindingPresetCatalog.DefaultPresetId);
        KeybindingEntry alphaInDefault = second.Service.FindByCommand("lyre.test.alpha")!;

        // Assert
        restoredPreset.Should().Be(KeybindingPresetCatalog.ImageJPresetId);
        betaInImageJ.Origin.Should().Be(KeybindingOrigin.UserBound);
        betaInImageJ.Shortcut.Should().Be(TestKeys.CtrlC);
        alphaInDefault.Origin.Should().Be(KeybindingOrigin.UserBound);
        alphaInDefault.Shortcut.Should().Be(TestKeys.CtrlB);
        await second.StopAsync();
        second.Dispose();
    }

    [Fact(DisplayName = "12.损坏文件使服务只读：查询只用默认、全部变更与预设切换抛只读异常、原文件不变")]
    public async Task Test012()
    {
        // Arrange
        using var temp = new TempDirectory();
        string path = Path.Combine(temp.Path, "shortcuts.toml");
        const string corrupt = "version = 1\ncurrent_preset = ";
        File.WriteAllText(path, corrupt);
        using var harness = new KeybindingHarness(
            seed: registry => registry.RegisterCommand(TestCommands.Create("lyre.test.alpha", TestKeys.F1)),
            configDirectory: temp.Path);
        await harness.StartAsync();
        IKeybindingService service = harness.Service;

        // Act
        KeybindingStoreStatus status = service.StoreStatus;
        Action[] mutations =
        [
            () => service.SetUserKeybinding("lyre.test.alpha", TestKeys.CtrlB),
            () => service.UnbindUserKeybinding("lyre.test.alpha"),
            () => service.ResetUserKeybinding("lyre.test.alpha"),
            () => service.ReplaceUserKeybinding("lyre.test.alpha", TestKeys.CtrlB),
            () => service.ResetAllUserKeybindings(),
            () => service.SwitchPreset(KeybindingPresetCatalog.ImageJPresetId),
        ];

        // Assert
        status.State.Should().Be(KeybindingStoreState.ReadOnly);
        status.DiagnosticCode.Should().Be("LYRE-KEY-005");
        status.BackupPath.Should().NotBeNull();
        File.Exists(status.BackupPath!).Should().BeTrue();
        service.CurrentPresetId.Should().Be(KeybindingPresetCatalog.DefaultPresetId);
        service.GetAll().Should().BeEquivalentTo(
        [
            new KeybindingEntry
            {
                CommandId = "lyre.test.alpha",
                Shortcut = TestKeys.F1,
                Scope = KeybindingScope.Global,
                Origin = KeybindingOrigin.Default,
                Status = KeybindingStatus.Effective,
            },
        ]);
        service.FindEffectiveByShortcut(TestKeys.F1)!.CommandId.Should().Be("lyre.test.alpha");
        foreach (Action mutation in mutations)
        {
            KeybindingStoreReadOnlyException exception = mutation.Should()
                .Throw<KeybindingStoreReadOnlyException>().Which;
            exception.DiagnosticCode.Should().Be("LYRE-KEY-005");
        }

        File.ReadAllText(path).Should().Be(corrupt);
        service.GetAll().Should().ContainSingle();
    }

    [Fact(DisplayName = "13.只读状态跨重启保持，删除原文件重启后恢复可写")]
    public async Task Test013()
    {
        // Arrange
        using var temp = new TempDirectory();
        string path = Path.Combine(temp.Path, "shortcuts.toml");
        const string corrupt = "version = 999\ncurrent_preset = \"lyre.default\"\n";
        File.WriteAllText(path, corrupt);
        Action<FakeCommandRegistry> seed = registry =>
            registry.RegisterCommand(TestCommands.Create("lyre.test.alpha", TestKeys.F1));

        var first = new KeybindingHarness(seed, configDirectory: temp.Path);
        await first.StartAsync();
        KeybindingStoreStatus firstStatus = first.Service.StoreStatus;
        await first.StopAsync();
        first.Dispose();

        var second = new KeybindingHarness(seed, configDirectory: temp.Path);
        await second.StartAsync();
        KeybindingStoreStatus secondStatus = second.Service.StoreStatus;
        await second.StopAsync();
        second.Dispose();

        // Act
        File.Delete(path);
        var recovered = new KeybindingHarness(seed, configDirectory: temp.Path);
        await recovered.StartAsync();
        KeybindingStoreStatus recoveredStatus = recovered.Service.StoreStatus;
        recovered.Service.SetUserKeybinding("lyre.test.alpha", TestKeys.CtrlB);

        // Assert
        firstStatus.State.Should().Be(KeybindingStoreState.ReadOnly);
        secondStatus.State.Should().Be(KeybindingStoreState.ReadOnly);
        secondStatus.DiagnosticCode.Should().Be("LYRE-KEY-005");
        recoveredStatus.State.Should().Be(KeybindingStoreState.Writable);
        recoveredStatus.DiagnosticCode.Should().BeNull();
        recoveredStatus.BackupPath.Should().BeNull();
        recovered.Service.CurrentPresetId.Should().Be(KeybindingPresetCatalog.DefaultPresetId);
        recovered.Service.FindEffectiveByShortcut(TestKeys.CtrlB)!.CommandId.Should().Be("lyre.test.alpha");
        File.Exists(path).Should().BeTrue();
        await recovered.StopAsync();
        recovered.Dispose();
    }

    [Fact(DisplayName = "14.文件含一条有效覆盖与一条非法记录时整份文件不加载，有效记录也不进入执行面")]
    public async Task Test014()
    {
        // Arrange
        using var temp = new TempDirectory();
        string path = Path.Combine(temp.Path, "shortcuts.toml");
        const string partial = """
            version = 1
            current_preset = "lyre.default"

            [[overrides]]
            preset = "lyre.default"
            command_id = "lyre.test.alpha"
            status = "Bound"
            key = "B"
            modifiers = ["Control"]
            scope = "Global"

            [[overrides]]
            preset = "lyre.default"
            command_id = "lyre.test.beta"
            status = "Bound"
            key = "NotAKey"
            modifiers = []
            scope = "Global"
            """;
        File.WriteAllText(path, partial);
        using var harness = new KeybindingHarness(
            seed: registry =>
            {
                registry.RegisterCommand(TestCommands.Create("lyre.test.alpha", TestKeys.F1));
                registry.RegisterCommand(TestCommands.Create("lyre.test.beta", TestKeys.F2));
            },
            configDirectory: temp.Path);
        await harness.StartAsync();

        // Act
        KeybindingEntry alpha = harness.Service.FindByCommand("lyre.test.alpha")!;
        KeybindingEntry beta = harness.Service.FindByCommand("lyre.test.beta")!;

        // Assert
        harness.Service.StoreStatus.State.Should().Be(KeybindingStoreState.ReadOnly);
        alpha.Origin.Should().Be(KeybindingOrigin.Default);
        alpha.Shortcut.Should().Be(TestKeys.F1);
        beta.Origin.Should().Be(KeybindingOrigin.Default);
        beta.Shortcut.Should().Be(TestKeys.F2);
        harness.Service.FindEffectiveByShortcut(TestKeys.CtrlB).Should().BeNull();
    }

    [Fact(DisplayName = "15.服务写入失败不修改内存与事件，原文件保持不变")]
    public async Task Test015()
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
        var recorder = new KeybindingEventRecorder();
        using IDisposable subscription = harness.Service.KeybindingsChanged.Subscribe(recorder);
        harness.Service.SetUserKeybinding("lyre.test.alpha", TestKeys.CtrlB);
        KeybindingChange initial = await recorder.NextAsync();
        initial.CommandId.Should().Be("lyre.test.alpha");
        string baseline = File.ReadAllText(harness.FilePath);
        store.SaveException = new KeybindingStoreException("写盘失败。", "LYRE-KEY-006");

        // Act
        Action failed = () => harness.Service.SetUserKeybinding("lyre.test.beta", TestKeys.CtrlC);

        // Assert
        failed.Should().Throw<KeybindingStoreException>().Which.DiagnosticCode.Should().Be("LYRE-KEY-006");
        harness.Service.FindByCommand("lyre.test.beta")!.Origin.Should().Be(KeybindingOrigin.Default);
        harness.Service.FindByCommand("lyre.test.beta")!.Shortcut.Should().Be(TestKeys.F2);
        File.ReadAllText(harness.FilePath).Should().Be(baseline);
        recorder.Received.Should().ContainSingle();

        // Act 2：清掉失败注入后，下一次成功变更的事件只包含该变更。
        store.SaveException = null;
        harness.Service.SetUserKeybinding("lyre.test.alpha", TestKeys.CtrlD);
        KeybindingChange marker = await recorder.NextAsync();

        // Assert 2
        marker.Should().Be(new KeybindingChange(
            KeybindingChangeKind.UserBindingChanged,
            "lyre.test.alpha",
            KeybindingPresetCatalog.DefaultPresetId));
        recorder.Received.Should().HaveCount(2);
    }

    [Fact(DisplayName = "16.并发写入按提交门串行化，全部覆盖都进入内存与文件")]
    public async Task Test016()
    {
        // Arrange
        using var temp = new TempDirectory();
        string[] commandIds =
        [
            "lyre.test.alpha",
            "lyre.test.beta",
            "lyre.test.gamma",
            "lyre.test.delta",
            "lyre.test.epsilon",
        ];
        KeyCombination[] shortcuts =
        [
            TestKeys.CtrlA,
            TestKeys.CtrlB,
            TestKeys.CtrlC,
            TestKeys.CtrlD,
            TestKeys.CtrlShiftS,
        ];
        Action<FakeCommandRegistry> seed = registry =>
        {
            foreach (string commandId in commandIds)
            {
                registry.RegisterCommand(TestCommands.Create(commandId));
            }
        };
        var first = new KeybindingHarness(seed, configDirectory: temp.Path);
        await first.StartAsync();

        // Act
        await Task.WhenAll(commandIds.Select((commandId, index) => Task.Run(
            () => first.Service.SetUserKeybinding(commandId, shortcuts[index]),
            TestContext.Current.CancellationToken)));
        await first.StopAsync();
        first.Dispose();
        var reloaded = new KeybindingHarness(seed, configDirectory: temp.Path);
        await reloaded.StartAsync();

        // Assert
        for (int index = 0; index < commandIds.Length; index++)
        {
            KeybindingEntry entry = reloaded.Service.FindByCommand(commandIds[index])!;
            entry.Origin.Should().Be(KeybindingOrigin.UserBound);
            entry.Status.Should().Be(KeybindingStatus.Effective);
            entry.Shortcut.Should().Be(shortcuts[index]);
        }

        await reloaded.StopAsync();
        reloaded.Dispose();
    }

    [Fact(DisplayName = "17.仅切换预设且无用户覆盖时保存的空覆盖文件可重新装载并恢复当前预设")]
    public async Task Test017()
    {
        // Arrange
        using var temp = new TempDirectory();
        Action<FakeCommandRegistry> seed = registry =>
            registry.RegisterCommand(TestCommands.Create("lyre.test.alpha", TestKeys.F1));
        var first = new KeybindingHarness(seed, configDirectory: temp.Path);
        await first.StartAsync();
        first.Service.SwitchPreset(KeybindingPresetCatalog.ImageJPresetId);
        await first.StopAsync();
        first.Dispose();

        // Act
        var second = new KeybindingHarness(seed, configDirectory: temp.Path);
        await second.StartAsync();

        // Assert
        second.Service.StoreStatus.State.Should().Be(KeybindingStoreState.Writable);
        second.Service.CurrentPresetId.Should().Be(KeybindingPresetCatalog.ImageJPresetId);
        second.Service.FindByCommand("lyre.test.alpha")!.Origin.Should().Be(KeybindingOrigin.Default);
        second.Service.FindEffectiveByShortcut(TestKeys.F1)!.CommandId.Should().Be("lyre.test.alpha");
        await second.StopAsync();
        second.Dispose();
    }

    [Fact(DisplayName = "18.修复未知版本文件为合法文件后重启恢复可写")]
    public async Task Test018()
    {
        // Arrange
        using var temp = new TempDirectory();
        string path = Path.Combine(temp.Path, "shortcuts.toml");
        File.WriteAllText(path, "version = 999\ncurrent_preset = \"lyre.default\"\n");
        Action<FakeCommandRegistry> seed = registry =>
            registry.RegisterCommand(TestCommands.Create("lyre.test.alpha", TestKeys.F1));
        var first = new KeybindingHarness(seed, configDirectory: temp.Path);
        await first.StartAsync();
        first.Service.StoreStatus.State.Should().Be(KeybindingStoreState.ReadOnly);
        await first.StopAsync();
        first.Dispose();

        // Act
        File.WriteAllText(path, "version = 1\ncurrent_preset = \"lyre.default\"\n");
        var repaired = new KeybindingHarness(seed, configDirectory: temp.Path);
        await repaired.StartAsync();

        // Assert
        repaired.Service.StoreStatus.State.Should().Be(KeybindingStoreState.Writable);
        repaired.Service.StoreStatus.DiagnosticCode.Should().BeNull();
        repaired.Service.CurrentPresetId.Should().Be(KeybindingPresetCatalog.DefaultPresetId);
        repaired.Service.FindEffectiveByShortcut(TestKeys.F1)!.CommandId.Should().Be("lyre.test.alpha");
        await repaired.StopAsync();
        repaired.Dispose();
    }
}
