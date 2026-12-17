using ImageLyre.Contracts;
using ImageLyre.Contracts.Commands;

namespace ImageLyre.Feature.CommandPalette.Internal;

/// <summary>命令面板列表的分区种类。</summary>
internal enum CommandPaletteSectionKind
{
    /// <summary>最近使用分区。</summary>
    Recent,

    /// <summary>全部命令分区。</summary>
    Commands,
}

/// <summary>命令面板空结果与空最近状态的种类。</summary>
internal enum CommandPaletteEmptyState
{
    /// <summary>有结果，不显示空态提示。</summary>
    None,

    /// <summary>查询没有命中，显示无结果提示。</summary>
    NoResults,

    /// <summary>最近模式没有可显示的最近命令，显示无最近提示。</summary>
    NoRecent,
}

/// <summary>命令面板里一条可执行的行。</summary>
/// <param name="Descriptor">命令描述符引用。</param>
/// <param name="Title">按当前语言解析出的标题，缺键时回退 <see cref="CommandDescriptor.DisplayName"/>。</param>
/// <param name="Category">按当前语言解析出的分类；没有时为 <see langword="null"/>。</param>
/// <param name="Description">按当前语言解析出的描述；没有时为 <see langword="null"/>。</param>
/// <param name="Gesture">键表 Effective 条目的组合键文本；没有生效手势时为 <see langword="null"/>。</param>
/// <param name="IsEnabled">命令当前是否可执行；不可执行的行仍显示但置灰。</param>
internal sealed record CommandPaletteItem(
    CommandDescriptor Descriptor,
    string Title,
    string? Category,
    string? Description,
    string? Gesture,
    bool IsEnabled)
{
    /// <summary>命令的稳定 Id。</summary>
    public string CommandId => Descriptor.CommandId;
}

/// <summary>命令面板的一个分区及其行。</summary>
/// <param name="Kind">分区种类。</param>
/// <param name="Items">分区内的行，顺序已由搜索逻辑固定。</param>
internal sealed record CommandPaletteSection(
    CommandPaletteSectionKind Kind,
    IReadOnlyList<CommandPaletteItem> Items);

/// <summary>一次搜索的完整结果：可见分区与空态提示种类。</summary>
/// <param name="Sections">可见分区；空分区不出现。</param>
/// <param name="EmptyState">空态提示种类；有结果时为 <see cref="CommandPaletteEmptyState.None"/>。</param>
internal sealed record CommandPaletteResult(
    IReadOnlyList<CommandPaletteSection> Sections,
    CommandPaletteEmptyState EmptyState);

/// <summary>命令面板的纯搜索逻辑：按当前语言字段、Keywords、调用方手势与可用性快照生成分区行。</summary>
/// <remarks>
/// 本类型不访问命令注册表、键表或习惯服务，也不保存状态；调用方负责在 UI 线程取快照后传入。
/// 匹配字段包含当前语言标题、<see cref="CommandDescriptor.DisplayName"/>、Keywords、分类、描述与 CommandId；
/// 查询按空白分词且全部词命中，空查询匹配全部；匹配不区分大小写。</remarks>
internal static class CommandPaletteSearch
{
    /// <summary>按模式、查询与快照构建命令面板结果。</summary>
    /// <param name="commands"><see cref="ICommandRegistry.GetAllCommands"/> 的 User 面快照。</param>
    /// <param name="recentCommandIds">最近命令 Id，按最近使用倒序排列。</param>
    /// <param name="query">搜索框文本；空白按空查询处理。</param>
    /// <param name="mode">普通或最近模式。</param>
    /// <param name="localization">用于解析当前语言标题、分类与描述。</param>
    /// <param name="gestures">命令 Id 到已格式化手势文本的映射；没有手势的命令不出现。</param>
    /// <param name="disabledCommandIds">当前不可执行的命令 Id 集合；集合中的命令仍显示但置灰。</param>
    /// <returns>分区列表与空态提示种类；命令缺失的最近 Id 只被过滤，不改变传入历史。</returns>
    /// <exception cref="ArgumentNullException">必需参数为 <see langword="null"/>。</exception>
    public static CommandPaletteResult Build(
        IReadOnlyList<CommandDescriptor> commands,
        IReadOnlyList<string> recentCommandIds,
        string? query,
        CommandPaletteMode mode,
        ILocalizationService localization,
        IReadOnlyDictionary<string, string>? gestures = null,
        IReadOnlySet<string>? disabledCommandIds = null)
    {
        ArgumentNullException.ThrowIfNull(commands);
        ArgumentNullException.ThrowIfNull(recentCommandIds);
        ArgumentNullException.ThrowIfNull(localization);

        string[] tokens = SplitQuery(query);
        Dictionary<string, CommandPaletteItem> byId = new(StringComparer.Ordinal);
        Dictionary<string, string> searchTexts = new(StringComparer.Ordinal);
        List<(CommandPaletteItem Item, string SearchText)> candidates = [];

        foreach (CommandDescriptor descriptor in commands)
        {
            if (!TryCreateItem(descriptor, localization, gestures, disabledCommandIds, out CommandPaletteItem? item))
                continue;

            byId[descriptor.CommandId] = item;
            string searchText = BuildSearchText(descriptor, item);
            searchTexts[descriptor.CommandId] = searchText;
            candidates.Add((item, searchText));
        }

        List<CommandPaletteSection> sections = [];
        HashSet<string> seenRecent = new(StringComparer.Ordinal);
        List<CommandPaletteItem> recentItems = [];

        foreach (string commandId in recentCommandIds)
        {
            if (string.IsNullOrWhiteSpace(commandId)
                || !seenRecent.Add(commandId)
                || !byId.TryGetValue(commandId, out CommandPaletteItem? item))
            {
                continue;
            }

            if (MatchesText(searchTexts[commandId], tokens))
                recentItems.Add(item);
        }

        if (mode == CommandPaletteMode.Recent)
        {
            if (recentItems.Count > 0)
                sections.Add(new CommandPaletteSection(CommandPaletteSectionKind.Recent, recentItems));

            CommandPaletteEmptyState empty = sections.Count > 0
                ? CommandPaletteEmptyState.None
                : tokens.Length == 0
                    ? CommandPaletteEmptyState.NoRecent
                    : CommandPaletteEmptyState.NoResults;

            return new CommandPaletteResult(sections, empty);
        }

        if (recentItems.Count > 0)
            sections.Add(new CommandPaletteSection(CommandPaletteSectionKind.Recent, recentItems));

        List<CommandPaletteItem> commandItems = [];
        foreach ((CommandPaletteItem item, string searchText) in candidates)
        {
            if (MatchesText(searchText, tokens))
                commandItems.Add(item);
        }

        commandItems.Sort(CompareByTitleThenId);
        if (commandItems.Count > 0)
            sections.Add(new CommandPaletteSection(CommandPaletteSectionKind.Commands, commandItems));

        return new CommandPaletteResult(
            sections,
            sections.Count > 0 ? CommandPaletteEmptyState.None : CommandPaletteEmptyState.NoResults);
    }

