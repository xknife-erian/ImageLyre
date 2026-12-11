using Cangming.Logs;
using Cangming.PicoPlugins;
using Cangming.PicoPlugins.Core;
using Cangming.PicoPlugins.Core.Modules;
using Cangming.PicoPlugins.Core.Support;
using ImageLyre.Contracts.Preferences;
using ImageLyre.Module.PreferenceService.Internal;
using Microsoft.Extensions.Logging;

namespace ImageLyre.Module.PreferenceService;

/// <summary>首选项服务插件：向宿主提供 <see cref="IPreferencesService"/>，并收集各插件声明的默认首选项。</summary>
/// <remarks>
/// <para>
/// 模块只对外提供 <see cref="IPreferencesService"/>，不消费任何模块契约，因此依赖声明保持为空；
/// 它额外实现 <see cref="ISupportUsingPlugin"/>，因为默认首选项的清单要从插件管理器的
/// <see cref="IPluginManager.Plugins"/> 里扫描，而那属于插件层而非模块层能力。
/// </para>
/// <para>
/// 生命周期：<c>InjectAsync</c> 只保存插件管理器的延迟引用，不求值；<c>Build</c> 首次求值时创建服务、
/// 用插件清单完成注册并返回同一个实例，之后重复调用返回同一个延迟对象；<c>OnDispose</c> 让服务做最后一次落盘。
/// 服务实例的创建被推迟到第一次取用，是因为注册动作依赖插件管理器已经能给出完整清单。
/// </para>
/// <para>
/// 路径：默认写到 <c>%APPDATA%/ImageLyre/app-preferences.toml</c>；<c>Build</c> 的实参可以覆盖目录与文件名，
/// 测试用它把文件导向临时目录。
/// </para>
/// </remarks>
[Plugin(id: "lyre.module.preferences", name: "首选项服务")]
public sealed class PreferencesServiceModule : BasePicoModule<IPreferencesService>, ISupportUsingPlugin
{
    private static readonly ILogger s_logger = LogHub.For(typeof(PreferencesServiceModule));

    private Lazy<IPluginManager>? _pluginManagerLazy;
    private DefaultPreferencesService? _preferencesService;
    private Lazy<IPreferencesService>? _preferencesServiceLazy;

    /// <summary>首选项文件的默认目录：<c>%APPDATA%/ImageLyre</c>。</summary>
    /// <remarks>用 <see cref="Environment.SpecialFolder.ApplicationData"/> 取漫游应用数据目录，不读环境变量。</remarks>
    internal static string DefaultConfigDirectory =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ImageLyre");

    /// <summary>只保存插件管理器的延迟引用，不在注入阶段求值。</summary>
    /// <param name="pluginManagerLazy">插件管理器延迟引用。</param>
    /// <returns>被注入的插件本身。</returns>
    public Task<IPicoPlugin> InjectAsync(Lazy<IPluginManager> pluginManagerLazy)
    {
        _pluginManagerLazy = pluginManagerLazy;

        return Task.FromResult<IPicoPlugin>(this);
    }

    /// <summary>产出首选项服务；首次求值时才创建服务并装载插件清单。</summary>
    /// <param name="args">
    /// 可选的路径覆盖：<c>args[0]</c> 为目录、<c>args[1]</c> 为文件名，非字符串实参被忽略。
    /// </param>
    /// <returns>首选项服务的延迟实例；同一模块多次调用返回同一个对象。</returns>
    /// <exception cref="InvalidOperationException">首次求值前没有注入插件管理器。</exception>
    // ponytail: 上游用 IPreferencesService.PreferencesDataSaveMode 静态属性传文件名，契约去掉静态状态后改为 Build 实参；
    // 宿主若要按命令行改路径，在这里接实参而不是恢复静态属性。
    public override Lazy<IPreferencesService> Build(params object[] args)
    {
        return _preferencesServiceLazy ??= new Lazy<IPreferencesService>(() =>
        {
            var (directory, fileName) = ResolvePath(args);
            var pluginManager = _pluginManagerLazy
                                ?? throw new InvalidOperationException(
                                    "首选项服务模块尚未注入插件管理器，无法读取首选项清单。");

            _preferencesService ??= new DefaultPreferencesService(directory, fileName);
            _preferencesService.Initialize(pluginManager.Value.Plugins);

            return _preferencesService;
        });
    }

    /// <summary>启动时记录首选项服务插件已就绪。</summary>
    /// <returns>恒为 <see langword="true"/>。</returns>
    protected override Task<bool> OnStartAsync()
    {
        s_logger.LogInformation("首选项服务插件已启动。");

        return Task.FromResult(true);
    }

    /// <summary>释放首选项服务，由它做最后一次落盘。</summary>
    protected override void OnDispose() => _preferencesService?.Dispose();

    /// <summary>解析首选项文件的目录与文件名，缺省回到应用数据目录与通用默认文件名。</summary>
    private static (string Directory, string FileName) ResolvePath(object[] args)
    {
        var directory = DefaultConfigDirectory;
        var fileName = DefaultPreferenceInfo.DEFAULT_FILE_NAME;

        if (args.Length > 0 && args[0] is string directoryArgument)
            directory = directoryArgument;

        if (args.Length > 1 && args[1] is string fileNameArgument)
            fileName = fileNameArgument;

        return (directory, fileName);
    }
}
