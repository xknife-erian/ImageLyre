namespace ImageLyre.Feature.Preference;

/// <summary>首选项功能用到的资源键；键前缀固定为 <c>lyre.feature.preference.</c>，避免与其它插件撞键。</summary>
internal static class PreferenceStringKeys
{
    /// <summary>顶层菜单「工具」的标题键。</summary>
    public const string MenuTools = "lyre.feature.preference.menu.tools";

    /// <summary>菜单项「首选项」的标题键。</summary>
    public const string MenuPreferences = "lyre.feature.preference.menu.preferences";

    /// <summary>首选项窗口标题。</summary>
    public const string WindowTitle = "lyre.feature.preference.window.title";

    /// <summary>无分组偏好的树节点显示名。</summary>
    public const string GeneralGroup = "lyre.feature.preference.group.general";

    /// <summary>保存按钮。</summary>
    public const string Save = "lyre.feature.preference.button.save";

    /// <summary>关闭按钮。</summary>
    public const string Close = "lyre.feature.preference.button.close";

    /// <summary>保存成功状态。</summary>
    public const string SaveSucceeded = "lyre.feature.preference.status.saved";

    /// <summary>保存失败状态。</summary>
    public const string SaveFailed = "lyre.feature.preference.status.failed";

    /// <summary>选中分组没有可编辑项时的空态提示。</summary>
    public const string EmptyGroup = "lyre.feature.preference.empty.group";

    /// <summary>没有任何可显示首选项时树里的空态提示。</summary>
    public const string EmptyTree = "lyre.feature.preference.empty.tree";
}
