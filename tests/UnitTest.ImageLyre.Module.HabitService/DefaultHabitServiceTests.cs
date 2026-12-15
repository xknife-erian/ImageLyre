using FluentAssertions;
using ImageLyre.Contracts.Preferences;
using ImageLyre.Module.HabitService.Internal;
using Xunit;

namespace ImageLyre.Module.HabitService.Tests;

/// <summary>守住习惯服务的内存标记、显式刷盘、TOML 往返、分组路径、损坏留档与重置口径。</summary>
public sealed class DefaultHabitServiceTests : IDisposable
{
    private readonly string _rootDirectory;
    private readonly string _filePath;

    public DefaultHabitServiceTests()
    {
        _rootDirectory = Path.Combine(
            Path.GetTempPath(),
            "ImageLyre.Tests",
            "habit-service-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_rootDirectory);
        _filePath = Path.Combine(_rootDirectory, DefaultHabitService.DefaultFileName);
    }

    public void Dispose()
    {
        if (Directory.Exists(_rootDirectory))
            Directory.Delete(_rootDirectory, recursive: true);
    }

    private enum SampleMode
    {
        Alpha,
        Beta,
    }

    private DefaultHabitService CreateService() => new(_rootDirectory);

    private static PreferenceKey Key(string key, params string[] groups) => new(key, groups);

    [Fact(DisplayName = "1.缺文件时读取返回默认值，TryGetValue 为 false，构造与空 Flush 都不创建文件")]
    public void Test001()
    {
        // Arrange
        DefaultHabitService service = CreateService();

        // Act
        int width = service.GetValue(Key("Width", "window"), 1280);
        bool hit = service.TryGetValue(Key("Width", "window"), out int stored);
        service.Flush();

        // Assert
        width.Should().Be(1280);
        hit.Should().BeFalse();
        stored.Should().Be(0);
        File.Exists(_filePath).Should().BeFalse();
    }

    [Fact(DisplayName = "2.RecordValue 后立即读到新值，但 Flush 前不产生文件")]
    public void Test002()
    {
        // Arrange
        DefaultHabitService service = CreateService();

        // Act
        service.RecordValue(Key("Width", "window"), 1280);

        // Assert
        service.GetValue(Key("Width", "window"), 0).Should().Be(1280);
        service.TryGetValue(Key("Width", "window"), out int width).Should().BeTrue();
        width.Should().Be(1280);
        File.Exists(_filePath).Should().BeFalse();
    }

    [Fact(DisplayName = "3.已有文件时 RecordValue 只改内存，Flush 前文件内容不变")]
    public void Test003()
    {
        // Arrange
        File.WriteAllText(_filePath, "[window]\nWidth = 800\n");
        DefaultHabitService service = CreateService();

        // Act
        service.RecordValue(Key("Width", "window"), 1280);
        service.RecordValue(Key("Height", "window"), 600);
        string onDisk = File.ReadAllText(_filePath);

        // Assert
        onDisk.Should().Be("[window]\nWidth = 800\n");
        service.GetValue(Key("Width", "window"), 0).Should().Be(1280);
        service.GetValue(Key("Height", "window"), 0).Should().Be(600);
    }

    [Fact(DisplayName = "4.Flush 后 bool/int/double/string/enum/string[] 往返，TOML 形状固定")]
    public void Test004()
    {
        // Arrange
        DefaultHabitService service = CreateService();
        service.RecordValue(Key("Enabled", "habit"), true);
        service.RecordValue(Key("Count", "habit"), 42);
        service.RecordValue(Key("Ratio", "habit"), 1.5);
        service.RecordValue(Key("Name", "habit"), "示例");
        service.RecordValue(Key("Mode", "habit"), SampleMode.Beta);
        service.RecordValue(Key("Tags", "habit"), new[] { "x", "y" });

        // Act
        service.Flush();

        // Assert
        DefaultHabitService reloaded = CreateService();
        reloaded.GetValue(Key("Enabled", "habit"), false).Should().BeTrue();
        reloaded.GetValue(Key("Count", "habit"), 0).Should().Be(42);
        reloaded.GetValue(Key("Ratio", "habit"), 0d).Should().Be(1.5);
        reloaded.GetValue(Key("Name", "habit"), "").Should().Be("示例");
        reloaded.GetValue(Key("Mode", "habit"), SampleMode.Alpha).Should().Be(SampleMode.Beta);
        reloaded.GetValue(Key("Tags", "habit"), Array.Empty<string>()).Should().Equal("x", "y");

        string text = File.ReadAllText(_filePath);
        text.Should().Contain("[habit]")
            .And.Contain("Enabled = true")
            .And.Contain("Count = 42")
            .And.Contain("Ratio = 1.5")
            .And.Contain("Name = \"示例\"")
            .And.Contain("Mode = \"Beta\"")
            .And.Contain("Tags = [\"x\", \"y\"]");
    }

    [Fact(DisplayName = "5.连续 Flush 幂等，目录里只剩习惯文件、无 .tmp 残留")]
    public void Test005()
    {
        // Arrange
        DefaultHabitService service = CreateService();
        service.RecordValue(Key("Count", "habit"), 7);
        service.Flush();
        string first = File.ReadAllText(_filePath);

        // Act
        service.Flush();
        service.Flush();

        // Assert
        File.ReadAllText(_filePath).Should().Be(first);
        Directory.EnumerateFiles(_rootDirectory).Should().ContainSingle().Which.Should().Be(_filePath);
        Directory.EnumerateFiles(_rootDirectory)
            .Should().NotContain(path => Path.GetFileName(path).Contains(".tmp-", StringComparison.Ordinal));
    }

    [Fact(DisplayName = "6.损坏 TOML 构造不抛，文件改名 .corrupt-* 留档且从空状态开始")]
    public void Test006()
    {
        // Arrange
        File.WriteAllText(_filePath, "[window\nWidth = 800\n");
        DefaultHabitService? service = null;

        // Act
        Action act = () => service = CreateService();

        // Assert
        act.Should().NotThrow();
        service!.GetValue(Key("Width", "window"), 0).Should().Be(0);
        service.TryGetValue(Key("Width", "window"), out int width).Should().BeFalse();
        width.Should().Be(0);
        File.Exists(_filePath).Should().BeFalse();

        string[] archives = Directory.GetFiles(
            _rootDirectory, DefaultHabitService.DefaultFileName + ".corrupt-*");
        archives.Should().ContainSingle();
        File.ReadAllText(archives[0]).Should().Contain("[window");
    }

    [Fact(DisplayName = "7.Reset 清空内存并写空文件，之后再次 Flush 正常")]
    public void Test007()
    {
        // Arrange
        DefaultHabitService service = CreateService();
        service.RecordValue(Key("Count", "habit"), 7);
        service.Flush();
        service.RecordValue(Key("Name", "habit"), "x");

        // Act
        service.Reset();

        // Assert
        service.GetValue(Key("Count", "habit"), 0).Should().Be(0);
        service.TryGetValue(Key("Count", "habit"), out int _).Should().BeFalse();
        File.Exists(_filePath).Should().BeTrue();
        File.ReadAllText(_filePath).Trim().Should().BeEmpty();

        service.RecordValue(Key("Count", "habit"), 9);
        service.Flush();
        CreateService().GetValue(Key("Count", "habit"), 0).Should().Be(9);
    }

    [Fact(DisplayName = "8.文件缺失时 Reset 也写空文件，不留 .tmp")]
    public void Test008()
    {
        // Arrange
        DefaultHabitService service = CreateService();
        service.RecordValue(Key("Count", "habit"), 7);

        // Act
        service.Reset();

        // Assert
        File.Exists(_filePath).Should().BeTrue();
        File.ReadAllText(_filePath).Trim().Should().BeEmpty();
        service.GetValue(Key("Count", "habit"), 0).Should().Be(0);
        Directory.EnumerateFiles(_rootDirectory).Should().ContainSingle().Which.Should().Be(_filePath);
    }

    [Fact(DisplayName = "9.PreferenceKey 分组往返：一级分组、多级分组与根级键都落到对应 TOML 表")]
    public void Test009()
    {
        // Arrange
        DefaultHabitService service = CreateService();
        service.RecordValue(Key("Width", "window"), 1280);
        service.RecordValue(Key("Left", "window", "position"), -10);
        service.RecordValue(Key("Top", "window", "position"), 20);
        service.RecordValue(Key("Version"), 3);

        // Act
        service.Flush();

        // Assert
        DefaultHabitService reloaded = CreateService();
        reloaded.GetValue(Key("Width", "window"), 0).Should().Be(1280);
        reloaded.GetValue(Key("Left", "window", "position"), 0).Should().Be(-10);
        reloaded.GetValue(Key("Top", "window", "position"), 0).Should().Be(20);
        reloaded.GetValue(Key("Version"), 0).Should().Be(3);

        string text = File.ReadAllText(_filePath);
        text.Should().Contain("[window]")
            .And.Contain("Width = 1280")
            .And.Contain("[window.position]")
            .And.Contain("Left = -10")
            .And.Contain("Top = 20")
            .And.Contain("Version = 3");
    }

    [Fact(DisplayName = "10.文件里本服务不认识的键在写入后原样保留，且可按同一约定读回")]
    public void Test010()
    {
        // Arrange
        File.WriteAllText(_filePath, "[unknown]\nKeep = \"x\"\n[window]\nWidth = 800\n");
        DefaultHabitService service = CreateService();
        service.RecordValue(Key("Height", "window"), 600);

        // Act
        service.Flush();

        // Assert
        DefaultHabitService reloaded = CreateService();
        reloaded.GetValue(Key("Width", "window"), 0).Should().Be(800);
        reloaded.GetValue(Key("Height", "window"), 0).Should().Be(600);
        reloaded.GetValue(Key("Keep", "unknown"), "").Should().Be("x");
        File.ReadAllText(_filePath).Should().Contain("[unknown]").And.Contain("Keep = \"x\"");
    }

    [Fact(DisplayName = "11.类型不符与未知键返回默认值或 false，不抛异常")]
    public void Test011()
    {
        // Arrange
        DefaultHabitService service = CreateService();
        service.RecordValue(Key("Count", "h"), 5);
        service.RecordValue(Key("Ratio", "h"), 1.5);
        service.RecordValue(Key("Name", "h"), "text");
        service.RecordValue(Key("Mode", "h"), "notAMode");

        // act
        double countAsDouble = service.GetValue(Key("Count", "h"), 0d);
        int ratioAsInt = service.GetValue(Key("Ratio", "h"), 0);
        int nameAsInt = service.GetValue(Key("Name", "h"), 1);
        SampleMode badEnum = service.GetValue(Key("Mode", "h"), SampleMode.Alpha);
        string missing = service.GetValue(Key("Missing", "h"), "fallback");
        bool stringAsInt = service.TryGetValue(Key("Name", "h"), out int storedInt);
        bool stringHit = service.TryGetValue(Key("Name", "h"), out string storedString);

        // Assert
        countAsDouble.Should().Be(0d);
        ratioAsInt.Should().Be(0);
        nameAsInt.Should().Be(1);
        badEnum.Should().Be(SampleMode.Alpha);
        missing.Should().Be("fallback");
        stringAsInt.Should().BeFalse();
        storedInt.Should().Be(0);
        stringHit.Should().BeTrue();
        storedString.Should().Be("text");
    }

    [Fact(DisplayName = "12.整数按范围解释：300 读成 byte 回退默认，long 值可按 int/long 读回")]
    public void Test012()
    {
        // Arrange
        DefaultHabitService service = CreateService();
        service.RecordValue(Key("Count", "h"), 300);
        service.RecordValue(Key("Big", "h"), long.MaxValue);

        // Act
        byte asByte = service.GetValue(Key("Count", "h"), (byte)0);
        long asLong = service.GetValue(Key("Count", "h"), 0L);
        int asInt = service.GetValue(Key("Count", "h"), 0);
        long big = service.GetValue(Key("Big", "h"), 0L);

        // Assert
        asByte.Should().Be((byte)0);
        asLong.Should().Be(300L);
        asInt.Should().Be(300);
        big.Should().Be(long.MaxValue);
    }

    [Fact(DisplayName = "13.数组必须是字符串元素：混型数组读成 string[] 落回默认，空数组命中有空结果")]
    public void Test013()
    {
        // Arrange
        File.WriteAllText(_filePath, "[h]\nMixed = [1, 2]\nEmpty = []\n");
        DefaultHabitService service = CreateService();

        // Act
        string[] mixed = service.GetValue(Key("Mixed", "h"), new[] { "fallback" });
        bool mixedHit = service.TryGetValue(Key("Mixed", "h"), out string[]? mixedValue);
        bool emptyHit = service.TryGetValue(Key("Empty", "h"), out string[]? emptyValue);

        // Assert
        mixed.Should().Equal("fallback");
        mixedHit.Should().BeFalse();
        mixedValue.Should().BeNull();
        emptyHit.Should().BeTrue();
        emptyValue.Should().BeEmpty();
    }

    [Fact(DisplayName = "14.null 键抛 ArgumentNullException，空键不可构造")]
    public void Test014()
    {
        // Arrange
        DefaultHabitService service = CreateService();

        // Act
        Action get = () => service.GetValue<int>(null!, 0);
        Action tryGet = () => service.TryGetValue<int>(null!, out _);
        Action record = () => service.RecordValue(null!, 1);
        Action invalidKey = () => _ = new PreferenceKey("", "h");

        // Assert
        get.Should().Throw<ArgumentNullException>().WithParameterName("key");
        tryGet.Should().Throw<ArgumentNullException>().WithParameterName("key");
        record.Should().Throw<ArgumentNullException>().WithParameterName("key");
        invalidKey.Should().Throw<ArgumentException>().WithParameterName("key");
    }

    [Fact(DisplayName = "15.RecordValue 的 null 值抛 ArgumentNullException")]
    public void Test015()
    {
        // Arrange
        DefaultHabitService service = CreateService();

        // Act
        Action act = () => service.RecordValue<string>(Key("Name", "h"), null!);

        // Assert
        act.Should().Throw<ArgumentNullException>().WithParameterName("value");
    }

    [Fact(DisplayName = "16.不支持的值类型抛 NotSupportedException 且不写入内存")]
    public void Test016()
    {
        // Arrange
        DefaultHabitService service = CreateService();

        // Act
        Action guid = () => service.RecordValue(Key("Id", "h"), Guid.NewGuid());
        Action ints = () => service.RecordValue(Key("Ids", "h"), new[] { 1, 2 });

        // Assert
        guid.Should().Throw<NotSupportedException>();
        ints.Should().Throw<NotSupportedException>();
        service.TryGetValue(Key("Id", "h"), out Guid _).Should().BeFalse();
        service.TryGetValue(Key("Ids", "h"), out int[]? _).Should().BeFalse();
    }

    [Fact(DisplayName = "17.目标被同名目录占用时 Flush 不抛、内存值保留、不留 .tmp；解除占用后重试落盘")]
    public void Test017()
    {
        // Arrange
        Directory.CreateDirectory(_filePath);
        DefaultHabitService service = CreateService();
        service.RecordValue(Key("Count", "h"), 7);

        // Act
        Action flush = () => service.Flush();

        // Assert
        flush.Should().NotThrow();
        service.GetValue(Key("Count", "h"), 0).Should().Be(7);
        Directory.EnumerateFiles(_rootDirectory)
            .Should().NotContain(path => Path.GetFileName(path).Contains(".tmp-", StringComparison.Ordinal));

        Directory.Delete(_filePath);
        service.Flush();
        File.Exists(_filePath).Should().BeTrue();
        CreateService().GetValue(Key("Count", "h"), 0).Should().Be(7);
    }

    [Fact(DisplayName = "18.构造路径按目录与文件名拼接，空目录或空文件名抛 ArgumentException")]
    public void Test018()
    {
        // Arrange & Act
        var service = new DefaultHabitService(_rootDirectory, "custom.toml");
        Action emptyDirectory = () => _ = new DefaultHabitService(" ");
        Action emptyFileName = () => _ = new DefaultHabitService(_rootDirectory, "");

        // Assert
        service.FilePath.Should().Be(Path.Combine(_rootDirectory, "custom.toml"));
        emptyDirectory.Should().Throw<ArgumentException>();
        emptyFileName.Should().Throw<ArgumentException>();
    }

    [Fact(DisplayName = "19.空白内容文件视为空，不当作损坏")]
    public void Test019()
    {
        // Arrange
        File.WriteAllText(_filePath, "   \n");

        // Act
        DefaultHabitService service = CreateService();

        // Assert
        service.GetValue(Key("X", "h"), 0).Should().Be(0);
        Directory.GetFiles(_rootDirectory, "*.corrupt-*").Should().BeEmpty();
    }
}
