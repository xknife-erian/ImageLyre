namespace ImageLyre.Feature.CommandPalette;

/// <summary>命令面板用到的资源键；键前缀固定为 <c>lyre.feature.commandpalette.</c>，避免与其它插件撞键。</summary>
internal static class CommandPaletteStringKeys
{
    /// <summary>命令 <c>lyre.commands.palette</c> 的标题键。</summary>
    public const string CommandTitle = "lyre.feature.commandpalette.command.palette.title";

    /// <summary>命令 <c>lyre.commands.recent</c> 的标题键。</summary>
    public const string RecentCommandTitle = "lyre.feature.commandpalette.command.recent.title";

    /// <summary>两个命令共用的分类键。</summary>
    public const string CommandCategory = "lyre.feature.commandpalette.command.category";

    /// <summary>命令 <c>lyre.commands.palette</c> 的描述键。</summary>
    public const string CommandDescription = "lyre.feature.commandpalette.command.palette.description";

    /// <summary>命令 <c>lyre.commands.recent</c> 的描述键。</summary>
    public const string RecentCommandDescription = "lyre.feature.commandpalette.command.recent.description";

    /// <summary>命令面板窗口标题。</summary>
    public const string WindowTitle = "lyre.feature.commandpalette.window.title";

    /// <summary>搜索框占位文案。</summary>
    public const string SearchPlaceholder = "lyre.feature.commandpalette.search.placeholder";

    /// <summary>「最近」分区标题。</summary>
    public const string SectionRecent = "lyre.feature.commandpalette.section.recent";

    /// <summary>「命令」分区标题。</summary>
    public const string SectionCommands = "lyre.feature.commandpalette.section.commands";

    /// <summary>查询没有命中任何命令时的提示。</summary>
    public const string NoResults = "lyre.feature.commandpalette.empty.results";

    /// <summary>最近模式没有可显示最近命令时的提示。</summary>
    public const string NoRecent = "lyre.feature.commandpalette.empty.recent";

    /// <summary>Feature 已停止或命令面板不可用时命令返回的失败消息。</summary>
    public const string Unavailable = "lyre.feature.commandpalette.error.unavailable";

    /// <summary>命令面板窗口创建或显示失败时命令返回的失败消息。</summary>
    public const string OpenFailed = "lyre.feature.commandpalette.error.open";
}
