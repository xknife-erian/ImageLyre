using Cangming.Logs;
using Cangming.PicoPlugins;
using Cangming.PicoPlugins.Core;
using Cangming.PicoPlugins.Core.Features;
using Cangming.PicoPlugins.Core.Modules;
using Cangming.PicoPlugins.Core.Support;
using ImageLyre.Contracts.Habits;
using ImageLyre.Shell.Contracts;
using ImageLyre.Shell.Contracts.Menus;
using ImageLyre.Shell.Contracts.Theming;
using Microsoft.Extensions.Logging;

namespace ImageLyre.Module.Shell;

/// <summary>M1 的壳插件：以 <see cref="Build"/> 产出主窗体，并在窗口构造期贡献四个一级槽位。</summary>
/// <remarks>
/// <para>
/// 壳是 M1 唯一的 UI 型 Module：它接收槽位管理器注入、贡献槽位、构造 <see cref="ShellWindow"/>，
/// 并实现 <see cref="IWorkbenchShell"/> 让宿主把窗口挂到桌面。模块契约方面只可选依赖
/// <see cref="IHabitService"/>（用户习惯服务，用于持久化窗口几何），提供者缺席时壳照常启动并按默认几何打开；
/// 槽位管理器走 <see cref="ISupportSlotManager"/> 的独立注入通道，本地化服务走 <see cref="ISupportUsingIoC"/>
/// 从宿主容器解析，两者都不写进依赖声明，也不经 <c>Use&lt;T&gt;()</c> 取用。
/// </para>
/// <para>
/// 时序铁律：构造函数只装配上下文，不读任何依赖；两个 <c>InjectAsync</c> 重载都只保存延迟引用；
/// <see cref="Build"/> 的 <see cref="Lazy{T}"/> 工厂在宿主第一次取窗口时执行，槽位贡献与控件构造都发生在那里，
/// 因此宿主必须在 Avalonia 就绪后、在 UI 线程上取壳。
/// </para>
/// <para>
/// cangming 0.1.9.1122 的 <c>BasePicoModule(BaseModuleContext)</c> 是 <c>private protected</c>，跨程序集派生类不可调用，
/// 所以这里先用无参基类构造，再在构造函数里用 <c>UseContext</c> 替换为 <see cref="ShellModuleContext"/>；
/// Mercury 指南中的 <c>base(new XxxModuleContext())</c> 基于 0.1.6，不能直接照抄。
/// </para>
/// </remarks>
[Plugin(id: "lyre.shell.workbench", name: "工作台壳")]
public sealed class ShellModule : BasePicoModule<IWorkbenchShell>, ISupportSlotManager, ISupportUsingIoC
{
    private static readonly ILogger s_logger = LogHub.For(typeof(ShellModule));

    private readonly ShellModuleContext _context;
    private readonly ShellStringSource _stringSource = new();
    private Lazy<IIoCManager>? _ioc;
    private Lazy<IWorkbenchShell>? _shell;

    /// <summary>创建一个只完成上下文装配的壳插件。</summary>
    /// <remarks>构造函数不读取槽位管理器，也不构造任何控件；这些动作分别属于注入阶段与 <see cref="Build"/>。</remarks>
    public ShellModule() : base()
    {
        _context = new ShellModuleContext();
        UseContext(_context);
    }

    /// <summary>接收宿主注入的槽位管理器延迟引用并记录一行日志。</summary>
    /// <param name="slotManagerLazy">槽位管理器延迟引用，不得为 <see langword="null"/>。</param>
    /// <returns>被注入的插件本身。</returns>
    /// <exception cref="ArgumentNullException"><paramref name="slotManagerLazy"/> 为 <see langword="null"/>。</exception>
    /// <remarks>
    /// 实现的是 <see cref="ISupportSlotManager"/> 的注入点，不是模块管理器重载；本类不碰
    /// <c>InjectAsync(Lazy&lt;IModulesManager&gt;)</c>，因此基类写入依赖声明的那条路径不受影响。
    /// 这里只保存引用，不求值，也不构造控件。
    /// </remarks>
    public Task<IPicoPlugin> InjectAsync(Lazy<ISlotManager> slotManagerLazy)
    {
        ArgumentNullException.ThrowIfNull(slotManagerLazy);
        _context.SetSlotManager(slotManagerLazy);
        s_logger.LogInformation("槽位管理器已注入壳。");

        return Task.FromResult<IPicoPlugin>(this);
    }

    /// <summary>接收宿主注入的 IoC 访问器，供启动期解析本地化服务。</summary>
    /// <param name="iocLazy">IoC 访问器的延迟引用，不得为 <see langword="null"/>。</param>
    /// <returns>被注入的插件本身。</returns>
    /// <exception cref="ArgumentNullException"><paramref name="iocLazy"/> 为 <see langword="null"/>。</exception>
    /// <remarks>
    /// 实现的是 <see cref="ISupportUsingIoC"/> 的注入点，不是模块管理器重载；这里只保存引用，
    /// 真正的 <c>Resolve&lt;ILocalizationService&gt;()</c> 发生在 <see cref="OnStartAsync"/> 与窗口构造时。
    /// </remarks>
    public Task<IPicoPlugin> InjectAsync(Lazy<IIoCManager> iocLazy)
    {
        ArgumentNullException.ThrowIfNull(iocLazy);
        _ioc = iocLazy;
        _context.SetIoC(iocLazy);

        return Task.FromResult<IPicoPlugin>(this);
    }

