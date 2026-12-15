using ImageLyre.Contracts.Preferences;
using PreferenceEntry = ImageLyre.Contracts.Preferences.Preference;

namespace ImageLyre.Feature.Preference.Internal;

/// <summary>把首选项集合按分组路径构造成一棵轻量树。</summary>
/// <remarks>
/// <para>
/// 节点的兄弟顺序只由分组名的序号决定，与输入顺序无关：首选项服务返回的键来自并发字典，
/// 枚举顺序不稳定，照输入顺序建树会让同一台机器每次打开窗口看到不同的树序。
/// </para>
/// <para>
/// 无分组的偏好归到一个 <see cref="PreferenceTreeNode.GroupNames"/> 为空、显示名取
/// <c>generalGroupName</c> 的根节点，并排在最前；它有偏好但没有子节点。
/// </para>
/// </remarks>
internal static class PreferenceTreeBuilder
{
    /// <summary>无分组偏好的默认节点显示名。</summary>
    public const string GeneralGroupName = "通用";

    private const char PathSeparator = '\u001F';

    /// <summary>构造首选项树。</summary>
    /// <param name="preferences">进入选项板的首选项，元素会被原样保留在节点的偏好列表里。</param>
    /// <param name="generalGroupName">无分组节点的显示名。</param>
    /// <returns>根节点列表：通用节点（若存在）在前，其后按分组名序号排列。</returns>
    /// <exception cref="ArgumentNullException"><paramref name="preferences"/> 为 <see langword="null"/>。</exception>
    /// <exception cref="ArgumentException"><paramref name="generalGroupName"/> 为空白。</exception>
    public static IReadOnlyList<PreferenceTreeNode> Build(IEnumerable<PreferenceEntry> preferences,
                                                          string generalGroupName = GeneralGroupName)
    {
        ArgumentNullException.ThrowIfNull(preferences);
        ArgumentException.ThrowIfNullOrWhiteSpace(generalGroupName);

        var groups = preferences
            .GroupBy(preference => FormatPath(preference.PreferenceKey.GroupNames), StringComparer.Ordinal)
            .Select(group => new GroupEntry(group.First().PreferenceKey.GroupNames, group.ToList()))
            .ToList();

        var roots = new List<PreferenceTreeNode>();

        var general = groups.FirstOrDefault(group => group.Path.Length == 0);

        if (general is not null)
            roots.Add(new PreferenceTreeNode(generalGroupName, [], [], Sort(general.Preferences)));

        roots.AddRange(BuildLevels([.. groups.Where(group => group.Path.Length > 0)], depth: 0));

        return roots;
    }

    /// <summary>按 Order 与键的展平文本排序一组偏好。</summary>
    /// <param name="preferences">待排序的偏好。</param>
    /// <returns>排序后的偏好；同 Order 的项按键的展平文本序号排列，与输入顺序无关。</returns>
    /// <exception cref="ArgumentNullException"><paramref name="preferences"/> 为 <see langword="null"/>。</exception>
    public static IReadOnlyList<PreferenceEntry> Sort(IEnumerable<PreferenceEntry> preferences)
    {
        ArgumentNullException.ThrowIfNull(preferences);

        return
        [
            .. preferences
               .OrderBy(preference => preference.PreferencePaletteParams is PreferencePaletteLayoutParams layout
                                          ? layout.Order
                                          : 0)
               .ThenBy(preference => preference.PreferenceKey.ToString(), StringComparer.Ordinal),
        ];
    }

    /// <summary>在给定深度上按分组名分组并递归建节点。</summary>
    private static List<PreferenceTreeNode> BuildLevels(List<GroupEntry> entries, int depth)
    {
        var nodes = new List<PreferenceTreeNode>();

        var segments = entries.Select(entry => entry.Path[depth])
            .Distinct(StringComparer.Ordinal)
            .OrderBy(segment => segment, StringComparer.Ordinal);

        foreach (var segment in segments)
        {
            string[] path = [.. entries.First(entry => entry.Path[depth] == segment).Path[..(depth + 1)]];

            var exact = entries.FirstOrDefault(entry => entry.Path.Length == depth + 1 && entry.Path[depth] == segment);

            var children = BuildLevels(
                [.. entries.Where(entry => entry.Path.Length > depth + 1 && entry.Path[depth] == segment)],
                depth + 1);

            nodes.Add(new PreferenceTreeNode(segment,
                                             path,
                                             children,
                                             exact is null ? [] : Sort(exact.Preferences)));
        }

        return nodes;
    }

    private static string FormatPath(string[] groupNames) => string.Join(PathSeparator, groupNames);

    private sealed record GroupEntry(string[] Path, List<PreferenceEntry> Preferences);
}
