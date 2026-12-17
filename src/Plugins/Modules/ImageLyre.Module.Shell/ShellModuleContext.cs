using Cangming.PicoPlugins.Core;
using Cangming.PicoPlugins.Core.Features;
using Cangming.PicoPlugins.Core.Modules;
using Cangming.PicoPlugins.Core.Support;
using ImageLyre.Contracts;
using ImageLyre.Contracts.Commands;
using ImageLyre.Contracts.Habits;
using ImageLyre.Shell.Contracts.Keybinding;
using ImageLyre.Shell.Contracts.Theming;
using ImageLyre.Shell.Contracts.Menus;
using ImageLyre.Shell.Contracts.PluginCenter;

namespace ImageLyre.Module.Shell;

/// <summary>壳插件自己的上下文：保存槽位管理器与 IoC 访问器的延迟引用，并给出取用入口。</summary>
/// <remarks>
/// <para>
/// 依赖声明集中在 <c>ShellModule.DeclareDependencies</c>，本类只提供取用入口；壳必需消费 <see cref="ICommandRegistry"/>，
/// 可选消费习惯服务、快捷键分发器与键表服务；槽位管理器走 <see cref="ISupportSlotManager"/> 注入，本地化、菜单与主题服务走
/// <see cref="ISupportUsingIoC"/> 注入，二者都不写进依赖声明，也不经 <c>Use&lt;T&gt;()</c> 取用。上下文与模块一一对应，不共用实例，也不外传。
/// </para>
/// <para>
/// 时序：注入阶段只保存 <see cref="Lazy{T}"/>，第一次读取槽位或本地化服务才求值；
/// <c>ShellModule.OnStartAsync</c> 与 <see cref="ShellWindow"/> 的构造都发生在注入之后，因此合法。
/// </para>
/// </remarks>
internal sealed class ShellModuleContext : BaseModuleContext
{
    private Lazy<IIoCManager>? _ioc;
    private Lazy<ISlotManager>? _slots;

    /// <summary>接收 <see cref="ISupportSlotManager"/> 注入的槽位管理器延迟引用。</summary>
    /// <param name="slots">槽位管理器延迟引用，不得为 <see langword="null"/>。</param>
    /// <exception cref="ArgumentNullException"><paramref name="slots"/> 为 <see langword="null"/>。</exception>
    /// <remarks>只保存引用，不求值；求值点留在 <see cref="SlotManager"/> 与 <see cref="Registry"/> 的读取处。</remarks>
    public void SetSlotManager(Lazy<ISlotManager> slots)
    {
        ArgumentNullException.ThrowIfNull(slots);
        _slots = slots;
    }

    /// <summary>接收 <see cref="ISupportUsingIoC"/> 注入的宿主容器访问器。</summary>
    /// <param name="ioc">IoC 访问器的延迟引用，不得为 <see langword="null"/>。</param>
    /// <exception cref="ArgumentNullException"><paramref name="ioc"/> 为 <see langword="null"/>。</exception>
    /// <remarks>只保存引用，不求值；真正的服务解析发生在 <see cref="Localization"/> 被读取时。</remarks>
    public void SetIoC(Lazy<IIoCManager> ioc)
    {
        ArgumentNullException.ThrowIfNull(ioc);
        _ioc = ioc;
    }

    /// <summary>注入的槽位管理器；尚未注入或延迟引用返回 <see langword="null"/> 时抛出。</summary>
    /// <remarks>求值后返回的就是宿主注入的同一个实例，四个 <c>SlotPanel</c> 必须共享它。</remarks>
    /// <exception cref="InvalidOperationException">尚未注入，或延迟引用返回 <see langword="null"/>。</exception>
    public ISlotManager SlotManager => _slots?.Value
        ?? throw new InvalidOperationException(
            "SlotManager 尚未注入：ShellWindow 只能在宿主调用 InjectSlotManager 之后构造。");

    /// <summary>贡献槽位用的注册面，由同一个槽位管理器强转而来。</summary>
    /// <remarks>
    /// 实现不是 <see cref="IAttachmentRegistry"/> 时直接报错，不降级为“无槽位”状态，
    /// 因为那样窗口会看起来正常，但所有 Feature 附着都会失败。
    /// </remarks>
    /// <exception cref="InvalidOperationException">槽位管理器未注入，或其实现不包含 <see cref="IAttachmentRegistry"/>。</exception>
    public IAttachmentRegistry Registry => SlotManager as IAttachmentRegistry
        ?? throw new InvalidOperationException(
            "SlotManager 的实现没有 IAttachmentRegistry，无法贡献槽位；请注入同时实现 ISlotManager 与 IAttachmentRegistry 的实例。");

    /// <summary>宿主注册的本地化服务；IoC 未注入或容器里没有该服务时抛出。</summary>
    /// <remarks>
    /// 壳插件在 <c>OnStartAsync</c> 里用它注册 <see cref="ShellStringSource"/>，窗口构造时用它取窗口标题与其他文案；
    /// 求值后返回的是宿主创建的同一个实例，因此语言切换会直接作用到壳窗口。
    /// </remarks>
    /// <exception cref="InvalidOperationException">IoC 未注入，或宿主未注册 <see cref="ILocalizationService"/>。</exception>
    public ILocalizationService Localization => _ioc?.Value.Resolve<ILocalizationService>()
        ?? throw new InvalidOperationException(
            "宿主未注册 ILocalizationService：壳插件无法取得本地化服务，请检查 Bootstrap 容器的注册。");

