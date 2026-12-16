using ImageLyre.Contracts.Keyboard;

namespace ImageLyre.Shell.Contracts.Keybinding;

/// <summary>键盘快捷键分发契约：同步解析按键并异步执行命中命令。</summary>
/// <remarks>
/// <para>
/// 分发拆成同步 <see cref="Resolve"/> 与异步 <see cref="ExecuteAsync"/>：Shell 在按键同步路由阶段拿到 <c>Handled</c> 后立即设置
/// 事件已处理，再启动异步执行，命令结果不阻塞键盘事件。实现依赖 <see cref="IKeybindingService"/> 与
/// <see cref="ImageLyre.Contracts.Commands.ICommandRegistry"/>，不持久化状态，不缓存可用性、不合并重复命令、不决定单飞。
/// </para>
/// <para>
/// 线程与生命周期：两个成员允许从任意线程调用，但同一窗口的按键事件由 UI 线程串行调用；实现不得阻塞在命令执行上，也不得在
/// <see cref="Resolve"/> 内等待 UI 或调度器。实例由模块创建并随其生命周期存在，消费者不释放；停止后 <see cref="Resolve"/> 返回
/// <see cref="KeybindingResolutionStatus.NotHandled"/> 且不消费按键，不再开始新的命令执行。
/// </para>
/// <para>
/// 失败与结果：<see cref="ExecuteAsync"/> 不把命令失败、停止、注销竞态或调用方取消作为异常抛给键盘事件，而是映射到
/// <see cref="KeybindingDispatchStatus"/>；命令自身的失败结果仍由 <see cref="KeybindingDispatchResult.Result"/> 的分类承载。
/// 重复 key 事件按普通按键进入解析，由命令自行处理重复。
/// </para>
/// <para>焦点控件优先由 Shell 适配器保证：只有焦点控件未处理的按键才进入本分发器，分发器不接管控件自身的文本编辑与导航。</para>
/// </remarks>
public interface IKeyboardShortcutDispatcher
{
    /// <summary>同步解析一次按键，返回是否消费与命中命令。</summary>
    /// <param name="shortcut">平台适配层转换后的逻辑组合键。</param>
    /// <param name="context">本次按键的输入上下文快照。</param>
    /// <returns>解析结果；仅 <see cref="KeybindingResolutionStatus.Ready"/> 时 <see cref="KeybindingResolution.Handled"/> 为 <see langword="true"/>。</returns>
    /// <remarks>
    /// <para>输入门按以下顺序执行：</para>
    /// <list type="number">
    ///   <item><description><c>WindowActive=false</c> 时直接返回 Suppressed、Handled=false，不消费按键，后续 ExecuteAsync 不执行。</description></item>
    ///   <item><description>FocusScope 为 TextInput 或 IsImeComposing 为真时，对文本与编辑类无命令修饰键（可打印字符及其 Shift 变体、Space、Enter、Backspace、Delete、方向键、Home/End/PageUp/PageDown）返回 Suppressed；F1–F12 与带 Control/Alt/Windows 的命令仍可分发，TextInput 范围的显式绑定优先于默认抑制。</description></item>
    ///   <item><description>按焦点范围经 IKeybindingService.FindEffectiveByShortcut 查找唯一生效条目；无条目返回 NoBinding，默认冲突返回 Ambiguous 并携带 Conflict。</description></item>
    ///   <item><description>对命中命令调用 ICommandRegistry.CanExecute；不可用时返回 CommandUnavailable、Handled=false，不继续回退其他范围，也不消费按键。</description></item>
    ///   <item><description>命令可用时返回 Ready、Handled=true，CommandId 与 Scope 指向命中条目；Shell 据此设置事件已处理并异步调用 ExecuteAsync。</description></item>
    /// </list>
    /// <para>解析不执行命令、不改变键表状态，也不抛异常；解析不等待命令执行结果。</para>
    /// </remarks>
    KeybindingResolution Resolve(
        KeyCombination shortcut,
        KeybindingInputContext context);

    /// <summary>异步执行一次 Ready 解析所命中的命令。</summary>
    /// <param name="resolution">由 <see cref="Resolve"/> 返回的解析结果；调用方只应对 Ready 的解析调用。</param>
    /// <param name="cancellationToken">调用方取消令牌；取消映射为 <see cref="KeybindingDispatchStatus.Canceled"/>，不向调用方抛异常。</param>
    /// <returns>分发结果；命令执行结果在 Result 中，未进入执行体或未获得命令结果时为 <see langword="null"/>。</returns>
    /// <remarks>
    /// <para>
    /// 本方法异步调用 <see cref="ImageLyre.Contracts.Commands.ICommandRegistry.ExecuteAsync(string, object?, CancellationToken)"/>，不阻塞调用线程；
    /// 命令正常返回时把 CommandResult 放入 Result。执行前或执行中遇到命令已停止、已注销、不可用或其他非取消异常时映射为 CommandUnavailable 或
    /// ExecutionFailed；调用方令牌取消导致的 <see cref="OperationCanceledException"/> 映射为 Canceled。
    /// </para>
    /// <para>非 Ready 的解析不会执行任何命令，返回 CommandUnavailable；结果中的 CommandId 沿用解析携带的命令 Id。</para>
    /// <para>本方法不修改键表，不订阅事件，也不缓存可用性；每次按键重新解析与执行。实现不保证在 UI 线程继续执行。</para>
    /// </remarks>
    Task<KeybindingDispatchResult> ExecuteAsync(
        KeybindingResolution resolution,
        CancellationToken cancellationToken = default);
}
