using Cangming.PicoPlugins;
using Cangming.PicoPlugins.Core.Modules;
using FluentAssertions;
using ImageLyre.Contracts.Habits;
using ImageLyre.Contracts.Preferences;
using ImageLyre.Module.HabitService.Internal;
using Xunit;

namespace ImageLyre.Module.HabitService.Tests;

/// <summary>守住插件声明、默认路径、Build 实参覆盖与 OnDispose 刷盘。</summary>
public sealed class HabitServiceModuleTests : IDisposable
{
    private readonly string _rootDirectory;

    public HabitServiceModuleTests()
    {
        _rootDirectory = Path.Combine(
            Path.GetTempPath(),
            "ImageLyre.Tests",
            "habit-module-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_rootDirectory);
    }

    public void Dispose()
    {
        if (Directory.Exists(_rootDirectory))
            Directory.Delete(_rootDirectory, recursive: true);
    }

    [Fact(DisplayName = "1.插件声明为 lyre.module.habits 与「用户习惯服务」")]
    public void Test001()
    {
        // Arrange & Act
        var attribute = (PluginAttribute?)Attribute.GetCustomAttribute(
            typeof(HabitServiceModule), typeof(PluginAttribute));

        // Assert
        attribute.Should().NotBeNull();
        attribute!.Id.Should().Be("lyre.module.habits");
        attribute.Name.Should().Be("用户习惯服务");
    }

    [Fact(DisplayName = "2.模块是 BasePicoModule<IHabitService>，默认目录为 %LOCALAPPDATA%/ImageLyre 且文件名 habits.toml")]
    public void Test002()
    {
        // Arrange
        var module = new HabitServiceModule();
        string expectedDirectory = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "ImageLyre");

        // Act & Assert
        module.Should().BeAssignableTo<BasePicoModule<IHabitService>>();
        HabitServiceModule.DefaultConfigDirectory.Should().Be(expectedDirectory);
        DefaultHabitService.DefaultFileName.Should().Be("habits.toml");
    }

    [Fact(DisplayName = "3.Build 注入目录与文件名并产出习惯服务，重复求值返回同一实例")]
    public void Test003()
    {
        // Arrange
        var module = new HabitServiceModule();

        // Act
        IHabitService service = module.Build(_rootDirectory).Value;
        IHabitService again = module.Build(_rootDirectory).Value;

        // Assert
        service.Should().BeOfType<DefaultHabitService>()
            .Which.FilePath.Should().Be(Path.Combine(_rootDirectory, DefaultHabitService.DefaultFileName));
        again.Should().BeSameAs(service);
    }

    [Fact(DisplayName = "4.Build 实参覆盖目录与文件名，文件落在覆盖后的路径")]
    public void Test004()
    {
        // Arrange
        var module = new HabitServiceModule();
        const string customFileName = "custom-habits.toml";

        // Act
        IHabitService service = module.Build(_rootDirectory, customFileName).Value;
        service.RecordValue(new PreferenceKey("Width", "window"), 1024);
        service.Flush();

        // Assert
        File.Exists(Path.Combine(_rootDirectory, customFileName)).Should().BeTrue();
        File.Exists(Path.Combine(_rootDirectory, DefaultHabitService.DefaultFileName)).Should().BeFalse();
    }

    [Fact(DisplayName = "5.OnDispose 触发 Flush，未刷盘的内存值被写进文件并可重新读回")]
    public void Test005()
    {
        // Arrange
        var module = new HabitServiceModule();
        IHabitService service = module.Build(_rootDirectory).Value;
        service.RecordValue(new PreferenceKey("Width", "window"), 1280);
        string filePath = Path.Combine(_rootDirectory, DefaultHabitService.DefaultFileName);
        File.Exists(filePath).Should().BeFalse();

        // Act
        module.Dispose();

        // Assert
        File.Exists(filePath).Should().BeTrue();
        new DefaultHabitService(_rootDirectory)
            .GetValue(new PreferenceKey("Width", "window"), 0).Should().Be(1280);
    }

    [Fact(DisplayName = "6.未 Build 就释放不抛且不创建文件")]
    public void Test006()
    {
        // Arrange
        var module = new HabitServiceModule();

        // Act
        Action act = () => module.Dispose();

        // Assert
        act.Should().NotThrow();
        Directory.EnumerateFiles(_rootDirectory).Should().BeEmpty();
    }

    [Fact(DisplayName = "7.OnStartAsync 启动成功")]
    public async Task Test007()
    {
        // Arrange
        var module = new HabitServiceModule();

        // Act
        bool started = await module.StartServiceAsync();

        // Assert
        started.Should().BeTrue();
    }
}
