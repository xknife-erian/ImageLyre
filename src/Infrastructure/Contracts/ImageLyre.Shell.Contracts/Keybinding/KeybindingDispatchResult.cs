using ImageLyre.Contracts.Commands;

namespace ImageLyre.Shell.Contracts.Keybinding;

/// <summary>一次快捷键分发执行的结果。</summary>
/// <param name="Status">分发执行分类。</param>
/// <param name="CommandId">被分发的命令 Id；解析未携带命令时可为 <see langword="null"/>。</param>
/// <param name="Result">命令执行返回的结果；未进入命令执行体或未获得命令结果时为 <see langword="null"/>。</param>
/// <remarks>
/// <para>
/// <see cref="KeybindingDispatchStatus.Executed"/> 时 <see cref="Result"/> 为命令返回的 <see cref="CommandResult"/>，成功、失败、取消与超时分类
/// 由该结果承载；分发层不把命令失败再作为异常抛给键盘事件。
/// </para>
/// </remarks>
public readonly record struct KeybindingDispatchResult(
    KeybindingDispatchStatus Status,
    string? CommandId,
    CommandResult? Result);
