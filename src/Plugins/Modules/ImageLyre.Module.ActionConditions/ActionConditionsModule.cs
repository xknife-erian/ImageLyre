using Cangming.Logs;
using Cangming.PicoPlugins;
using Cangming.PicoPlugins.Core.Modules;
using ImageLyre.Contracts.ActionConditions;
using ImageLyre.Module.ActionConditions.Internal;
using Microsoft.Extensions.Logging;

namespace ImageLyre.Module.ActionConditions;

/// <summary>动作条件服务插件：向宿主提供 <see cref="IActionConditionStateService"/>。</summary>
/// <remarks>
/// <para>
/// 模块不声明任何模块契约依赖，构造函数只装配上下文；服务实例在 <see cref="Module"/> 首次求用时创建并缓存，
/// 启动阶段不提前创建服务。停止阶段由模块创建唯一停止截止时间并交给服务的等待 API，超时诊断由服务记录，
/// 模块自身只记录启动与停止结果。
/// </para>
/// </remarks>
[Plugin(id: "lyre.module.actionconditions", name: "动作条件服务")]
public sealed class ActionConditionsModule : BasePicoModule<IActionConditionStateService>
{
    private static readonly ILogger s_logger = LogHub.For(typeof(ActionConditionsModule));

    private readonly ActionConditionsModuleContext _context;

    /// <summary>创建一个使用默认队列容量与默认停止预算的动作条件服务插件。</summary>
    public ActionConditionsModule() : this(new ActionConditionsModuleContext())
    {
    }

    /// <summary>用调用方提供的上下文创建动作条件服务插件；供测试注入队列容量与停止预算。</summary>
    /// <param name="context">动作条件服务上下文，不可为 <see langword="null"/>。</param>
    /// <exception cref="ArgumentNullException"><paramref name="context"/> 为 <see langword="null"/>。</exception>
    internal ActionConditionsModule(ActionConditionsModuleContext context) : base()
    {
        ArgumentNullException.ThrowIfNull(context);
        _context = context;
        UseContext(context);
    }

    /// <summary>返回单实例的动作条件服务；首次求用时创建并启动 drainer。</summary>
    /// <remarks>
    /// 基类 <c>Build()</c> 的 <see cref="Lazy{T}"/> 会转到本属性；服务实例由上下文缓存，重复取用返回同一实例。
    /// </remarks>
    protected override IActionConditionStateService Module =>
        _context.Service ??= new DefaultActionConditionStateService(_context.QueueCapacity);

    /// <summary>启动时记录动作条件服务插件已就绪。</summary>
    /// <returns>恒为 <see langword="true"/>。</returns>
    protected override Task<bool> OnStartAsync()
    {
        s_logger.LogInformation("动作条件服务插件已启动。");
        return Task.FromResult(true);
    }

    /// <summary>停止动作条件服务，丢弃未派发事件并在上下文停止预算内等待回调结束。</summary>
    /// <returns>恒为 <see langword="true"/>；重复调用幂等。</returns>
    /// <remarks>
    /// 服务未创建时不做任何事，也不为了停止而创建服务。服务在截止时间内未完成回调等待时记录
    /// <c>LYRE-STOP-001</c>，本方法仍返回，资源由服务延迟到 active 回调归零后释放。
    /// </remarks>
    protected override async Task<bool> OnStopAsync()
    {
        DefaultActionConditionStateService? service = _context.Service;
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
            completed ? "动作条件服务已停止。" : "动作条件服务停止等待超时，资源将在回调结束后延迟释放。");
        return true;
    }

    /// <summary>兜底停止动作条件服务；不等待阻塞回调，也不触碰界面、控件或 Dispatcher。</summary>
    protected override void OnDispose() => _context.Service?.Dispose();
}
