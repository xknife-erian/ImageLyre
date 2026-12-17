using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Threading;
using Cangming.Logs;
using Cangming.PicoPlugins;
using Cangming.PicoPlugins.Avalonias.Core;
using Cangming.PicoPlugins.Core;
using Cangming.PicoPlugins.Core.Features;
using Cangming.PicoPlugins.Core.Modules;
using Cangming.PicoPlugins.Core.Support;
using ImageLyre.Contracts;
using ImageLyre.Contracts.Commands;
using ImageLyre.Contracts.Habits;
using ImageLyre.Contracts.Keyboard;
using ImageLyre.Feature.CommandPalette.Internal;
using ImageLyre.Shell.Contracts.Keybinding;
using Microsoft.Extensions.Logging;

namespace ImageLyre.Feature.CommandPalette;

/// <summary>命令面板 Feature：注册打开面板的两个 User 命令，执行时在 UI 线程打开或切换命令面板窗口。</summary>
/// <remarks>
/// 命令面板只消费命令注册表、可选键表与可选习惯契约，不依赖菜单注册表，也不在 Shell 里硬编码快捷键；
/// 两个命令的默认键由命令描述符声明，Shell 的 View 菜单项由 Shell 自己登记。
/// 本地化源只在 <see cref="OnStartAsync"/> 注册，停止时不移除，属于既有缺口。</remarks>
[Plugin(id: "lyre.feature.commandpalette", name: "命令面板")]
public sealed class CommandPaletteFeature : BasePicoFeatures, ILocalizationSource, ISupportUsingIoC
{
    private static readonly ILogger s_logger = LogHub.For(typeof(CommandPaletteFeature));

    /// <summary>打开普通模式命令面板的命令 Id。</summary>
    internal const string PaletteCommandId = "lyre.commands.palette";

    /// <summary>打开最近模式命令面板的命令 Id。</summary>
    internal const string RecentCommandId = "lyre.commands.recent";

    private static readonly IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> s_texts =
        new Dictionary<string, IReadOnlyDictionary<string, string>>(StringComparer.Ordinal)
        {
            ["zh-CN"] = new Dictionary<string, string>(StringComparer.Ordinal)
            {
                [CommandPaletteStringKeys.CommandTitle] = "命令面板",
                [CommandPaletteStringKeys.RecentCommandTitle] = "最近命令",
                [CommandPaletteStringKeys.CommandCategory] = "界面",
                [CommandPaletteStringKeys.CommandDescription] = "打开命令面板并搜索、执行命令",
                [CommandPaletteStringKeys.RecentCommandDescription] = "打开命令面板并显示最近使用的命令",
                [CommandPaletteStringKeys.WindowTitle] = "命令面板",
                [CommandPaletteStringKeys.SearchPlaceholder] = "搜索命令",
                [CommandPaletteStringKeys.SectionRecent] = "最近",
                [CommandPaletteStringKeys.SectionCommands] = "命令",
                [CommandPaletteStringKeys.NoResults] = "没有匹配的命令",
                [CommandPaletteStringKeys.NoRecent] = "没有最近使用的命令",
                [CommandPaletteStringKeys.Unavailable] = "命令面板当前不可用",
                [CommandPaletteStringKeys.OpenFailed] = "无法打开命令面板",
            },
            ["en-US"] = new Dictionary<string, string>(StringComparer.Ordinal)
            {
                [CommandPaletteStringKeys.CommandTitle] = "Command Palette",
                [CommandPaletteStringKeys.RecentCommandTitle] = "Recent Commands",
                [CommandPaletteStringKeys.CommandCategory] = "Interface",
                [CommandPaletteStringKeys.CommandDescription] = "Open the command palette to search and run commands",
                [CommandPaletteStringKeys.RecentCommandDescription] = "Open the command palette showing recently used commands",
                [CommandPaletteStringKeys.WindowTitle] = "Command Palette",
                [CommandPaletteStringKeys.SearchPlaceholder] = "Search commands",
                [CommandPaletteStringKeys.SectionRecent] = "Recent",
                [CommandPaletteStringKeys.SectionCommands] = "Commands",
                [CommandPaletteStringKeys.NoResults] = "No matching commands",
                [CommandPaletteStringKeys.NoRecent] = "No recent commands",
                [CommandPaletteStringKeys.Unavailable] = "Command palette is currently unavailable",
                [CommandPaletteStringKeys.OpenFailed] = "Unable to open the command palette",
            },
        };

