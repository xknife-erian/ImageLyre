using Cangming.PicoPlugins;
using Cangming.PicoPlugins.Core;
using Cangming.PicoPlugins.Core.Support;
using FluentAssertions;
using ImageLyre.Contracts.Preferences;
using ImageLyre.Module.PreferenceService.Internal;
using Tomlyn;
using Xunit;

namespace ImageLyre.Module.PreferenceService.Tests;

/// <summary>守住插件声明、默认路径、上下文路径覆盖与 Module 的装载、停止和兜底落盘路径。</summary>
public sealed class PreferencesServiceModuleTests : IDisposable
{
    private readonly string _rootDirectory;

    public PreferencesServiceModuleTests()
    {
        _rootDirectory = Path.Combine(
            Path.GetTempPath(),
            "ImageLyre.Tests",
            "preference-module-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_rootDirectory);
    }

    public void Dispose()
    {
        if (Directory.Exists(_rootDirectory))
            Directory.Delete(_rootDirectory, recursive: true);
    }

    private PreferencesServiceModule CreateModule(string? fileName = null)
    {
        var context = fileName is null
            ? new PreferencesServiceModuleContext(_rootDirectory)
            : new PreferencesServiceModuleContext(_rootDirectory, fileName);

        return new PreferencesServiceModule(context);
    }

    [Fact(DisplayName = "301.插件声明为 lyre.module.preferences 与「首选项服务」")]
    public void Test301()
    {
        // Arrange & Act
        var attribute = (PluginAttribute?)Attribute.GetCustomAttribute(
            typeof(PreferencesServiceModule),
            typeof(PluginAttribute));

        // Assert
        attribute.Should().NotBeNull();
        attribute!.Id.Should().Be("lyre.module.preferences");
        attribute.Name.Should().Be("首选项服务");
    }

    [Fact(DisplayName = "302.模块实现 ISupportUsingPlugin，默认目录为 %APPDATA%/ImageLyre 且文件名固定")]
    public void Test302()
    {
        // Arrange
        var module = new PreferencesServiceModule();
        var expectedDirectory = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "ImageLyre");

        // Act & Assert
        module.Should().BeAssignableTo<ISupportUsingPlugin>();
        PreferencesServiceModule.DefaultConfigDirectory.Should().Be(expectedDirectory);
        DefaultPreferenceInfo.DEFAULT_FILE_NAME.Should().Be("app-preferences.toml");
    }

    [Fact(DisplayName = "303.Module 用插件清单注册默认值并在注入目录下建文件")]
    public async Task Test303()
    {
        // Arrange
        var manager = new FakePluginManager(
            new FakeManifestPlugin(new ServiceTestManifest().ToRecordArray()));
        var module = CreateModule();
        await module.InjectAsync(new Lazy<IPluginManager>(() => manager));

        // Act
        IPreferencesService service = module.Build().Value;

        // Assert
        service.GetPreferenceValue<int>(TestPreferences.Count).Should().Be(7);
        service.GetPreferenceValue<AlignmentOrientation>(TestPreferences.Orientation)
            .Should().Be(AlignmentOrientation.Horizontal);
        File.Exists(Path.Combine(_rootDirectory, DefaultPreferenceInfo.DEFAULT_FILE_NAME)).Should().BeTrue();

        module.Dispose();
    }

    [Fact(DisplayName = "304.未注入插件管理器就求值 Module 时抛 InvalidOperationException 且不创建文件")]
    public void Test304()
    {
        // Arrange
        var module = CreateModule();

        // Act
        Action act = () => _ = module.Build().Value;

        // Assert
        act.Should().Throw<InvalidOperationException>().WithMessage("*插件管理器*");
        Directory.EnumerateFiles(_rootDirectory).Should().BeEmpty();

        module.Dispose();
    }

    [Fact(DisplayName = "305.上下文覆盖目录与文件名，重复 Build().Value 返回同一服务实例")]
    public async Task Test305()
    {
        // Arrange
        var manager = new FakePluginManager(
            new FakeManifestPlugin(new ServiceTestManifest().ToRecordArray()));
        var module = CreateModule("custom-preferences.toml");
        await module.InjectAsync(new Lazy<IPluginManager>(() => manager));

        // Act
        IPreferencesService first = module.Build().Value;
        IPreferencesService second = module.Build().Value;

        // Assert
        first.Should().BeSameAs(second);
        File.Exists(Path.Combine(_rootDirectory, "custom-preferences.toml")).Should().BeTrue();
        File.Exists(Path.Combine(_rootDirectory, DefaultPreferenceInfo.DEFAULT_FILE_NAME)).Should().BeFalse();

        module.Dispose();
    }

