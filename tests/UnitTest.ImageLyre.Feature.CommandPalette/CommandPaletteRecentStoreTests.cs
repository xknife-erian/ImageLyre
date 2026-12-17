using FluentAssertions;
using ImageLyre.Contracts.Habits;
using ImageLyre.Feature.CommandPalette.Internal;
using Xunit;

namespace UnitTest.ImageLyre.Feature.CommandPalette;

/// <summary>最近命令存储：去重、十条上限、习惯服务读写与刷盘失败隔离、服务缺席内存保留与停止后分离。</summary>
public sealed class CommandPaletteRecentStoreTests
{
    [Fact(DisplayName = "1.最近命令习惯键为 [commandpalette.recent]")]
    public void Test001()
    {
        // Act
        HabitKey key = CommandPaletteRecentStore.RecentKey;

        // Assert
        key.Key.Should().Be("recent");
        key.GroupNames.Should().Equal("commandpalette");
        key.ToString().Should().Be("[commandpalette.recent]");
    }

    [Fact(DisplayName = "2.服务缺席时按 CommandId 去重并把最近使用的排在最前")]
    public void Test002()
    {
        // Arrange
        var store = new CommandPaletteRecentStore(null);

        // Act
        store.Record("lyre.test.a");
        store.Record("lyre.test.b");
        store.Record("lyre.test.a");

        // Assert
        store.Recent.Should().Equal("lyre.test.a", "lyre.test.b");
    }

    [Fact(DisplayName = "3.最近记录最多保留十条，超出时丢弃最旧条目")]
    public void Test003()
    {
        // Arrange
        var store = new CommandPaletteRecentStore(null);

        // Act
        for (int index = 0; index < 12; index++)
            store.Record($"lyre.test.{index}");

        // Assert
        store.Recent.Should().HaveCount(10);
        store.Recent.Should().Equal(
            "lyre.test.11",
            "lyre.test.10",
            "lyre.test.9",
            "lyre.test.8",
            "lyre.test.7",
            "lyre.test.6",
            "lyre.test.5",
            "lyre.test.4",
            "lyre.test.3",
            "lyre.test.2");
    }

    [Fact(DisplayName = "4.服务存在时窗口读取、记录与刷盘都写入 [commandpalette.recent] 的 string[]")]
    public void Test004()
    {
        // Arrange
        var habits = new FakeHabitService();
        habits.RecordValue(
            CommandPaletteRecentStore.RecentKey,
            new[] { "lyre.test.previous", "lyre.test.older" });
        var store = new CommandPaletteRecentStore(habits);

        // Act
        store.Reload();
        store.Record("lyre.test.new");
        store.Flush();

        // Assert
        store.Recent.Should().Equal("lyre.test.new", "lyre.test.previous", "lyre.test.older");
        habits.Values.Should().ContainKey("[commandpalette.recent]");
        habits.Values["[commandpalette.recent]"].Should().BeEquivalentTo(
            new[] { "lyre.test.new", "lyre.test.previous", "lyre.test.older" },
            options => options.WithStrictOrdering());
        habits.Calls.Should().Equal(
            "set:[commandpalette.recent]",
            "get:[commandpalette.recent]",
            "set:[commandpalette.recent]",
            "flush");
    }

    [Fact(DisplayName = "5.读取失败不抛出且保留已有内存列表")]
    public void Test005()
    {
        // Arrange
        var habits = new FakeHabitService();
        var store = new CommandPaletteRecentStore(habits);
        store.Record("lyre.test.kept");
        habits.FailRead = true;

        // Act
        Action reload = () => store.Reload();

        // Assert
        reload.Should().NotThrow();
        store.Recent.Should().Equal("lyre.test.kept");
    }

    [Fact(DisplayName = "6.写入失败不抛出且内存列表仍然更新")]
    public void Test006()
    {
        // Arrange
        var habits = new FakeHabitService { FailWrite = true };
        var store = new CommandPaletteRecentStore(habits);

        // Act
        Action record = () => store.Record("lyre.test.failed-write");

        // Assert
        record.Should().NotThrow();
        store.Recent.Should().Equal("lyre.test.failed-write");
    }

    [Fact(DisplayName = "7.刷盘失败不抛出")]
    public void Test007()
    {
        // Arrange
        var habits = new FakeHabitService { FailFlush = true };
        var store = new CommandPaletteRecentStore(habits);

        // Act
        Action flush = () => store.Flush();

        // Assert
        flush.Should().NotThrow();
        habits.Calls.Should().Equal("flush");
    }

    [Fact(DisplayName = "8.服务缺席时 Reload 保留内存列表")]
    public void Test008()
    {
        // Arrange
        var store = new CommandPaletteRecentStore(null);
        store.Record("lyre.test.memory");

        // Act
        store.Reload();

        // Assert
        store.Recent.Should().Equal("lyre.test.memory");
    }

    [Fact(DisplayName = "9.Detach 后读写与刷盘不再访问习惯服务且 IsActive 为 false")]
    public void Test009()
    {
        // Arrange
        var habits = new FakeHabitService();
        var store = new CommandPaletteRecentStore(habits);
        store.Record("lyre.test.before-detach");
        int callsBeforeDetach = habits.Calls.Count;

        // Act
        store.Detach();
        store.Record("lyre.test.after-detach");
        store.Flush();
        store.Reload();

        // Assert
        store.IsActive.Should().BeFalse();
        habits.Calls.Should().HaveCount(callsBeforeDetach);
        store.Recent.Should().Equal("lyre.test.before-detach");
    }

    [Fact(DisplayName = "10.Reload 对存储值去重并裁剪到十条，未知命令 Id 不删除")]
    public void Test010()
    {
        // Arrange
        var habits = new FakeHabitService();
        string[] stored =
        [
            "lyre.test.missing", "lyre.test.a", "lyre.test.a", "lyre.test.b", "lyre.test.c",
            "lyre.test.d", "lyre.test.e", "lyre.test.f", "lyre.test.g", "lyre.test.h",
            "lyre.test.i", "lyre.test.j", "lyre.test.k",
        ];
        habits.RecordValue(CommandPaletteRecentStore.RecentKey, stored);
        var store = new CommandPaletteRecentStore(habits);

        // Act
        store.Reload();

        // Assert
        store.Recent.Should().HaveCount(10);
        store.Recent[0].Should().Be("lyre.test.missing");
        store.Recent.Should().NotContain("lyre.test.k");
        store.Recent.Should().OnlyHaveUniqueItems();
    }
}