    /// <summary>宿主注册的菜单注册表；IoC 未注入或容器里没有该服务时抛出。</summary>
    /// <remarks>
    /// 壳窗口按注册表渲染插件贡献的菜单，Feature 在启动时向同一实例注册菜单项；
    /// 求值后返回的是宿主创建的同一个实例，因此双方看到的是同一份登记。
    /// </remarks>
    /// <exception cref="InvalidOperationException">IoC 未注入，或宿主未注册 <see cref="IMenuRegistry"/>。</exception>
    public IMenuRegistry Menus => _ioc?.Value.Resolve<IMenuRegistry>()
        ?? throw new InvalidOperationException(
            "宿主未注册 IMenuRegistry：壳窗口无法取得菜单注册表，请检查 Bootstrap 容器的注册。");

    /// <summary>桌面宿主注册的主题服务；没有该宿主服务时返回 <see langword="null"/>。</summary>
    /// <remarks>
    /// <see cref="IThemeService"/> 只由桌面 UI 宿主注册，<c>--plugins</c> 等无界面宿主没有该服务，因此这里按可空结果返回；
    /// 主题菜单点击时由 <see cref="ShellModule.ApplyThemeAsync"/> 决定服务缺席的日志降级，解析发生在 UI 线程上的菜单回调里。
    /// </remarks>
    public IThemeService? ThemeService => _ioc?.Value.Resolve<IThemeService>();

    /// <summary>桌面宿主注册的插件中心入口；无界面宿主没有该服务时返回 <see langword="null"/>。</summary>
    /// <remarks>
    /// <see cref="IPluginCenterHost"/> 只由桌面组合根注册，CLI 与无界面宿主没有该服务；命令执行时按可空结果降级，
    /// 不把服务缺席变成壳启动失败。解析发生在 UI 线程的命令回调里。
    /// </remarks>
    public IPluginCenterHost? PluginCenterHost
    {
        get
        {
            try
            {
                return _ioc?.Value.Resolve<IPluginCenterHost>();
            }
            catch
            {
                // 可选宿主服务：CLI/无界面宿主未注册时命令按“宿主不可用”降级，不反噬壳启动或命令发现。
                return null;
            }
        }
    }

    /// <summary>用户习惯服务；提供者缺席时为 <see langword="null"/>，壳按默认几何打开窗口。</summary>
    /// <remarks>
    /// 这是模块契约，走 <see cref="ShellModule.DeclareDependencies"/> 里的 <c>Optional</c> 声明与本类的
    /// <c>UseOptional</c> 解析，不经过 IoC 容器：首选项与习惯这类模块服务都不在宿主容器里注册。
    /// 只在 <c>ShellWindow</c> 构造时取一次，缺席时窗口照常构造，几何恢复与保存都跳过。
    /// 返回值保持 <see cref="Lazy{T}"/> 形态，求值点留在 <see cref="ShellWindow"/> 读取 <c>.Value</c> 的地方；
    /// 上下文尚未完成注入时 <see cref="UseOptional{T}"/> 抛出异常，不再在这里 catch 后降级成 <see langword="null"/>。
    /// </remarks>
    public Lazy<IHabitService>? Habits => UseOptional<IHabitService>();

    /// <summary>命令注册表，延迟求值；构造与注入阶段不读取。</summary>
    /// <remarks>
    /// 这是壳的必需模块契约，走 <see cref="ShellModule.DeclareDependencies"/> 的 <c>Require</c> 声明与本类的 <c>Use</c> 解析；
    /// 启动阶段注册主题命令、窗口渲染与点击菜单时读取，构造与注入阶段不求值。
    /// </remarks>
    public Lazy<ICommandRegistry> Commands => Use<ICommandRegistry>();

    /// <summary>键表服务；提供者缺席时为 <see langword="null"/>，菜单照常显示但没有手势。</summary>
    /// <remarks>
    /// 这是可选模块契约，走 <c>Optional</c> 与 <c>UseOptional</c>，不经过 IoC 容器；窗口构造时取一次延迟引用，
    /// 注入阶段不读取。上下文尚未完成注入时 <see cref="UseOptional{T}"/> 抛出异常，不 catch 降级为 <see langword="null"/>。
    /// </remarks>
    public Lazy<IKeybindingService>? Keybindings => UseOptional<IKeybindingService>();

    /// <summary>快捷键分发器；提供者缺席时为 <see langword="null"/>，壳不挂接键盘事件处理器。</summary>
    /// <remarks>
    /// 这是模块契约，走 <see cref="ShellModule.DeclareDependencies"/> 里的 <c>Optional</c> 声明与本类的
    /// <c>UseOptional</c> 解析，不经过 IoC 容器；注入阶段不读取属性，<see cref="ShellWindow"/> 构造时取一次延迟引用并在
    /// 有提供者时接入键盘事件。上下文尚未完成注入时 <see cref="UseOptional{T}"/> 抛出异常，不在这里 catch 后降级成
    /// <see langword="null"/>。
    /// </remarks>
    public Lazy<IKeyboardShortcutDispatcher>? ShortcutDispatcher => UseOptional<IKeyboardShortcutDispatcher>();
}
