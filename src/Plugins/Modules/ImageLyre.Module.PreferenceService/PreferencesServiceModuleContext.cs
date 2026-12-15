using Cangming.PicoPlugins.Core;
using Cangming.PicoPlugins.Core.Modules;
using ImageLyre.Contracts.Preferences;
using ImageLyre.Module.PreferenceService.Internal;

namespace ImageLyre.Module.PreferenceService;

/// <summary>首选项服务插件自己的上下文：保存插件管理器延迟引用、路径配置与服务实例。</summary>
/// <remarks>
/// <para>
/// 依赖声明为空，本类只提供状态与取用入口；路径在构造时确定，服务实例由模块属性在首次求值时写入并缓存。
/// 插件管理器延迟引用由 <see cref="PreferencesServiceModule.InjectAsync"/> 存入，只有服务创建时才求值，
/// 因此构造与注入阶段不访问插件清单。
/// </para>
/// </remarks>
internal sealed class PreferencesServiceModuleContext : BaseModuleContext
{
    private Lazy<IPluginManager>? _pluginManagerLazy;

    /// <summary>创建一个使用默认目录与默认文件名的上下文。</summary>
    public PreferencesServiceModuleContext()
        : this(PreferencesServiceModule.DefaultConfigDirectory, DefaultPreferenceInfo.DEFAULT_FILE_NAME)
    {
    }

    /// <summary>创建一个使用指定目录与默认文件名的上下文。</summary>
    /// <param name="configDirectory">首选项文件所在目录，不可为空白。</param>
    /// <exception cref="ArgumentException"><paramref name="configDirectory"/> 为空白。</exception>
    public PreferencesServiceModuleContext(string configDirectory)
        : this(configDirectory, DefaultPreferenceInfo.DEFAULT_FILE_NAME)
    {
    }

    /// <summary>创建一个使用指定目录与文件名的上下文。</summary>
    /// <param name="configDirectory">首选项文件所在目录，不可为空白。</param>
    /// <param name="preferencesFileName">首选项文件名，不可为空白。</param>
    /// <exception cref="ArgumentException"><paramref name="configDirectory"/> 或 <paramref name="preferencesFileName"/> 为空白。</exception>
    public PreferencesServiceModuleContext(string configDirectory, string preferencesFileName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(configDirectory);
        ArgumentException.ThrowIfNullOrWhiteSpace(preferencesFileName);
        ConfigDirectory = configDirectory;
        PreferencesFileName = preferencesFileName;
    }

    /// <summary>首选项文件所在目录。</summary>
    public string ConfigDirectory { get; }

    /// <summary>首选项文件名，不含路径。</summary>
    public string PreferencesFileName { get; }

    /// <summary>插件管理器的延迟引用；尚未注入时为 <see langword="null"/>。</summary>
    public Lazy<IPluginManager>? PluginManager => _pluginManagerLazy;

    /// <summary>已创建的首选项服务；尚未取用或创建失败时为 <see langword="null"/>。</summary>
    public DefaultPreferencesService? Service { get; set; }

    /// <summary>接收宿主注入的插件管理器延迟引用，只保存不求值。</summary>
    /// <param name="pluginManagerLazy">插件管理器延迟引用，不可为 <see langword="null"/>。</param>
    /// <exception cref="ArgumentNullException"><paramref name="pluginManagerLazy"/> 为 <see langword="null"/>。</exception>
    public void SetPluginManager(Lazy<IPluginManager> pluginManagerLazy)
    {
        ArgumentNullException.ThrowIfNull(pluginManagerLazy);
        _pluginManagerLazy = pluginManagerLazy;
    }
}
