namespace ImageLyre.Contracts.Commands;

/// <summary>命令注册表：命令的注册、查找、可用性查询、执行与变更通知。</summary>
/// <remarks>
/// <para>
/// 本接口是模块服务实例，不是静态全局对象；命令是通用动作身份，菜单、工具栏、快捷键、命令面板与自动化入口都只是它的消费者。
/// 注册表不依赖菜单、不负责快捷键键表与热键解析，也不保存 Undo/Redo 历史或命令实例。
/// </para>
/// <para>
/// 线程与生命周期：所有成员都允许从任意线程调用，实现需自行处理并发；<c>When</c> 与
/// <see cref="CommandDescriptor.CanExecutePredicate"/> 的求值不持内部锁，也不发生在写线程上。实例由
/// <c>lyre.module.commands</c> 模块创建并随其生命周期存在，消费者不释放实例。
/// </para>
/// <para>
/// 注册表不取消也不等待已经开始的命令执行：执行体持有描述符快照并继续到完成，注册命令的插件在自身
/// <c>OnStopAsync</c> 中取消或等待自己在飞命令，注册表只停止自己的分发与回调；注销与可用性变化同样不取消已经在飞的执行。
/// </para>
/// <para>
/// 服务停止后，<see cref="RegisterCommand"/>、<see cref="UnregisterCommand"/> 与注册句柄的 <see cref="IDisposable.Dispose"/>
/// 安全无操作，且停止判断先于参数校验，不再因参数为 <see langword="null"/>、空白或描述符非法而抛异常；
/// <see cref="GetCommand"/>、<see cref="GetAllCommands"/>、<see cref="GetAvailableCommands"/> 与
/// <see cref="CanExecute"/> 返回最后快照，<see cref="ExecuteAsync"/> 的新调用抛 <see cref="InvalidOperationException"/>，
/// 已经开始的执行继续到完成；未派发的事件丢弃。
/// </para>
/// <para>
/// 事件与失败隔离：变更由单一 drainer 串行分发，同一条流内回调按序且不并发，观察者异常由实现捕获并记日志，不影响其他观察者，
/// 也不调用流的 <c>OnError</c>；写操作不等待观察者。回调不得阻塞或同步等待 UI、调度器与其他插件，也不得在回调内调用停止流程。
/// </para>
/// <para>
/// 可用性由动作条件表达式与谓词实时求值，服务只在动作条件变化、注册与注销时重算并推送事件；任意外部状态变化不会自动通知。
/// 变更流是热流、不回放，查询接口返回的快照是权威来源。
/// </para>
/// </remarks>
public interface ICommandRegistry
{
    /// <summary>注册一条命令并返回撤销注册的句柄。</summary>
    /// <param name="descriptor">命令描述符，不可为 <see langword="null"/>。</param>
    /// <returns>
    /// 只撤销本次注册的句柄；释放幂等，并且只在注册表当前仍保存本次注册时移除，旧句柄迟到释放不会删除同一 Id 的新注册。
    /// 句柄允许从任意线程释放。
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="descriptor"/> 为 <see langword="null"/>。</exception>
    /// <exception cref="ArgumentException">
    /// 描述符非法：<c>CommandId</c> 或 <c>DisplayName</c> 为空白，<see cref="CommandDescriptor.Surfaces"/> 为
    /// <see cref="CommandSurface.None"/> 或含未定义位，含 <see cref="CommandSurface.User"/> 时缺少 <c>TitleKey</c> 或填写分类/描述却缺少对应键，
    /// <c>ExecuteAsync</c> 为 <see langword="null"/>，或 <c>When</c> 无法编译。
    /// </exception>
    /// <exception cref="InvalidOperationException">同一 <c>CommandId</c> 已经注册；失败时不得留下半注册状态。</exception>
    /// <remarks>
    /// <para>
    /// 注册成功后，服务在独立 drainer 上先发出 <see cref="CommandChangeKind.Registered"/>，再在全部消费面的可用命令集合相对上一次
    /// 已分发快照发生变化时补发 <see cref="CommandChangeKind.AvailabilityChanged"/>；方法返回不代表事件已经送达。
    /// </para>
    /// <para>
    /// 校验失败时不得部分写入；注册方在 <c>OnStartAsync</c> 失败时自行释放已经取得的句柄。注册按描述符引用保存，调用方在注册后不得修改描述符。
    /// 服务停止后本方法安全无操作，不抛异常，返回的句柄释放同样无操作。
    /// </para>
    /// </remarks>
    IDisposable RegisterCommand(CommandDescriptor descriptor);

