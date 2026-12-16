using Cangming.Logs;
using Cangming.PicoPlugins;
using Cangming.PicoPlugins.Core.Modules;
using ImageLyre.Contracts.ActionConditions;
using ImageLyre.Contracts.Commands;
using ImageLyre.Module.Commands.Internal;
using Microsoft.Extensions.Logging;

namespace ImageLyre.Module.Commands;

/// <summary>命令注册表插件：向宿主提供 <see cref="ICommandRegistry"/>。</summary>
/// <remarks>
/// <para>
/// 模块声明对 <see cref="IActionConditionStateService"/> 的必需依赖与启动先后，构造与注入阶段都不求值该依赖；
/// 注册表实例在首次取用或启动时创建并缓存，<see cref="OnStartAsync"/> 订阅动作条件流。
/// </para>
/// <para>
/// 停止阶段由模块创建唯一停止截止时间并交给注册表的等待 API，超时诊断由注册表记录 <c>LYRE-STOP-001</c>，
/// 模块自身只记录启动与停止结果；资源在回调与订阅处理器归零前不释放。
/// </para>
/// </remarks>
[Plugin(id: "lyre.module.commands", name: "命令注册表")]
public sealed class CommandsModule : BasePicoModule<ICommandRegistry>
{
    private static readonly ILogger s_logger = LogHub.For(typeof(CommandsModule));

    private readonly CommandsModuleContext _context;

    /// <summary>创建一个使用默认停止预算的命令注册表插件。</summary>
    public CommandsModule() : this(new CommandsModuleContext())
    {
    }

    /// <summary>用调用方提供的上下文创建命令注册表插件；供测试注入停止预算。</summary>
    /// <param name="context">命令注册表上下文，不可为 <see langword="null"/>。</param>
    /// <exception cref="ArgumentNullException"><paramref name="context"/> 为 <see langword="null"/>。</exception>
    internal CommandsModule(CommandsModuleContext context) : base()
    {
        ArgumentNullException.ThrowIfNull(context);
        _context = context;
        UseContext(context);
    }

    /// <summary>返回单实例的命令注册表；首次取用时创建，重复取用返回同一实例。</summary>
    /// <remarks>基类 <c>Build()</c> 的 <see cref="Lazy{T}"/> 会转到本属性；构造注册表不读取动作条件依赖。</remarks>
    protected override ICommandRegistry Module => EnsureService();

    /// <summary>创建或返回缓存的注册表；构造注册表不读取动作条件依赖。</summary>
    private DefaultCommandRegistry EnsureService()
        => _context.Service ??= new DefaultCommandRegistry(_context.Conditions);

    /// <summary>声明对动作条件服务的必需依赖与启动先后。</summary>
    /// <param name="modules">依赖声明构建器。</param>
    /// <remarks>本方法会被读依赖与读顺序各调用一次，只写声明、不读取条件服务。</remarks>
    protected override void DeclareDependencies(IModuleDeclarationBuilder modules)
    {
        modules.Require<IActionConditionStateService>();
        modules.After<IActionConditionStateService>();
    }

    /// <summary>启动时创建注册表并订阅动作条件流。</summary>
    /// <returns>恒为 <see langword="true"/>。</returns>
    protected override Task<bool> OnStartAsync()
    {
        EnsureService().Start();
        s_logger.LogInformation("命令注册表插件已启动。");
        return Task.FromResult(true);
    }

    /// <summary>停止注册表并在上下文停止预算内退订、等待回调与订阅处理器结束。</summary>
    /// <returns>恒为 <see langword="true"/>；重复调用幂等。</returns>
    /// <remarks>
    /// 注册表未创建时不做任何事，也不为了停止而创建注册表；超时诊断由注册表记录 <c>LYRE-STOP-001</c>，
    /// 资源延迟到回调与订阅处理器归零后释放。
    /// </remarks>
    protected override async Task<bool> OnStopAsync()
    {
        DefaultCommandRegistry? service = _context.Service;
        if (service is null)
        {
            return true;
        }

        using var deadline = new CancellationTokenSource();
        if (_context.StopBudget <= TimeSpan.Zero)
        {
            deadline.Cancel();
        }
        else
        {
            deadline.CancelAfter(_context.StopBudget);
        }

        bool completed = await service.StopAsync(deadline.Token).ConfigureAwait(false);
        s_logger.LogInformation(
            completed ? "命令注册表已停止。" : "命令注册表停止等待超时，资源将在回调结束后延迟释放。");
        return true;
    }

    /// <summary>兜底停止注册表；不等待阻塞回调，也不触碰界面、控件或 Dispatcher。</summary>
    protected override void OnDispose() => _context.Service?.Dispose();
}
