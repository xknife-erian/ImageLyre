using Avalonia;
using Avalonia.Controls;
using FluentAssertions;
using ImageLyre.Contracts.Habits;
using ImageLyre.Contracts.Preferences;
using ImageLyre.Module.Shell.Internal;
using Xunit;

namespace ImageLyre.Module.Shell.Tests;

/// <summary>守住壳窗口几何的恢复校验、关闭采集、缩放换算与写回键名。</summary>
public sealed class WindowGeometryTests
{
    private static readonly PixelRect s_workingArea = new(0, 0, 1920, 1080);

    private static PreferenceKey Key(string name) => new(name, "window", "main");

    private static FakeHabitService Habits(double? width = 1100,
                                           double? height = 700,
                                           double? left = 100,
                                           double? top = 100)
    {
        var habits = new FakeHabitService();

        if (width is { } w)
            habits.Seed(Key("Width"), w);

        if (height is { } h)
            habits.Seed(Key("Height"), h);

        if (left is { } l)
            habits.Seed(Key("Left"), l);

        if (top is { } t)
            habits.Seed(Key("Top"), t);

        return habits;
    }

    [Fact(DisplayName = "1.习惯里没有任何记录时不可恢复")]
    public void Test001()
    {
        // Arrange
        var habits = new FakeHabitService();

        // Act
        bool restored = WindowGeometry.TryRestore(habits, s_workingArea, 1.0, out WindowGeometry? geometry);

        // Assert
        restored.Should().BeFalse();
        geometry.Should().BeNull();
    }

    [Fact(DisplayName = "2.四项齐全且合法时恢复到同一几何")]
    public void Test002()
    {
        // Arrange
        FakeHabitService habits = Habits();

        // Act
        bool restored = WindowGeometry.TryRestore(habits, s_workingArea, 1.0, out WindowGeometry? geometry);

        // Assert
        restored.Should().BeTrue();
        geometry.Should().Be(new WindowGeometry(1100, 700, 100, 100));
    }

    [Theory(DisplayName = "3.四个键缺任意一个都不可恢复")]
    [InlineData("Width")]
    [InlineData("Height")]
    [InlineData("Left")]
    [InlineData("Top")]
    public void Test003(string missing)
    {
        // Arrange
        FakeHabitService habits = Habits();
        habits.Remove(Key(missing));

        // Act
        bool restored = WindowGeometry.TryRestore(habits, s_workingArea, 1.0, out WindowGeometry? geometry);

        // Assert
        restored.Should().BeFalse();
        geometry.Should().BeNull();
    }

    [Theory(DisplayName = "4.任一值为 NaN 或无穷大时不可恢复")]
    [InlineData("Width", true)]
    [InlineData("Width", false)]
    [InlineData("Height", true)]
    [InlineData("Height", false)]
    [InlineData("Left", true)]
    [InlineData("Left", false)]
    [InlineData("Top", true)]
    [InlineData("Top", false)]
    public void Test004(string field, bool notANumber)
    {
        // Arrange
        double bad = notANumber ? double.NaN : double.PositiveInfinity;
        var habits = new FakeHabitService();
        habits.Seed(Key("Width"), field == "Width" ? bad : 1100d);
        habits.Seed(Key("Height"), field == "Height" ? bad : 700d);
        habits.Seed(Key("Left"), field == "Left" ? bad : 100d);
        habits.Seed(Key("Top"), field == "Top" ? bad : 100d);

        // Act
        bool restored = WindowGeometry.TryRestore(habits, s_workingArea, 1.0, out WindowGeometry? geometry);

        // Assert
        restored.Should().BeFalse();
        geometry.Should().BeNull();
    }

    [Theory(DisplayName = "5.小于最小尺寸或负尺寸不可恢复，960×600 边界可恢复")]
    [InlineData(959, 700, false)]
    [InlineData(1280, 599, false)]
    [InlineData(-1100, 700, false)]
    [InlineData(1100, -700, false)]
    [InlineData(960, 600, true)]
    [InlineData(960, 700, true)]
    public void Test005(double width, double height, bool expected)
    {
        // Arrange
        FakeHabitService habits = Habits(width: width, height: height);

        // Act
        bool restored = WindowGeometry.TryRestore(habits, s_workingArea, 1.0, out WindowGeometry? geometry);

        // Assert
        restored.Should().Be(expected);
        geometry.Should().Be(expected ? new WindowGeometry(width, height, 100, 100) : null);
    }

