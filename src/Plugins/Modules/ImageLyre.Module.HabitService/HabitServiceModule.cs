using Cangming.Logs;
using Cangming.PicoPlugins;
using Cangming.PicoPlugins.Core.Modules;
using ImageLyre.Contracts.Habits;
using ImageLyre.Module.HabitService.Internal;
using Microsoft.Extensions.Logging;

namespace ImageLyre.Module.HabitService;

/// <summary>用户习惯服务插件：向宿主提供 <see cref="IHabitService"/>，并在停止与兜底释放时刷盘。</summary>
/// <remarks>
/// <para>
/// 模块只对外提供 <see cref="IHabitService"/>，不消费任何模块契约，因此依赖声明保持为空；路径配置与服务实例
/// 都保存在 <see cref="HabitServiceModuleContext"/>，模块只负责装配与生命周期。服务实例的创建推迟到第一次取用，
/// 因为构造时会读取习惯文件，那时才需要把目录与文件名定下来。
/// </para>
/// <para>
/// 生命周期：<see cref="Module"/> 首次求值时创建 <see cref="DefaultHabitService"/>，之后重复调用返回同一实例；
/// <see cref="OnStopAsync"/> 让服务刷盘，<see cref="OnDispose"/> 只做兜底刷盘；没有创建过服务时不做任何事，
/// 也不创建空文件。默认路径是 <c>%LOCALAPPDATA%/ImageLyre/habits.toml</c>；测试通过内部构造注入带临时目录与
/// 文件名的 <see cref="HabitServiceModuleContext"/>，不再经 <c>Build</c> 实参覆盖路径。
/// </para>
/// </remarks>
[Plugin(id: "lyre.module.habits", name: "用户习惯服务")]
public sealed class HabitServiceModule : BasePicoModule<IHabitService>
{
    private static readonly ILogger s_logger = LogHub.For(typeof(HabitServiceModule));

    private readonly HabitServiceModuleContext _context;

    /// <summary>习惯文件的默认目录：<c>%LOCALAPPDATA%/ImageLyre</c>。</summary>
    /// <remarks>用 <see cref="Environment.SpecialFolder.LocalApplicationData"/> 取本机应用数据目录，不读环境变量。</remarks>
    internal static string DefaultConfigDirectory =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ImageLyre");

    /// <summary>创建一个使用默认路径的用户习惯服务插件。</summary>
    public HabitServiceModule() : this(new HabitServiceModuleContext())
    {
    }

    /// <summary>用调用方提供的上下文创建用户习惯服务插件；供测试注入临时路径。</summary>
    /// <param name="context">已配置路径的用户习惯服务上下文，不可为 <see langword="null"/>。</param>
    /// <exception cref="ArgumentNullException"><paramref name="context"/> 为 <see langword="null"/>。</exception>
    // ponytail: 测试通过内部构造注入临时路径 context；若将来需要公开的多配置实例，引入公开工厂并迁移测试。
    internal HabitServiceModule(HabitServiceModuleContext context) : base()
    {
        ArgumentNullException.ThrowIfNull(context);
        _context = context;
        UseContext(context);
    }

    /// <summary>返回单实例的用户习惯服务；首次求值时按上下文路径创建。</summary>
    /// <remarks>
    /// 基类 <c>Build()</c> 的 <see cref="Lazy{T}"/> 会转到本属性；服务实例由上下文缓存，重复取用返回同一实例。
    /// 服务构造只读取文件，不触碰磁盘上的其他路径；文件损坏时由服务自行留档后从空状态开始。
    /// </remarks>
    protected override IHabitService Module
    {
        get
        {
            // ponytail: 服务首次取用才创建，因为构造时要读取习惯文件；若宿主需要启动期预读，再在 OnStartAsync 显式求值。
            return _context.Service ??= CreateService();
        }
    }

    /// <summary>用上下文的目录与文件名创建习惯服务。</summary>
    /// <returns>尚未刷盘、已读入现有文件的服务实例。</returns>
    private DefaultHabitService CreateService() => new(_context.ConfigDirectory, _context.FileName);

    /// <summary>启动时记录习惯服务插件已就绪。</summary>
    /// <returns>恒为 <see langword="true"/>。</returns>
    protected override Task<bool> OnStartAsync()
    {
        s_logger.LogInformation("用户习惯服务插件已启动。");

        return Task.FromResult(true);
    }

    /// <summary>停止时让已创建的服务刷盘；服务未创建时不做任何事。</summary>
    /// <returns>恒为 <see langword="true"/>；重复调用幂等。</returns>
    /// <remarks>
    /// 服务实例创建后由上下文持有，停止时调用其 <c>Flush</c> 写出待刷盘的内存值；未创建过服务时不创建文件，也不报错。
    /// <see cref="OnDispose"/> 兜底调用同一刷盘入口，二者都不触碰界面、控件或 Dispatcher。
    /// </remarks>
    protected override Task<bool> OnStopAsync()
    {
        // ponytail: OnStop 与 OnDispose 调同一个 Flush；将来若有异步刷盘或宿主级失活事件，再拆出异步停止入口。
        _context.Service?.Flush();

        return Task.FromResult(true);
    }

    /// <summary>兜底让服务刷盘；不触碰界面、控件或 Dispatcher。</summary>
    protected override void OnDispose() => _context.Service?.Flush();
}
