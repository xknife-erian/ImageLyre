using ImageLyre.Contracts.Keyboard;

namespace ImageLyre.Contracts.Commands;

/// <summary>一条命令的描述符：稳定身份、展示与发现元数据、可用性条件和执行入口。</summary>
/// <remarks>
/// <para>
/// 描述符在注册成功后按引用被注册表持有，调用方不得再修改；执行开始后注册表的注销与可用性变化不取消本次执行。
/// 命令是通用动作身份，可以没有菜单、没有快捷键，菜单、工具栏、快捷键、命令面板与自动化入口都只是它的消费者。
/// </para>
/// <para>注册时按以下规则校验，未通过由 <see cref="ICommandRegistry.RegisterCommand"/> 抛异常，由注册方在启动失败时回滚：</para>
/// <list type="bullet">
///   <item><description><c>CommandId</c> 与 <c>DisplayName</c> 必须非空白，同一注册表内 <c>CommandId</c> 不可重复。</description></item>
///   <item><description><c>Surfaces</c> 取 <see cref="CommandSurface.User"/>、<see cref="CommandSurface.Automation"/> 或 <see cref="CommandSurface.All"/>，不得为 <see cref="CommandSurface.None"/> 或含未定义位。</description></item>
///   <item><description><c>Surfaces</c> 含 <see cref="CommandSurface.User"/> 时必须提供非空 <c>TitleKey</c>；填写 <c>Category</c>/<c>Description</c> 时必须同时提供对应的 <c>CategoryKey</c>/<c>DescriptionKey</c>。</description></item>
///   <item><description><c>ExecuteAsync</c> 不得为 <see langword="null"/>；<c>When</c> 非空时必须能被动作条件服务编译。</description></item>
/// </list>
/// <para>
/// 展示文本的解析链由消费者执行：<c>TitleKey → DisplayName</c>、<c>CategoryKey → Category → 省略</c>、
/// <c>DescriptionKey → Description → 省略</c>；不得用 <c>DisplayName</c> 充当描述，缺键时按本地化缺键规则处理，不展示裸键。
/// </para>
/// <para>
/// 线程与生命周期：谓词会在任意线程的可用性查询中被并发调用，必须廉价、纯且可重入；执行体是异步委托，不得假定运行在 UI 线程。
/// 描述符只承载不可变数据，不持有命令实例、撤销历史或任何状态。
/// </para>
/// </remarks>
public sealed record CommandDescriptor
{
    /// <summary>命令的稳定公共身份，注册表内唯一。</summary>
    /// <remarks>
    /// 现有官方 Id <c>lyre.help.about</c>、<c>lyre.tools.preferences</c>、<c>lyre.plugins.refresh</c> 与
    /// <c>lyre.theme.light</c>/<c>lyre.theme.dark</c>/<c>lyre.theme.system</c> 原样保留；新插件命令建议
    /// <c>lyre.&lt;plugin-id 去 lyre 前缀&gt;.&lt;action&gt;</c>。本期不做运行期别名或迁移窗口，插件改名需保留旧 Id 或按破坏性变更声明。
    /// </remarks>
    public required string CommandId { get; init; }

    /// <summary>非本地化的显示回退文本，只在缺少标题键时兜底并用于诊断。</summary>
    public required string DisplayName { get; init; }

    /// <summary>标题的本地化资源键；<see cref="Surfaces"/> 含 <see cref="CommandSurface.User"/> 时必填。</summary>
    /// <remarks>消费者按 <c>TitleKey → DisplayName</c> 解析，语言切换后重新解析；缺键时不得展示裸键。</remarks>
    public string? TitleKey { get; init; }

    /// <summary>命令可被发现的消费面，默认 <see cref="CommandSurface.User"/>。</summary>
    /// <remarks>
    /// 自动化可见性必须显式声明 <see cref="CommandSurface.Automation"/>，未声明者只对用户界面可见；三档取值为
    /// <see cref="CommandSurface.User"/>（仅 UI）、<see cref="CommandSurface.Automation"/>（仅 CLI/Agent）与
    /// <see cref="CommandSurface.All"/>（三处可见）。<see cref="CommandSurface.None"/> 与未定义位在注册时被拒绝。
    /// </remarks>
    public CommandSurface Surfaces { get; init; } = CommandSurface.User;

    /// <summary>分类的非本地化回退文本。</summary>
    /// <remarks>含 <see cref="CommandSurface.User"/> 且填写本属性时必须同时提供 <see cref="CategoryKey"/>；解析链为 <c>CategoryKey → Category → 省略</c>。</remarks>
    public string? Category { get; init; }

    /// <summary>分类的本地化资源键，优先于 <see cref="Category"/> 使用。</summary>
    public string? CategoryKey { get; init; }