    [Theory(DisplayName = "6.与工作区相交不足 96px 的记录不可恢复")]
    [InlineData(5000, 5000, false)]
    [InlineData(-1500, 100, false)]
    [InlineData(1825, 100, false)]
    [InlineData(100, 985, false)]
    [InlineData(1824, 100, true)]
    [InlineData(100, 984, true)]
    public void Test006(double left, double top, bool expected)
    {
        // Arrange
        FakeHabitService habits = Habits(left: left, top: top);

        // Act
        bool restored = WindowGeometry.TryRestore(habits, s_workingArea, 1.0, out WindowGeometry? geometry);

        // Assert
        restored.Should().Be(expected);
        geometry.Should().Be(expected ? new WindowGeometry(1100, 700, left, top) : null);
    }

    [Fact(DisplayName = "7.部分离屏但宽高都保留至少 96px 的记录可恢复")]
    public void Test007()
    {
        // Arrange
        FakeHabitService habits = Habits(left: -100, top: -100);

        // Act
        bool restored = WindowGeometry.TryRestore(habits, s_workingArea, 1.0, out WindowGeometry? geometry);

        // Assert
        restored.Should().BeTrue();
        geometry.Should().Be(new WindowGeometry(1100, 700, -100, -100));
    }

    [Fact(DisplayName = "8.工作区取不到时只做尺寸校验，离屏记录也按合法尺寸恢复")]
    public void Test008()
    {
        // Act
        bool valid = WindowGeometry.TryRestore(Habits(), null, 1.0, out WindowGeometry? geometry);
        bool tooSmall = WindowGeometry.TryRestore(Habits(width: 959), null, 1.0, out WindowGeometry? invalid);
        bool farAway = WindowGeometry.TryRestore(Habits(left: 9000, top: 9000), null, 1.0, out WindowGeometry? far);

        // Assert
        valid.Should().BeTrue();
        geometry.Should().Be(new WindowGeometry(1100, 700, 100, 100));
        tooSmall.Should().BeFalse();
        invalid.Should().BeNull();
        farAway.Should().BeTrue();
        far.Should().Be(new WindowGeometry(1100, 700, 9000, 9000));
    }

    [Fact(DisplayName = "9.仅 Normal 状态采集几何，最大化/最小化/全屏不保存")]
    public void Test009()
    {
        // Act
        WindowGeometry? normal = WindowGeometry.Capture(WindowState.Normal, 1100, 700, new PixelPoint(100, 100), 1.0);
        WindowGeometry? maximized =
            WindowGeometry.Capture(WindowState.Maximized, 1920, 1080, new PixelPoint(0, 0), 1.0);
        WindowGeometry? minimized =
            WindowGeometry.Capture(WindowState.Minimized, 1100, 700, new PixelPoint(100, 100), 1.0);
        WindowGeometry? fullScreen =
            WindowGeometry.Capture(WindowState.FullScreen, 1920, 1080, new PixelPoint(0, 0), 1.0);

        // Assert
        normal.Should().Be(new WindowGeometry(1100, 700, 100, 100));
        maximized.Should().BeNull();
        minimized.Should().BeNull();
        fullScreen.Should().BeNull();
    }

    [Fact(DisplayName = "10.Normal 状态但值非有限或小于最小尺寸时也不采集")]
    public void Test010()
    {
        // Act
        WindowGeometry? notANumber =
            WindowGeometry.Capture(WindowState.Normal, double.NaN, 700, new PixelPoint(100, 100), 1.0);
        WindowGeometry? tooSmall =
            WindowGeometry.Capture(WindowState.Normal, 959, 700, new PixelPoint(100, 100), 1.0);
        WindowGeometry? infinitePosition = WindowGeometry.Capture(
            WindowState.Normal, 1100, -700, new PixelPoint(100, 100), 1.0);

        // Assert
        notANumber.Should().BeNull();
        tooSmall.Should().BeNull();
        infinitePosition.Should().BeNull();
    }

    [Fact(DisplayName = "11.保存只写 window.main 下的四个键，值为四项几何且不触发刷盘")]
    public void Test011()
    {
        // Arrange
        var habits = new FakeHabitService();
        var geometry = new WindowGeometry(1100, 700, 100, 200);

        // Act
        geometry.Save(habits);

        // Assert
        habits.Records.Should().HaveCount(4);
        habits.Records.Should().BeEquivalentTo(new[]
        {
            new RecordedHabit("Width", "window.main", 1100d),
            new RecordedHabit("Height", "window.main", 700d),
            new RecordedHabit("Left", "window.main", 100d),
            new RecordedHabit("Top", "window.main", 200d),
        });
        habits.FlushCount.Should().Be(0);
    }

