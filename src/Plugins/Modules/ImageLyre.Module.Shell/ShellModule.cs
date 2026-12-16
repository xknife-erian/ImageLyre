using Avalonia.Threading;
using Cangming.Logs;
using Cangming.PicoPlugins;
using Cangming.PicoPlugins.Core;
using Cangming.PicoPlugins.Core.Features;
using Cangming.PicoPlugins.Core.Modules;
using Cangming.PicoPlugins.Core.Support;
using ImageLyre.Contracts.Habits;
using ImageLyre.Shell.Contracts;
using ImageLyre.Shell.Contracts.Keybinding;
using ImageLyre.Shell.Contracts.Menus;
using ImageLyre.Shell.Contracts.Theming;
using Microsoft.Extensions.Logging;

namespace ImageLyre.Module.Shell;

/// <summary>M1 的壳插件：以 <see cref="Module"/> 产出主窗体，并在窗口构造期贡献四个一级槽位。</summary>
/// <remarks>
/// <para>
/// 壳是 M1 唯一的 UI 型 Module：它接收槽位管理器注入、贡献槽位、以单实例 <see cref="Lazy{T}"/> 缓存
/// <see cref="ShellWindow"/>，并实现 <see cref="IWorkbenchShell"/> 让宿主把窗口挂到桌面。模块契约方面只可选依赖
/// <see cref="IHabitService"/>（用户习惯服务，用于持久化窗口几何），提供者缺席时壳照常启动并按默认几何打开；
/// 槽位管理器走 <see cref="ISupportSlotManager"/> 的独立注入通道，本地化、菜单与主题服务走
/// <see cref="ISupportUsingIoC"/> 经 <see cref="ShellModuleContext"/> 解析，两者都不写进依赖声明，也不经
/// <c>Use&lt;T&gt;()</c> 取用。
/// </para>
/// <para>
/// 时序铁律：构造函数只装配上下文，不读任何依赖；两个 <c>InjectAsync</c> 重载都只保存延迟引用；
/// <see cref="Module"/> 的 <see cref="Lazy{T}"/> 工厂在宿主第一次取窗口时执行，槽位贡献与控件构造都发生在那里，
/// 因此宿主必须在 Avalonia 就绪后、在 UI 线程上取壳；在非 UI 线程上求值会明确失败。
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
    private readonly Lazy<IWorkbenchShell> _shell;
    private IDisposable? _viewMenuHandle;
    private readonly List<IDisposable> _themeItemHandles = [];

    /// <summary>创建一个只完成上下文装配的壳插件。</summary>
    /// <remarks>构造函数不读取槽位管理器，也不构造任何控件；这些动作分别属于注入阶段与 <see cref="Module"/>。</remarks>
    public ShellModule() : base()
    {
        _context = new ShellModuleContext();
        UseContext(_context);
        _shell = new Lazy<IWorkbenchShell>(() => new ShellWindow(_context));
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

    /// <summary>接收宿主注入的 IoC 访问器，供上下文解析宿主服务。</summary>
    /// <param name="iocLazy">IoC 访问器的延迟引用，不得为 <see langword="null"/>。</param>
    /// <returns>被注入的插件本身。</returns>
    /// <exception cref="ArgumentNullException"><paramref name="iocLazy"/> 为 <see langword="null"/>。</exception>
    /// <remarks>
    /// 实现的是 <see cref="ISupportUsingIoC"/> 的注入点，不是模块管理器重载；这里只把引用保存到
    /// <see cref="ShellModuleContext"/>，真正的 <c>Resolve&lt;T&gt;()</c> 发生在上下文属性被读取时。
    /// </remarks>
    public Task<IPicoPlugin> InjectAsync(Lazy<IIoCManager> iocLazy)
    {
        ArgumentNullException.ThrowIfNull(iocLazy);
        _context.SetIoC(iocLazy);

        return Task.FromResult<IPicoPlugin>(this);
    }

    /// <summary>返回缓存同一窗口实例的模块服务；首次求值时构造 <see cref="ShellWindow"/>。</summary>
    /// <remarks>
    /// 基类 <c>Build()</c> 返回的 <see cref="Lazy{T}"/> 会转到本属性，字段上的 <see cref="Lazy{T}"/> 保证多次取壳只构造一次，
    /// 不会触发同名槽位重复贡献；窗口构造会创建控件并贡献四个槽位，因此只在宿主 <c>BuildShell</c> 的 UI 线程上求值。
    /// </remarks>
    /// <exception cref="InvalidOperationException">在非 UI 线程上求值。</exception>
    protected override IWorkbenchShell Module
    {
        get
        {
            if (!Dispatcher.UIThread.CheckAccess())
                throw new InvalidOperationException(
                    "壳窗口只能在 Avalonia UI 线程上求值；请在宿主 BuildShell 的 UI 线程取壳。");

            return _shell.Value;
        }
    }

    /// <summary>壳对 <see cref="IHabitService"/> 只做可选依赖，提供者缺席时窗口仍按默认几何打开。</summary>
    /// <param name="modules">依赖声明构建器。</param>
    /// <remarks>
    /// 习惯服务只影响窗口几何的记忆，快捷键分发器只影响按键是否有命令响应；两者都声明成 <c>Optional</c> 而非
    /// <c>Require</c>，因此没有安装习惯插件或键表插件的配置里壳必须照常启动。分发器的 <c>After</c> 只表达启动先后，
    /// 不改变可选语义，提供者缺席时壳不挂接键盘事件处理器。本方法会被读依赖与读顺序各调用一次，因此这里不能写任何副作用。
    /// </remarks>
    protected override void DeclareDependencies(IModuleDeclarationBuilder modules)
    {
        modules.Optional<IHabitService>();
        modules.Optional<IKeyboardShortcutDispatcher>();
        modules.After<IKeyboardShortcutDispatcher>();
    }

    /// <summary>启动时注册主题菜单与壳文案源；注册失败时回滚本次已注册的菜单句柄，不构造任何控件。</summary>
    /// <returns>成功时为 <see langword="true"/>；菜单或文案源注册失败时异常向上抛出。</returns>
    /// <exception cref="InvalidOperationException">宿主未注册 <c>ILocalizationService</c> 或 <c>IMenuRegistry</c>，或菜单注册发生冲突。</exception>
    /// <remarks>
    /// <c>OnStartAsync</c> 早于 Avalonia 就绪，构建窗口必须留到 <see cref="Module"/>；这里先注册主题菜单，再向宿主注册的
    /// <c>ILocalizationService</c> 加入 <see cref="ShellStringSource"/>，使窗口构造时已经能按资源键取到文案。任一步抛出异常时
    /// 释放本次已登记的菜单句柄并把异常交给管理器；文案源没有移除接口，已追加的来源按 <c>DESIGN-0005</c> §8 的已知缺口保留。
    /// </remarks>
    protected override Task<bool> OnStartAsync()
    {
        try
        {
            RegisterThemeMenu();
            _context.Localization.AddSource(_stringSource);
            s_logger.LogInformation("壳插件已启动，主题菜单与文案源已注册。");

            return Task.FromResult(true);
        }
        catch
        {
            DisposeMenuHandles();
            throw;
        }
    }

    /// <summary>注册「视图」顶层菜单与浅色/深色/跟随系统三项主题命令。</summary>
    /// <remarks>
    /// 注册发生在 <see cref="Module"/> 构造窗口之前，因此窗口第一次渲染就能看到三项；点击只调
    /// <see cref="IThemeService.ApplyAsync"/>，失败写日志，不弹窗、不改窗口；注册失败向上抛出，由
    /// <see cref="OnStartAsync"/> 回滚，不再在本方法里 catch 后吞掉。
    /// </remarks>
    private void RegisterThemeMenu()
    {
        IMenuRegistry menus = _context.Menus;
        _viewMenuHandle = menus.RegisterMenu(new MenuDefinition("view", ShellStringKeys.MenuView, 20));
        _themeItemHandles.Add(RegisterThemeItem(menus, "light", ShellStringKeys.MenuThemeLight, 10, ThemePreference.Light));
        _themeItemHandles.Add(RegisterThemeItem(menus, "dark", ShellStringKeys.MenuThemeDark, 20, ThemePreference.Dark));
        _themeItemHandles.Add(RegisterThemeItem(menus, "system", ShellStringKeys.MenuThemeSystem, 30, ThemePreference.System));
        s_logger.LogInformation("视图菜单已注册：浅色/深色/跟随系统。");
    }

    private IDisposable RegisterThemeItem(
        IMenuRegistry menus,
        string id,
        string titleKey,
        int order,
        ThemePreference preference)
    {
        return menus.RegisterItem(new MenuItemDefinition(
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
        try
        {
            IThemeService? service = _context.ThemeService;
            if (service is null)
            {
                s_logger.LogWarning("主题服务未注册，忽略视图菜单的主题切换。");
                return;
            }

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

    /// <summary>停止时撤销主题菜单并释放已创建的壳窗口，不关闭宿主主窗体。</summary>
    /// <returns>恒为 <see langword="true"/>；重复调用保持幂等。</returns>
    /// <remarks>
    /// <see cref="DisposeMenuHandles"/> 撤销本插件登记的视图菜单与三个主题项；窗口在宿主先关闭主窗体之后，
    /// 由 <see cref="OnStopAsync"/> 在 UI 线程调用 <see cref="ShellWindow.Dispose"/> 退订本地化/菜单事件并释放槽位引用，
    /// 不调用窗口的 <c>Close</c>，也不关闭宿主主窗体。方法可从非 UI 线程触发，切回 UI 线程由
    /// <see cref="Dispatcher.UIThread.InvokeAsync"/> 完成；<see cref="OnDispose"/> 只涉及非 UI 的菜单句柄。
    /// </remarks>
    protected override async Task<bool> OnStopAsync()
    {
        DisposeMenuHandles();

        if (_shell.IsValueCreated)
        {
            IWorkbenchShell shell = _shell.Value;

            if (Dispatcher.UIThread.CheckAccess())
                shell.Dispose();
            else
                await Dispatcher.UIThread.InvokeAsync(shell.Dispose);
        }

        s_logger.LogInformation("壳插件已停止：主题菜单已撤销，窗口引用已释放。");

        return true;
    }

    /// <summary>兜底释放菜单注册句柄；不触碰窗口、控件或 <see cref="Dispatcher"/>。</summary>
    protected override void OnDispose() => DisposeMenuHandles();

    /// <summary>释放当前登记的主题菜单与主题项句柄；重复调用幂等。</summary>
    private void DisposeMenuHandles()
    {
        foreach (IDisposable handle in _themeItemHandles)
            handle.Dispose();

        _themeItemHandles.Clear();
        _viewMenuHandle?.Dispose();
        _viewMenuHandle = null;
    }
}
