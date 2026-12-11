using System.Collections.Immutable;

namespace ImageLyre.Contracts.Preferences;

/// <summary>声明一组默认首选项的插件实现的接口。</summary>
/// <remarks>
/// <para>
/// 首选项服务在初始化时扫描插件清单，只认实现了本接口的插件；<see cref="BaseModulePreference"/> 是本接口的
/// 反射式实现基类，模块通常持有一个它的派生实例并把结果转交给本接口。
/// </para>
/// <para>
/// 实现方返回的字典以 <see cref="PreferenceKey.ToString"/> 的结果为键；返回值是快照，服务不得原地修改它，
/// 调用方也不得依赖同一次调用返回同一个实例。
/// </para>
/// </remarks>
public interface IPreferenceManifest
{
    /// <summary>获取本插件声明的全部默认首选项记录。</summary>
    /// <returns>以键的展平文本为键的默认记录集合，不可为 <see langword="null"/>。</returns>
    IImmutableDictionary<string, DefaultPreferenceRecord> GetDefaultPreferenceRecords();
}
