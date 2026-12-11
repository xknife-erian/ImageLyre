using System.Diagnostics.CodeAnalysis;

namespace ImageLyre.Contracts.Preferences;

/// <summary>一条首选项：键、默认值、来源信息、选项板信息与当前值。</summary>
/// <remarks>
/// <para>
/// 本类型是服务对外暴露的可读快照，<see cref="CurrentValue"/> 由服务在读取时填好；调用方修改它不会落盘，
/// 落盘必须走 <see cref="IPreferenceModifier.ModifyPreferenceValue"/>，否则内存、文件与
/// <see cref="IPreferencesService.PreferenceUpdated"/> 三处会各说各话。
/// </para>
/// <para>
/// 线程安全与生命周期由持有它的服务负责：服务内部可能被多线程读取，调用方拿到实例后只读使用即可，
/// 不要在其他线程上原地改 <see cref="CurrentValue"/>。
/// </para>
/// </remarks>
public class Preference(PreferenceKey preferenceKey,
                        [NotNull] object defaultValue,
                        PreferenceSourceParams preferenceSourceParams,
                        PreferencePaletteParams preferencePaletteParams)
{
    /// <summary>首选项键。</summary>
    public PreferenceKey PreferenceKey { get; } = preferenceKey;

    /// <summary>首选项默认值，用于缺省、转换失败与重置。</summary>
    public object DefaultValue { get; } = defaultValue;

    /// <summary>首选项来源信息，描述它属于哪个模块。</summary>
    public PreferenceSourceParams PreferenceSourceParams { get; } = preferenceSourceParams;

    /// <summary>首选项选项板信息，决定它是否出现在首选项界面及以何种控件编辑。</summary>
    public PreferencePaletteParams PreferencePaletteParams { get; } = preferencePaletteParams;

    /// <summary>首选项当前值；为空时调用方应回落到 <see cref="DefaultValue"/>。</summary>
    public object CurrentValue { get; set; } = defaultValue;
}
