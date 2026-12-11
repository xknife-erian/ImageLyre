namespace ImageLyre.Contracts.Preferences;

/// <summary>首选项文件的固定名称。</summary>
/// <remarks>
/// 本仓没有历史包袱，只保留通用默认名一个常量；上游为兼容旧版产品另存过一份 Mercury 专用文件名，
/// 那段复制逻辑不移植，迁移路线写在 <c>ImageLyre.Module.PreferenceService</c> 的 README。
/// </remarks>
public static class DefaultPreferenceInfo
{
    /// <summary>通用首选项默认文件名。</summary>
    public const string DEFAULT_FILE_NAME = "app-preferences.toml";
}