    [Theory(DisplayName = "12.工作区按主屏缩放换算成 DIP 后再做离屏判定")]
    [InlineData(2.0, 3840, 2160)]
    [InlineData(1.5, 2880, 1620)]
    public void Test012(double scaling, int pixelWidth, int pixelHeight)
    {
        // Arrange：换算后工作区仍是 1920×1080 DIP
        var workingArea = new PixelRect(0, 0, pixelWidth, pixelHeight);

        // Act
        bool visible = WindowGeometry.TryRestore(Habits(), workingArea, scaling, out WindowGeometry? geometry);
        bool justOutside = WindowGeometry.TryRestore(Habits(left: 1825), workingArea, scaling, out _);
        bool edgeInside = WindowGeometry.TryRestore(Habits(left: 1824), workingArea, scaling, out _);

        // Assert
        visible.Should().BeTrue();
        geometry.Should().Be(new WindowGeometry(1100, 700, 100, 100));
        justOutside.Should().BeFalse();
        edgeInside.Should().BeTrue();
    }

    [Fact(DisplayName = "13.采集时像素位置按缩放换算成 DIP 的 Left/Top")]
    public void Test013()
    {
        // Act
        WindowGeometry? geometry = WindowGeometry.Capture(
            WindowState.Normal, 1100, 700, new PixelPoint(150, 225), 1.5);

        // Assert
        geometry.Should().Be(new WindowGeometry(1100, 700, 100, 150));
    }

    [Fact(DisplayName = "14.恢复时 DIP 的 Left/Top 按缩放换算回像素位置并四舍五入")]
    public void Test014()
    {
        // Act
        PixelPoint atOneAndHalf = new WindowGeometry(1100, 700, 100, 150).ToPixelPosition(1.5);
        PixelPoint atTwo = new WindowGeometry(1100, 700, 100, 100).ToPixelPosition(2.0);
        PixelPoint negative = new WindowGeometry(1100, 700, -10, -20).ToPixelPosition(1.0);

        // Assert
        atOneAndHalf.Should().Be(new PixelPoint(150, 225));
        atTwo.Should().Be(new PixelPoint(200, 200));
        negative.Should().Be(new PixelPoint(-10, -20));
    }

    [Fact(DisplayName = "15.工作区带偏移时按偏移后的矩形判断相交")]
    public void Test015()
    {
        // Arrange：第二块屏从像素 1920 开始
        var rightScreen = new PixelRect(1920, 0, 1920, 1080);

        // Act
        bool offscreen = WindowGeometry.TryRestore(Habits(left: 100), rightScreen, 1.0, out _);
        bool onScreen = WindowGeometry.TryRestore(Habits(left: 2000), rightScreen, 1.0, out WindowGeometry? geometry);

        // Assert
        offscreen.Should().BeFalse();
        onScreen.Should().BeTrue();
        geometry.Should().Be(new WindowGeometry(1100, 700, 2000, 100));
    }

    private sealed record RecordedHabit(string Key, string GroupNames, object Value);

    private sealed class FakeHabitService : IHabitService
    {
        private readonly Dictionary<string, object> _values = [];

        public List<RecordedHabit> Records { get; } = [];

        public int FlushCount { get; private set; }

        public void Seed(PreferenceKey key, object value) => _values[key.ToString()] = value;

        public void Remove(PreferenceKey key) => _values.Remove(key.ToString());

        public T GetValue<T>(PreferenceKey key, T defaultValue) =>
            TryGetValue(key, out T value) ? value : defaultValue;

        public bool TryGetValue<T>(PreferenceKey key, out T value)
        {
            if (_values.TryGetValue(key.ToString(), out object? raw) && raw is T typed)
            {
                value = typed;

                return true;
            }

            value = default!;

            return false;
        }

        public void RecordValue<T>(PreferenceKey key, T value)
        {
            _values[key.ToString()] = value!;
            Records.Add(new RecordedHabit(key.Key, string.Join('.', key.GroupNames), value!));
        }

        public void Flush() => FlushCount++;

        public void Reset()
        {
            _values.Clear();
            Records.Clear();
        }
    }
}
