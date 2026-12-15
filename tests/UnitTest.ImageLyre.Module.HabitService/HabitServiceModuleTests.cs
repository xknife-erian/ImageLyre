using Cangming.PicoPlugins;
using Cangming.PicoPlugins.Core.Modules;
using FluentAssertions;
using ImageLyre.Contracts.Habits;
using ImageLyre.Module.HabitService.Internal;
using Xunit;

namespace ImageLyre.Module.HabitService.Tests;

/// <summary>守住插件声明、默认路径、上下文路径覆盖、Module 单实例与停止/兜底刷盘。</summary>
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

    private HabitServiceModule CreateModule(string? fileName = null)
    {
        var context = fileName is null
            ? new HabitServiceModuleContext(_rootDirectory)
            : new HabitServiceModuleContext(_rootDirectory, fileName);

        return new HabitServiceModule(context);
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

    [Fact(DisplayName = "3.上下文目录与文件名产出习惯服务，重复 Build().Value 返回同一实例")]
    public void Test003()
    {
        // Arrange
        var module = CreateModule();

        // Act
        IHabitService service = module.Build().Value;
        IHabitService again = module.Build().Value;

        // Assert
        service.Should().BeOfType<DefaultHabitService>()
            .Which.FilePath.Should().Be(Path.Combine(_rootDirectory, DefaultHabitService.DefaultFileName));
        again.Should().BeSameAs(service);

        module.Dispose();
    }

    [Fact(DisplayName = "4.上下文覆盖目录与文件名，文件落在覆盖后的路径")]
    public void Test004()
    {
        // Arrange
        var module = CreateModule("custom-habits.toml");

        // Act
        IHabitService service = module.Build().Value;
        service.RecordValue(new HabitKey("Width", "window"), 1024);
        service.Flush();

        // Assert
        File.Exists(Path.Combine(_rootDirectory, "custom-habits.toml")).Should().BeTrue();
        File.Exists(Path.Combine(_rootDirectory, DefaultHabitService.DefaultFileName)).Should().BeFalse();

        module.Dispose();
    }

    [Fact(DisplayName = "5.OnDispose 触发 Flush，未刷盘的内存值被写进文件并可重新读回")]
    public void Test005()
    {
        // Arrange
        var module = CreateModule();
        IHabitService service = module.Build().Value;
        service.RecordValue(new HabitKey("Width", "window"), 1280);
        string filePath = Path.Combine(_rootDirectory, DefaultHabitService.DefaultFileName);
        File.Exists(filePath).Should().BeFalse();

        // Act
        module.Dispose();

        // Assert
        File.Exists(filePath).Should().BeTrue();
        new DefaultHabitService(_rootDirectory)
            .GetValue(new HabitKey("Width", "window"), 0).Should().Be(1280);
    }

    [Fact(DisplayName = "6.未取用服务就释放不抛且不创建文件")]
    public void Test006()
    {
        // Arrange
        var module = CreateModule();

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
        var module = CreateModule();

        // Act
        bool started = await module.StartServiceAsync();

        // Assert
        started.Should().BeTrue();

        module.Dispose();
    }

    [Fact(DisplayName = "8.OnStopAsync 让服务刷盘，未刷盘的内存值写进文件并可重新读回")]
    public async Task Test008()
    {
        // Arrange
        var module = CreateModule();
        IHabitService service = module.Build().Value;
        service.RecordValue(new HabitKey("Width", "window"), 1440);
        string filePath = Path.Combine(_rootDirectory, DefaultHabitService.DefaultFileName);
        File.Exists(filePath).Should().BeFalse();

        // Act
        bool stopped = await module.StopServiceAsync();

        // Assert
        stopped.Should().BeTrue();
        File.Exists(filePath).Should().BeTrue();
        new DefaultHabitService(_rootDirectory)
            .GetValue(new HabitKey("Width", "window"), 0).Should().Be(1440);

        module.Dispose();
    }

    [Fact(DisplayName = "9.Stop×2 幂等，第二次停止不改变首次停止写出的文件")]
    public async Task Test009()
    {
        // Arrange
        var module = CreateModule();
        IHabitService service = module.Build().Value;
        service.RecordValue(new HabitKey("Width", "window"), 1600);
        string filePath = Path.Combine(_rootDirectory, DefaultHabitService.DefaultFileName);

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

    [Fact(DisplayName = "10.启动与停止不提前创建服务，首次取用前不落盘")]
    public async Task Test010()
    {
        // Arrange
        var module = CreateModule();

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

    [Fact(DisplayName = "11.上下文路径为空或传给模块的上下文为空时构造明确失败")]
    public void Test011()
    {
        // Arrange & Act
        Action blankDirectory = () => _ = new HabitServiceModuleContext(" ");
        Action blankFileName = () => _ = new HabitServiceModuleContext(_rootDirectory, " ");
        Action nullContext = () => _ = new HabitServiceModule(null!);

        // Assert
        blankDirectory.Should().Throw<ArgumentException>();
        blankFileName.Should().Throw<ArgumentException>();
        nullContext.Should().Throw<ArgumentNullException>();
        Directory.EnumerateFiles(_rootDirectory).Should().BeEmpty();
    }
}
