namespace ImageLyre.Contracts.Keyboard;

/// <summary>快捷键绑定的输入范围，决定按键解析时的候选范围与回退规则。</summary>
/// <remarks>
/// <para>
/// 范围是命令默认键与用户绑定的元数据，不属于用户可改字段；<see cref="Commands.CommandDescriptor.DefaultShortcutScope"/> 声明命令默认范围，
/// 用户覆盖沿用同一范围。本枚举只承载数据，命令注册表不解释取值，查找与回退由键表服务与分发器按 <c>DESIGN-0007</c> 执行。
/// </para>
/// <para>
/// 本期每命令在每个范围只有一条绑定；范围只描述按键解析层次，不包含控件、窗口或 UI 框架依赖。
/// </para>
/// </remarks>
public enum KeybindingScope
{
    /// <summary>应用级范围，承载菜单命令、命令面板打开等全局快捷键；也是 Canvas/Panel 无本范围候选时的回退层。</summary>
    Global,

    /// <summary>图像画布与工具动作范围，单键工具快捷键通常在此；本范围无绑定候选时才回退 Global，画布内联文本编辑期间改用 TextInput。</summary>
    Canvas,

    /// <summary>当前面板与结果表等面板命令范围；本范围无绑定候选时才回退 Global，Panel 单键绑定只在其范围生效。</summary>
    Panel,

    /// <summary>显式允许在文本输入中使用的绑定范围；文本与编辑类无命令修饰键默认被抑制，本范围显式绑定优先于默认抑制。</summary>
    TextInput,

    /// <summary>模态窗口自有范围；只查找本范围，不回退 Global。</summary>
    Modal,

    /// <summary>命令面板自有范围；只查找本范围，不回退 Global。</summary>
    CommandPalette,
}
