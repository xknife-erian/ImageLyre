namespace ImageLyre.Contracts.ActionConditions;

/// <summary>应用级动作条件表：保存布尔条件键、编译与求值条件表达式并推送状态变更。</summary>
/// <remarks>
/// <para>
/// 动作条件供命令、菜单、工具栏、快捷键与界面显隐共用，只保存布尔状态并提供编译句柄，不是设置、习惯、历史或通用事件总线，
/// 不持久化、不保存大对象、不承担权限。实现在独立模块中，调用方通过模块契约取得服务实例。
/// </para>
/// <para>
/// 键约定：键非空且按点分层；宿主保留 <c>editor.*</c>、<c>document.*</c>、<c>selection.*</c>、<c>user.*</c> 与 <c>shell.*</c> 前缀，
/// 插件只写 <c>plugin.&lt;plugin-id&gt;.*</c>。第一期不实现写入 ACL，越界写入不拦截、冲突按 last-writer-wins 处理。
/// </para>
/// <para>条件值域第一期只有 bool：缺失键由 Get 返回 false，TryGet 区分缺失与 present false，Set(false) 作用于缺失键会产生 Set 事件。</para>
/// <para>
/// 线程与生命周期：所有成员都允许从任意线程调用；写入在内部锁内更新状态与版本并入队，不等待观察者，也不在锁内求值或调用观察者。
/// 状态变更由单一 drainer 在锁外按序分发。实例由 <c>lyre.module.actionconditions</c> 模块创建并在停止阶段处理回调，
/// 消费者不释放实例；订阅方负责在自身停止时退订并等待在途处理器返回。
/// </para>
/// <para>
/// 服务停止后，写入与移除安全无操作，查询返回最后快照，已编译表达式固定按最后快照求值，
/// <see cref="TryCompileCondition"/> 与 <see cref="EvaluateCondition"/> 返回 false 且不抛异常，流不再推送也不调用 <c>OnError</c>，
/// 尚未派发的事件丢弃。
/// </para>
/// </remarks>
public interface IActionConditionStateService
{
    /// <summary>把一个条件键设为指定布尔值；值与原状态相同时不产生事件。</summary>
    /// <param name="key">条件键，不可为 <see langword="null"/> 或空白，按点分层命名。</param>
    /// <param name="value">新的布尔值；对缺失键设为 false 会把键变为 present 并产生 <see cref="ActionConditionChangeKind.Set"/> 事件。</param>
    /// <exception cref="ArgumentNullException"><paramref name="key"/> 为 <see langword="null"/>。</exception>
    /// <exception cref="ArgumentException"><paramref name="key"/> 为空白。</exception>
    /// <remarks>
    /// 写入只改状态、递增版本并入队，不等待观察者；键已 present 且值相同则状态与事件都不变。服务停止后本方法为安全无操作。
    /// </remarks>
    void SetActionCondition(string key, bool value);

    /// <summary>读取条件键当前的布尔值。</summary>
    /// <param name="key">条件键，不可为 <see langword="null"/> 或空白。</param>
    /// <returns>键 present 时为存储值；键缺失时为 <see langword="false"/>。</returns>
    /// <exception cref="ArgumentNullException"><paramref name="key"/> 为 <see langword="null"/>。</exception>
    /// <exception cref="ArgumentException"><paramref name="key"/> 为空白。</exception>
    /// <remarks>可从任意线程调用；服务停止后返回最后快照中的值。</remarks>
    bool GetActionCondition(string key);

    /// <summary>尝试读取条件键，并区分键缺失与 present false。</summary>
    /// <param name="key">条件键，不可为 <see langword="null"/> 或空白。</param>
    /// <param name="value">键 present 时为存储值；键缺失时为 <see langword="false"/>。</param>
    /// <returns>键 present（无论值为 true 还是 false）时为 <see langword="true"/>；键缺失时为 <see langword="false"/>。</returns>
    /// <exception cref="ArgumentNullException"><paramref name="key"/> 为 <see langword="null"/>。</exception>
    /// <exception cref="ArgumentException"><paramref name="key"/> 为空白。</exception>
    /// <remarks>命令模块用本方法判断条件缺失并做运行期缺失诊断；服务停止后返回最后快照。</remarks>
    bool TryGetActionCondition(string key, out bool value);

