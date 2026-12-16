using Cangming.PicoPlugins.Core.Modules;
using ImageLyre.Module.ActionConditions.Internal;

namespace ImageLyre.Module.ActionConditions;

/// <summary>动作条件服务插件自己的上下文：保存队列容量、停止预算与服务实例。</summary>
/// <remarks>
/// 本模块不声明任何模块契约依赖，上下文只承载本插件自己的生命周期状态；服务实例由模块属性首次求用时写入并缓存。
/// 生产无参构造使用默认队列容量与 5 秒停止预算，测试通过内部构造注入更小的值。
/// </remarks>
internal sealed class ActionConditionsModuleContext : BaseModuleContext
{
    /// <summary>创建一个使用默认队列容量与默认停止预算的上下文。</summary>
    public ActionConditionsModuleContext()
        : this(DefaultActionConditionStateService.DefaultQueueCapacity, DefaultStopBudget)
    {
    }

    /// <summary>创建一个使用指定队列容量与停止预算的上下文。</summary>
    /// <param name="queueCapacity">待派发键上限，必须大于零。</param>
    /// <param name="stopBudget">停止阶段的等待预算，不可为负数。</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="queueCapacity"/> 不大于零，或 <paramref name="stopBudget"/> 为负数。</exception>
    public ActionConditionsModuleContext(int queueCapacity, TimeSpan stopBudget)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(queueCapacity);
        ArgumentOutOfRangeException.ThrowIfLessThan(stopBudget, TimeSpan.Zero);
        QueueCapacity = queueCapacity;
        StopBudget = stopBudget;
    }

    /// <summary>默认停止预算：5 秒，覆盖本插件的所有停止等待。</summary>
    public static TimeSpan DefaultStopBudget => TimeSpan.FromSeconds(5);

    /// <summary>待派发键上限。</summary>
    public int QueueCapacity { get; }

    /// <summary>停止阶段等待回调结束的预算。</summary>
    public TimeSpan StopBudget { get; }

    /// <summary>已创建的动作条件服务；尚未取用或创建失败时为 <see langword="null"/>。</summary>
    public DefaultActionConditionStateService? Service { get; set; }
}
