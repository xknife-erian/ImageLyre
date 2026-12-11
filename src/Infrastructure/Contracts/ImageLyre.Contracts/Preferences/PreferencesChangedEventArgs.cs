namespace ImageLyre.Contracts.Preferences;

/// <summary>首选项值发生更新时携带的变更内容。</summary>
/// <param name="key">被更新的首选项键；整体重置时为 <see langword="null"/>。</param>
/// <param name="oldValue">更新前的值；整体重置时为空。</param>
/// <param name="newValue">更新后的值；整体重置时为空。</param>
/// <remarks>
/// 事件只做通知，不参与事务：订阅方抛出的异常按 <see cref="IPreferencesService.PreferenceUpdated"/> 的约定
/// 由服务一侧收容，不影响已经落盘的值。
/// </remarks>
public class PreferencesChangedEventArgs(PreferenceKey? key, object? oldValue, object? newValue) : EventArgs
{
    /// <summary>被更新的首选项键；整体重置时为 <see langword="null"/>。</summary>
    public PreferenceKey? Key { get; } = key;

    /// <summary>更新前的值。</summary>
    public object? OldValue { get; } = oldValue;

    /// <summary>更新后的值。</summary>
    public object? NewValue { get; } = newValue;
}
