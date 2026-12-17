using FluentAssertions;
using ImageLyre.Contracts.Preferences;
using ImageLyre.Module.PreferenceService.Errors;
using ImageLyre.Module.PreferenceService.Internal;
using Tomlyn;
using Xunit;

namespace ImageLyre.Module.PreferenceService.Tests;

/// <summary>守住首选项服务在默认值、TOML 往返、重复键、损坏文件、未知键清理、选项板筛选与原子写上的行为。</summary>
public sealed class DefaultPreferencesServiceTests : IDisposable
{
    private readonly string _rootDirectory;
    private readonly string _filePath;

    public DefaultPreferencesServiceTests()
    {
        _rootDirectory = Path.Combine(
            Path.GetTempPath(),
            "ImageLyre.Tests",
            "preference-service-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_rootDirectory);
        _filePath = Path.Combine(_rootDirectory, DefaultPreferenceInfo.DEFAULT_FILE_NAME);
    }

    public void Dispose()
    {
        if (Directory.Exists(_rootDirectory))
            Directory.Delete(_rootDirectory, recursive: true);
    }

    private DefaultPreferencesService CreateService() => new(_rootDirectory);

    /// <summary>构造一个只提供标准清单的服务，已注册 <see cref="ServiceTestManifest"/> 的全部记录。</summary>
    private DefaultPreferencesService CreateInitializedService()
    {
        var service = CreateService();
        service.Initialize([new FakeManifestPlugin(new ServiceTestManifest().ToRecordArray())]);

        return service;
    }

    [Fact(DisplayName = "1.空目录首次构造即建文件，未改动的项按默认值返回")]
    public void Test001()
    {
        // Arrange
        var service = CreateService();

        // Act
        service.Initialize([new FakeManifestPlugin(new ServiceTestManifest().ToRecordArray())]);

        // Assert
        File.Exists(_filePath).Should().BeTrue();
        service.GetPreferenceValue<int>(TestPreferences.Count).Should().Be(7);
        service.GetPreferenceValue<bool>(TestPreferences.Flag).Should().BeFalse();
        service.GetPreferenceValue<string>(TestPreferences.Title).Should().Be("默认标题");
        service.GetPreferenceValue<AlignmentOrientation>(TestPreferences.Orientation)
            .Should().Be(AlignmentOrientation.Horizontal);
        service.GetPreferenceValue<PreferenceSampleOptions>(TestPreferences.Options).Should().BeEquivalentTo(
            new PreferenceSampleOptions { Width = 10, Title = "默认", Ratio = 1.5 });

        service.Dispose();
    }

    [Fact(DisplayName = "2.bool/int/string/enum/复杂对象修改后重新加载仍取回新值，TOML 里枚举存字符串")]
    public void Test002()
    {
        // Arrange
        var records = new ServiceTestManifest().ToRecordArray();
        var service = CreateService();
        service.Initialize([new FakeManifestPlugin(records)]);
        var options = new PreferenceSampleOptions { Width = 20, Title = "改过", Ratio = 2.5 };

        // Act
        service.ModifyPreferenceValue(TestPreferences.Count, 42);
        service.ModifyPreferenceValue(TestPreferences.Flag, true);
        service.ModifyPreferenceValue(TestPreferences.Title, "改过的标题");
        service.ModifyPreferenceValue(TestPreferences.Orientation, AlignmentOrientation.Vertical);
        service.ModifyPreferenceValue(TestPreferences.Options, options);

        // 写入即落盘：不等释放，文件里就应当已经有新值
        var persisted = File.ReadAllText(_filePath);
        service.Dispose();

        var reloaded = CreateService();
        reloaded.Initialize([new FakeManifestPlugin(records)]);

        // Assert
        persisted.Should()
            .Contain("count = 42")
            .And.Contain("flag = true")
            .And.Contain("title = \"改过的标题\"")
            .And.Contain("orientation = \"Vertical\"");

        reloaded.GetPreferenceValue<int>(TestPreferences.Count).Should().Be(42);
        reloaded.GetPreferenceValue<bool>(TestPreferences.Flag).Should().BeTrue();
        reloaded.GetPreferenceValue<string>(TestPreferences.Title).Should().Be("改过的标题");
        reloaded.GetPreferenceValue<AlignmentOrientation>(TestPreferences.Orientation)
            .Should().Be(AlignmentOrientation.Vertical);
        reloaded.GetPreferenceValue<PreferenceSampleOptions>(TestPreferences.Options)
            .Should().BeEquivalentTo(options);

        reloaded.Dispose();
    }

    [Fact(DisplayName = "3.已知问题：注册默认记录时重建表会清空未声明的键")]
    public void Test003()
    {
        // Arrange：文件里既有已声明的 count，也有谁都没声明的 notDeclared
        File.WriteAllText(_filePath, """
            [Test]
            count = 1
            notDeclared = "keep me"
            """);
        var service = CreateService();

        // Act
        service.Initialize([new FakeManifestPlugin(new ServiceTestManifest().ToRecordArray())]);

        // Assert：已声明的值被保留，未声明的键在 RebuildTomlTable 里被清掉
        service.GetPreferenceValue<int>(TestPreferences.Count).Should().Be(1);
        service.GetPreferenceKeys().Select(key => key.ToString()).Should().NotContain("[Test.notDeclared]");
        File.ReadAllText(_filePath).Should().NotContain("notDeclared");

        // 已知问题，后续修：重建应当只覆盖已声明键，保留未知键，否则卸载插件会丢它写入的偏好。
        service.Dispose();
    }

    [Fact(DisplayName = "4.已知问题：损坏 TOML 构造即抛 TomlException，不留档也不回落默认值")]
    public void Test004()
    {
        // Arrange
        File.WriteAllText(_filePath, "[Test\ncount = 1\n");

        // Act
        Action act = () => CreateService();

        // Assert：待修——应当改名留档并回落默认值，而不是让启动直接失败
        act.Should().Throw<TomlException>();
        File.Exists(_filePath).Should().BeTrue();
        Directory.EnumerateFiles(_rootDirectory).Should().ContainSingle().Which.Should().Be(_filePath);
    }

    [Fact(DisplayName = "5.连续保存用临时文件原子替换，目录里只剩首选项文件、无 .tmp 残留")]
    public void Test005()
    {
        // Arrange
        var service = CreateInitializedService();

        // Act
        service.ModifyPreferenceValue(TestPreferences.Count, 11);
        service.ModifyPreferenceValue(TestPreferences.Count, 12);

        // Assert
        service.GetPreferenceValue<int>(TestPreferences.Count).Should().Be(12);
        File.ReadAllText(_filePath).Should().Contain("count = 12");
        Directory.EnumerateFiles(_rootDirectory).Should().ContainSingle().Which.Should().Be(_filePath);
        Directory.EnumerateFiles(_rootDirectory).Should()
            .NotContain(path => Path.GetFileName(path).Contains(".tmp-", StringComparison.Ordinal));

        service.Dispose();
    }

    [Fact(DisplayName = "6.选项板筛选只返回标记为进入选项板的项")]
    public void Test006()
    {
        // Arrange
        var service = CreateInitializedService();

        // Act
        var oriented = service.GetAllPaletteOrientedPreferences()
            .Select(preference => preference.PreferenceKey.ToString())
            .ToArray();
        var orientedKeys = service.GetAllPaletteOrientedPreferenceKeys()
            .Select(key => key.ToString())
            .ToArray();

        // Assert：PlainValue 显式标为不进选项板，NoPalette 没有选项板参数，两者都不出现在结果里
        oriented.Should().BeEquivalentTo(["[Test.boolValue]"]);
        orientedKeys.Should().BeEquivalentTo(["[Test.boolValue]"]);

        service.Dispose();
    }

    [Fact(DisplayName = "7.未注册键写入抛异常，放开运行期新增后可写入并读回")]
    public void Test007()
    {
        // Arrange
        var service = CreateInitializedService();
        var unknownKey = new PreferenceKey("unknown", TestPreferences.GroupNames);

        // Act
        Action act = () => service.ModifyPreferenceValue(unknownKey, 1);

        // Assert
        act.Should().Throw<InvalidOperationException>().WithMessage("*[Test.unknown]*");

        service.CanAddPreferencesAtRuntime = true;
        service.ModifyPreferenceValue(unknownKey, 1);

        service.GetPreferenceValue<int>(unknownKey).Should().Be(1);
        File.ReadAllText(_filePath).Should().Contain("unknown = 1");

        service.Dispose();
    }

    [Fact(DisplayName = "8.两个清单声明同一个键时注册抛异常且消息带键名")]
    public void Test008()
    {
        // Arrange
        var service = CreateService();
        var first = new FakeManifestPlugin(new DefaultPreferenceRecord(TestPreferences.Count, 1));
        var second = new FakeManifestPlugin(new DefaultPreferenceRecord(TestPreferences.Count, 2));

        // Act
        Action act = () => service.Initialize([first, second]);

        // Assert
        act.Should().Throw<InvalidOperationException>().WithMessage("*[Test.count]*");
        service.GetPreferences().Should().BeEmpty();

        service.Dispose();
    }

    [Fact(DisplayName = "9.写入成功触发一次更新事件，携带同一个键与新旧值")]
    public void Test009()
    {
        // Arrange
        var service = CreateInitializedService();
        var events = new List<PreferencesChangedEventArgs>();
        service.PreferenceUpdated += (_, args) => events.Add(args);
        var countKey = TestPreferences.Count;

        // Act
        service.ModifyPreferenceValue(countKey, 8);

        // Assert
        events.Should().ContainSingle();
        events[0].Key.Should().BeSameAs(countKey);
        events[0].OldValue.Should().Be(7);
        events[0].NewValue.Should().Be(8);

        service.Dispose();
    }

    [Fact(DisplayName = "10.写入与表中现有值相同的值不触发更新事件")]
    public void Test010()
    {
        // Arrange：注册完成后表里 count 已是 7，再写 7 属于无变化
        var service = CreateInitializedService();
        var events = new List<PreferencesChangedEventArgs>();
        service.PreferenceUpdated += (_, args) => events.Add(args);

        // Act
        service.ModifyPreferenceValue(TestPreferences.Count, 7);

        // Assert
        events.Should().BeEmpty();

        service.Dispose();
    }

    [Fact(DisplayName = "11.读取未注册的键抛异常且消息带键名")]
    public void Test011()
    {
        // Arrange
        var service = CreateInitializedService();

        // Act
        Action act = () => service.GetPreferenceValue<int>(new PreferenceKey("missing", TestPreferences.GroupNames));

        // Assert
        act.Should().Throw<InvalidOperationException>().WithMessage("*[Test.missing]*");

        service.Dispose();
    }

    [Fact(DisplayName = "12.值无法转换成目标类型时抛 PreferenceConversionException 且消息带键名")]
    public void Test012()
    {
        // Arrange
        var service = CreateInitializedService();

        // Act
        Action act = () => service.GetPreferenceValue<Guid>(TestPreferences.Title);

        // Assert
        act.Should().Throw<PreferenceConversionException>().WithMessage("*[Test.title]*");

        service.Dispose();
    }

    [Fact(DisplayName = "13.TryGetPreference 对已注册键返回实例、对未注册键返回 false 且不给实例")]
    public void Test013()
    {
        // Arrange
        var service = CreateInitializedService();

        // Act
        var found = service.TryGetPreference(TestPreferences.Count, out var preference);
        var missing = service.TryGetPreference(new PreferenceKey("missing", TestPreferences.GroupNames), out var none);

        // Assert
        found.Should().BeTrue();
        preference.Should().NotBeNull();
        preference!.DefaultValue.Should().Be(7);
        missing.Should().BeFalse();
        none.Should().BeNull();

        service.Dispose();
    }

    [Fact(DisplayName = "14.MultiModifyPreference 逐项写入并返回 true，读回值全部生效")]
    public void Test014()
    {
        // Arrange
        var service = CreateInitializedService();
        var countKey = TestPreferences.Count;
        var flagKey = TestPreferences.Flag;
        var batch = new[]
        {
            new Preference(countKey, 7, new PreferenceSourceParams(), new DefaultPreferencePaletteParams(countKey))
            {
                CurrentValue = 3,
            },
            new Preference(flagKey, false, new PreferenceSourceParams(), new DefaultPreferencePaletteParams(flagKey))
            {
                CurrentValue = true,
            },
        };

        // Act
        var modified = service.MultiModifyPreference(batch);

        // Assert
        modified.Should().BeTrue();
        service.GetPreferenceValue<int>(countKey).Should().Be(3);
        service.GetPreferenceValue<bool>(flagKey).Should().BeTrue();

        service.Dispose();
    }

    [Fact(DisplayName = "15.Initialize 只生效一次，重复调用不把已修改的值覆盖回默认值")]
    public void Test015()
    {
        // Arrange
        var records = new ServiceTestManifest().ToRecordArray();
        var plugins = new[] { new FakeManifestPlugin(records) };
        var service = CreateService();
        service.Initialize(plugins);
        service.ModifyPreferenceValue(TestPreferences.Count, 99);

        // Act
        service.Initialize(plugins);

        // Assert
        service.GetPreferenceValue<int>(TestPreferences.Count).Should().Be(99);

        service.Dispose();
    }

    [Fact(DisplayName = "16.首选项文件路径被目录占据时构造不抛，内存可读写且保存不抛")]
    public void Test016()
    {
        // Arrange
        Directory.CreateDirectory(_filePath);
        DefaultPreferencesService? service = null;

        // Act
        Action create = () => service = CreateService();

        // Assert
        create.Should().NotThrow();
        service.Should().NotBeNull();
        service!.Initialize([new FakeManifestPlugin(new ServiceTestManifest().ToRecordArray())]);
        service.ModifyPreferenceValue(TestPreferences.Count, 42);
        service.GetPreferenceValue<int>(TestPreferences.Count).Should().Be(42);
        Directory.Exists(_filePath).Should().BeTrue();
        Action dispose = () => service.Dispose();
        dispose.Should().NotThrow();
    }

    [Fact(DisplayName = "17.父路径是文件导致目录创建失败时构造不抛，内存可读写且后续保存不抛")]
    public void Test017()
    {
        // Arrange
        string blockedParent = Path.Combine(_rootDirectory, "blocked-parent");
        File.WriteAllText(blockedParent, "not a directory");
        DefaultPreferencesService? service = null;

        // Act
        Action create = () => service = new DefaultPreferencesService(blockedParent);

        // Assert
        create.Should().NotThrow();
        service.Should().NotBeNull();
        service!.Initialize([new FakeManifestPlugin(new ServiceTestManifest().ToRecordArray())]);
        service.ModifyPreferenceValue(TestPreferences.Title, "内存标题");
        service.GetPreferenceValue<string>(TestPreferences.Title).Should().Be("内存标题");
        File.Exists(blockedParent).Should().BeTrue();
        Action dispose = () => service.Dispose();
        dispose.Should().NotThrow();
    }

    [Fact(DisplayName = "18.首选项文件被独占打开导致读取失败时构造不抛，释放后内存与保存可用")]
    public void Test018()
    {
        // Arrange
        File.WriteAllText(_filePath, "[Test]\ncount = 1\n");
        DefaultPreferencesService? service = null;

        // Act
        using (var stream = new FileStream(_filePath, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            Action create = () => service = CreateService();
            create.Should().NotThrow();
        }

        // Assert
        service.Should().NotBeNull();
        service!.Initialize([new FakeManifestPlugin(new ServiceTestManifest().ToRecordArray())]);
        service.ModifyPreferenceValue(TestPreferences.Count, 42);
        service.GetPreferenceValue<int>(TestPreferences.Count).Should().Be(42);
        File.ReadAllText(_filePath).Should().Contain("count = 42");
        Action dispose = () => service.Dispose();
        dispose.Should().NotThrow();
    }

    [Fact(DisplayName = "19.ResetPreferencesFile 在文件路径被目录占据时返回 false 且不抛")]
    public void Test019()
    {
        // Arrange
        Directory.CreateDirectory(_filePath);
        var service = CreateService();
        bool resetResult = true;

        // Act
        Action reset = () => resetResult = service.ResetPreferencesFile();

        // Assert
        reset.Should().NotThrow();
        resetResult.Should().BeFalse();
        Directory.Exists(_filePath).Should().BeTrue();
        File.Exists(_filePath).Should().BeFalse();
        service.Dispose();
    }
}