    /// <summary>注销指定命令 Id 的当前注册。</summary>
    /// <param name="commandId">命令 Id，不可为 <see langword="null"/> 或空白。</param>
    /// <exception cref="ArgumentNullException"><paramref name="commandId"/> 为 <see langword="null"/>。</exception>
    /// <exception cref="ArgumentException"><paramref name="commandId"/> 为空白。</exception>
    /// <remarks>
    /// <para>
    /// 注销按 Id 移除当前注册并先发出 <see cref="CommandChangeKind.Unregistered"/>，可用集合相对上一次已分发快照变化时再补发
    /// <see cref="CommandChangeKind.AvailabilityChanged"/>；未注册的 Id 静默返回，重复注销幂等。
    /// </para>
    /// <para>
    /// 注销不取消已经开始的执行，进行中的命令继续持有其描述符快照并在完成后返回结果；插件在自身的停止流程里取消或等待在飞命令。
    /// 服务停止后本方法安全无操作，不抛异常。
    /// </para>
    /// </remarks>
    void UnregisterCommand(string commandId);

    /// <summary>按命令 Id 查找已注册的描述符。</summary>
    /// <param name="commandId">命令 Id；为 <see langword="null"/>、空白或未注册时按未命中处理。</param>
    /// <returns>已注册的描述符引用；未命中时为 <see langword="null"/>。</returns>
    /// <remarks>
    /// 查询不触发可用性求值，也不等待 drainer；返回的是描述符引用，调用方不得修改其属性。服务停止后返回最后快照。
    /// </remarks>
    CommandDescriptor? GetCommand(string commandId);

    /// <summary>列出与指定消费面有交集的所有命令描述符，包含当前不可用的命令。</summary>
    /// <param name="surface">消费面过滤，默认 <see cref="CommandSurface.User"/>；<see cref="CommandSurface.All"/> 返回全部已注册命令。</param>
    /// <returns>与 <paramref name="surface"/> 位与结果非零的描述符只读快照；无匹配时为空集合。</returns>
    /// <remarks>
    /// 本方法不调用 <c>When</c> 与谓词，也不等待 drainer；返回的快照不随后续注册或状态变化更新。服务停止后返回最后快照。
    /// </remarks>
    IReadOnlyList<CommandDescriptor> GetAllCommands(CommandSurface surface = CommandSurface.User);

    /// <summary>列出指定消费面下当前可执行的命令描述符。</summary>
    /// <param name="surface">消费面过滤，默认 <see cref="CommandSurface.User"/>。</param>
    /// <returns>
    /// 与 <paramref name="surface"/> 有交集且以 <see langword="null"/> 参数调用 <see cref="CanExecute"/> 为真的描述符，
    /// 按 <c>CommandId</c> 升序排列的只读快照。
    /// </returns>
    /// <remarks>
    /// <para>
    /// 可用性按调用时刻的 <c>When</c> 与谓词实时计算，求值不持内部锁；谓词抛出的异常按不可执行处理。
    /// 本方法结果以查询时刻为准，可能与流上最近一次 <see cref="CommandChangeKind.AvailabilityChanged"/> 所代表的快照不同。
    /// </para>
    /// <para>本期公共可发现命令都必须能以 <see langword="null"/> 参数执行；服务停止后返回最后快照。</para>
    /// </remarks>
    IReadOnlyList<CommandDescriptor> GetAvailableCommands(CommandSurface surface = CommandSurface.User);

    /// <summary>查询命令在给定参数下当前是否可执行。</summary>
    /// <param name="commandId">命令 Id；为 <see langword="null"/>、空白或未注册时返回 <see langword="false"/>。</param>
    /// <param name="parameter">传给 <see cref="CommandDescriptor.CanExecutePredicate"/> 的执行参数，默认 <see langword="null"/>。</param>
    /// <returns>命令存在且条件表达式与谓词均成立时为 <see langword="true"/>；否则为 <see langword="false"/>。</returns>
    /// <remarks>
    /// <para>
    /// 谓词与条件表达式不在注册表内部锁内求值，也不在 drainer 上求值；谓词必须廉价、纯且可重入，抛出的异常按不可执行处理。
    /// 谓词依赖的外部状态变化不会自动通知，只有动作条件变化、注册与注销会驱动变更事件；需要准确判断时调用方应主动调用本方法。
    /// </para>
    /// <para>本方法不抛异常；服务停止后返回最后快照。</para>
    /// </remarks>
    bool CanExecute(string commandId, object? parameter = null);

