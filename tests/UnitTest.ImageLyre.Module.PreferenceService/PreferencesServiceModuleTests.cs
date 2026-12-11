using Cangming.PicoPlugins;
using Cangming.PicoPlugins.Core;
using Cangming.PicoPlugins.Core.Support;
using FluentAssertions;
using ImageLyre.Contracts.Preferences;
using ImageLyre.Module.PreferenceService.Internal;
using Xunit;

namespace ImageLyre.Module.PreferenceService.Tests;

/// <summary>守住插件声明、默认路径与 Build 的装载路径（注入 → 创建服务 → 扫描清单）。</summary>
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

    [Fact(DisplayName = "303.Build 用插件清单注册默认值并在注入目录下建文件")]
    public async Task Test303()
    {
        // Arrange
        var manager = new FakePluginManager(
            new FakeManifestPlugin(new ServiceTestManifest().ToRecordArray()));
        var module = new PreferencesServiceModule();
        await module.InjectAsync(new Lazy<IPluginManager>(() => manager));

        // Act
        IPreferencesService service = module.Build(_rootDirectory).Value;

        // Assert
        service.GetPreferenceValue<int>(TestPreferences.Count).Should().Be(7);
        service.GetPreferenceValue<AlignmentOrientation>(TestPreferences.Orientation)
            .Should().Be(AlignmentOrientation.Horizontal);
        File.Exists(Path.Combine(_rootDirectory, DefaultPreferenceInfo.DEFAULT_FILE_NAME)).Should().BeTrue();

        module.Dispose();
    }

    [Fact(DisplayName = "304.未注入插件管理器就求值时抛 InvalidOperationException 且点明原因")]
    public void Test304()
    {
        // Arrange
        var module = new PreferencesServiceModule();

        // Act
        Action act = () => _ = module.Build(_rootDirectory).Value;

        // Assert
        act.Should().Throw<InvalidOperationException>().WithMessage("*插件管理器*");
    }

    [Fact(DisplayName = "305.Build 实参覆盖目录与文件名，重复求值返回同一服务实例")]
    public async Task Test305()
    {
        // Arrange
        var manager = new FakePluginManager(
            new FakeManifestPlugin(new ServiceTestManifest().ToRecordArray()));
        var module = new PreferencesServiceModule();
        await module.InjectAsync(new Lazy<IPluginManager>(() => manager));
        const string customFileName = "custom-preferences.toml";

        // Act
        Lazy<IPreferencesService> lazy = module.Build(_rootDirectory, customFileName);
        var first = lazy.Value;
        var second = lazy.Value;

        // Assert
        first.Should().BeSameAs(second);
        File.Exists(Path.Combine(_rootDirectory, customFileName)).Should().BeTrue();
        File.Exists(Path.Combine(_rootDirectory, DefaultPreferenceInfo.DEFAULT_FILE_NAME)).Should().BeFalse();

        module.Dispose();
    }

    [Fact(DisplayName = "306.释放后再建服务仍能读回修改过的值")]
    public async Task Test306()
    {
        // Arrange
        var records = new ServiceTestManifest().ToRecordArray();
        var manager = new FakePluginManager(new FakeManifestPlugin(records));
        var module = new PreferencesServiceModule();
        await module.InjectAsync(new Lazy<IPluginManager>(() => manager));
        IPreferencesService service = module.Build(_rootDirectory).Value;
        service.ModifyPreferenceValue(TestPreferences.Count, 5);

        // Act
        module.Dispose();

        var reloaded = new DefaultPreferencesService(_rootDirectory);
        reloaded.Initialize([new FakeManifestPlugin(records)]);

        // Assert
        reloaded.GetPreferenceValue<int>(TestPreferences.Count).Should().Be(5);

        reloaded.Dispose();
    }
}
