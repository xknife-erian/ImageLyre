using FluentAssertions;
using ImageLyre.Contracts.Preferences;
using Xunit;

namespace ImageLyre.Module.PreferenceService.Tests;

/// <summary>守住首选项键的展平文本、点号校验与两套相等性口径。</summary>
public sealed class PreferenceKeyTests
{
    [Fact(DisplayName = "201.展平文本为方括号包围的分组加点号加键名")]
    public void Test201()
    {
        // Arrange
        var grouped = new PreferenceKey("count", "Test", "Module");
        var flat = new PreferenceKey("count");

        // Act
        var groupedText = grouped.ToString();
        var flatText = flat.ToString();

        // Assert
        groupedText.Should().Be("[Test.Module.count]");
        flatText.Should().Be("[count]");
        flat.Key.Should().Be("count");
        flat.GroupNames.Should().BeEmpty();
    }

    [Fact(DisplayName = "202.键名含点号时抛 ArgumentException 且参数名为 key")]
    public void Test202()
    {
        // Arrange & Act
        Action act = () => _ = new PreferenceKey("Test.count");

        // Assert
        act.Should().Throw<ArgumentException>()
            .WithMessage("*'.'*")
            .WithParameterName("key");
    }

    [Fact(DisplayName = "203.分组名含点号时抛 ArgumentException 且参数名为 groupNames")]
    public void Test203()
    {
        // Arrange & Act
        Action act = () => _ = new PreferenceKey("count", "Test.Module");

        // Assert
        act.Should().Throw<ArgumentException>()
            .WithMessage("*'.'*")
            .WithParameterName("groupNames");
    }

    [Fact(DisplayName = "204.键名为空时抛 ArgumentException 且参数名为 key")]
    public void Test204()
    {
        // Arrange & Act
        Action act = () => _ = new PreferenceKey("", "Test");

        // Assert
        act.Should().Throw<ArgumentException>().WithParameterName("key");
    }

    [Fact(DisplayName = "205.静态 Equals 按值比较，记录自动相等性对分组数组按引用比较")]
    public void Test205()
    {
        // Arrange
        var left = new PreferenceKey("count", "Test");
        var right = new PreferenceKey("count", "Test");

        // Act
        var byValue = PreferenceKey.Equals(left, right);

        // Assert：两套口径并存是上游语义；服务因此用展平文本而非记录相等性作字典键
        byValue.Should().BeTrue();
        left.Should().NotBe(right);
    }
}
