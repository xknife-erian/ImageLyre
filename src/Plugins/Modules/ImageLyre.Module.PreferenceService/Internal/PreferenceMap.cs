using System.Collections.Concurrent;
using System.Collections.Immutable;
using ImageLyre.Contracts.Preferences;

namespace ImageLyre.Module.PreferenceService.Internal;

/// <summary>首选项的内存字典，键是 <see cref="PreferenceKey.ToString"/> 的结果。</summary>
/// <remarks>
/// <para>
/// 用展平文本而不是 <see cref="PreferenceKey"/> 本身作键，是因为键记录的分组名是数组、记录的自动相等性按引用比较，
/// 同一逻辑键换个实例就查不到；展平文本是稳定且可读的标识。
/// </para>
/// <para>
/// 线程安全：内部用 <see cref="System.Collections.Concurrent.ConcurrentDictionary{TKey,TValue}"/> 承接并发读写，
/// 但「读改写一条首选项」不是原子动作，调用方（服务）须自己串行化这种复合操作。
/// </para>
/// </remarks>
internal sealed class PreferenceMap
{
    private readonly ConcurrentDictionary<string, Preference> _innerMap = [];

    /// <summary>全局首选项字典的快照。</summary>
    public ImmutableDictionary<string, Preference> PreferenceDict => _innerMap.ToImmutableDictionary();

    /// <summary>获取所有首选项。</summary>
    /// <returns>当前映射里的全部首选项，顺序不作保证。</returns>
    public IEnumerable<Preference> GetAllPreferences() => _innerMap.Values;

    /// <summary>获取所有进入选项板的首选项。</summary>
    /// <returns>选项板标记为真的首选项，顺序不作保证。</returns>
    public IEnumerable<Preference> GetAllPaletteOrientedPreferences() =>
        _innerMap.Values.Where(preference => preference.PreferencePaletteParams.IsPaletteOriented);

    /// <summary>获取一条首选项。</summary>
    /// <param name="preferenceKey">首选项键。</param>
    /// <returns>命中时为该首选项，未命中时为 <see langword="null"/>。</returns>
    public Preference? GetPreference(PreferenceKey preferenceKey) =>
        _innerMap.TryGetValue(preferenceKey.ToString(), out var preference) ? preference : null;

    /// <summary>登记一条首选项；同键已存在时不覆盖。</summary>
    /// <param name="preference">待登记的首选项。</param>
    /// <returns>实际插入返回 <see langword="true"/>，同键已存在返回 <see langword="false"/>。</returns>
    /// <remarks>
    /// 不覆盖是上游语义：更新已登记项时调用方改的是同一个实例上的 <see cref="Preference.CurrentValue"/>，
    /// 再调用本方法只是空操作，因此这里返回布尔值只用于表达「有没有插进去」。
    /// </remarks>
    public bool SetPreference(Preference preference) =>
        _innerMap.TryAdd(preference.PreferenceKey.ToString(), preference);

    /// <summary>登记多条首选项。</summary>
    /// <param name="preferences">待登记的首选项。</param>
    /// <returns>全部实际插入返回 <see langword="true"/>。</returns>
    public bool SetPreferences(params Preference[] preferences)
    {
        var allAdded = true;

        foreach (var preference in preferences)
            allAdded &= SetPreference(preference);

        return allAdded;
    }
}
