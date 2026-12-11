namespace ImageLyre.Shell.Theme.Preferences;

/// <summary>主题偏好的最小存储契约：只读写一个状态，不承诺通用设置。</summary>
/// <remarks>
/// <para>
/// 同步 IO，不返回任务；调用发生在启动早期或设置页的显式操作里，文件很小，异步只会把失败语义拆成两处。
/// </para>
/// <para>
/// <see cref="Load"/> 不得抛异常：文件缺失、损坏、版本不符或不可读时返回 <see cref="ThemePreferenceState.Default"/>，
/// 损坏文件由实现留档；<see cref="Save"/> 不得抛异常，失败返回 <see langword="false"/>，日志由 T05 决定。
/// </para>
/// </remarks>
public interface IThemePreferenceStore
{
    /// <summary>读取偏好；任何读取或解析失败都回落到 <see cref="ThemePreferenceState.Default"/>。</summary>
    /// <returns>可用的偏好状态；不会返回 <see langword="null"/>。</returns>
    ThemePreferenceState Load();

    /// <summary>原子写入偏好；失败不改变已有文件。</summary>
    /// <param name="state">要保存的主题与明暗意愿。</param>
    /// <returns>写入并替换成功时为 <see langword="true"/>；目录不可建、目标被占用或写入失败时为 <see langword="false"/>。</returns>
    bool Save(ThemePreferenceState state);
}
