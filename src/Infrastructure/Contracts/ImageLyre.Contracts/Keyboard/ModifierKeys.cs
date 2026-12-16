namespace ImageLyre.Contracts.Keyboard;

/// <summary>键盘修饰键的位标志组合。</summary>
/// <remarks>
/// 位标志可组合使用，例如 <c>Ctrl+Shift</c> 写作 <see cref="Control"/> | <see cref="Shift"/>；<see cref="All"/> 是全部四个修饰键的并集，
/// 用于掩码或全匹配。macOS 的 Command 与 Option 到 <see cref="Windows"/>、<see cref="Alt"/> 的映射由平台适配层负责。
/// </remarks>
[Flags]
public enum ModifierKeys
{
    /// <summary>没有修饰键。</summary>
    None = 0,

    /// <summary>Control 键；在 macOS 上通常映射为 Command，映射差异由平台适配层处理。</summary>
    Control = 1 << 0,

    /// <summary>Shift 键。</summary>
    Shift = 1 << 1,

    /// <summary>Alt 键；在 macOS 上通常映射为 Option。</summary>
    Alt = 1 << 2,

    /// <summary>Windows 键或 macOS 的 Command 键；被操作系统保留的组合可能无法拦截。</summary>
    Windows = 1 << 3,

    /// <summary>全部修饰键的并集。</summary>
    All = Control | Shift | Alt | Windows,
}