    private static bool TryCreateItem(
        CommandDescriptor descriptor,
        ILocalizationService localization,
        IReadOnlyDictionary<string, string>? gestures,
        IReadOnlySet<string>? disabledCommandIds,
        out CommandPaletteItem item)
    {
        if (!CommandDisplayText.TryResolveTitle(localization, descriptor, out string title)
            || string.IsNullOrWhiteSpace(title))
        {
            item = null!;
            return false;
        }

        string? category = CommandDisplayText.TryResolveCategory(localization, descriptor, out string categoryText)
            && !string.IsNullOrWhiteSpace(categoryText)
                ? categoryText
                : null;
        string? description = CommandDisplayText.TryResolveDescription(localization, descriptor, out string descriptionText)
            && !string.IsNullOrWhiteSpace(descriptionText)
                ? descriptionText
                : null;
        string? gesture = null;
        if (gestures is not null
            && gestures.TryGetValue(descriptor.CommandId, out string? gestureText)
            && !string.IsNullOrWhiteSpace(gestureText))
        {
            gesture = gestureText;
        }

        bool isEnabled = disabledCommandIds is null || !disabledCommandIds.Contains(descriptor.CommandId);
        item = new CommandPaletteItem(descriptor, title, category, description, gesture, isEnabled);
        return true;
    }

    private static string BuildSearchText(CommandDescriptor descriptor, CommandPaletteItem item)
    {
        List<string> fields =
        [
            item.Title,
            descriptor.DisplayName,
            descriptor.CommandId,
        ];

        if (item.Category is { Length: > 0 })
            fields.Add(item.Category);
        if (item.Description is { Length: > 0 })
            fields.Add(item.Description);
        if (descriptor.Keywords is { } keywords)
        {
            foreach (string keyword in keywords)
            {
                if (!string.IsNullOrWhiteSpace(keyword))
                    fields.Add(keyword);
            }
        }

        return string.Join('\n', fields);
    }

    private static bool MatchesText(string searchText, string[] tokens)
    {
        foreach (string token in tokens)
        {
            if (searchText.IndexOf(token, StringComparison.OrdinalIgnoreCase) < 0)
                return false;
        }

        return true;
    }

    private static string[] SplitQuery(string? query)
    {
        if (string.IsNullOrWhiteSpace(query))
            return [];

        return query.Trim().Split(
            (char[]?)null,
            StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    }

    private static int CompareByTitleThenId(CommandPaletteItem left, CommandPaletteItem right)
    {
        int titleComparison = StringComparer.OrdinalIgnoreCase.Compare(left.Title, right.Title);
        return titleComparison != 0
            ? titleComparison
            : StringComparer.Ordinal.Compare(left.CommandId, right.CommandId);
    }
}