    /// <summary>按命令 Id 执行命令并返回分类后的结果。</summary>
    /// <param name="commandId">命令 Id，不可为 <see langword="null"/>、空白或未注册。</param>
    /// <param name="parameter">执行参数；本期公共可发现命令以 <see langword="null"/> 执行，默认 <see langword="null"/>。</param>
    /// <param name="cancellationToken">调用方取消令牌，默认 <see langword="default"/>。</param>
    /// <returns>执行体返回的成功、取消、超时或失败结果。</returns>
    /// <exception cref="InvalidOperationException">服务已停止；命令当前不可执行，或进入执行体前的第二次可用性检查为 false。</exception>
    /// <exception cref="ArgumentException"><paramref name="commandId"/> 为 <see langword="null"/>、空白或未注册，参数名为 <c>commandId</c>。</exception>
    /// <exception cref="OperationCanceledException">调用方令牌已取消或在执行期间被取消，且取消由该令牌引起。</exception>
    /// <remarks>
    /// <para>失败分类按以下顺序执行：</para>
    /// <list type="number">
    ///   <item><description>服务已停止时，新调用抛 <see cref="InvalidOperationException"/>；已经开始的执行继续。</description></item>
    ///   <item><description><paramref name="commandId"/> 为 null、空白或未注册时抛 <see cref="ArgumentException"/>，参数名为 <c>commandId</c>。</description></item>
    ///   <item><description><paramref name="cancellationToken"/> 已取消时重抛 <see cref="OperationCanceledException"/>。</description></item>
    ///   <item><description><see cref="CanExecute"/> 为 false，或进入执行体前再查一次仍为 false 时，抛 <see cref="InvalidOperationException"/>。</description></item>
    ///   <item><description>执行体抛出的调用方取消异常重抛；其他异常由服务包装为失败结果，异常详情只进日志。</description></item>
    ///   <item><description>执行体自行返回的超时使用 <see cref="CommandResult.TimedOut"/>，用户主动取消使用 <see cref="CommandResult.Canceled"/>，两者都不按错误弹窗。</description></item>
    /// </list>
    /// <para>
    /// 执行开始后，注销与动作条件变化不取消本次执行，本次执行继续持有描述符快照并返回结果；服务停止也不取消已经开始的执行。
    /// 命令的重复触发与单飞由命令实现负责。执行体不得假定运行在 UI 线程，需要 UI 线程时自行异步调度，也不得在回调内阻塞等待其他插件。
    /// </para>
    /// </remarks>
    Task<CommandResult> ExecuteAsync(string commandId, object? parameter = null, CancellationToken cancellationToken = default);

    /// <summary>命令注册、注销或可用命令集合变化时推送的变更流。</summary>
    /// <remarks>
    /// <para>
    /// 流是 BCL <see cref="IObservable{T}"/> 热流，不回放；订阅后只收到后续事件，首次查询与断线恢复都以
    /// <see cref="GetAllCommands"/>、<see cref="GetAvailableCommands"/> 与 <see cref="CanExecute"/> 的快照为准。
    /// </para>
    /// <para>
    /// 注册先发 <see cref="CommandChangeKind.Registered"/>，注销先发 <see cref="CommandChangeKind.Unregistered"/>，两者都在全部消费面的
    /// 可用命令集合相对上一次已分发快照变化时再补发一次 <see cref="CommandChangeKind.AvailabilityChanged"/>；动作条件变化只发
    /// <see cref="CommandChangeKind.AvailabilityChanged"/>，并按条件意图合并。
    /// </para>
    /// <para>
    /// 分发在单一 drainer 上串行进行：同一条流的回调按序且不并发，观察者异常被捕获并记日志，不影响其他观察者，也不调用 <c>OnError</c>；
    /// 分发期间新增的订阅在下一轮生效，分发期间退订的订阅当前一次事件可能仍被送达。
    /// </para>
    /// <para>
    /// 订阅方同时订阅动作条件流时，两条流分属不同 drainer，订阅方必须自行同步；每条流各自至多一个在途回调。
    /// 回调不得阻塞；订阅方在其停止流程中自行退订并等待自身在途处理器返回。服务停止后不再推送，也不调用 <c>OnError</c>，
    /// 尚未派发的事件丢弃。
    /// </para>
    /// </remarks>
    IObservable<CommandRegistryChange> AvailableCommandsChanged { get; }
}