    /// <summary>移除一个条件键。</summary>
    /// <param name="key">条件键，不可为 <see langword="null"/> 或空白。</param>
    /// <exception cref="ArgumentNullException"><paramref name="key"/> 为 <see langword="null"/>。</exception>
    /// <exception cref="ArgumentException"><paramref name="key"/> 为空白。</exception>
    /// <remarks>
    /// 只有原本 present 的键会产生 <see cref="ActionConditionChangeKind.Removed"/> 事件并把值置为 false；缺失键的移除不产生事件。
    /// 服务停止后本方法为安全无操作。
    /// </remarks>
    void RemoveActionCondition(string key);

    /// <summary>动作条件状态变更流：hot、无回放，订阅后只收到后续事件。</summary>
    /// <remarks>
    /// <para>
    /// 待派发键在队列中按 key 合并并保留最新状态，队列有界（默认 1024 个待派发键）；溢出时丢弃待派发键并发送一条
    /// <see cref="ActionConditionChangeKind.Resync"/> 事件（<c>Key</c> 为空字符串、<c>Value</c> 为 false），消费者收到后重新读取全部状态快照。
    /// </para>
    /// <para>
    /// 事件由单一 drainer 按序分发，同一条流内回调不并发；观察者异常被捕获并记日志，不影响其他观察者，也不调用 <c>OnError</c>。
    /// 分发期间新增的订阅在下一轮生效，分发期间退订的订阅当前一次事件可能仍被送达；回调不得阻塞或同步等待 UI、其他插件。
    /// </para>
    /// <para>
    /// 订阅方在自身停止流程中退订并等待在途处理器返回；服务停止后流不再推送，也不调用 <c>OnError</c>。本流与命令流分属不同 drainer，
    /// 同时订阅两条流的消费者必须自行串行化。
    /// </para>
    /// </remarks>
    IObservable<ActionConditionChanged> ActionConditionChanged { get; }

    /// <summary>编译一个布尔条件表达式；语法错误通过返回值与 error 报告而不抛出。</summary>
    /// <param name="expression">条件表达式；第一期支持条件键、<c>true</c>/<c>false</c>、<c>!</c>、<c>&amp;&amp;</c>、<c>||</c> 与括号。</param>
    /// <param name="compiled">编译成功时为表达式句柄；失败时为 <see langword="null"/>。</param>
    /// <param name="error">失败时的错误说明；成功时为 <see langword="null"/>，服务已停止时为固定文本 <c>service stopped</c>。</param>
    /// <returns>编译成功返回 <see langword="true"/>；语法非法、空表达式或服务已停止返回 <see langword="false"/>。</returns>
    /// <remarks>
    /// <para>
    /// 本方法不抛异常，表达式为 null 或空白也按编译失败返回；同一个表达式重复调用不保证复用缓存。
    /// 编译句柄不复用表达式之外的状态，每次求值读取服务当前快照；语法错误与停止后的返回均不产生诊断以外的副作用。
    /// </para>
    /// </remarks>
    bool TryCompileCondition(string expression, out IActionConditionExpression? compiled, out string? error);

    /// <summary>一次性编译并求值一个条件表达式；不承诺缓存。</summary>
    /// <param name="expression">条件表达式，语法与 <see cref="TryCompileCondition"/> 相同。</param>
    /// <returns>表达式成立时为 <see langword="true"/>；语法非法、空表达式、键缺失或服务已停止时为 <see langword="false"/>。</returns>
    /// <remarks>
    /// 本方法不抛异常；每次调用都按当前状态快照求值，不做缓存承诺。需要反复求值时应使用 <see cref="TryCompileCondition"/>
    /// 取得句柄后复用 <see cref="IActionConditionExpression.Evaluate"/>。
    /// </remarks>
    bool EvaluateCondition(string expression);
}