    [Fact(DisplayName = "306.释放后再建服务仍能读回修改过的值")]
    public async Task Test306()
    {
        // Arrange
        var records = new ServiceTestManifest().ToRecordArray();
        var manager = new FakePluginManager(new FakeManifestPlugin(records));
        var module = CreateModule();
        await module.InjectAsync(new Lazy<IPluginManager>(() => manager));
        IPreferencesService service = module.Build().Value;
        service.ModifyPreferenceValue(TestPreferences.Count, 5);

        // Act
        module.Dispose();

        var reloaded = new DefaultPreferencesService(_rootDirectory);
        reloaded.Initialize([new FakeManifestPlugin(records)]);

        // Assert
        reloaded.GetPreferenceValue<int>(TestPreferences.Count).Should().Be(5);

        reloaded.Dispose();
    }

    [Fact(DisplayName = "307.OnStopAsync 让服务落盘，删除文件后重新写出当前内存值")]
    public async Task Test307()
    {
        // Arrange
        var manager = new FakePluginManager(
            new FakeManifestPlugin(new ServiceTestManifest().ToRecordArray()));
        var module = CreateModule();
        await module.InjectAsync(new Lazy<IPluginManager>(() => manager));
        IPreferencesService service = module.Build().Value;
        string filePath = Path.Combine(_rootDirectory, DefaultPreferenceInfo.DEFAULT_FILE_NAME);
        service.ModifyPreferenceValue(TestPreferences.Count, 5);
        File.Delete(filePath);

        // Act
        bool stopped = await module.StopServiceAsync();

        // Assert
        stopped.Should().BeTrue();
        File.Exists(filePath).Should().BeTrue();
        File.ReadAllText(filePath).Should().Contain("count = 5");

        module.Dispose();
    }

    [Fact(DisplayName = "308.Stop×2 幂等，第二次停止不改变首次停止写出的文件")]
    public async Task Test308()
    {
        // Arrange
        var manager = new FakePluginManager(
            new FakeManifestPlugin(new ServiceTestManifest().ToRecordArray()));
        var module = CreateModule();
        await module.InjectAsync(new Lazy<IPluginManager>(() => manager));
        IPreferencesService service = module.Build().Value;
        string filePath = Path.Combine(_rootDirectory, DefaultPreferenceInfo.DEFAULT_FILE_NAME);
        service.ModifyPreferenceValue(TestPreferences.Count, 6);
        File.Delete(filePath);

        // Act
        bool firstStop = await module.StopServiceAsync();
        string afterFirstStop = File.ReadAllText(filePath);
        bool secondStop = await module.StopServiceAsync();
        string afterSecondStop = File.ReadAllText(filePath);

        // Assert
        firstStop.Should().BeTrue();
        secondStop.Should().BeTrue();
        afterSecondStop.Should().Be(afterFirstStop);
        File.Exists(filePath).Should().BeTrue();

        module.Dispose();
    }

    [Fact(DisplayName = "309.OnDispose 兜底落盘，删除文件后重新写出当前内存值")]
    public async Task Test309()
    {
        // Arrange
        var manager = new FakePluginManager(
            new FakeManifestPlugin(new ServiceTestManifest().ToRecordArray()));
        var module = CreateModule();
        await module.InjectAsync(new Lazy<IPluginManager>(() => manager));
        IPreferencesService service = module.Build().Value;
        string filePath = Path.Combine(_rootDirectory, DefaultPreferenceInfo.DEFAULT_FILE_NAME);
        service.ModifyPreferenceValue(TestPreferences.Count, 8);
        File.Delete(filePath);

        // Act
        module.Dispose();

        // Assert
        File.Exists(filePath).Should().BeTrue();
        File.ReadAllText(filePath).Should().Contain("count = 8");
    }

    [Fact(DisplayName = "310.初始化失败不缓存异常，修复损坏文件后可重新求值")]
    public async Task Test310()
    {
        // Arrange
        var manager = new FakePluginManager(
            new FakeManifestPlugin(new ServiceTestManifest().ToRecordArray()));
        string filePath = Path.Combine(_rootDirectory, DefaultPreferenceInfo.DEFAULT_FILE_NAME);
        File.WriteAllText(filePath, "[Test\ncount = 1\n");
        var module = CreateModule();
        await module.InjectAsync(new Lazy<IPluginManager>(() => manager));
        Action first = () => _ = module.Build().Value;
        first.Should().Throw<TomlException>();
        File.Delete(filePath);

        // Act
        IPreferencesService service = module.Build().Value;

        // Assert
        service.GetPreferenceValue<int>(TestPreferences.Count).Should().Be(7);
        File.Exists(filePath).Should().BeTrue();

        module.Dispose();
    }

    [Fact(DisplayName = "311.启动与停止不提前创建服务，首次取用前不落盘")]
    public async Task Test311()
    {
        // Arrange
        var manager = new FakePluginManager(
            new FakeManifestPlugin(new ServiceTestManifest().ToRecordArray()));
        var module = CreateModule();
        await module.InjectAsync(new Lazy<IPluginManager>(() => manager));

        // Act
        bool started = await module.StartServiceAsync();
        bool stopped = await module.StopServiceAsync();

        // Assert
        started.Should().BeTrue();
        stopped.Should().BeTrue();
        Directory.EnumerateFiles(_rootDirectory).Should().BeEmpty();

        module.Dispose();
        Directory.EnumerateFiles(_rootDirectory).Should().BeEmpty();
    }
}
