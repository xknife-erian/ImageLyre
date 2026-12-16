using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;
using ImageLyre.Contracts.Keyboard;
using ImageLyre.Shell.Contracts.Keybinding;
using AtomAbstractTextInput = AtomUI.Desktop.Controls.AbstractTextInput;
using AtomNumericUpDown = AtomUI.Desktop.Controls.NumericUpDown;

namespace ImageLyre.Module.Shell.Internal;

/// <summary>把 Avalonia 键盘输入与焦点控件转换为键表分发所需的组合键和输入上下文。</summary>
internal static class ShellKeybindingAdapter
{
    /// <summary>把 Avalonia 主键映射为逻辑 <see cref="KeyCode"/>；不支持的按键返回 <see cref="KeyCode.None"/>。</summary>
    /// <param name="key">Avalonia 事件携带的主键。</param>
    /// <returns>对应的逻辑按键；未登记映射时返回 <see cref="KeyCode.None"/>。</returns>
    public static KeyCode MapKey(Key key) => key switch
    {
        Key.A => KeyCode.A,
        Key.B => KeyCode.B,
        Key.C => KeyCode.C,
        Key.D => KeyCode.D,
        Key.E => KeyCode.E,
        Key.F => KeyCode.F,
        Key.G => KeyCode.G,
        Key.H => KeyCode.H,
        Key.I => KeyCode.I,
        Key.J => KeyCode.J,
        Key.K => KeyCode.K,
        Key.L => KeyCode.L,
        Key.M => KeyCode.M,
        Key.N => KeyCode.N,
        Key.O => KeyCode.O,
        Key.P => KeyCode.P,
        Key.Q => KeyCode.Q,
        Key.R => KeyCode.R,
        Key.S => KeyCode.S,
        Key.T => KeyCode.T,
        Key.U => KeyCode.U,
        Key.V => KeyCode.V,
        Key.W => KeyCode.W,
        Key.X => KeyCode.X,
        Key.Y => KeyCode.Y,
        Key.Z => KeyCode.Z,
        Key.D0 => KeyCode.D0,
        Key.D1 => KeyCode.D1,
        Key.D2 => KeyCode.D2,
        Key.D3 => KeyCode.D3,
        Key.D4 => KeyCode.D4,
        Key.D5 => KeyCode.D5,
        Key.D6 => KeyCode.D6,
        Key.D7 => KeyCode.D7,
        Key.D8 => KeyCode.D8,
        Key.D9 => KeyCode.D9,
        Key.F1 => KeyCode.F1,
        Key.F2 => KeyCode.F2,
        Key.F3 => KeyCode.F3,
        Key.F4 => KeyCode.F4,
        Key.F5 => KeyCode.F5,
        Key.F6 => KeyCode.F6,
        Key.F7 => KeyCode.F7,
        Key.F8 => KeyCode.F8,
        Key.F9 => KeyCode.F9,
        Key.F10 => KeyCode.F10,
        Key.F11 => KeyCode.F11,
        Key.F12 => KeyCode.F12,
        Key.Enter => KeyCode.Enter,
        Key.Escape => KeyCode.Escape,
        Key.Space => KeyCode.Space,
        Key.Tab => KeyCode.Tab,
        Key.Back => KeyCode.Backspace,
        Key.Delete => KeyCode.Delete,
        Key.Insert => KeyCode.Insert,
        Key.Home => KeyCode.Home,
        Key.End => KeyCode.End,
        Key.PageUp => KeyCode.PageUp,
        Key.PageDown => KeyCode.PageDown,
        Key.Up => KeyCode.Up,
        Key.Down => KeyCode.Down,
        Key.Left => KeyCode.Left,
        Key.Right => KeyCode.Right,
        Key.OemComma => KeyCode.Comma,
        Key.OemPeriod => KeyCode.Period,
        Key.OemQuestion => KeyCode.Slash,
        Key.OemSemicolon => KeyCode.Semicolon,
        Key.OemQuotes => KeyCode.Quote,
        Key.OemTilde => KeyCode.Backquote,
        Key.OemOpenBrackets => KeyCode.BracketLeft,
        Key.OemCloseBrackets => KeyCode.BracketRight,
        Key.OemPipe => KeyCode.Backslash,
        Key.OemBackslash => KeyCode.Backslash,
        Key.OemMinus => KeyCode.Minus,
        Key.OemPlus => KeyCode.Equal,
        Key.NumPad0 => KeyCode.NumPad0,
        Key.NumPad1 => KeyCode.NumPad1,
        Key.NumPad2 => KeyCode.NumPad2,
        Key.NumPad3 => KeyCode.NumPad3,
        Key.NumPad4 => KeyCode.NumPad4,
        Key.NumPad5 => KeyCode.NumPad5,
        Key.NumPad6 => KeyCode.NumPad6,
        Key.NumPad7 => KeyCode.NumPad7,
        Key.NumPad8 => KeyCode.NumPad8,
        Key.NumPad9 => KeyCode.NumPad9,
        Key.Add => KeyCode.NumPadAdd,
        Key.Subtract => KeyCode.NumPadSubtract,
        Key.Multiply => KeyCode.NumPadMultiply,
        Key.Divide => KeyCode.NumPadDivide,
        Key.Decimal => KeyCode.NumPadDecimal,
        _ => KeyCode.None,
    };

