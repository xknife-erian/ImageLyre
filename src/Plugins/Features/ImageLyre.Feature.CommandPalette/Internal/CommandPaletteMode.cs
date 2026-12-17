namespace ImageLyre.Feature.CommandPalette.Internal;

/// <summary>命令面板的显示模式。</summary>
internal enum CommandPaletteMode
{
    /// <summary>普通模式：显示最近（非空时）与全部命令两个分区。</summary>
    Palette,

    /// <summary>最近模式：只显示最近分区。</summary>
    Recent,
}
