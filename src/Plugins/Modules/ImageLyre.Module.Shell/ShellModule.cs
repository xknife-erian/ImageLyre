using Avalonia.Threading;
using Cangming.Logs;
using Cangming.PicoPlugins;
using Cangming.PicoPlugins.Core;
using Cangming.PicoPlugins.Core.Features;
using Cangming.PicoPlugins.Core.Modules;
using Cangming.PicoPlugins.Core.Support;
using ImageLyre.Contracts.Commands;
using ImageLyre.Contracts.Habits;
using ImageLyre.Shell.Contracts;
using ImageLyre.Shell.Contracts.Keybinding;
using ImageLyre.Shell.Contracts.Menus;
using ImageLyre.Shell.Contracts.PluginCenter;
using ImageLyre.Shell.Contracts.Theming;
using Microsoft.Extensions.Logging;

namespace ImageLyre.Module.Shell;

/// <summary>M1 的壳插件：以 <see cref="Module"/> 产出主窗体，并在窗口构造期贡献四个一级槽位。</summary>
/// <remarks>
/// <para>
/// 壳是 M1 唯一的 UI 型 Module：它接收槽位管理器注入、贡献槽位、以单实例 <see cref="Lazy{T}"/> 缓存
/// <see cref="ShellWindow"/>，并实现 <see cref="IWorkbenchShell"/> 让宿主把窗口挂到桌面。模块契约方面必需依赖
/// <see cref="ICommandRegistry"/> 并注册三个主题 User 命令，可选依赖 <see cref="IHabitService"/>（用户习惯服务，用于持久化窗口几何）、
/// <see cref="IKeyboardShortcutDispatcher"/>（键盘输入适配）与 <see cref="IKeybindingService"/>（菜单手势）；提供者缺席时壳照常启动并按默认几何与无手势菜单打开。
/// 槽位管理器走 <see cref="ISupportSlotManager"/> 的独立注入通道，本地化、菜单与主题服务走
/// <see cref="ISupportUsingIoC"/> 经 <see cref="ShellModuleContext"/> 解析，二者都不写进依赖声明，也不经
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
    private IDisposable? _extensionsMenuHandle;
    private IDisposable? _pluginCenterItemHandle;
    private IDisposable? _pluginCenterCommandHandle;
    private readonly List<IDisposable> _viewItemHandles = [];
    private readonly List<IDisposable> _themeCommandHandles = [];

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

    /// <summary>壳必需依赖命令注册表，并对习惯服务、快捷键分发器与键表服务做可选依赖。</summary>
    /// <param name="modules">依赖声明构建器。</param>
    /// <remarks>
    /// 命令注册表是壳注册主题命令、渲染菜单与执行菜单项的身份来源，声明为 <c>Require</c> + <c>After</c>；
    /// 习惯服务只影响窗口几何，快捷键分发器只影响按键是否有命令响应，键表服务只影响菜单是否显示手势，三者都声明成
    /// <c>Optional</c> 并各自 <c>After</c> 以表达启动先后，因此没有安装这些插件的配置里壳必须照常启动。
    /// 本方法会被读依赖与读顺序各调用一次，因此这里不能写任何副作用。
    /// </remarks>
    protected override void DeclareDependencies(IModuleDeclarationBuilder modules)
    {
        modules.Require<ICommandRegistry>();
        modules.After<ICommandRegistry>();
        modules.Optional<IHabitService>();
        modules.Optional<IKeyboardShortcutDispatcher>();
        modules.After<IKeyboardShortcutDispatcher>();
        modules.Optional<IKeybindingService>();
        modules.After<IKeybindingService>();
    }

    /// <summary>启动时注册壳文案源、主题与插件中心命令、视图与扩展菜单；注册失败时按逆序回滚命令与菜单句柄，不构造任何控件。</summary>
    /// <returns>成功时为 <see langword="true"/>；文案源、命令或菜单注册失败时异常向上抛出。</returns>
    /// <exception cref="InvalidOperationException">宿主未注册 <c>ILocalizationService</c> 或 <c>IMenuRegistry</c>，命令或菜单注册发生冲突。</exception>
    /// <remarks>
    /// <c>OnStartAsync</c> 早于 Avalonia 就绪，构建窗口必须留到 <see cref="Module"/>；这里按“文案源 → 主题与插件中心命令 → 视图菜单 → 四项视图菜单项 → 扩展菜单与插件中心项”
    /// 的顺序注册，使窗口构造时命令与标题键都可解析。任一步抛出异常时释放本次已登记的菜单与命令句柄并把异常交给管理器；
    /// 文案源没有移除接口，已追加的来源按 <c>DESIGN-0005</c> §8 的已知缺口保留。
    /// </remarks>
    protected override Task<bool> OnStartAsync()
    {
        try
        {
            _context.Localization.AddSource(_stringSource);
            RegisterThemeCommands();
            RegisterPluginCenterCommand();
            RegisterViewMenu();
            RegisterExtensionMenu();
            s_logger.LogInformation("壳插件已启动：主题与插件中心命令、视图与扩展菜单及文案源已注册。");

            return Task.FromResult(true);
        }
        catch
        {
            DisposeMenuHandles();
            DisposeCommandHandles();
            throw;
        }
    }

    /// <summary>注册 <c>lyre.theme.light</c>/<c>dark</c>/<c>system</c> 三个 User 命令。</summary>
    /// <remarks>
    /// 命令标题键复用壳现有的主题菜单键，执行体调用主题服务并保持既有日志降级；注册发生在窗口构造之前，
    /// 菜单项只保存 CommandId，点击经命令注册表进入同一执行体。任一项注册失败时异常向上抛出，由 <see cref="OnStartAsync"/> 回滚已登记句柄。
    /// </remarks>
    private void RegisterThemeCommands()
    {
        ICommandRegistry commands = _context.Commands.Value;
        _themeCommandHandles.Add(commands.RegisterCommand(
            CreateThemeCommand(
                "lyre.theme.light",
                ShellStringKeys.MenuThemeLight,
                "Light",
                ThemePreference.Light,
                ["视图", "主题", "浅色", "view", "theme", "light"])));
        _themeCommandHandles.Add(commands.RegisterCommand(
            CreateThemeCommand(
                "lyre.theme.dark",
                ShellStringKeys.MenuThemeDark,
                "Dark",
                ThemePreference.Dark,
                ["视图", "主题", "深色", "view", "theme", "dark"])));
        _themeCommandHandles.Add(commands.RegisterCommand(
            CreateThemeCommand(
                "lyre.theme.system",
                ShellStringKeys.MenuThemeSystem,
                "Follow system",
                ThemePreference.System,
                ["视图", "主题", "跟随系统", "view", "theme", "system"])));
    }

    private CommandDescriptor CreateThemeCommand(
        string commandId,
        string titleKey,
        string displayName,
        ThemePreference preference,
        IReadOnlyList<string> keywords) => new()
    {
        CommandId = commandId,
        DisplayName = displayName,
        TitleKey = titleKey,
        Surfaces = CommandSurface.User,
        Keywords = keywords,
        ExecuteAsync = async (_, _) => await ApplyThemeAsync(preference).ConfigureAwait(false),
    };

    /// <summary>注册宿主级 <c>lyre.plugins.center</c> User 命令，菜单入口与后续命令面板共用同一身份。</summary>
    private void RegisterPluginCenterCommand()
    {
        _pluginCenterCommandHandle = _context.Commands.Value.RegisterCommand(new CommandDescriptor
        {
            CommandId = "lyre.plugins.center",
            DisplayName = "Plugins…",
            TitleKey = ShellStringKeys.MenuPluginCenter,
            Surfaces = CommandSurface.User,
            Description = "Open the Plugin Center to inspect plugins, dependencies, and self-check diagnostics",
            DescriptionKey = ShellStringKeys.CommandPluginCenterDescription,
            Keywords = ["插件", "插件中心", "扩展", "plugins", "plugin center", "extensions"],
            ExecuteAsync = async (_, cancellationToken) => await OpenPluginCenterAsync(cancellationToken).ConfigureAwait(false),
        });
    }

    /// <summary>打开插件中心；宿主服务缺席或提供者打开失败时返回失败结果。</summary>
    private async Task<CommandResult> OpenPluginCenterAsync(CancellationToken cancellationToken)
    {
        IPluginCenterHost? host = _context.PluginCenterHost;
        if (host is null)
        {
            s_logger.LogWarning("插件中心宿主未注册，无法打开插件中心。");
            return CommandResult.Failed("插件中心宿主不可用。");
        }

        try
        {
            await host.OpenAsync(cancellationToken).ConfigureAwait(false);
            return CommandResult.Success();
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            s_logger.LogError(ex, "打开插件中心失败。");
            return CommandResult.Failed("打开插件中心失败。");
        }
    }

    /// <summary>注册「视图」顶层菜单与浅色/深色/跟随系统/命令面板四个菜单项。</summary>
    /// <remarks>
    /// 菜单项只携带 <c>CommandId</c>，不保存回调或手势；标题与手势由窗口按命令注册表、键表和本地化服务解析。
    /// 命令面板菜单项只声明 <c>lyre.commands.palette</c>，命令本身属于命令面板 Feature，不由壳注册或持有；命令缺失时窗口按既有规则隐藏该项。
    /// 注册失败向上抛出，由 <see cref="OnStartAsync"/> 回滚本次菜单与命令句柄。
    /// </remarks>
    private void RegisterViewMenu()
    {
        IMenuRegistry menus = _context.Menus;
        _viewMenuHandle = menus.RegisterMenu(new MenuDefinition("view", ShellStringKeys.MenuView, 20));
        _viewItemHandles.Add(RegisterThemeItem(menus, "light", ShellStringKeys.MenuThemeLight, 10));
        _viewItemHandles.Add(RegisterThemeItem(menus, "dark", ShellStringKeys.MenuThemeDark, 20));
        _viewItemHandles.Add(RegisterThemeItem(menus, "system", ShellStringKeys.MenuThemeSystem, 30));
        _viewItemHandles.Add(menus.RegisterItem(new MenuItemDefinition(
            "view",
            "lyre.shell.commandPalette",
            ShellStringKeys.MenuCommandPalette,
            "lyre.commands.palette",
            40)));
        s_logger.LogInformation("视图菜单已注册：浅色/深色/跟随系统/命令面板。");
    }

    private IDisposable RegisterThemeItem(
        IMenuRegistry menus,
        string id,
        string titleKey,
        int order)
    {
        return menus.RegisterItem(new MenuItemDefinition(
            "view",
            $"lyre.shell.theme.{id}",
            titleKey,
            $"lyre.theme.{id}",
            order));
    }

    /// <summary>注册「扩展」顶层菜单与「插件…」叶子，叶子只声明宿主命令 Id，不拥有实现。</summary>
    private void RegisterExtensionMenu()
    {
        IMenuRegistry menus = _context.Menus;
        _extensionsMenuHandle = menus.RegisterMenu(
            new MenuDefinition("extensions", ShellStringKeys.MenuExtensions, 50));
        _pluginCenterItemHandle = menus.RegisterItem(new MenuItemDefinition(
            "extensions",
            "lyre.shell.pluginCenter",
            ShellStringKeys.MenuPluginCenter,
            "lyre.plugins.center",
            10));
        s_logger.LogInformation("扩展菜单已注册：插件…。");
    }

    /// <summary>把主题命令执行转成主题服务的一次意图；失败只记日志并返回失败结果。</summary>
    /// <param name="preference">目标明暗意愿。</param>
    /// <returns>执行结果；主题服务缺席或切换失败时为失败结果。</returns>
    private async Task<CommandResult> ApplyThemeAsync(ThemePreference preference)
    {
        try
        {
            IThemeService? service = _context.ThemeService;
            if (service is null)
            {
                s_logger.LogWarning("主题服务未注册，忽略视图菜单的主题切换。");
                return CommandResult.Failed("主题服务不可用。");
            }

            ThemeChoice current = service.Current;
            ThemeChangeOutcome outcome = await service.ApplyAsync(
                new ThemeChoice(current.ThemeId, preference), CancellationToken.None).ConfigureAwait(false);
            if (outcome == ThemeChangeOutcome.Failed)
            {
                s_logger.LogWarning("主题切换失败：{Preference}", preference);
                return CommandResult.Failed("主题切换失败。");
            }

            s_logger.LogInformation("主题切换已提交：{Preference}（{Outcome}）", preference, outcome);
            return CommandResult.Success();
        }
        catch (Exception ex)
        {
            s_logger.LogError(ex, "主题切换抛出异常：{Preference}", preference);
            return CommandResult.Failed("主题切换失败。");
        }
    }

    /// <summary>停止时撤销主题菜单并释放已创建的壳窗口，不关闭宿主主窗体。</summary>
    /// <returns>恒为 <see langword="true"/>；重复调用保持幂等。</returns>
    /// <remarks>
    /// <see cref="DisposeMenuHandles"/> 撤销本插件登记的视图菜单与四个菜单项，<see cref="DisposeCommandHandles"/> 释放三个主题命令句柄；
    /// 窗口在宿主先关闭主窗体之后，由 <see cref="OnStopAsync"/> 在 UI 线程调用 <see cref="ShellWindow.Dispose"/> 退订本地化/菜单/命令/键表事件并释放槽位引用，
    /// 不调用窗口的 <c>Close</c>，也不关闭宿主主窗体。方法可从非 UI 线程触发，切回 UI 线程由
    /// <see cref="Dispatcher.UIThread.InvokeAsync"/> 完成；<see cref="OnDispose"/> 只涉及非 UI 的命令与菜单句柄。
    /// </remarks>
    protected override async Task<bool> OnStopAsync()
    {
        DisposeMenuHandles();
        DisposeCommandHandles();

        if (_shell.IsValueCreated)
        {
            IWorkbenchShell shell = _shell.Value;

            if (Dispatcher.UIThread.CheckAccess())
                shell.Dispose();
            else
                await Dispatcher.UIThread.InvokeAsync(shell.Dispose);
        }

        s_logger.LogInformation("壳插件已停止：主题命令与菜单已撤销，窗口引用已释放。");

        return true;
    }

    /// <summary>兜底释放命令与菜单注册句柄；不触碰窗口、控件或 <see cref="Dispatcher"/>。</summary>
    protected override void OnDispose()
    {
        DisposeMenuHandles();
        DisposeCommandHandles();
    }

    /// <summary>释放当前登记的视图菜单与菜单项句柄；重复调用幂等。</summary>
    private void DisposeMenuHandles()
    {
        foreach (IDisposable handle in _viewItemHandles)
            handle.Dispose();

        _viewItemHandles.Clear();
        _viewMenuHandle?.Dispose();
        _viewMenuHandle = null;
        _pluginCenterItemHandle?.Dispose();
        _pluginCenterItemHandle = null;
        _extensionsMenuHandle?.Dispose();
        _extensionsMenuHandle = null;
    }

    /// <summary>释放当前登记的三个主题命令句柄；重复调用幂等。</summary>
    private void DisposeCommandHandles()
    {
        foreach (IDisposable handle in _themeCommandHandles)
            handle.Dispose();

        _themeCommandHandles.Clear();
        _pluginCenterCommandHandle?.Dispose();
        _pluginCenterCommandHandle = null;
    }
}
