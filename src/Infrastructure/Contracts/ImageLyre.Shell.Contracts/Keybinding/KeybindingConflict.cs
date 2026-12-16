using ImageLyre.Contracts.Keyboard;

namespace ImageLyre.Shell.Contracts.Keybinding;

/// <summary>同一输入范围与同一组合键上的默认绑定冲突。</summary>
/// <param name="Shortcut">产生冲突的组合键。</param>
/// <param name="Scope">冲突发生的输入范围。</param>
/// <param name="CommandIds">同范围同组合键的全部默认绑定命令 Id 只读快照。</param>
/// <remarks>
/// <para>
/// 冲突只描述默认与预设默认之间的相撞；默认被其他命令的用户绑定压制不列入本类型，由 <see cref="KeybindingStatus.Shadowed"/> 表达。
/// </para>
/// <para>冲突记录不可变；<see cref="CommandIds"/> 为只读快照，调用方不得原地修改。</para>
/// </remarks>
public sealed record KeybindingConflict(
    KeyCombination Shortcut,
    KeybindingScope Scope,
    IReadOnlyList<string> CommandIds);
