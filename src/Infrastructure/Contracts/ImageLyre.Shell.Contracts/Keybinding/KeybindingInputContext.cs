using ImageLyre.Contracts.Keyboard;

namespace ImageLyre.Shell.Contracts.Keybinding;

/// <summary>一次按键解析所需的输入上下文快照。</summary>
/// <param name="WindowActive">按键所在窗口是否处于活动状态；为 <see langword="false"/> 时输入门第一步抑制，不消费也不执行。</param>
/// <param name="FocusScope">焦点控件所在范围，由 Shell 适配器维护；画布内联文本编辑期间必须为 <see cref="KeybindingScope.TextInput"/>。</param>
/// <param name="IsImeComposing">输入法是否正在组合文本；为 <see langword="true"/> 时按文本输入规则抑制文本与编辑类无命令修饰键。</param>
/// <remarks>
/// <para>三个字段彼此正交，不由焦点控件类型单独推断；适配器在每次按键时生成新快照，分发器不缓存上下文。</para>
/// <para>上下文只描述本次按键，不写入键表，也不携带快捷键、命令可用性或本地化文本。</para>
/// </remarks>
public readonly record struct KeybindingInputContext(
    bool WindowActive,
    KeybindingScope FocusScope,
    bool IsImeComposing);
