namespace ImageLyre.Contracts.ActionConditions;

/// <summary>动作条件状态流的事件种类。</summary>
public enum ActionConditionChangeKind
{
    /// <summary>条件键的值被设为 true 或 false，包括键从缺失变为 present 且值为 false。</summary>
    Set,

    /// <summary>原本 present 的条件键被移除；缺失键的 Remove 不产生事件。</summary>
    Removed,

    /// <summary>条件队列溢出后的全量重同步，消费者必须重新读取快照并重算全部相关命令。</summary>
    Resync,
}

/// <summary>动作条件状态流的一条变更载荷。</summary>
/// <param name="Key">发生变更的条件键；<see cref="ActionConditionChangeKind.Resync"/> 时为空字符串。</param>
/// <param name="Value">变更后的布尔值；<see cref="ActionConditionChangeKind.Removed"/> 与 <see cref="ActionConditionChangeKind.Resync"/> 时为 <see langword="false"/>。</param>
/// <param name="Kind">变更种类。</param>
/// <remarks>
/// <para>
/// <see cref="ActionConditionChangeKind.Set"/> 且值为 false 表示键存在且为 false，与 <see cref="ActionConditionChangeKind.Removed"/>
/// 表示的缺失状态不同；<see cref="ActionConditionChangeKind.Resync"/> 表示队列溢出，消费者据此重算全部引用键的命令。
/// </para>
/// <para>
/// 事件队列按 key 合并并保留最新状态，合并后的最终态与上一次已分发状态相同则不会补发，因此订阅方必须以服务快照为权威，
/// 不能只靠事件增量维护状态。
/// </para>
/// </remarks>
public readonly record struct ActionConditionChanged(
    string Key,
    bool Value,
    ActionConditionChangeKind Kind);
