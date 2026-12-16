namespace ImageLyre.Shell.Contracts.Keybinding;

/// <summary>键表变化流的事件种类。</summary>
public enum KeybindingChangeKind
{
    /// <summary>当前预设已完成切换；事件的 <see cref="KeybindingChange.PresetId"/> 为新预设 Id。</summary>
    PresetChanged,

    /// <summary>默认绑定或预设映射已重新装载并完成派生状态重算；属于批量变化。</summary>
    DefaultsReloaded,

    /// <summary>当前预设下某条用户绑定被设置或替换成功。</summary>
    UserBindingChanged,

    /// <summary>当前预设下某条用户绑定被显式解绑，或被原子替换解除占用。</summary>
    UserBindingRemoved,

    /// <summary>当前预设下某条命令的用户覆盖被删除并恢复默认。</summary>
    BindingReset,

    /// <summary>当前预设下全部用户覆盖被清除。</summary>
    AllUserBindingsReset,
}

/// <summary>键表变化流发布的一条事件。</summary>
/// <param name="Kind">事件种类。</param>
/// <param name="CommandId">针对单条命令的变更所对应的命令 Id；批量变化与预设切换为 <see langword="null"/>。</param>
/// <param name="PresetId">变更后的当前预设 Id。</param>
/// <remarks>
/// <para>
/// 事件只提示消费者重新查询 <see cref="IKeybindingService"/> 的快照，不携带完整条目增量；消费者以查询结果而不是事件增量作为状态。
/// </para>
/// <para>事件在变更持久化并提交内存之后发出；写失败、冲突失败与只读拒绝不产生事件。</para>
/// </remarks>
public readonly record struct KeybindingChange(
    KeybindingChangeKind Kind,
    string? CommandId,
    string? PresetId);
