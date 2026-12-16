using ImageLyre.Contracts.Keyboard;

namespace ImageLyre.Shell.Contracts.Keybinding;

/// <summary>快捷键键表服务：按当前预设装载默认绑定、维护用户覆盖与解绑、报告冲突与存储状态并发布变化。</summary>
/// <remarks>
/// <para>
/// 实现由 <c>ImageLyre.Module.Keybindings</c> 提供；本接口只定义语义，不引用 UI 框架。键表以命令 Id 为身份，默认值来自当前预设下
/// <see cref="ImageLyre.Contracts.Commands.CommandDescriptor.DefaultShortcut"/> 或内建预设施加，用户只保存覆盖与解绑；
/// 每命令在每个 <see cref="KeybindingScope"/> 只有一条绑定，多快捷键与多段序列不在本期契约内。
/// </para>
/// <para>
/// 预设与覆盖：内建预设为 <c>lyre.default</c> 与 <c>lyre.imagej</c>，用户覆盖按预设隔离保存；当前预设与覆盖持久化并在重启后保留。
/// 默认或预设值更新不清除用户覆盖，显式解绑保持解绑；命令注销只移除默认，持久化覆盖保留为孤儿且不进入执行面。
/// </para>
/// <para>
/// 线程与生命周期：查询与写入允许从任意线程调用，实现自行串行化写入与存储提交；实例由模块创建并随其生命周期存在，消费者不释放。
/// 服务停止后查询返回最后快照，写入、切换与重置安全无操作且不抛异常，不再推送事件；已开始的存储提交在停止预算内等待。
/// </para>
/// <para>
/// 失败语义：所有变更先完成校验与持久化，再提交内存并发出事件；冲突不产生部分提交，写盘失败不改变内存也不发事件；
/// 只读降级状态下全部变更接口抛 <see cref="KeybindingStoreReadOnlyException"/>，查询只使用内置默认且不加载任何用户覆盖。
/// </para>
/// <para>
/// 事件流为 BCL <see cref="IObservable{T}"/> 热流，不回放、不承诺 UI 线程、订阅异常隔离；消费者按
/// <see cref="GetAll"/>、<see cref="GetConflicts"/> 与 <see cref="StoreStatus"/> 的快照重查，不以事件增量作为状态。
/// </para>
/// </remarks>
public interface IKeybindingService
{
    /// <summary>返回当前预设下所有有默认或用户覆盖的命令条目，包含 Shadowed、Conflict 与 Unbound 状态。</summary>
    /// <returns>条目只读快照；没有候选条目时为空集合。</returns>
    /// <remarks>
    /// 查询不等待事件派发，也不触发命令可用性求值；返回快照不随后续变更更新，调用方不得依赖其列表顺序。
    /// 只读降级状态下返回只含内置默认的条目，不包含任何用户覆盖。
    /// </remarks>
    IReadOnlyList<KeybindingEntry> GetAll();

    /// <summary>按命令 Id 查找当前预设下的绑定条目。</summary>
    /// <param name="commandId">命令 Id；为 <see langword="null"/>、空白或未命中时按未命中处理。</param>
    /// <returns>对应条目；不存在时为 <see langword="null"/>。</returns>
    /// <remarks>返回条目快照，不随后续状态更新而变化；查询不抛异常，也不等待事件派发。</remarks>
    KeybindingEntry? FindByCommand(string commandId);

    /// <summary>按当前焦点范围查找指定组合键唯一生效的绑定条目。</summary>
    /// <param name="shortcut">待解析的组合键；<c>default</c> 非法组合按未命中处理。</param>
    /// <param name="focusScope">焦点所在范围，默认 <see cref="KeybindingScope.Global"/>。</param>
    /// <returns>唯一生效的 <see cref="KeybindingStatus.Effective"/> 条目；无绑定、默认冲突、被压制或无法唯一确定时为 <see langword="null"/>。</returns>
    /// <remarks>
    /// <para>查找规则：</para>
    /// <list type="bullet">
    ///   <item><description>Canvas 与 Panel 先找本范围；只有本范围没有绑定候选（无条目、无冲突）时才回退 Global，本范围有绑定但命令不可用或存在冲突时不回退。</description></item>
    ///   <item><description>Modal 与 CommandPalette 只找本范围，不回退 Global。</description></item>
    ///   <item><description>TextInput 先找本范围，再按文本输入规则处理 Global；文本与编辑类无命令修饰键的按键抑制由分发器执行。</description></item>
    ///   <item><description>Global 只找 Global。</description></item>
    /// </list>
    /// <para>
    /// 本方法只基于键表当前状态判断，不调用 <see cref="ImageLyre.Contracts.Commands.ICommandRegistry.CanExecute"/>；
    /// 命令可用性由分发器在按键解析时查询。默认冲突与被用户压制的条目不返回，查询不抛异常。
    /// </para>
    /// </remarks>
    KeybindingEntry? FindEffectiveByShortcut(KeyCombination shortcut, KeybindingScope focusScope = KeybindingScope.Global);

