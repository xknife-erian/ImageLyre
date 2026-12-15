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
/// <see cref="IPluginManager.Plugins"/> 里扫描，而那属于插件层而非模块层能力。路径配置、插件管理器延迟引用、
/// 服务实例都保存在 <see cref="PreferencesServiceModuleContext"/>，模块只负责装配与生命周期。
/// </para>
/// <para>
/// 生命周期：<c>InjectAsync</c> 只保存插件管理器的延迟引用，不求值；<see cref="Module"/> 首次求值时创建
/// <see cref="DefaultPreferencesService"/>、用插件清单完成注册并返回同一个实例；<see cref="OnStopAsync"/> 让服务落盘，
/// <see cref="OnDispose"/> 只做兜底落盘；服务创建失败不会缓存异常，修复后可再次求值。
/// </para>
/// <para>
/// 路径：生产无参构造使用 <c>%APPDATA%/ImageLyre/app-preferences.toml</c>；测试通过内部构造注入带临时目录与文件名的
/// <see cref="PreferencesServiceModuleContext"/>，不再经 <c>Build</c> 实参覆盖路径。
/// </para>
/// </remarks>
[Plugin(id: "lyre.module.preferences", name: "首选项服务")]
public sealed class PreferencesServiceModule : BasePicoModule<IPreferencesService>, ISupportUsingPlugin
{
    private static readonly ILogger s_logger = LogHub.For(typeof(PreferencesServiceModule));

    private readonly PreferencesServiceModuleContext _context;

    /// <summary>首选项文件的默认目录：<c>%APPDATA%/ImageLyre</c>。</summary>
    /// <remarks>用 <see cref="Environment.SpecialFolder.ApplicationData"/> 取漫游应用数据目录，不读环境变量。</remarks>
    internal static string DefaultConfigDirectory =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ImageLyre");

    /// <summary>创建一个使用默认路径的首选项服务插件。</summary>
    public PreferencesServiceModule() : this(new PreferencesServiceModuleContext())
    {
    }

    /// <summary>用调用方提供的上下文创建首选项服务插件；供测试注入临时路径。</summary>
    /// <param name="context">已配置路径的首选项服务上下文，不可为 <see langword="null"/>。</param>
    /// <exception cref="ArgumentNullException"><paramref name="context"/> 为 <see langword="null"/>。</exception>
    // ponytail: 测试通过内部构造注入临时路径 context；若将来需要公开的多配置实例，引入公开工厂并迁移测试。
    internal PreferencesServiceModule(PreferencesServiceModuleContext context) : base()
    {
        ArgumentNullException.ThrowIfNull(context);
        _context = context;
        UseContext(context);
    }

    /// <summary>只保存插件管理器的延迟引用，不在注入阶段求值。</summary>
    /// <param name="pluginManagerLazy">插件管理器延迟引用，不可为 <see langword="null"/>。</param>
    /// <returns>被注入的插件本身。</returns>
    /// <exception cref="ArgumentNullException"><paramref name="pluginManagerLazy"/> 为 <see langword="null"/>。</exception>
    public Task<IPicoPlugin> InjectAsync(Lazy<IPluginManager> pluginManagerLazy)
    {
        _context.SetPluginManager(pluginManagerLazy);

        return Task.FromResult<IPicoPlugin>(this);
    }

    /// <summary>返回单实例的首选项服务；首次求值时创建并装载插件清单。</summary>
    /// <remarks>
    /// 基类 <c>Build()</c> 的 <see cref="Lazy{T}"/> 会转到本属性；服务实例由上下文缓存，重复取用返回同一实例。
    /// 首次创建时从注入的插件管理器读取清单并注册默认记录；创建失败时不缓存异常，修复后可再次求值。
    /// </remarks>
    protected override IPreferencesService Module
    {
        get
        {
            // ponytail: 服务首次取用才创建，因为默认记录扫描依赖插件清单在 Start 后完整；宿主若能在 Start 前提供稳定清单可改为构造期创建。
            return _context.Service ??= CreateService();
        }
    }

    /// <summary>用上下文的插件管理器与路径创建首选项服务。</summary>
    /// <returns>已装载插件默认记录的服务实例。</returns>
    /// <exception cref="InvalidOperationException">尚未注入插件管理器。</exception>
    /// <exception cref="Tomlyn.TomlException">首选项文件存在但不是合法 TOML。</exception>
    private DefaultPreferencesService CreateService()
    {
        Lazy<IPluginManager> pluginManagerLazy = _context.PluginManager
            ?? throw new InvalidOperationException(
                "首选项服务模块尚未注入插件管理器，无法读取首选项清单。");
        var service = new DefaultPreferencesService(_context.ConfigDirectory, _context.PreferencesFileName);
        service.Initialize(pluginManagerLazy.Value.Plugins);

        return service;
    }

    /// <summary>启动时记录首选项服务插件已就绪。</summary>
    /// <returns>恒为 <see langword="true"/>。</returns>
    protected override Task<bool> OnStartAsync()
    {
        s_logger.LogInformation("首选项服务插件已启动。");

        return Task.FromResult(true);
    }

    /// <summary>停止时让已创建的服务落盘；服务未创建时不做任何事。</summary>
    /// <returns>恒为 <see langword="true"/>；重复调用幂等。</returns>
    /// <remarks>
    /// 服务实例创建后由上下文持有，停止时调用其 <c>Dispose</c> 做最后一次落盘；未创建过服务时不创建文件，也不报错。
    /// <see cref="OnDispose"/> 兜底调用同一落盘入口，二者都不触碰界面、控件或 Dispatcher。
    /// </remarks>
    protected override Task<bool> OnStopAsync()
    {
        // ponytail: 服务只有 Dispose 落盘入口，因此 OnStop 调 Dispose；将来提供显式 Flush 时改用 Flush 并让 OnDispose 只释放非持久资源。
        _context.Service?.Dispose();

        return Task.FromResult(true);
    }

    /// <summary>兜底让服务落盘；不触碰界面、控件或 Dispatcher。</summary>
    protected override void OnDispose() => _context.Service?.Dispose();
}
