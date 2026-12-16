using ImageLyre.Contracts.Keyboard;

namespace ImageLyre.Shell.Contracts.Keybinding;

/// <summary>一次原子替换用户绑定的结果。</summary>
/// <param name="CommandId">被设置新快捷键的目标命令 Id。</param>
/// <param name="Shortcut">目标命令被设置的新组合键。</param>
/// <param name="ReplacedCommandIds">同范围同组合键上因替换而被写成用户解绑的其他命令 Id 只读快照。</param>
/// <remarks>
/// <para>记录只在替换成功持久化并提交内存后返回；写盘失败或参数非法时不会产生本结果，也不会有任何部分生效。</para>
/// <para>结果不可变；<see cref="ReplacedCommandIds"/> 为只读快照，调用方不得原地修改。</para>
/// </remarks>
public sealed record KeybindingReplacement(
    string CommandId,
    KeyCombination Shortcut,
    IReadOnlyList<string> ReplacedCommandIds);