    /// <summary>列出当前预设下同范围同组合键的默认绑定冲突。</summary>
    /// <returns>冲突记录只读快照；无冲突时为空集合。</returns>
    /// <remarks>
    /// 只包含默认与预设默认之间的相撞；被用户绑定压制的默认条目由 <see cref="KeybindingStatus.Shadowed"/> 表达，不列入冲突。
    /// 返回快照不随后续变更更新，查询不抛异常。
    /// </remarks>
    IReadOnlyList<KeybindingConflict> GetConflicts();

    /// <summary>键表存储的当前状态快照。</summary>
    /// <remarks>
    /// 只读时记录诊断码与可选备份路径，原文件保留在原路径且状态跨重启保持，直至用户修复或移除原文件；
    /// 每次读取返回快照，调用方不得缓存后当作实时状态。查询不抛异常，服务停止后返回最后快照。
    /// </remarks>
    KeybindingStoreStatus StoreStatus { get; }

    /// <summary>列出全部内建预设。</summary>
    /// <returns>预设只读快照，至少包含 <c>lyre.default</c> 与 <c>lyre.imagej</c>。</returns>
    /// <remarks>预设标题为本地化资源键，显示文本由 UI 解析；本期没有匹配模式字段，返回快照不随后续变更更新。</remarks>
    IReadOnlyList<KeybindingPreset> GetPresets();

    /// <summary>当前生效的预设 Id。</summary>
    /// <remarks>启动时从存储的 <c>current_preset</c> 恢复；只读降级时为 <c>lyre.default</c>，切换成功并持久化后更新。</remarks>
    string CurrentPresetId { get; }

    /// <summary>切换当前预设并持久化 <c>current_preset</c>。</summary>
    /// <param name="presetId">目标预设 Id，必须为 <see cref="GetPresets"/> 返回的 Id。</param>
    /// <exception cref="ArgumentException"><paramref name="presetId"/> 为 <see langword="null"/>、空白或不是已知预设，参数名为 <c>presetId</c>。</exception>
    /// <exception cref="KeybindingStoreReadOnlyException">存储处于只读降级状态。</exception>
    /// <exception cref="KeybindingStoreException"><c>current_preset</c> 持久化失败；当前预设保持不变。</exception>
    /// <remarks>
    /// <para>
    /// 切换不修改任何预设的用户覆盖，只切换当前预设的用户层并重算派生状态；若产生默认冲突，冲突进入
    /// <see cref="GetConflicts"/> 与诊断，不阻止切换。成功后发出 <see cref="KeybindingChangeKind.PresetChanged"/>。
    /// </para>
    /// <para>失败时不改变当前预设、内存条目与事件；服务停止后本方法安全无操作，不抛异常。</para>
    /// </remarks>
    void SwitchPreset(string presetId);

    /// <summary>在当前预设下为指定命令设置用户绑定。</summary>
    /// <param name="commandId">目标命令 Id，必须为当前已注册的命令。</param>
    /// <param name="shortcut">要绑定的组合键，不得为 <c>default</c> 非法组合。</param>
    /// <exception cref="ArgumentException"><paramref name="commandId"/> 为 <see langword="null"/>、空白或未知，或 <paramref name="shortcut"/> 非法；参数名分别为 <c>commandId</c> 或 <c>shortcut</c>。</exception>
    /// <exception cref="KeybindingConflictException">目标组合键在当前预设同一范围内已被其他命令的生效绑定占用；不修改任何条目。</exception>
    /// <exception cref="KeybindingStoreReadOnlyException">存储处于只读降级状态。</exception>
    /// <exception cref="KeybindingStoreException">持久化失败；内存与事件保持不变。</exception>
    /// <remarks>
    /// 成功时先持久化再提交内存并发出 <see cref="KeybindingChangeKind.UserBindingChanged"/>，事件携带当前预设与目标命令 Id；
    /// 同命令同范围的原默认绑定被用户绑定覆盖，不记为冲突。失败时不产生部分提交。
    /// </remarks>
    void SetUserKeybinding(string commandId, KeyCombination shortcut);

    /// <summary>在当前预设下把指定命令写为用户显式解绑。</summary>
    /// <param name="commandId">目标命令 Id，必须为当前已注册的命令。</param>
    /// <exception cref="ArgumentException"><paramref name="commandId"/> 为 <see langword="null"/>、空白或未知，参数名为 <c>commandId</c>。</exception>
    /// <exception cref="KeybindingStoreReadOnlyException">存储处于只读降级状态。</exception>
    /// <exception cref="KeybindingStoreException">持久化失败；内存与事件保持不变。</exception>
    /// <remarks>
    /// 写入来源为 <see cref="KeybindingOrigin.UserUnbound"/>、状态为 <see cref="KeybindingStatus.Unbound"/> 的用户覆盖；成功提交后发出
    /// <see cref="KeybindingChangeKind.UserBindingRemoved"/>。显式解绑与恢复默认分离，后续默认值更新不会解除解绑。
    /// </remarks>
    void UnbindUserKeybinding(string commandId);