    private readonly CommandPaletteFeatureContext _context;
    private readonly CommandPaletteLifetime _lifetime = new();
    private readonly Func<Window?>? _ownerProvider;
    private readonly ICommandPaletteImeState? _imeState;
    private ILocalizationService? _localization;
    private ICommandRegistry? _commands;
    private IKeybindingService? _keybindings;
    private IDisposable? _paletteCommandHandle;
    private IDisposable? _recentCommandHandle;
    private CommandPaletteRecentStore? _recentStore;
    private CommandPaletteWindow? _window;
    private bool _disposed;
    private bool _stopped;

    /// <summary>创建一个只完成上下文装配的命令面板 Feature。</summary>
    /// <remarks>构造函数不解析服务、不注册命令，也不创建窗口。</remarks>
    public CommandPaletteFeature()
        : this(null, null)
    {
    }

    /// <summary>创建命令面板 Feature，并允许测试注入拥有者来源与 IME 组合状态接缝。</summary>
    /// <param name="ownerProvider">拥有者窗口来源；为 <see langword="null"/> 时取桌面生命周期的主窗口。</param>
    /// <param name="imeState">IME 组合状态接缝；为 <see langword="null"/> 时跟踪搜索框真实客户端。</param>
    internal CommandPaletteFeature(Func<Window?>? ownerProvider, ICommandPaletteImeState? imeState = null)
    {
        _ownerProvider = ownerProvider;
        _imeState = imeState;
        _context = new CommandPaletteFeatureContext();
        UseContext(_context);
    }

    /// <summary>保存宿主 IoC 的延迟引用。</summary>
    /// <param name="iocLazy">宿主容器访问器的延迟引用，不可为 <see langword="null"/>。</param>
    /// <returns>当前 Feature，供注入链继续。</returns>
    public Task<IPicoPlugin> InjectAsync(Lazy<IIoCManager> iocLazy)
    {
        _context.SetIoC(iocLazy);
        return Task.FromResult<IPicoPlugin>(this);
    }

    /// <summary>命令面板依赖命令注册表，并可选消费键表与习惯服务。</summary>
    /// <param name="modules">依赖声明构建器。</param>
    /// <remarks>
    /// 命令注册表用于登记两个命令，启动期即求值，因此声明 <c>Require</c> 与 <c>After</c>；
    /// 键表与习惯服务缺席时分别降级为不显示手势与只保留内存最近列表，<c>After</c> 仅约束提供者存在时的启动先后。
    /// </remarks>
    protected override void DeclareDependencies(IModuleDeclarationBuilder modules)
    {
        modules.Require<ICommandRegistry>();
        modules.After<ICommandRegistry>();
        modules.Optional<IKeybindingService>();
        modules.Optional<IHabitService>();
        modules.After<IKeybindingService>();
        modules.After<IHabitService>();
    }

    /// <summary>注册文案源与两个命令；注册失败时按逆序释放已登记的命令句柄。</summary>
    /// <returns>恒为 <see langword="true"/>。</returns>
    /// <remarks>
    /// 注册顺序固定为“文案源 → <c>lyre.commands.palette</c> → <c>lyre.commands.recent</c>”：先让标题与描述键可解析，再登记命令。
    /// 任一命令注册失败时释放已取得的句柄并继续抛出；文案源没有移除接口，其残留属于已知缺口。
    /// </remarks>
    protected override Task<bool> OnStartAsync()
    {
        _localization = _context.Localization;
        _commands = _context.Commands.Value;
        _keybindings = ResolveOptional(_context.Keybindings);
        IHabitService? habits = ResolveOptional(_context.Habits);
        _recentStore = new CommandPaletteRecentStore(habits);

        try
        {
            _localization.AddSource(this);
            _paletteCommandHandle = _commands.RegisterCommand(CreatePaletteDescriptor());
            _recentCommandHandle = _commands.RegisterCommand(CreateRecentDescriptor());
            s_logger.LogInformation("命令面板 Feature 已启动，两个 User 命令已注册。");
            return Task.FromResult(true);
        }
        catch
        {
            UnregisterCommands();
            throw;
        }
    }

