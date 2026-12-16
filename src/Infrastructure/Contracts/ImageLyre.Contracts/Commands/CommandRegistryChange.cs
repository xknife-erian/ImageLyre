namespace ImageLyre.Contracts.Commands;

/// <summary>命令注册表变更流的事件种类。</summary>
public enum CommandChangeKind
{
    /// <summary>一条命令已完成注册；可用命令集合是否随之变化由紧随其后的补发事件表达。</summary>
    Registered,

    /// <summary>一条命令已完成注销；可用命令集合是否随之变化由紧随其后的补发事件表达。</summary>
    Unregistered,

    /// <summary>可用命令集合相对上一次已分发快照发生变化；批量事件，不携带具体命令 Id。</summary>
    AvailabilityChanged,
}

/// <summary>命令注册表变更流的一条事件。</summary>
/// <param name="Kind">事件种类。</param>
/// <param name="CommandId">注册或注销的命令 Id；<see cref="CommandChangeKind.AvailabilityChanged"/> 时固定为 <see langword="null"/>。</param>
/// <remarks>
/// <para>
/// 注册先发一条 <see cref="CommandChangeKind.Registered"/>，只有在全部消费面的可用命令集合相对上一次已分发快照发生变化时
/// 才补发一条 <see cref="CommandChangeKind.AvailabilityChanged"/>；注销同理先发 <see cref="CommandChangeKind.Unregistered"/>。
/// </para>
/// <para>
/// 动作条件变化只发 <see cref="CommandChangeKind.AvailabilityChanged"/>，且按条件意图合并；批量事件不携带命令 Id，
/// 消费者收到后重新查询注册表，以查询结果而不是事件增量作为可用性快照。
/// </para>
/// </remarks>
public readonly record struct CommandRegistryChange(CommandChangeKind Kind, string? CommandId);