    /// <summary>在首次取壳时构造并缓存主窗体。</summary>
    /// <param name="args">构建参数，M1 不使用；壳没有按参数产出不同窗体的场景。</param>
    /// <returns>缓存同一个窗口实例的 <see cref="Lazy{T}"/>。</returns>
    /// <remarks>
    /// 窗口构造会贡献四个槽位并创建 <c>SlotPanel</c>，因此调用方必须在 UI 线程取 <c>.Value</c>；
    /// <see cref="Lazy{T}"/> 与字段双重缓存保证重复取壳只构造一次，不会触发同名槽位重复贡献。
    /// </remarks>
    public override Lazy<IWorkbenchShell> Build(params object[] args) =>
        _shell ??= new Lazy<IWorkbenchShell>(() => new ShellWindow(_context));

    /// <summary>壳对 <see cref="IHabitService"/> 只做可选依赖，提供者缺席时窗口仍按默认几何打开。</summary>
    /// <param name="modules">依赖声明构建器。</param>
    /// <remarks>
    /// 习惯服务只影响窗口几何的记忆，声明成 <c>Optional</c> 而非 <c>Require</c>：没有安装习惯插件的配置里壳必须照常启动。
    /// 本方法会被读依赖与读顺序各调用一次，因此这里不能写任何副作用。
    /// </remarks>
    protected override void DeclareDependencies(IModuleDeclarationBuilder modules)
    {
        modules.Optional<IHabitService>();
    }

    /// <summary>启动时注册壳文案源，并记录一行日志；不构造任何控件。</summary>
    /// <returns>恒为 <see langword="true"/>。</returns>
    /// <remarks>
    /// <c>OnStartAsync</c> 早于 Avalonia 就绪，构建窗口必须留到 <see cref="Build"/>；
    /// 这里先取得宿主注册的 <c>ILocalizationService</c> 并加入 <see cref="ShellStringSource"/>，
    /// 使窗口构造时已经能按资源键取到文案。文案源实例在模块生命周期内复用，重复启动不会重复注册。
    /// </remarks>
    protected override Task<bool> OnStartAsync()
    {
        _context.Localization.AddSource(_stringSource);
        RegisterThemeMenu();
        s_logger.LogInformation("壳插件已启动，文案源已注册。");
        return Task.FromResult(true);
    }

    /// <summary>注册「视图」顶层菜单与浅色/深色/跟随系统三项主题命令。</summary>
    /// <remarks>
    /// 注册发生在 <see cref="Build"/> 构造窗口之前，因此窗口第一次渲染就能看到三项；点击只调
    /// <see cref="IThemeService.ApplyAsync"/>，失败写日志，不弹窗、不改窗口。
    /// </remarks>
    private void RegisterThemeMenu()
    {
        try
        {
            IMenuRegistry menus = _context.Menus;
            menus.RegisterMenu(new MenuDefinition("view", ShellStringKeys.MenuView, 20));
            RegisterThemeItem(menus, "light", ShellStringKeys.MenuThemeLight, 10, ThemePreference.Light);
            RegisterThemeItem(menus, "dark", ShellStringKeys.MenuThemeDark, 20, ThemePreference.Dark);
            RegisterThemeItem(menus, "system", ShellStringKeys.MenuThemeSystem, 30, ThemePreference.System);
            s_logger.LogInformation("视图菜单已注册：浅色/深色/跟随系统。");
        }
        catch (Exception ex)
        {
            s_logger.LogError(ex, "视图菜单注册失败，主题切换入口不可用。");
        }
    }

    private void RegisterThemeItem(
        IMenuRegistry menus,
        string id,
        string titleKey,
        int order,
        ThemePreference preference)
    {
        menus.RegisterItem(new MenuItemDefinition(
            "view",
            $"lyre.shell.theme.{id}",
            titleKey,
            order,
            () => ApplyThemeAsync(preference),
            $"lyre.theme.{id}"));
    }

    /// <summary>把菜单点击转成主题服务的一次意图；失败只记日志。</summary>
    private async Task ApplyThemeAsync(ThemePreference preference)
    {
        IThemeService? service = ResolveThemeService();
        if (service is null)
        {
            s_logger.LogWarning("主题服务未注册，忽略视图菜单的主题切换。");
            return;
        }

        try
        {
            ThemeChoice current = service.Current;
            ThemeChangeOutcome outcome = await service.ApplyAsync(
                new ThemeChoice(current.ThemeId, preference), CancellationToken.None);
            if (outcome == ThemeChangeOutcome.Failed)
            {
                s_logger.LogWarning("主题切换失败：{Preference}", preference);
            }
            else
            {
                s_logger.LogInformation("主题切换已提交：{Preference}（{Outcome}）", preference, outcome);
            }
        }
        catch (Exception ex)
        {
            s_logger.LogError(ex, "主题切换抛出异常：{Preference}", preference);
        }
    }

    private IThemeService? ResolveThemeService()
    {
        try
        {
            return _ioc?.Value.Resolve<IThemeService>();
        }
        catch (Exception ex)
        {
            s_logger.LogWarning(ex, "主题服务解析失败。");
            return null;
        }
    }
}