    /// <summary>描述的非本地化回退文本；不得用 <see cref="DisplayName"/> 代替。</summary>
    /// <remarks>含 <see cref="CommandSurface.User"/> 且填写本属性时必须同时提供 <see cref="DescriptionKey"/>；解析链为 <c>DescriptionKey → Description → 省略</c>。</remarks>
    public string? Description { get; init; }

    /// <summary>描述的本地化资源键，优先于 <see cref="Description"/> 使用。</summary>
    public string? DescriptionKey { get; init; }

    /// <summary>供搜索与旧菜单名使用的关键词列表；没有时为 <see langword="null"/>。</summary>
    /// <remarks>列表按只读快照对待，调用方与消费者不得原地修改；注册表不解释关键词内容。</remarks>
    public IReadOnlyList<string>? Keywords { get; init; }

    /// <summary>可选的图标字形或图标标识，具体语义由消费者解释。</summary>
    public string? IconGlyph { get; init; }

    /// <summary>默认快捷键数据；<see langword="null"/> 表示没有默认快捷键，注册表只保存不执行。</summary>
    /// <remarks>
    /// 值使用强类型 <see cref="KeyCombination"/> 而不是字符串；键表上线后由键表作为唯一默认来源读取，其他入口不得手写快捷键文本。
    /// 本期不因默认快捷键做注册或冲突校验。
    /// </remarks>
    public KeyCombination? DefaultShortcut { get; init; }

    /// <summary>默认快捷键声明的绑定范围，默认 <see cref="KeybindingScope.Global"/>。</summary>
    /// <remarks>
    /// <para>
    /// 该字段与 <see cref="DefaultShortcut"/> 一样只是键表数据，注册表只保存、不解释、不做冲突检测；工具/面板命令可声明
    /// <see cref="KeybindingScope.Canvas"/> 或 <see cref="KeybindingScope.Panel"/>，但不因声明自动注册快捷键。
    /// </para>
    /// <para>
    /// 键表把默认键装入命令声明的范围，用户覆盖沿用同一范围；该字段是 <c>DESIGN-0006</c> 1.2 承接 <c>DESIGN-0007</c> 的增量契约，
    /// 键表行为与冲突规则以 <c>DESIGN-0007</c> 为准。
    /// </para>
    /// </remarks>
    public KeybindingScope DefaultShortcutScope { get; init; } = KeybindingScope.Global;

    /// <summary>决定命令可用性的布尔条件表达式；为 <see langword="null"/> 时表示不附加条件。</summary>
    /// <remarks>
    /// <para>
    /// 第一期语法只有条件键、<c>true</c>/<c>false</c>、<c>!</c>、<c>&amp;&amp;</c>、<c>||</c> 与括号；缺失键按 false 参与运算，
    /// 不支持比较、字符串、数值、属性访问与函数。表达式在注册时编译，语法错误使注册失败，运行期缺失键由命令模块去重诊断。
    /// </para>
    /// <para>条件表达式不执行命令、不改状态；命令可用性等于本表达式与 <see cref="CanExecutePredicate"/> 同时成立。</para>
    /// </remarks>
    public string? When { get; init; }

    /// <summary>命令执行体，接收调用方参数与取消令牌并返回分类后的结果。</summary>
    /// <remarks>
    /// <para>
    /// 本期公共可发现命令都必须能以 <see langword="null"/> 参数执行；<c>parameter</c> 保留给后续参数化契约。
    /// 执行体不得假定运行在 UI 线程，需要 UI 线程时自行异步调度；重复触发与单飞由命令实现负责。
    /// </para>
    /// <para>
    /// 调用方令牌取消时执行体应抛出 <see cref="OperationCanceledException"/>，注册表会重抛；其他异常由注册表包装为失败结果。
    /// 用户主动取消返回 <see cref="CommandResult.Canceled"/>，内部超时返回 <see cref="CommandResult.TimedOut"/>；
    /// 失败与超时消息是执行时刻的当前语言文本。执行开始后注销或条件变化不取消本次执行。
    /// </para>
    /// </remarks>
    public required Func<object?, CancellationToken, Task<CommandResult>> ExecuteAsync { get; init; }

    /// <summary>可选的附加可用性谓词；为 <see langword="null"/> 时只由 <see cref="When"/> 决定可用性。</summary>
    /// <remarks>
    /// <para>
    /// 谓词在每次 <see cref="ICommandRegistry.CanExecute"/> 与执行前检查时实时调用，不在注册表锁内或 drainer 上执行；
    /// 必须廉价、纯、线程安全且可重入，不得依赖调用线程的 UI 上下文。谓词抛出的异常按不可执行处理。
    /// </para>
    /// <para>谓词依赖的外部状态没有自动通知源，只有动作条件变化、注册与注销会驱动可用性变更事件。</para>
    /// </remarks>
    public Func<object?, bool>? CanExecutePredicate { get; init; }
}
