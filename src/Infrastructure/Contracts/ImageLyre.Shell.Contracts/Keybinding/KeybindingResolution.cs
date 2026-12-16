using ImageLyre.Contracts.Keyboard;

namespace ImageLyre.Shell.Contracts.Keybinding;

/// <summary>一次按键同步解析的结果。</summary>
/// <param name="Handled">是否消费该按键；只有 <see cref="KeybindingResolutionStatus.Ready"/> 时为 <see langword="true"/>。</param>
/// <param name="Status">解析分类。</param>
/// <param name="CommandId">命中的命令 Id；Ready 与 CommandUnavailable 时非空，其他状态为 <see langword="null"/>。</param>
/// <param name="Scope">命中条目所在范围；Ready 与 CommandUnavailable 时非空，其他状态为 <see langword="null"/>。</param>
/// <param name="Conflict">Ambiguous 时的默认冲突；其他状态为 <see langword="null"/>。</param>
/// <remarks>
/// <para>
/// 解析结果不可变，只描述 <c>Resolve</c> 时刻的快照；Shell 只在 <see cref="Handled"/> 为 <see langword="true"/> 时设置键盘事件已处理，
/// 随后把本结果交给 <c>ExecuteAsync</c>。执行时不再重新决定范围。
/// </para>
/// </remarks>
public readonly record struct KeybindingResolution(
    bool Handled,
    KeybindingResolutionStatus Status,
    string? CommandId,
    KeybindingScope? Scope,
    KeybindingConflict? Conflict);
