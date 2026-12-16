using Avalonia.Controls;
using Avalonia.Input;
using FluentAssertions;
using ImageLyre.Contracts.Keyboard;
using ImageLyre.Module.Shell.Internal;
using ImageLyre.Shell.Contracts.Keybinding;
using Xunit;
using AtomLineEdit = AtomUI.Desktop.Controls.LineEdit;
using AtomNumericUpDown = AtomUI.Desktop.Controls.NumericUpDown;
using AtomTextArea = AtomUI.Desktop.Controls.TextArea;

namespace ImageLyre.Module.Shell.Tests;

/// <summary>守住 Avalonia 键与修饰键映射、焦点控件到键位范围的分类以及输入上下文构造。</summary>
public sealed class ShellKeybindingAdapterTests
{
    [Theory(DisplayName = "1.字母、数字、功能键与导航编辑键映射到对应逻辑 KeyCode")]
    [InlineData(Key.A, KeyCode.A)]
    [InlineData(Key.Z, KeyCode.Z)]
    [InlineData(Key.D0, KeyCode.D0)]
    [InlineData(Key.D9, KeyCode.D9)]
    [InlineData(Key.F1, KeyCode.F1)]
    [InlineData(Key.F12, KeyCode.F12)]
    [InlineData(Key.Enter, KeyCode.Enter)]
    [InlineData(Key.Back, KeyCode.Backspace)]
    [InlineData(Key.Escape, KeyCode.Escape)]
    [InlineData(Key.Space, KeyCode.Space)]
    [InlineData(Key.Tab, KeyCode.Tab)]
    [InlineData(Key.Delete, KeyCode.Delete)]
    [InlineData(Key.Insert, KeyCode.Insert)]
    [InlineData(Key.Home, KeyCode.Home)]
    [InlineData(Key.End, KeyCode.End)]
    [InlineData(Key.PageUp, KeyCode.PageUp)]
    [InlineData(Key.PageDown, KeyCode.PageDown)]
    [InlineData(Key.Up, KeyCode.Up)]
    [InlineData(Key.Down, KeyCode.Down)]
    [InlineData(Key.Left, KeyCode.Left)]
    [InlineData(Key.Right, KeyCode.Right)]
    public void Test001(Key key, KeyCode expected)
    {
        // Act
        KeyCode actual = ShellKeybindingAdapter.MapKey(key);

        // Assert
        actual.Should().Be(expected);
    }

    [Theory(DisplayName = "2.符号键与小键盘键映射到独立逻辑 KeyCode，不与主键盘数字合并")]
    [InlineData(Key.OemComma, KeyCode.Comma)]
    [InlineData(Key.OemPeriod, KeyCode.Period)]
    [InlineData(Key.OemQuestion, KeyCode.Slash)]
    [InlineData(Key.OemSemicolon, KeyCode.Semicolon)]
    [InlineData(Key.OemQuotes, KeyCode.Quote)]
    [InlineData(Key.OemTilde, KeyCode.Backquote)]
    [InlineData(Key.OemOpenBrackets, KeyCode.BracketLeft)]
    [InlineData(Key.OemCloseBrackets, KeyCode.BracketRight)]
    [InlineData(Key.OemPipe, KeyCode.Backslash)]
    [InlineData(Key.OemMinus, KeyCode.Minus)]
    [InlineData(Key.OemPlus, KeyCode.Equal)]
    [InlineData(Key.NumPad0, KeyCode.NumPad0)]
    [InlineData(Key.NumPad9, KeyCode.NumPad9)]
    [InlineData(Key.Multiply, KeyCode.NumPadMultiply)]
    [InlineData(Key.Add, KeyCode.NumPadAdd)]
    [InlineData(Key.Subtract, KeyCode.NumPadSubtract)]
    [InlineData(Key.Decimal, KeyCode.NumPadDecimal)]
    [InlineData(Key.Divide, KeyCode.NumPadDivide)]
    public void Test002(Key key, KeyCode expected)
    {
        // Act
        KeyCode actual = ShellKeybindingAdapter.MapKey(key);

        // Assert
        actual.Should().Be(expected);
    }

    [Theory(DisplayName = "3.未登记映射的按键返回 KeyCode.None")]
    [InlineData(Key.None)]
    [InlineData(Key.CapsLock)]
    [InlineData(Key.F24)]
    public void Test003(Key key)
    {
        // Act
        KeyCode actual = ShellKeybindingAdapter.MapKey(key);

        // Assert
        actual.Should().Be(KeyCode.None);
    }

