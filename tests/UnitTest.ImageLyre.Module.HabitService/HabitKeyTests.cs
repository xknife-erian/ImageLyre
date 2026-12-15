using FluentAssertions;
using ImageLyre.Contracts.Habits;
using Xunit;

namespace ImageLyre.Module.HabitService.Tests;

/// <summary>守住习惯键的展平文本、点号与空值校验以及两套相等性口径。</summary>
public sealed class HabitKeyTests
{
    [Fact(DisplayName = "1.展平文本为方括号包围的分组加点号加键名")]
    public void Test001()
    {
        // Arrange
        var grouped = new HabitKey("Width", "window", "main");
        var flat = new HabitKey("Width");

        // Act
        string groupedText = grouped.ToString();
        string flatText = flat.ToString();

        // Assert
        groupedText.Should().Be("[window.main.Width]");
        flatText.Should().Be("[Width]");
        flat.Key.Should().Be("Width");
        flat.GroupNames.Should().BeEmpty();
        grouped.Key.Should().Be("Width");
        grouped.GroupNames.Should().Equal("window", "main");
    }

    [Fact(DisplayName = "2.键名含点号时抛 ArgumentException 且参数名为 key")]
    public void Test002()
    {
        // Arrange & Act
        Action act = () => _ = new HabitKey("window.Width");

        // Assert
        act.Should().Throw<ArgumentException>()
            .WithMessage("*'.'*")
            .WithParameterName("key");
    }

    [Fact(DisplayName = "3.分组名含点号时抛 ArgumentException 且参数名为 groupNames")]
    public void Test003()
    {
        // Arrange & Act
        Action act = () => _ = new HabitKey("Width", "window.main");

        // Assert
        act.Should().Throw<ArgumentException>()
            .WithMessage("*'.'*")
            .WithParameterName("groupNames");
    }

    [Fact(DisplayName = "4.键名为空时抛 ArgumentException 且参数名为 key")]
    public void Test004()
    {
        // Arrange & Act
        Action act = () => _ = new HabitKey("", "window");

        // Assert
        act.Should().Throw<ArgumentException>().WithParameterName("key");
    }

    [Fact(DisplayName = "5.分组名多级时保留顺序并逐项参与展平与比较")]
    public void Test005()
    {
        // Arrange
        var left = new HabitKey("Count", "a", "b", "c");
        var right = new HabitKey("Count", "a", "b", "c");
        var other = new HabitKey("Count", "a", "b");

        // Act
        bool same = HabitKey.Equals(left, right);
        bool different = HabitKey.Equals(left, other);

        // Assert
        same.Should().BeTrue();
        different.Should().BeFalse();
        left.ToString().Should().Be("[a.b.c.Count]");
    }

    [Fact(DisplayName = "6.静态 Equals 按值比较，记录自动相等性对分组数组按引用比较")]
    public void Test006()
    {
        // Arrange
        var left = new HabitKey("Width", "window", "main");
        var right = new HabitKey("Width", "window", "main");

        // Act
        bool byValue = HabitKey.Equals(left, right);

        // Assert：两套口径并存与首选项键一致；服务用展平文本而非记录相等性作字典键
        byValue.Should().BeTrue();
        left.Should().NotBe(right);
    }

    [Fact(DisplayName = "7.静态 Equals 对同键不同分组、空引用与同引用给出确定结果")]
    public void Test007()
    {
        // Arrange
        var left = new HabitKey("Width", "window", "main");
        var differentGroup = new HabitKey("Width", "window", "other");
        var differentKey = new HabitKey("Height", "window", "main");

        // Assert
        HabitKey.Equals(left, left).Should().BeTrue();
        HabitKey.Equals(left, null).Should().BeFalse();
        HabitKey.Equals(null, left).Should().BeFalse();
        HabitKey.Equals((HabitKey?)null, (HabitKey?)null).Should().BeTrue();
        HabitKey.Equals(left, differentGroup).Should().BeFalse();
        HabitKey.Equals(left, differentKey).Should().BeFalse();
    }
}