    /// <summary>停止时取消活动标记、在 UI 线程关闭窗口并刷盘最近记录，随后释放命令句柄。</summary>
    /// <returns>恒为 <see langword="true"/>；重复调用幂等。</returns>
    protected override async Task<bool> OnStopAsync()
    {
        if (_stopped)
            return true;

        _stopped = true;
        _lifetime.Dispose();
        if (Dispatcher.UIThread.CheckAccess())
            CloseWindowAndFlush();
        else
            await Dispatcher.UIThread.InvokeAsync(CloseWindowAndFlush);

        _recentStore?.Detach();
        UnregisterCommands();
        return true;
    }

    /// <summary>释放时切断在途续体对窗口与习惯服务的访问，并再次释放命令句柄；不触碰控件或 Dispatcher。</summary>
    protected override void OnDispose()
    {
        _disposed = true;
        _lifetime.Dispose();
        _recentStore?.Detach();
        UnregisterCommands();
        base.OnDispose();
    }

    /// <summary>按指定语言取命令面板文案。</summary>
    /// <param name="key">资源键。</param>
    /// <param name="culture">目标语言。</param>
    /// <param name="value">命中文案；未命中时为空串。</param>
    /// <returns>命中时为 <see langword="true"/>。</returns>
    public bool TryGet(string key, CultureInfo culture, out string value)
    {
        if (key is not null &&
            culture is not null &&
            s_texts.TryGetValue(culture.Name, out IReadOnlyDictionary<string, string>? texts) &&
            texts.TryGetValue(key, out string? text))
        {
            value = text;
            return true;
        }

        value = string.Empty;
        return false;
    }

    /// <summary>当前窗口，供测试观察打开与关闭语义。</summary>
    internal CommandPaletteWindow? PaletteWindow => _window;

    /// <summary>当前最近命令存储，供测试观察停止后的分离状态。</summary>
    internal CommandPaletteRecentStore? RecentStore => _recentStore;

    private Task<CommandResult> OpenPanelAsync(CommandPaletteMode mode)
    {
        return OpenPanelCoreAsync(mode);
    }

    private void OpenOnUiThread(CommandPaletteMode mode)
    {
        if (_disposed || !_lifetime.IsActive || _commands is null || _localization is null || _recentStore is null)
            throw new InvalidOperationException("命令面板当前不可用。");

        if (_window is { } existing)
        {
            if (existing.IsVisible)
            {
                existing.SwitchMode(mode);
                existing.Activate();
                return;
            }

            _window = null;
        }

        Window? owner = ResolveOwner();
        CommandPaletteWindow window = CreateWindow(mode, owner);
        _window = window;
        window.Closed += OnWindowClosed;

        try
        {
            if (owner is null)
                window.Show();
            else
                window.Show(owner);
        }
        catch
        {
            _window = null;
            window.Closed -= OnWindowClosed;
            try
            {
                window.Close();
            }
            catch (Exception ex)
            {
                s_logger.LogWarning(ex, "清理打开失败的命令面板窗口时出错。");
            }

            throw;
        }
    }

    private CommandPaletteWindow CreateWindow(CommandPaletteMode mode, Window? owner)
    {
        return new CommandPaletteWindow(
            _commands!,
            _localization!,
            _keybindings,
            _recentStore!,
            _lifetime,
            owner,
            _imeState,
            mode);
    }

    private Window? ResolveOwner()
    {
        if (_ownerProvider is not null)
            return _ownerProvider();

        return (Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)
            ?.MainWindow;
    }

