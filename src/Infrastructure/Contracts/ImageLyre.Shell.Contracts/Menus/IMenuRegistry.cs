namespace ImageLyre.Shell.Contracts.Menus;

/// <summary>菜单贡献的注册表：壳渲染菜单，插件提供菜单与菜单项定义。</summary>
/// <remarks>
/// <para>
/// 菜单只描述结构与位置标签，不持有动作回调或快捷键文本：可执行菜单项以 <see cref="MenuItemDefinition.CommandId"/> 为唯一动作身份，
/// 由壳经 <c>ICommandRegistry</c> 解析、置灰与执行；本注册表不依赖命令注册表，也不校验命令是否存在。
/// </para>
/// <para>
/// 唯一性：顶层菜单 Id 全局唯一；同一菜单内菜单项 Id 唯一，同一菜单内 <c>CommandId</c> 唯一；不同菜单允许使用同一 <c>CommandId</c>。
/// 字段空白校验与重复检查都在写入前完成，失败不留下部分条目。
/// </para>
/// <para>
/// 线程与生命周期：注册与读取都允许在任意线程发生，实现需自行加锁；实例由宿主创建并贯穿进程，
/// 插件停止时应释放 <see cref="RegisterMenu"/> 与 <see cref="RegisterItem"/> 返回的句柄，重复释放幂等。
/// </para>
/// <para>
/// 顺序：<see cref="Menus"/> 与 <see cref="GetItems"/> 都按 <c>Order</c> 升序排列，<c>Order</c> 相同时按
/// 注册先后排列；壳按此顺序渲染，不另做二次排序。
/// </para>
/// </remarks>
public interface IMenuRegistry
{
    /// <summary>当前已注册的顶层菜单，按 <c>Order</c> 与注册顺序排列。</summary>
    IReadOnlyList<MenuDefinition> Menus { get; }

    /// <summary>读取指定菜单下的菜单项，按 <c>Order</c> 与注册顺序排列。</summary>
    /// <param name="menuId">顶层菜单标识。</param>
    /// <returns>菜单项列表；菜单不存在时返回空列表而不是 <see langword="null"/>。</returns>
    IReadOnlyList<MenuItemDefinition> GetItems(string menuId);

    /// <summary>注册一个顶层菜单。</summary>
    /// <param name="menu">菜单定义，不可为 <see langword="null"/>。</param>
    /// <returns>撤销注册的句柄；释放后菜单与它下面的菜单项一并移除。</returns>
    /// <exception cref="ArgumentNullException"><paramref name="menu"/> 为 <see langword="null"/>。</exception>
    /// <exception cref="ArgumentException"><c>Id</c> 或 <c>TitleKey</c> 为空白，参数名为 <c>menu</c>。</exception>
    /// <exception cref="InvalidOperationException">同一 <c>Id</c> 的菜单已注册；失败不写入集合，也不触发 <see cref="Changed"/>。</exception>
    /// <remarks>顶层菜单只承载身份、标题键、排序与启用状态，不承担动作身份；注册成功触发一次 <see cref="Changed"/>。</remarks>
    IDisposable RegisterMenu(MenuDefinition menu);

    /// <summary>向已注册的菜单注册一个菜单项。</summary>
    /// <param name="item">菜单项定义，不可为 <see langword="null"/>。</param>
    /// <returns>撤销注册的句柄；重复释放幂等。</returns>
    /// <exception cref="ArgumentNullException"><paramref name="item"/> 为 <see langword="null"/>。</exception>
    /// <exception cref="ArgumentException"><c>MenuId</c>、<c>Id</c>、<c>TitleKey</c> 或 <c>CommandId</c> 为空白，参数名为 <c>item</c>。</exception>
    /// <exception cref="InvalidOperationException">
    /// 目标菜单不存在；同一菜单下已存在相同 <c>Id</c> 或相同 <c>CommandId</c> 的菜单项。失败不留下部分条目，也不触发 <see cref="Changed"/>。
    /// </exception>
    /// <remarks>
    /// 同一菜单内 <c>Id</c> 与 <c>CommandId</c> 各自唯一，不同菜单允许同一 <c>CommandId</c>；注册表不依赖命令注册表，也不校验命令是否存在。
    /// 注册成功触发一次 <see cref="Changed"/>。
    /// </remarks>
    IDisposable RegisterItem(MenuItemDefinition item);

    /// <summary>菜单或菜单项集合发生结构变化时触发。</summary>
    /// <remarks>
    /// 仅在成功的注册或撤销确实改变集合时触发；校验失败、重复注册失败与句柄重复释放不触发。实现逐个调用订阅方并隔离异常；
    /// 订阅方负责退订，壳在窗口释放时退订。
    /// </remarks>
    event EventHandler? Changed;
}

/// <summary>一个顶层菜单的定义；只描述菜单身份、标题、排序与启用状态，不承担动作身份。</summary>
/// <param name="Id">菜单标识，全局唯一，例如 <c>help</c>；壳不解释其含义。</param>
/// <param name="TitleKey">标题的资源键，由壳通过本地化服务解析。</param>
/// <param name="Order">渲染顺序，升序；相同时按注册先后。</param>
/// <param name="IsEnabled">顶层菜单是否可用；为 <see langword="false"/> 时壳仍显示该顶层菜单但按禁用处理。</param>
public sealed record MenuDefinition(
    string Id,
    string TitleKey,
    int Order = 0,
    bool IsEnabled = true);

/// <summary>一个菜单项的定义；以 <c>CommandId</c> 作为唯一动作身份。</summary>
/// <param name="MenuId">所属顶层菜单的标识。</param>
/// <param name="Id">菜单项标识，在同一菜单内唯一。</param>
/// <param name="TitleKey">菜单位置标签的资源键，由壳通过本地化服务解析；键缺失时壳可回退到命令标题。</param>
/// <param name="CommandId">命令标识，必填；同一菜单内唯一，不同菜单可重复，壳经命令注册表解析并执行。</param>
/// <param name="Order">渲染顺序，升序；相同时按注册先后。</param>
/// <param name="IsEnabled">是否可用；为 <see langword="false"/> 时壳置灰该项。</param>
/// <remarks>
/// 菜单项不保存动作回调与快捷键文本：点击、可用性与快捷键提示分别由命令注册表与键表提供；本注册表不解析 <c>TitleKey</c>、
/// 不依赖命令注册表，也不校验 <c>CommandId</c> 是否存在。注册表只按约定校验字段非空白并维护同菜单唯一性。
/// </remarks>
public sealed record MenuItemDefinition(
    string MenuId,
    string Id,
    string TitleKey,
    string CommandId,
    int Order = 0,
    bool IsEnabled = true);
