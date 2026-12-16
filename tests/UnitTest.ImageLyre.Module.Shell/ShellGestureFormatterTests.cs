using FluentAssertions;
using ImageLyre.Contracts.Keyboard;
using ImageLyre.Module.Shell.Internal;
using Xunit;

namespace ImageLyre.Module.Shell.Tests;

/// <summary>守住菜单手势文本对功能键、Ctrl 组合与方向键的格式化结果。</summary>
public sealed class ShellGestureFormatterTests
{
    [Theory(DisplayName = "1.功能键、Ctrl+逗号与方向键按通用手势显示")]
    [InlineData(KeyCode.F1, ModifierKeys.None, "F1")]
    [InlineData(KeyCode.Comma, ModifierKeys.Control, "Ctrl+,")]
    [InlineData(KeyCode.Up, ModifierKeys.None, "↑")]
    public void Test001(KeyCode key, ModifierKeys modifiers, string expected)
    {
        // Arrange
        KeyCombination shortcut = new(key, modifiers);

        // Act
        string text = ShellGestureFormatter.Format(shortcut);

        // Assert
        text.Should().Be(expected);
    }
}
