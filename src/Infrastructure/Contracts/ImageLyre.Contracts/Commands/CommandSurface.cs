namespace ImageLyre.Contracts.Commands;

/// <summary>命令可被哪些消费面发现和执行。</summary>
/// <remarks>
/// <para>
/// 界面、CLI/Agent 与命令面板按各自消费面过滤命令，三档可见性分别是仅界面可见的 <see cref="User"/>、仅自动化入口可见的
/// <see cref="Automation"/> 与两者都可见的 <see cref="All"/>；<see cref="CommandSurface.None"/> 不参与任何消费面的交集。
/// </para>
/// <para>
/// 命令的默认消费面与「含 <see cref="User"/> 时必须有标题键」的约束记录在 <see cref="CommandDescriptor"/> 上，
/// 本枚举只定义位标志取值。
/// </para>
/// </remarks>
[Flags]
public enum CommandSurface
{
    /// <summary>不属于任何消费面；注册描述符时该值非法。</summary>
    None = 0,

    /// <summary>面向用户界面的菜单、工具栏、快捷键与命令面板。</summary>
    User = 1,

    /// <summary>面向 CLI 与 Agent 等自动化入口；必须由命令显式声明。</summary>
    Automation = 2,

    /// <summary>同时面向用户界面与自动化入口。</summary>
    All = User | Automation,
}