    private CommandDescriptor CreatePaletteDescriptor()
    {
        return new CommandDescriptor
        {
            CommandId = PaletteCommandId,
            DisplayName = "Command Palette",
            TitleKey = CommandPaletteStringKeys.CommandTitle,
            Surfaces = CommandSurface.User,
            Category = "Interface",
            CategoryKey = CommandPaletteStringKeys.CommandCategory,
            Description = "Open the command palette to search and run commands",
            DescriptionKey = CommandPaletteStringKeys.CommandDescription,
            Keywords = ["command palette", "命令面板", "palette", "搜索命令", "search commands"],
            DefaultShortcut = new KeyCombination(KeyCode.K, ModifierKeys.Control),
            ExecuteAsync = (_, _) => OpenPanelAsync(CommandPaletteMode.Palette),
        };
    }

    private CommandDescriptor CreateRecentDescriptor()
    {
        return new CommandDescriptor
        {
            CommandId = RecentCommandId,
            DisplayName = "Recent Commands",
            TitleKey = CommandPaletteStringKeys.RecentCommandTitle,
            Surfaces = CommandSurface.User,
            Category = "Interface",
            CategoryKey = CommandPaletteStringKeys.CommandCategory,
            Description = "Open the command palette showing recently used commands",
            DescriptionKey = CommandPaletteStringKeys.RecentCommandDescription,
            Keywords = ["recent commands", "最近命令", "recent", "最近使用的命令"],
            DefaultShortcut = new KeyCombination(KeyCode.D9, ModifierKeys.Control),
            ExecuteAsync = (_, _) => OpenPanelAsync(CommandPaletteMode.Recent),
        };
    }

    private void UnregisterCommands()
    {
        _paletteCommandHandle?.Dispose();
        _paletteCommandHandle = null;
        _recentCommandHandle?.Dispose();
        _recentCommandHandle = null;
    }

    private async Task<CommandResult> OpenPanelCoreAsync(CommandPaletteMode mode)
    {
        if (_disposed || !_lifetime.IsActive || _commands is null || _localization is null || _recentStore is null)
            return CommandResult.Failed(ResolveText(CommandPaletteStringKeys.Unavailable));

        try
        {
            if (Dispatcher.UIThread.CheckAccess())
                OpenOnUiThread(mode);
            else
                await Dispatcher.UIThread.InvokeAsync(() => OpenOnUiThread(mode));

            return CommandResult.Success();
        }
        catch (Exception ex)
        {
            s_logger.LogError(ex, "打开命令面板失败。");
            return CommandResult.Failed(ResolveText(CommandPaletteStringKeys.OpenFailed));
        }
    }

    private void CloseWindowAndFlush()
    {
        CommandPaletteWindow? window = _window;
        _window = null;
        if (window is not null)
        {
            try
            {
                window.Close();
            }
            catch (Exception ex)
            {
                s_logger.LogWarning(ex, "关闭命令面板窗口失败。");
            }
        }

        _recentStore?.Flush();
    }

    private void OnWindowClosed(object? sender, EventArgs e)
    {
        if (sender is CommandPaletteWindow window)
        {
            window.Closed -= OnWindowClosed;
            if (ReferenceEquals(window, _window))
                _window = null;
        }
    }

    private string ResolveText(string key)
    {
        if (_localization is not null
            && _localization.TryGet(key, out string text)
            && !string.IsNullOrWhiteSpace(text))
        {
            return text;
        }

        return key == CommandPaletteStringKeys.Unavailable
            ? "命令面板当前不可用"
            : "无法打开命令面板";
    }

    private static T? ResolveOptional<T>(Lazy<T>? lazy) where T : class
    {
        if (lazy is null)
            return null;

        try
        {
            return lazy.Value;
        }
        catch (Exception ex)
        {
            s_logger.LogWarning(ex, "命令面板可选依赖 {Contract} 求值失败，按缺席处理。", typeof(T).Name);
            return null;
        }
    }
}
