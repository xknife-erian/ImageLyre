namespace ImageLyre.Contracts.ActionConditions;

/// <summary>编译后的布尔动作条件表达式：引用键集与一次状态快照上的求值入口。</summary>
/// <remarks>
/// <para>
/// 句柄由 <see cref="IActionConditionStateService.TryCompileCondition"/> 产生，命令注册表在注册命令时编译并缓存它；
/// 句柄不注册订阅、不占用需要释放的资源，调用方丢弃引用即可。表达式自身不对外推送变更，可用性刷新由状态服务的事件驱动。
/// </para>
/// <para>
/// 线程与生命周期：<see cref="Evaluate"/> 必须线程安全，并且每次调用都在同一份状态快照上读取全部引用键；表达式不会在首次求值后冻结，
/// 状态变化影响下一次求值。提供方停止后，已经取得的句柄固定按最后一份快照求值，不再随状态变化。
/// </para>
/// <para>
/// 求值不执行命令、不改状态、不在求值期间持锁调用外部代码；缺失键按 false 参与运算，实现不得因缺失键抛异常。
/// </para>
/// </remarks>
public interface IActionConditionExpression
{
    /// <summary>表达式引用的全部条件键。</summary>
    /// <remarks>集合在句柄生命周期内不变，返回后按只读快照对待，调用方不得修改。</remarks>
    IReadOnlySet<string> ReferencedKeys { get; }

    /// <summary>在服务当前的一份状态快照上求值布尔结果。</summary>
    /// <returns>条件成立为 <see langword="true"/>；缺失键按 <see langword="false"/> 参与运算。</returns>
    /// <remarks>可从任意线程调用；求值只读取快照，不阻塞服务写入，也不依赖调用线程的锁或 UI 调度上下文。</remarks>
    bool Evaluate();
}
