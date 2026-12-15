using PreferenceEntry = ImageLyre.Contracts.Preferences.Preference;

namespace ImageLyre.Feature.Preference.Internal;

/// <summary>首选项树的一个节点，标识一条分组路径以及该分组下直接声明的偏好。</summary>
/// <remarks>
/// <para>
/// <see cref="GroupNames"/> 是节点在树上的完整路径；<see cref="Preferences"/> 只收分组路径与它严格相等的偏好，
/// 不合并子分组的项，因此选父节点不会把子分组的编辑器混进右侧页面。
/// </para>
/// <para>
/// 节点是不可变快照：每次打开窗口都从服务当前的首选项重新构建，不跨窗口缓存树。
/// </para>
/// </remarks>
internal sealed class PreferenceTreeNode
{
    /// <summary>创建一个树节点。</summary>
    /// <param name="name">节点显示名；通用节点取本地化后的「通用」，其余取路径最后一段。</param>
    /// <param name="groupNames">分组路径，空数组表示无分组的通用节点。</param>
    /// <param name="children">子节点，已按序号排序。</param>
    /// <param name="preferences">分组路径严格等于本节点的偏好，已按 Order 排序。</param>
    public PreferenceTreeNode(string name,
                              IReadOnlyList<string> groupNames,
                              IReadOnlyList<PreferenceTreeNode> children,
                              IReadOnlyList<PreferenceEntry> preferences)
    {
        Name          = name;
        GroupNames    = groupNames;
        Children      = children;
        Preferences   = preferences;
    }

    /// <summary>节点显示名。</summary>
    public string Name { get; }

    /// <summary>节点在树上的完整分组路径；通用节点为空。</summary>
    public IReadOnlyList<string> GroupNames { get; }

    /// <summary>子节点，按分组名序号排序。</summary>
    public IReadOnlyList<PreferenceTreeNode> Children { get; }

    /// <summary>分组路径严格等于本节点的偏好。</summary>
    public IReadOnlyList<PreferenceEntry> Preferences { get; }

    /// <summary>是否为无分组的通用节点。</summary>
    public bool IsGeneral => GroupNames.Count == 0;

    /// <summary>返回显示名，便于诊断与日志。</summary>
    /// <returns>节点显示名。</returns>
    public override string ToString() => Name;
}