    /// <summary>把 Avalonia 修饰键映射为逻辑 <see cref="ModifierKeys"/>。</summary>
    /// <param name="modifiers">Avalonia 事件携带的修饰键。</param>
    /// <param name="isMacOS">当前平台是否为 macOS；macOS 上 Meta（Command）映射为 Control。</param>
    /// <returns>逻辑修饰键组合。</returns>
    public static ModifierKeys MapModifiers(KeyModifiers modifiers, bool isMacOS)
    {
        ModifierKeys result = ModifierKeys.None;

        if ((modifiers & KeyModifiers.Control) != 0)
            result |= ModifierKeys.Control;
        if ((modifiers & KeyModifiers.Shift) != 0)
            result |= ModifierKeys.Shift;
        if ((modifiers & KeyModifiers.Alt) != 0)
            result |= ModifierKeys.Alt;
        if ((modifiers & KeyModifiers.Meta) != 0)
            result |= isMacOS ? ModifierKeys.Control : ModifierKeys.Windows;

        return result;
    }

    /// <summary>把一次 Avalonia 按键事件转换为逻辑快捷键组合。</summary>
    /// <param name="key">Avalonia 事件携带的主键。</param>
    /// <param name="modifiers">Avalonia 事件携带的修饰键。</param>
    /// <param name="isMacOS">当前平台是否为 macOS。</param>
    /// <param name="combination">转换成功时为逻辑组合；失败时为 <see langword="default"/>。</param>
    /// <returns>主键可映射时为 <see langword="true"/>；否则为 <see langword="false"/>。</returns>
    public static bool TryCreateCombination(
        Key key,
        KeyModifiers modifiers,
        bool isMacOS,
        out KeyCombination combination)
    {
        KeyCode keyCode = MapKey(key);
        if (keyCode == KeyCode.None)
        {
            combination = default;
            return false;
        }

        combination = new KeyCombination(keyCode, MapModifiers(modifiers, isMacOS));
        return true;
    }

    /// <summary>按焦点控件分类输入范围：可编辑文本或数值控件为 TextInput，其余为 Global。</summary>
    /// <param name="focusedElement">当前焦点元素，可为 <see langword="null"/>。</param>
    /// <returns>焦点控件对应的键位范围；当前壳没有 Canvas、Panel、Modal 与 CommandPalette 的真实消费者。</returns>
    public static KeybindingScope ClassifyFocusScope(IInputElement? focusedElement)
    {
        IInputElement? current = focusedElement;
        while (current is not null)
        {
            if (current is Avalonia.Controls.TextBox
                or Avalonia.Controls.NumericUpDown
                or Avalonia.Controls.AutoCompleteBox
                or AtomAbstractTextInput
                or AtomNumericUpDown)
            {
                return KeybindingScope.TextInput;
            }

            current = current switch
            {
                StyledElement styled when styled.Parent is IInputElement logicalParent => logicalParent,
                Visual visual when visual.GetVisualParent() is IInputElement visualParent => visualParent,
                _ => null,
            };
        }

        return KeybindingScope.Global;
    }

    /// <summary>构造一次按键解析所需的输入上下文。</summary>
    /// <param name="windowActive">窗口是否处于活动状态。</param>
    /// <param name="focusedElement">当前焦点元素，可为 <see langword="null"/>。</param>
    /// <param name="isImeComposing">输入法是否处于组合状态。</param>
    /// <param name="focusScopeOverride">后续适配器显式指定 Canvas、Panel、Modal 等范围时使用的覆盖值。</param>
    /// <returns>本次按键的输入上下文快照。</returns>
    public static KeybindingInputContext CreateContext(
        bool windowActive,
        IInputElement? focusedElement,
        bool isImeComposing,
        KeybindingScope? focusScopeOverride = null)
    {
        KeybindingScope scope = focusScopeOverride ?? ClassifyFocusScope(focusedElement);
        return new(windowActive, scope, isImeComposing);
    }
}