    /// <summary>删除当前预设下指定命令的用户覆盖并恢复预设默认。</summary>
    /// <param name="commandId">目标命令 Id，必须为当前已注册的命令。</param>
    /// <exception cref="ArgumentException"><paramref name="commandId"/> 为 <see langword="null"/>、空白或未知，参数名为 <c>commandId</c>。</exception>
    /// <exception cref="KeybindingStoreReadOnlyException">存储处于只读降级状态。</exception>
    /// <exception cref="KeybindingStoreException">持久化失败；内存与事件保持不变。</exception>
    /// <remarks>
    /// 没有用户覆盖时按成功无操作处理；成功删除覆盖后发出 <see cref="KeybindingChangeKind.BindingReset"/>，恢复的默认可能因其他用户绑定而呈
    /// <see cref="KeybindingStatus.Shadowed"/> 或 <see cref="KeybindingStatus.Conflict"/>。
    /// </remarks>
    void ResetUserKeybinding(string commandId);

    /// <summary>原子地把目标命令设为指定组合键，并把同范围占用该组合键的其他生效命令写成用户解绑。</summary>
    /// <param name="commandId">目标命令 Id，必须为当前已注册的命令。</param>
    /// <param name="shortcut">目标命令的新组合键，不得为 <c>default</c> 非法组合。</param>
    /// <returns>包含目标命令、新组合键与被替换命令 Id 列表的结果。</returns>
    /// <exception cref="ArgumentException"><paramref name="commandId"/> 为 <see langword="null"/>、空白或未知，或 <paramref name="shortcut"/> 非法；参数名分别为 <c>commandId</c> 或 <c>shortcut</c>。</exception>
    /// <exception cref="KeybindingStoreReadOnlyException">存储处于只读降级状态。</exception>
    /// <exception cref="KeybindingStoreException">持久化失败；包括目标命令设置与占用者解绑在内的全部变更不生效。</exception>
    /// <remarks>
    /// <para>同范围占用该组合键的其他生效命令被写成用户解绑，本方法不因这些占用抛 <see cref="KeybindingConflictException"/>。</para>
    /// <para>
    /// 成功时先持久化再提交内存并发出变化：目标命令发 <see cref="KeybindingChangeKind.UserBindingChanged"/>，被解除占用的命令各发
    /// <see cref="KeybindingChangeKind.UserBindingRemoved"/>；任一步失败都不产生部分结果。
    /// </para>
    /// </remarks>
    KeybindingReplacement ReplaceUserKeybinding(string commandId, KeyCombination shortcut);

    /// <summary>清除当前预设下的全部用户覆盖。</summary>
    /// <exception cref="KeybindingStoreReadOnlyException">存储处于只读降级状态；本方法在只读状态下同样抛异常。</exception>
    /// <exception cref="KeybindingStoreException">持久化失败；内存与事件保持不变。</exception>
    /// <remarks>
    /// 清除后当前预设全部命令回到预设默认，其他预设的用户覆盖不受影响；成功提交后发出
    /// <see cref="KeybindingChangeKind.AllUserBindingsReset"/>，事件的 <see cref="KeybindingChange.CommandId"/> 为 <see langword="null"/>。
    /// </remarks>
    void ResetAllUserKeybindings();

    /// <summary>键表状态变化时推送的变更流。</summary>
    /// <remarks>
    /// <para>
    /// 流是 BCL <see cref="IObservable{T}"/> 热流，不回放；订阅后只收到后续事件，首次查询与断线恢复以
    /// <see cref="GetAll"/>、<see cref="GetConflicts"/>、<see cref="FindByCommand"/> 与 <see cref="StoreStatus"/> 的快照为准。
    /// </para>
    /// <para>
    /// 事件只在变更完成校验、持久化并提交内存之后发出；写失败、冲突失败与只读拒绝不产生事件。不承诺 UI 线程，订阅方自行切换。
    /// </para>
    /// <para>
    /// 同一条流的回调按序且不并发，观察者异常被捕获并隔离，不影响其他观察者，也不调用流的 <c>OnError</c>；
    /// 退订后不再收到新事件，退订时已在途的回调可能仍会完成，订阅方应在自身停止流程中等待在途回调返回。服务停止后不再推送。
    /// </para>
    /// </remarks>
    IObservable<KeybindingChange> KeybindingsChanged { get; }
}
