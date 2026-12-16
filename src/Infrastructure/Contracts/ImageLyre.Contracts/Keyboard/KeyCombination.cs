using System.Text;

namespace ImageLyre.Contracts.Keyboard;

/// <summary>键盘快捷键组合：一个主键加一组修饰键，只承载数据，不执行快捷键。</summary>
/// <remarks>
/// <para>
/// 组合是不可变值类型，构造时拒绝 <see cref="KeyCode.None"/> 主键，相等性由主键与修饰键共同决定，可安全跨线程传递并用作字典键。
/// 默认值 <c>default(KeyCombination)</c> 的主键为 <see cref="KeyCode.None"/>，属于非法组合，只应在解析失败等哨兵场景出现。
/// </para>
/// <para>
/// 本类型不绑定 UI 框架或键表：快捷键解析、冲突检测与用户覆盖后续由 Shell Contracts 的键表承担，命令注册表只保存
/// <see cref="Commands.CommandDescriptor.DefaultShortcut"/> 数据，不执行按键监听或热键注册。
/// </para>
/// </remarks>
public readonly struct KeyCombination : IEquatable<KeyCombination>
{
    /// <summary>组合中的主按键。</summary>
    public KeyCode Key { get; }

    /// <summary>组合中激活的修饰键；没有修饰键时为 <see cref="ModifierKeys.None"/>。</summary>
    public ModifierKeys Modifiers { get; }

    /// <summary>创建一个快捷键组合。</summary>
    /// <param name="key">主按键，不能为 <see cref="KeyCode.None"/>。</param>
    /// <param name="modifiers">修饰键组合，默认 <see cref="ModifierKeys.None"/>。</param>
    /// <exception cref="ArgumentException"><paramref name="key"/> 为 <see cref="KeyCode.None"/>，参数名为 <c>key</c>。</exception>
    public KeyCombination(KeyCode key, ModifierKeys modifiers = ModifierKeys.None)
    {
        if (key == KeyCode.None)
            throw new ArgumentException("主按键不能为 None。", nameof(key));

        Key = key;
        Modifiers = modifiers;
    }

    /// <summary>判断两个快捷键组合的主键与修饰键是否都相同。</summary>
    /// <param name="other">用于比较的另一组合。</param>
    /// <returns>主键与修饰键均相同时为 <see langword="true"/>。</returns>
    public bool Equals(KeyCombination other)
    {
        return Key == other.Key && Modifiers == other.Modifiers;
    }

    /// <summary>判断此组合是否等于指定对象。</summary>
    /// <param name="obj">用于比较的对象，可为 <see langword="null"/>。</param>
    /// <returns><paramref name="obj"/> 是值相等的 <see cref="KeyCombination"/> 时为 <see langword="true"/>。</returns>
    public override bool Equals(object? obj)
    {
        return obj is KeyCombination other && Equals(other);
    }

    /// <summary>获取此组合的哈希码。</summary>
    /// <returns>由主键与修饰键共同决定的哈希码。</returns>
    public override int GetHashCode()
    {
        unchecked
        {
            return ((int)Key * 397) ^ (int)Modifiers;
        }
    }

    /// <summary>返回组合的通用英文缩写文本，例如 <c>Ctrl+Shift+S</c>。</summary>
    /// <returns>修饰键按 Ctrl、Alt、Shift、Win 顺序拼接后的文本；本地化显示由界面层处理。</returns>
    /// <remarks>
    /// 符号键与小键盘键可能输出相同文本（如减号与小键盘减号都输出 <c>-</c>），<c>+</c> 还会与分隔符冲突，
    /// 因此本方法输出不保证与 <see cref="TryParse"/> 完全互逆，详见 <see cref="TryParse"/> 的说明。
    /// </remarks>
    public override string ToString()
    {
        var parts = new StringBuilder();

        if (Modifiers.HasFlag(ModifierKeys.Control))
            parts.Append("Ctrl+");
        if (Modifiers.HasFlag(ModifierKeys.Alt))
            parts.Append("Alt+");
        if (Modifiers.HasFlag(ModifierKeys.Shift))
            parts.Append("Shift+");
        if (Modifiers.HasFlag(ModifierKeys.Windows))
            parts.Append("Win+");

        parts.Append(Key switch
        {
            KeyCode.D0 => "0",
            KeyCode.D1 => "1",
            KeyCode.D2 => "2",
            KeyCode.D3 => "3",
            KeyCode.D4 => "4",
            KeyCode.D5 => "5",
            KeyCode.D6 => "6",
            KeyCode.D7 => "7",
            KeyCode.D8 => "8",
            KeyCode.D9 => "9",

            KeyCode.A => "A",
            KeyCode.B => "B",
            KeyCode.C => "C",
            KeyCode.D => "D",
            KeyCode.E => "E",
            KeyCode.F => "F",
            KeyCode.G => "G",
            KeyCode.H => "H",
            KeyCode.I => "I",
            KeyCode.J => "J",
            KeyCode.K => "K",
            KeyCode.L => "L",
            KeyCode.M => "M",
            KeyCode.N => "N",
            KeyCode.O => "O",
            KeyCode.P => "P",
            KeyCode.Q => "Q",
            KeyCode.R => "R",
            KeyCode.S => "S",
            KeyCode.T => "T",
            KeyCode.U => "U",
            KeyCode.V => "V",
            KeyCode.W => "W",
            KeyCode.X => "X",
            KeyCode.Y => "Y",
            KeyCode.Z => "Z",

            KeyCode.F1 => "F1",
            KeyCode.F2 => "F2",
            KeyCode.F3 => "F3",
            KeyCode.F4 => "F4",
            KeyCode.F5 => "F5",
            KeyCode.F6 => "F6",
            KeyCode.F7 => "F7",
            KeyCode.F8 => "F8",
            KeyCode.F9 => "F9",
            KeyCode.F10 => "F10",
            KeyCode.F11 => "F11",
            KeyCode.F12 => "F12",

            KeyCode.Enter => "Enter",
            KeyCode.Escape => "Esc",
            KeyCode.Space => "Space",
            KeyCode.Tab => "Tab",
            KeyCode.Backspace => "Backspace",
            KeyCode.Delete => "Del",
            KeyCode.Insert => "Ins",
            KeyCode.Home => "Home",
            KeyCode.End => "End",
            KeyCode.PageUp => "PgUp",
            KeyCode.PageDown => "PgDn",

            KeyCode.Up => "↑",
            KeyCode.Down => "↓",
            KeyCode.Left => "←",
            KeyCode.Right => "→",

            KeyCode.Comma => ",",
            KeyCode.Period => ".",
            KeyCode.Slash => "/",
            KeyCode.Semicolon => ";",
            KeyCode.Quote => "'",
            KeyCode.Backquote => "`",
            KeyCode.BracketLeft => "[",
            KeyCode.BracketRight => "]",
            KeyCode.Backslash => "\\",
            KeyCode.Minus => "-",
            KeyCode.Equal => "=",
            KeyCode.Plus => "+",
            KeyCode.Underscore => "_",

            KeyCode.NumPad0 => "Num0",
            KeyCode.NumPad1 => "Num1",
            KeyCode.NumPad2 => "Num2",
            KeyCode.NumPad3 => "Num3",
            KeyCode.NumPad4 => "Num4",
            KeyCode.NumPad5 => "Num5",
            KeyCode.NumPad6 => "Num6",
            KeyCode.NumPad7 => "Num7",
            KeyCode.NumPad8 => "Num8",
            KeyCode.NumPad9 => "Num9",
            KeyCode.NumPadEnter => "NumEnter",
            KeyCode.NumPadAdd => "+",
            KeyCode.NumPadSubtract => "-",
            KeyCode.NumPadMultiply => "*",
            KeyCode.NumPadDivide => "/",
            KeyCode.NumPadDecimal => ".",

            _ => Key.ToString(),
        });

        return parts.ToString();
    }

    /// <summary>解析快捷键文本，例如 <c>Ctrl+Shift+S</c> 或 <c>F5</c>。</summary>
    /// <param name="text">快捷键文本；修饰键顺序任意且不区分大小写，<c>null</c>、空白、未知修饰键与未知主键均无法解析。</param>
    /// <param name="result">解析成功时为对应组合；失败时为 <c>default</c>（主键为 <see cref="KeyCode.None"/>）。</param>
    /// <returns>解析成功返回 <see langword="true"/>；否则返回 <see langword="false"/>。</returns>
    /// <remarks>
    /// 本方法与 <see cref="ToString"/> 在绝大多数成员上互为逆操作，但有两处结构性歧义：<c>+</c> 是分隔符，所以
    /// <see cref="KeyCode.Plus"/> 与 <see cref="KeyCode.NumPadAdd"/> 的 <see cref="ToString"/> 输出无法再解析，只能经枚举名
    /// <c>Plus</c>、<c>NumPadAdd</c> 解析；符号键与小键盘键输出相同的文本按主键盘版本解析，小键盘版本经枚举名可达。
    /// </remarks>
    public static bool TryParse(string? text, out KeyCombination result)
    {
        result = default;

        if (string.IsNullOrWhiteSpace(text))
            return false;

        var segments = text.Split('+', StringSplitOptions.TrimEntries);

        var modifiers = ModifierKeys.None;
        for (var i = 0; i < segments.Length - 1; i++)
        {
            if (!TryParseModifier(segments[i], out var modifier))
                return false;
            modifiers |= modifier;
        }

        if (!TryParseKey(segments[^1], out var key))
            return false;

        try
        {
            result = new KeyCombination(key, modifiers);
            return true;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    /// <summary>比较两个快捷键组合是否相等。</summary>
    /// <param name="left">左操作数。</param>
    /// <param name="right">右操作数。</param>
    /// <returns>主键与修饰键均相同时为 <see langword="true"/>。</returns>
    public static bool operator ==(KeyCombination left, KeyCombination right)
    {
        return left.Equals(right);
    }

    /// <summary>比较两个快捷键组合是否不相等。</summary>
    /// <param name="left">左操作数。</param>
    /// <param name="right">右操作数。</param>
    /// <returns>主键或修饰键不同时为 <see langword="true"/>。</returns>
    public static bool operator !=(KeyCombination left, KeyCombination right)
    {
        return !(left == right);
    }

    /// <summary><see cref="ToString"/> 输出名到 <see cref="KeyCode"/> 的解析表，键名不区分大小写。</summary>
    private static readonly Dictionary<string, KeyCode> s_keyNames = new(StringComparer.OrdinalIgnoreCase)
    {
        ["0"] = KeyCode.D0, ["1"] = KeyCode.D1, ["2"] = KeyCode.D2, ["3"] = KeyCode.D3,
        ["4"] = KeyCode.D4, ["5"] = KeyCode.D5, ["6"] = KeyCode.D6, ["7"] = KeyCode.D7,
        ["8"] = KeyCode.D8, ["9"] = KeyCode.D9,
        ["A"] = KeyCode.A, ["B"] = KeyCode.B, ["C"] = KeyCode.C, ["D"] = KeyCode.D,
        ["E"] = KeyCode.E, ["F"] = KeyCode.F, ["G"] = KeyCode.G, ["H"] = KeyCode.H,
        ["I"] = KeyCode.I, ["J"] = KeyCode.J, ["K"] = KeyCode.K, ["L"] = KeyCode.L,
        ["M"] = KeyCode.M, ["N"] = KeyCode.N, ["O"] = KeyCode.O, ["P"] = KeyCode.P,
        ["Q"] = KeyCode.Q, ["R"] = KeyCode.R, ["S"] = KeyCode.S, ["T"] = KeyCode.T,
        ["U"] = KeyCode.U, ["V"] = KeyCode.V, ["W"] = KeyCode.W, ["X"] = KeyCode.X,
        ["Y"] = KeyCode.Y, ["Z"] = KeyCode.Z,
        ["F1"] = KeyCode.F1, ["F2"] = KeyCode.F2, ["F3"] = KeyCode.F3, ["F4"] = KeyCode.F4,
        ["F5"] = KeyCode.F5, ["F6"] = KeyCode.F6, ["F7"] = KeyCode.F7, ["F8"] = KeyCode.F8,
        ["F9"] = KeyCode.F9, ["F10"] = KeyCode.F10, ["F11"] = KeyCode.F11, ["F12"] = KeyCode.F12,
        ["Enter"] = KeyCode.Enter, ["Esc"] = KeyCode.Escape, ["Space"] = KeyCode.Space,
        ["Tab"] = KeyCode.Tab, ["Backspace"] = KeyCode.Backspace, ["Del"] = KeyCode.Delete,
        ["Ins"] = KeyCode.Insert, ["Home"] = KeyCode.Home, ["End"] = KeyCode.End,
        ["PgUp"] = KeyCode.PageUp, ["PgDn"] = KeyCode.PageDown,
        ["↑"] = KeyCode.Up, ["↓"] = KeyCode.Down, ["←"] = KeyCode.Left, ["→"] = KeyCode.Right,
        [","] = KeyCode.Comma, ["."] = KeyCode.Period, ["/"] = KeyCode.Slash,
        [";"] = KeyCode.Semicolon, ["'"] = KeyCode.Quote, ["`"] = KeyCode.Backquote,
        ["["] = KeyCode.BracketLeft, ["]"] = KeyCode.BracketRight, ["\\"] = KeyCode.Backslash,
        ["-"] = KeyCode.Minus, ["="] = KeyCode.Equal, ["_"] = KeyCode.Underscore,
        ["Num0"] = KeyCode.NumPad0, ["Num1"] = KeyCode.NumPad1, ["Num2"] = KeyCode.NumPad2,
        ["Num3"] = KeyCode.NumPad3, ["Num4"] = KeyCode.NumPad4, ["Num5"] = KeyCode.NumPad5,
        ["Num6"] = KeyCode.NumPad6, ["Num7"] = KeyCode.NumPad7, ["Num8"] = KeyCode.NumPad8,
        ["Num9"] = KeyCode.NumPad9, ["NumEnter"] = KeyCode.NumPadEnter,
        ["*"] = KeyCode.NumPadMultiply,
    };

    /// <summary>解析单个修饰键段。</summary>
    private static bool TryParseModifier(string segment, out ModifierKeys modifier)
    {
        modifier = ModifierKeys.None;
        switch (segment.ToUpperInvariant())
        {
            case "CTRL":
                modifier = ModifierKeys.Control;
                return true;
            case "ALT":
                modifier = ModifierKeys.Alt;
                return true;
            case "SHIFT":
                modifier = ModifierKeys.Shift;
                return true;
            case "WIN":
                modifier = ModifierKeys.Windows;
                return true;
            default:
                return false;
        }
    }

    /// <summary>解析主键段：先查输出名表，再按枚举名解析并拒绝纯数字与 <see cref="KeyCode.None"/>。</summary>
    private static bool TryParseKey(string segment, out KeyCode key)
    {
        if (s_keyNames.TryGetValue(segment, out key))
            return true;

        if (!int.TryParse(segment, out _)
            && Enum.TryParse<KeyCode>(segment, ignoreCase: true, out var parsed)
            && parsed != KeyCode.None)
        {
            key = parsed;
            return true;
        }

        key = default;
        return false;
    }
}
