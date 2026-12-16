using Cangming.PicoPlugins.Core.Modules;
using ImageLyre.Contracts.ActionConditions;
using ImageLyre.Module.Commands.Internal;

namespace ImageLyre.Module.Commands;

/// <summary>命令注册表插件自己的上下文：保存停止预算、条件服务延迟引用与注册表实例。</summary>
/// <remarks>
/// 本模块声明对 <see cref="IActionConditionStateService"/> 的必需依赖，上下文以 <see cref="Lazy{T}"/> 暴露它，
/// 构造函数与注入阶段都不读取它；生产无参构造使用 5 秒停止预算，测试通过内部构造注入更小的值。
/// </remarks>
internal sealed class CommandsModuleContext : BaseModuleContext
{
    /// <summary>创建一个使用默认停止预算的上下文。</summary>
    public CommandsModuleContext()
        : this(DefaultStopBudget)
    {
    }

    /// <summary>创建一个使用指定停止预算的上下文。</summary>
    /// <param name="stopBudget">停止阶段的等待预算，不可为负数。</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="stopBudget"/> 为负数。</exception>
    public CommandsModuleContext(TimeSpan stopBudget)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(stopBudget, TimeSpan.Zero);
        StopBudget = stopBudget;
    }

    /// <summary>默认停止预算：5 秒，覆盖本插件的所有停止等待。</summary>
    public static TimeSpan DefaultStopBudget => TimeSpan.FromSeconds(5);

    /// <summary>停止阶段等待回调、条件订阅与 drainer 结束的预算。</summary>
    public TimeSpan StopBudget { get; }

    /// <summary>动作条件服务，延迟求值；构造与注入阶段不读取。</summary>
    public Lazy<IActionConditionStateService> Conditions => Use<IActionConditionStateService>();

    /// <summary>已创建的命令注册表；尚未取用或创建失败时为 <see langword="null"/>。</summary>
    public DefaultCommandRegistry? Service { get; set; }
}
