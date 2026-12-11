using Cangming.PicoPlugins.Core;
using ImageLyre.Contracts.Preferences;

namespace ImageLyre.Module.PreferenceService.Internal;

/// <summary>从插件清单里收集默认首选项记录并交给服务注册。</summary>
/// <remarks>
/// 只有实现了 <see cref="IPreferenceManifest"/> 的插件参与收集；清单顺序由插件管理器的
/// <see cref="IPluginManager.Plugins"/> 决定，收集结果是各清单记录的顺序拼接。
/// </remarks>
internal static class DefaultPreferenceRecordLoader
{
    /// <summary>把插件清单里声明的默认首选项注册到服务上。</summary>
    /// <param name="preferencesService">接收记录的服务实例。</param>
    /// <param name="pluginList">当前插件清单。</param>
    /// <exception cref="InvalidOperationException">两个清单声明了同一个键，或记录本身不合法。</exception>
    public static void Load(DefaultPreferencesService preferencesService, IEnumerable<IPicoPlugin> pluginList)
    {
        var manifests = pluginList.OfType<IPreferenceManifest>().ToList();

        var defaultPreferenceList = manifests.SelectMany(manifest => manifest.GetDefaultPreferenceRecords().Values)
            .ToList();

        preferencesService.HandleDefaultPreferenceRecords([.. defaultPreferenceList]);
    }
}
