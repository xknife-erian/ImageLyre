using System.Diagnostics.CodeAnalysis;

namespace ImageLyre.Contracts.Preferences;

/// <summary>用户首选项服务：读取、枚举、监听与修改插件声明的首选项。</summary>
/// <remarks>
/// <para>
/// 契约分成三个面：<see cref="IPreferencesService"/> 负责读取与枚举，<see cref="IPaletteOrientedPreferencesService"/>
/// 负责挑出要进首选项界面的项，<see cref="IPreferenceModifier"/> 负责写入；实现方通常一个实例同时实现三者。
/// </para>
/// <para>
/// 线程安全：读取与枚举由实现方保证可被任意线程调用；写入与读取的并发语义由实现方定义，调用方不得假设
/// 写入在返回时对其他线程立即可见，也不要跨线程持有 <see cref="Preference"/> 实例。
/// </para>
/// <para>
/// 异常隔离：读取不到键、值转换失败时由实现方抛异常，调用方负责捕获；<see cref="PreferenceUpdated"/> 的订阅方
/// 抛出的异常不得反噬写入结果，实现方须自行收容。生命周期归宿主：服务实例由首选项服务插件创建与释放，
/// 释放后再读取的结果不作保证。
/// </para>
/// </remarks>
public interface IPreferencesService : IPaletteOrientedPreferencesService, IPreferenceModifier
{
    /// <summary>获取指定键的首选项的值。</summary>
    /// <param name="preferenceKey">首选项键。</param>
    /// <returns>首选项当前值；当前值为空时返回默认值。</returns>
    /// <exception cref="InvalidOperationException">该键没有注册过。</exception>
    object GetPreferenceValue(PreferenceKey preferenceKey);

    /// <summary>获取指定键的首选项的值，并反序列化成目标类型。</summary>
    /// <typeparam name="T">目标类型。</typeparam>
    /// <param name="preferenceKey">首选项键。</param>
    /// <returns>按 <typeparamref name="T"/> 解释后的当前值。</returns>
    /// <exception cref="InvalidOperationException">该键没有注册过，或值无法转换成 <typeparamref name="T"/>；实现方可抛更具体的子类。</exception>
    T GetPreferenceValue<T>(PreferenceKey preferenceKey);

    /// <summary>获取所有首选项的键。</summary>
    /// <returns>当前已注册的键；顺序不作保证。</returns>
    IEnumerable<PreferenceKey> GetPreferenceKeys();

    /// <summary>获取所有首选项。</summary>
    /// <returns>当前已注册的首选项；顺序不作保证，元素是快照。</returns>
    IEnumerable<Preference> GetPreferences();

    /// <summary>尝试获取指定键的首选项。</summary>
    /// <param name="preferenceKey">首选项键。</param>
    /// <param name="preference">命中时为该首选项，未命中时为 <see langword="null"/>。</param>
    /// <returns>该键已注册返回 <see langword="true"/>。</returns>
    bool TryGetPreference(PreferenceKey preferenceKey, out Preference? preference);

    /// <summary>首选项的值发生更新后触发。</summary>
    /// <remarks>
    /// 一次成功写入触发一次，携带旧值与新值；整体重置这类没有单一键的动作以空键触发。
    /// 订阅方应假设事件在写入方线程上同步触发，不要在其中做耗时操作。
    /// </remarks>
    event EventHandler<PreferencesChangedEventArgs>? PreferenceUpdated;
}

/// <summary>面向选项板（首选项界面）的首选项服务：挑出标记为要上界面的项。</summary>
/// <remarks>Palette 指标签页式的选项板；本接口只做筛选，不描述界面布局，也不引用任何 UI 类型。</remarks>
public interface IPaletteOrientedPreferencesService : IPreferenceModifier
{
    /// <summary>获取进入选项板的首选项键。</summary>
    /// <returns>所有 <see cref="PreferencePaletteParams.IsPaletteOriented"/> 为 <see langword="true"/> 的键。</returns>
    IEnumerable<PreferenceKey> GetAllPaletteOrientedPreferenceKeys();

    /// <summary>获取进入选项板的首选项。</summary>
    /// <returns>所有 <see cref="PreferencePaletteParams.IsPaletteOriented"/> 为 <see langword="true"/> 的首选项。</returns>
    IEnumerable<Preference> GetAllPaletteOrientedPreferences();
}

/// <summary>首选项修改器：写入单个或多个首选项并落盘。</summary>
/// <remarks>
/// 写入是「内存 + 文件 + 事件」三件事的合成动作，实现方须保证三者对同一个键说的是同一个值；
/// 落盘失败时的内存值去留由实现方决定，调用方不得假设写入返回即已持久化。
/// </remarks>
public interface IPreferenceModifier
{
    /// <summary>设置指定键的首选项的值。</summary>
    /// <param name="key">首选项键，必须已注册。</param>
    /// <param name="value">新值，不可为 <see langword="null"/>。</param>
    /// <exception cref="InvalidOperationException">该键没有注册过、实现方禁止运行期新增首选项，或新值无法序列化成可存储的形式；实现方可抛更具体的子类。</exception>
    void ModifyPreferenceValue(PreferenceKey key, [NotNull] object value);

    /// <summary>批量修改首选项。</summary>
    /// <param name="preferences">待修改的首选项集合，元素只需 <see cref="Preference.PreferenceKey"/> 与 <see cref="Preference.CurrentValue"/>。</param>
    /// <returns>全部写入成功返回 <see langword="true"/>。</returns>
    /// <remarks>
    /// 批量语义由实现方定义：本仓当前实现逐项写入，中途失败时先前的项已经落盘，调用方须按单项失败自行补偿。
    /// </remarks>
    bool MultiModifyPreference(IEnumerable<Preference> preferences);
}
