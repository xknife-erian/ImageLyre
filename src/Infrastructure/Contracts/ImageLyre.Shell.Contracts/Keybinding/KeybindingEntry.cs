using ImageLyre.Contracts.Keyboard;

namespace ImageLyre.Shell.Contracts.Keybinding;

/// <summary>当前预设下一个命令的派生绑定条目。</summary>
/// <remarks>
/// <para>
/// 条目是键表在查询时刻生成的不可变快照，不缓存命令可用性，也不携带 <c>When</c>；命令可用性由分发器每次按键调用
/// <see cref="ImageLyre.Contracts.Commands.ICommandRegistry.CanExecute"/> 判断。每命令在每个 <see cref="KeybindingScope"/> 只有一条绑定。
/// </para>
/// <para>
/// 条目不可变，可跨线程传递；消费者只能把 <see cref="Status"/> 为 <see cref="KeybindingStatus.Effective"/> 的条目当作生效手势展示，
/// 其他状态不得直接展示 <see cref="Shortcut"/>。
/// </para>
/// </remarks>
public sealed record KeybindingEntry
{
    /// <summary>条目所属命令的稳定 Id。</summary>
    public required string CommandId { get; init; }

    /// <summary>条目的组合键；用户显式解绑或无默认时为 <see langword="null"/>。</summary>
    public KeyCombination? Shortcut { get; init; }

    /// <summary>条目所属的输入范围，来自命令声明的默认范围或用户覆盖沿用的范围。</summary>
    public KeybindingScope Scope { get; init; }

    /// <summary>条目的值来源：默认值、用户绑定或用户解绑。</summary>
    public KeybindingOrigin Origin { get; init; }

    /// <summary>条目的派生状态。</summary>
    public KeybindingStatus Status { get; init; }

    /// <summary>压制本默认条目的用户绑定命令 Id；仅 <see cref="KeybindingStatus.Shadowed"/> 时非空。</summary>
    public string? ShadowedByCommandId { get; init; }
}
