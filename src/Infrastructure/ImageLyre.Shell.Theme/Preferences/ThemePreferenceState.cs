using ImageLyre.Shell.Contracts.Theming;

namespace ImageLyre.Shell.Theme.Preferences;

/// <summary>主题偏好的持久化状态：主题 Id 与用户明暗意愿，两个字段独立保存。</summary>
/// <param name="ThemeId">主题 Id，必须与主题文件 <c>Id</c> 一致；默认 <c>LyreLab</c>。</param>
/// <param name="Appearance">用户意愿，默认 <see cref="ThemePreference.System"/>；不保存解析后的明暗结果。</param>
/// <remarks>
/// 这是主题专用模型，不是全局设置模型；后续全局首选项服务单独立项，不把面板密度、缩放或语言并进来。
/// </remarks>
public sealed record ThemePreferenceState(string ThemeId, ThemePreference Appearance)
{
    /// <summary>缺省状态：默认主题 + 跟随系统。</summary>
    public static ThemePreferenceState Default { get; } =
        new(LyreThemeCatalog.ThemeId, ThemePreference.System);
}