    [Theory(DisplayName = "4.Windows/Linux 下 Meta 映射为 Windows，Alt、Control、Shift 各归其位")]
    [InlineData(KeyModifiers.None, ModifierKeys.None)]
    [InlineData(KeyModifiers.Shift, ModifierKeys.Shift)]
    [InlineData(KeyModifiers.Control, ModifierKeys.Control)]
    [InlineData(KeyModifiers.Alt, ModifierKeys.Alt)]
    [InlineData(KeyModifiers.Meta, ModifierKeys.Windows)]
    [InlineData(
        KeyModifiers.Control | KeyModifiers.Shift | KeyModifiers.Alt | KeyModifiers.Meta,
        ModifierKeys.Control | ModifierKeys.Shift | ModifierKeys.Alt | ModifierKeys.Windows)]
    public void Test004(KeyModifiers modifiers, ModifierKeys expected)
    {
        // Act
        ModifierKeys actual = ShellKeybindingAdapter.MapModifiers(modifiers, isMacOS: false);

        // Assert
        actual.Should().Be(expected);
    }

    [Theory(DisplayName = "5.macOS 下 Meta（Command）映射为 Control，Alt（Option）仍为 Alt")]
    [InlineData(KeyModifiers.Meta, ModifierKeys.Control)]
    [InlineData(KeyModifiers.Alt, ModifierKeys.Alt)]
    [InlineData(KeyModifiers.Shift, ModifierKeys.Shift)]
    [InlineData(KeyModifiers.Meta | KeyModifiers.Alt, ModifierKeys.Control | ModifierKeys.Alt)]
    public void Test005(KeyModifiers modifiers, ModifierKeys expected)
    {
        // Act
        ModifierKeys actual = ShellKeybindingAdapter.MapModifiers(modifiers, isMacOS: true);

        // Assert
        actual.Should().Be(expected);
    }

    [Fact(DisplayName = "6.TryCreateCombination 组合主键与修饰键，OemPlus 与 Shift 表达加号")]
    public void Test006()
    {
        // Act
        bool mapped = ShellKeybindingAdapter.TryCreateCombination(
            Key.OemPlus,
            KeyModifiers.Shift,
            isMacOS: false,
            out KeyCombination combination);

        // Assert
        mapped.Should().BeTrue();
        combination.Should().Be(new KeyCombination(KeyCode.Equal, ModifierKeys.Shift));
    }

    [Fact(DisplayName = "7.TryCreateCombination 对 Key.None 返回 false 并输出默认组合")]
    public void Test007()
    {
        // Act
        bool mapped = ShellKeybindingAdapter.TryCreateCombination(
            Key.None,
            KeyModifiers.Control,
            isMacOS: false,
            out KeyCombination combination);

        // Assert
        mapped.Should().BeFalse();
        combination.Should().Be(default(KeyCombination));
    }

    [Fact(DisplayName = "8.文本、数值与 AtomUI 输入控件映射 TextInput，普通控件与空焦点映射 Global")]
    public void Test008()
    {
        // Arrange
        IInputElement[] textInputs =
        [
            new Avalonia.Controls.TextBox(),
            new Avalonia.Controls.NumericUpDown(),
            new AtomLineEdit(),
            new AtomTextArea(),
            new AtomNumericUpDown(),
        ];

        // Act & Assert
        foreach (IInputElement input in textInputs)
            ShellKeybindingAdapter.ClassifyFocusScope(input).Should().Be(KeybindingScope.TextInput);

        ShellKeybindingAdapter.ClassifyFocusScope(new Avalonia.Controls.Button()).Should().Be(KeybindingScope.Global);
        ShellKeybindingAdapter.ClassifyFocusScope(null).Should().Be(KeybindingScope.Global);
    }

    [Fact(DisplayName = "9.CreateContext 按焦点控件分类并保留显式范围覆盖入口")]
    public void Test009()
    {
        // Act
        KeybindingInputContext fromTextBox = ShellKeybindingAdapter.CreateContext(
            windowActive: true,
            new Avalonia.Controls.TextBox(),
            isImeComposing: false);
        KeybindingInputContext overridden = ShellKeybindingAdapter.CreateContext(
            windowActive: false,
            new Avalonia.Controls.Button(),
            isImeComposing: true,
            KeybindingScope.Canvas);

        // Assert
        fromTextBox.Should().Be(new KeybindingInputContext(true, KeybindingScope.TextInput, false));
        overridden.Should().Be(new KeybindingInputContext(false, KeybindingScope.Canvas, true));
    }
}
