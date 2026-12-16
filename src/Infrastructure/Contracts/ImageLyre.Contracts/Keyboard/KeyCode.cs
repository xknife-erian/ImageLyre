namespace ImageLyre.Contracts.Keyboard;

/// <summary>键盘主按键的抽象编码，只描述按了哪个键，不绑定具体平台的键值。</summary>
/// <remarks>
/// <para>
/// 成员覆盖常用字母、数字、功能键、导航与编辑键、符号键和小键盘键；<see cref="None"/> 表示没有按键，不能作为
/// <see cref="KeyCombination"/> 的主按键。平台适配层负责把物理按键映射到这些成员，本类型不执行按键监听或快捷键。
/// </para>
/// </remarks>
public enum KeyCode
{
    /// <summary>无按键，用于默认值或无效状态。</summary>
    None = 0,

    /// <summary>字母键 A。</summary>
    A,

    /// <summary>字母键 B。</summary>
    B,

    /// <summary>字母键 C。</summary>
    C,

    /// <summary>字母键 D。</summary>
    D,

    /// <summary>字母键 E。</summary>
    E,

    /// <summary>字母键 F。</summary>
    F,

    /// <summary>字母键 G。</summary>
    G,

    /// <summary>字母键 H。</summary>
    H,

    /// <summary>字母键 I。</summary>
    I,

    /// <summary>字母键 J。</summary>
    J,

    /// <summary>字母键 K。</summary>
    K,

    /// <summary>字母键 L。</summary>
    L,

    /// <summary>字母键 M。</summary>
    M,

    /// <summary>字母键 N。</summary>
    N,

    /// <summary>字母键 O。</summary>
    O,

    /// <summary>字母键 P。</summary>
    P,

    /// <summary>字母键 Q。</summary>
    Q,

    /// <summary>字母键 R。</summary>
    R,

    /// <summary>字母键 S。</summary>
    S,

    /// <summary>字母键 T。</summary>
    T,

    /// <summary>字母键 U。</summary>
    U,

    /// <summary>字母键 V。</summary>
    V,

    /// <summary>字母键 W。</summary>
    W,

    /// <summary>字母键 X。</summary>
    X,

    /// <summary>字母键 Y。</summary>
    Y,

    /// <summary>字母键 Z。</summary>
    Z,

    /// <summary>主键盘数字键 0。</summary>
    D0,

    /// <summary>主键盘数字键 1。</summary>
    D1,

    /// <summary>主键盘数字键 2。</summary>
    D2,

    /// <summary>主键盘数字键 3。</summary>
    D3,

    /// <summary>主键盘数字键 4。</summary>
    D4,

    /// <summary>主键盘数字键 5。</summary>
    D5,

    /// <summary>主键盘数字键 6。</summary>
    D6,

    /// <summary>主键盘数字键 7。</summary>
    D7,

    /// <summary>主键盘数字键 8。</summary>
    D8,

    /// <summary>主键盘数字键 9。</summary>
    D9,

    /// <summary>功能键 F1。</summary>
    F1,

    /// <summary>功能键 F2。</summary>
    F2,

    /// <summary>功能键 F3。</summary>
    F3,

    /// <summary>功能键 F4。</summary>
    F4,

    /// <summary>功能键 F5。</summary>
    F5,

    /// <summary>功能键 F6。</summary>
    F6,

    /// <summary>功能键 F7。</summary>
    F7,

    /// <summary>功能键 F8。</summary>
    F8,

    /// <summary>功能键 F9。</summary>
    F9,

    /// <summary>功能键 F10。</summary>
    F10,

    /// <summary>功能键 F11。</summary>
    F11,

    /// <summary>功能键 F12。</summary>
    F12,

    /// <summary>回车键。</summary>
    Enter,

    /// <summary>Esc 键。</summary>
    Escape,

    /// <summary>空格键。</summary>
    Space,

    /// <summary>Tab 键。</summary>
    Tab,

    /// <summary>退格键。</summary>
    Backspace,

    /// <summary>Delete 键。</summary>
    Delete,

    /// <summary>Insert 键。</summary>
    Insert,

    /// <summary>Home 键。</summary>
    Home,

    /// <summary>End 键。</summary>
    End,

    /// <summary>PageUp 键。</summary>
    PageUp,

    /// <summary>PageDown 键。</summary>
    PageDown,

    /// <summary>方向键上。</summary>
    Up,

    /// <summary>方向键下。</summary>
    Down,

    /// <summary>方向键左。</summary>
    Left,

    /// <summary>方向键右。</summary>
    Right,

    /// <summary>逗号键（,）。</summary>
    Comma,

    /// <summary>句号键（.）。</summary>
    Period,

    /// <summary>斜杠键（/）。</summary>
    Slash,

    /// <summary>分号键（;）。</summary>
    Semicolon,

    /// <summary>单引号键（'）。</summary>
    Quote,

    /// <summary>反引号键（`）。</summary>
    Backquote,

    /// <summary>左方括号键（[）。</summary>
    BracketLeft,

    /// <summary>右方括号键（]）。</summary>
    BracketRight,

    /// <summary>反斜杠键（\）。</summary>
    Backslash,

    /// <summary>减号键（-）。</summary>
    Minus,

    /// <summary>等号键（=）。</summary>
    Equal,

    /// <summary>加号键（+，通常为 Shift+=，保留语义）。</summary>
    Plus,

    /// <summary>下划线键（_，通常为 Shift+-）。</summary>
    Underscore,

    /// <summary>小键盘数字键 0。</summary>
    NumPad0,

    /// <summary>小键盘数字键 1。</summary>
    NumPad1,

    /// <summary>小键盘数字键 2。</summary>
    NumPad2,

    /// <summary>小键盘数字键 3。</summary>
    NumPad3,

    /// <summary>小键盘数字键 4。</summary>
    NumPad4,

    /// <summary>小键盘数字键 5。</summary>
    NumPad5,

    /// <summary>小键盘数字键 6。</summary>
    NumPad6,

    /// <summary>小键盘数字键 7。</summary>
    NumPad7,

    /// <summary>小键盘数字键 8。</summary>
    NumPad8,

    /// <summary>小键盘数字键 9。</summary>
    NumPad9,

    /// <summary>小键盘回车键。</summary>
    NumPadEnter,

    /// <summary>小键盘加号键（+）。</summary>
    NumPadAdd,

    /// <summary>小键盘减号键（-）。</summary>
    NumPadSubtract,

    /// <summary>小键盘乘号键（*）。</summary>
    NumPadMultiply,

    /// <summary>小键盘除号键（/）。</summary>
    NumPadDivide,

    /// <summary>小键盘小数点键（.）。</summary>
    NumPadDecimal,
}
