using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;

namespace ImageLyre.Contracts.Preferences;

/// <summary>首选项清单的反射式实现基类：把派生类上的 <see cref="DefaultPreferenceRecord"/> 属性收成一张表。</summary>
/// <remarks>
/// <para>
/// 插件模块通常声明一个本类的派生实例，由模块把结果转交给 <see cref="IPreferenceManifest"/>；
/// 派生类只写属性，键与默认值由 <see cref="CreateRecord(string, object, PreferencePaletteParams?, bool, PreferenceSourceParams?)"/>
/// 生成，因此新增首选项不需要改服务。
/// </para>
/// <para>
/// 重复键的处理：上游遇到重复键只记一条错误日志并保留先注册的那条，本仓不再引入日志依赖，
/// 于是选择抛 <see cref="InvalidOperationException"/>。理由是重复键属于声明期的编码错误，静默保留其中一条
/// 会让另一个模块以为自己的默认值生效了，而失败点离真正的错误行很远；抛异常能在装载清单时立即定位。
/// </para>
/// </remarks>
public abstract class BaseModulePreference : IPreferenceManifest
{
    /// <summary>当前模块的首选项分组名，从最外层到最内层。</summary>
    public abstract string[] GroupNames { get; }

    /// <summary>获取本模块声明的全部默认首选项记录。</summary>
    /// <returns>以键的展平文本为键的默认记录集合。</returns>
    /// <exception cref="InvalidOperationException">两个属性声明了同一个键。</exception>
    public virtual IImmutableDictionary<string, DefaultPreferenceRecord> GetDefaultPreferenceRecords()
    {
        var records = new Dictionary<string, DefaultPreferenceRecord>();

        // 通过反射取所有默认首选项属性并收进字典，属性顺序即注册顺序，先出现的那个胜出。
        var properties = GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance);

        foreach (var property in properties)
        {
            if (property.PropertyType != typeof(DefaultPreferenceRecord))
                continue;

            if (property.GetValue(this) is not DefaultPreferenceRecord record)
                continue;

            var keyText = record.PreferenceKey.ToString();

            if (!records.TryAdd(keyText, record))
                throw new InvalidOperationException($"Duplicate preference key found: {keyText}");
        }

        return records.ToImmutableDictionary();
    }

    /// <summary>按当前模块的分组名快速创建一条默认首选项记录。</summary>
    /// <param name="key">首选项键名，不含分组。</param>
    /// <param name="defaultValue">首选项默认值，不可为 <see langword="null"/>。</param>
    /// <param name="preferencePalette">首选项选项板信息；为空时不进入选项板。</param>
    /// <param name="forceResetToDefaultValue">是否在初始化时强制重置为默认值。</param>
    /// <param name="preferenceSource">首选项来源信息；为空时服务补一个空来源。</param>
    /// <returns>默认首选项记录。</returns>
    protected DefaultPreferenceRecord CreateRecord(string key,
                                                   [NotNull] object defaultValue,
                                                   PreferencePaletteParams? preferencePalette = null,
                                                   bool forceResetToDefaultValue = false,
                                                   PreferenceSourceParams? preferenceSource = null)
    {
        var preferenceKey = new PreferenceKey(key, GroupNames);

        return CreateRecord(preferenceKey, defaultValue, preferencePalette, forceResetToDefaultValue, preferenceSource);
    }

    /// <summary>按调用方给出的键快速创建一条默认首选项记录。</summary>
    /// <param name="key">首选项键，可带与模块不同的分组。</param>
    /// <param name="defaultValue">首选项默认值，不可为 <see langword="null"/>。</param>
    /// <param name="preferencePalette">首选项选项板信息；为空时不进入选项板。</param>
    /// <param name="forceResetToDefaultValue">是否在初始化时强制重置为默认值。</param>
    /// <param name="preferenceSource">首选项来源信息；为空时服务补一个空来源。</param>
    /// <returns>默认首选项记录。</returns>
    /// <remarks>
    /// <paramref name="forceResetToDefaultValue"/> 当前不生效：记录上的同名属性恒为 <see langword="false"/>。
    /// 这是移植前就存在的缺陷（上游同名方法同样没有把它传下去），本任务照搬不修，登记在服务插件 README。
    /// </remarks>
    // ponytail: 保留上游签名与「参数不生效」的现状，修的时候一并改服务侧读取该标记的分支与测试。
    protected DefaultPreferenceRecord CreateRecord(PreferenceKey key,
                                                   [NotNull] object defaultValue,
                                                   PreferencePaletteParams? preferencePalette = null,
                                                   bool forceResetToDefaultValue = false,
                                                   PreferenceSourceParams? preferenceSource = null)
    {
        return new DefaultPreferenceRecord(key, defaultValue, false, preferenceSource, preferencePalette);
    }
}
