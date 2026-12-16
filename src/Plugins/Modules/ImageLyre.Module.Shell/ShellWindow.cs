using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Avalonia.Media;
using Avalonia.Threading;
using AtomUI.Theme.Resources;
using Cangming.Logs;
using Cangming.PicoPlugins.Avalonias.Slots;
using Cangming.PicoPlugins.Core.Features;
using ImageLyre.Contracts;
using ImageLyre.Contracts.Commands;
using ImageLyre.Contracts.Habits;
using ImageLyre.Module.Shell.Internal;
using ImageLyre.Shell.Contracts;
using ImageLyre.Shell.Contracts.Keybinding;
using ImageLyre.Shell.Contracts.Menus;
using Microsoft.Extensions.Logging;
using AtomMenu = AtomUI.Desktop.Controls.Menu;
using AtomMenuItem = AtomUI.Desktop.Controls.MenuItem;
using AtomTextBlock = AtomUI.Desktop.Controls.TextBlock;
using AtomUIWindow = AtomUI.Desktop.Controls.Window;

namespace ImageLyre.Module.Shell;

/// <summary>M1 的壳窗口：菜单栏、工具栏容器、视口容器、辅助面板容器与带状态栏槽位的底栏。</summary>
/// <remarks>
/// <para>
/// 窗口由 <see cref="ShellModule.Module"/> 在 Avalonia 就绪后构造，构造期先贡献四个一级槽位，再创建四个共享同一
/// <see cref="ISlotManager"/> 的 <c>SlotPanel</c>；因此“取到壳体”等价于“槽位已贡献”，宿主随后才能附着 Feature。
/// </para>
/// <para>
/// 布局只是骨架：视口与辅助面板没有内容时分别显示“无图像”与“尚无测量”空态，工具栏默认为空；
/// 菜单栏保留壳自有的「文件」顶层（语言切换与置灰占位项保持直接构造）并追加菜单注册表贡献的顶层菜单，后者只保存
/// <c>CommandId</c>：标题、启用状态、手势与点击分别由本地化服务、命令注册表、键表服务与命令注册表解析。
/// </para>
/// <para>
/// 文案：壳自有文本先经 <see cref="ILocalizationService.TryGet"/> 或 <see cref="ILocalizationService.Get"/> 取 <c>lyre.shell.*</c> 资源键；
/// 菜单项标题先取自身 <c>TitleKey</c>，缺失时经 <c>CommandDisplayText</c> 回退命令标题，仍缺失则隐藏并记录诊断；顶层菜单标题缺失也隐藏，不展示裸键。
/// 语言项只调用 <see cref="ILocalizationService.SetLanguageAsync"/>，菜单、命令可用性、键表与语言变化经单待处理刷新标志合并到一次
/// <see cref="Dispatcher.UIThread.Post(Action)"/>，顶层菜单打开期间的重建延后到关闭之后。
/// </para>
/// <para>
/// 生命周期：窗口由壳插件的停止路径在 UI 线程调用 <see cref="Dispose"/>，停止菜单刷新调度器并退订本地化、菜单、命令与键表事件，
/// 释放四个 <c>SlotPanel</c> 的槽位引用；<see cref="Dispose"/> 不调用窗口的 <c>Close</c>，也不关闭宿主主窗体，
/// M1 不提供运行期摘除附着物，控件树随窗口销毁由 Avalonia 统一回收。
/// </para>
/// <para>
/// 窗口几何：构造时经可选的 <see cref="IHabitService"/> 读取 <c>window.main</c> 分组的四个值，合法时恢复
/// <c>Width</c>/<c>Height</c>/<c>Left</c>/<c>Top</c> 并改为手动定位，非法、过小、离屏或服务缺席时保持 1280×800 居中；
/// 关闭时只记录 Normal 状态的几何并刷一次盘，最大化、最小化与全屏跳过。
/// </para>
/// <para>
/// 基类必须是 <c>AtomUI.Desktop.Controls.Window</c>，不能改回 <c>Avalonia.Controls.Window</c>：
/// Avalonia 原生 Window 在 AtomUI 主题下没有 OverlayLayer，打开「文件」子菜单或任何 Popup 时会抛
/// <c>InvalidOperationException: Unable to create IPopupImpl and no overlay layer is found for the target control</c>。
/// 换 UI 路线或窗口基类前，先确认新基类提供 OverlayLayer。
/// </para>
/// </remarks>
public sealed class ShellWindow : AtomUIWindow, IWorkbenchShell
{
    private static readonly ILogger s_logger = LogHub.For(typeof(ShellWindow));

    private readonly ILocalizationService _localization;
    private readonly ISlotManager _slotManager;
    private readonly IMenuRegistry _menuRegistry;
    private readonly ICommandRegistry _commands;
    private readonly IKeybindingService? _keybindings;
    private readonly Lazy<IHabitService>? _habits;
    private readonly ShellKeyboardShortcutHandler? _shortcuts;
    private readonly ShellMenuRefreshScheduler _menuRefresh;
    private readonly List<AtomMenuItem> _contributedMenus = [];
    private IDisposable? _commandSubscription;
    private IDisposable? _keybindingSubscription;
    private readonly ToolbarSlotPanel _toolbarPanel;
    private readonly ViewportSlotPanel _viewportPanel;
    private readonly DockPaneSlotPanel _panel;
    private AtomMenu _menu = null!;
    private SlotPanel _statusBarPanel = null!;

    private AtomMenuItem _fileMenu = null!;
    private AtomMenuItem _languageZhItem = null!;
    private AtomMenuItem _languageEnItem = null!;
    private AtomMenuItem _placeholderItem = null!;
    private (string Key, AtomTextBlock Block)[] _statusSegments = [];
    private AtomTextBlock _readyText = null!;
    private bool _firstFrameLogged;
    private bool _disposed;

    /// <summary>当前窗口是否已挂接快捷键键盘事件处理器。</summary>
    internal bool HasKeyboardShortcutHandler => _shortcuts is not null && !_disposed;

    /// <summary>按已注入的上下文构造壳窗口并贡献四个一级槽位。</summary>
    /// <param name="context">壳插件上下文，必须已完成槽位管理器与 IoC 注入。</param>
    /// <exception cref="ArgumentNullException"><paramref name="context"/> 为 <see langword="null"/>。</exception>
    /// <exception cref="InvalidOperationException">槽位管理器或本地化服务尚未注入。</exception>
    /// <remarks>
    /// 构造必须在 UI 线程执行，因为 <c>SlotPanel</c> 会创建控件并订阅槽位事件；
    /// 四个 <c>SlotPanel</c> 共用 <paramref name="context"/> 里的同一个 <see cref="ISlotManager"/> 实例，不各自创建。
    /// </remarks>
    internal ShellWindow(ShellModuleContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (!Dispatcher.UIThread.CheckAccess())
            throw new InvalidOperationException(
                "壳窗口只能在 Avalonia UI 线程上构造；请在宿主 BuildShell 的 UI 线程取壳。");

        _slotManager = context.SlotManager;
        _localization = context.Localization;
        _menuRegistry = context.Menus;
        _commands = context.Commands.Value;
        _keybindings = context.Keybindings?.Value;
        _menuRefresh = new ShellMenuRefreshScheduler(
            RefreshMenuOnUiThread,
            action => Dispatcher.UIThread.Post(action),
            IsAnyTopMenuOpen);
        ContributeSlots(context.Registry);

        Title = _localization.Get(ShellStringKeys.WindowTitle);
        Width = 1280;
        Height = 800;
        MinWidth = 960;
        MinHeight = 600;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;

        _habits = context.Habits;
        ApplyRestoredGeometry();

        Lazy<IKeyboardShortcutDispatcher>? shortcuts = context.ShortcutDispatcher;
        if (shortcuts is not null)
        {
            // IME 组合状态在 Avalonia/AtomUI 当前没有稳定查询接口；保留 isImeComposing 接缝并默认 false，
            // 真实 IME 支持见 README 平台限制。
            _shortcuts = new ShellKeyboardShortcutHandler(
                shortcuts.Value,
                () => IsActive,
                GetFocusedElement,
                isImeComposing: null,
                s_logger);
            KeyDown += OnKeyDown;
        }

        _toolbarPanel = CreateToolbarPanel(_slotManager);
        _viewportPanel = new ViewportSlotPanel(_slotManager, _localization);
        _panel = new DockPaneSlotPanel(_slotManager, _localization);

        BindWindowBackgrounds();
        BuildMenu();
        Content = BuildLayout();
        Opened += OnFirstFrameOpened;
        Closing += OnWindowClosing;
        _localization.LanguageChanged += OnLanguageChanged;
        _menuRegistry.Changed += OnMenuRegistryChanged;
        _commandSubscription = _commands.AvailableCommandsChanged.Subscribe(
            new ShellMenuRefreshObserver<CommandRegistryChange>(_menuRefresh.Request));
        if (_keybindings is not null)
        {
            _keybindingSubscription = _keybindings.KeybindingsChanged.Subscribe(
                new ShellMenuRefreshObserver<KeybindingChange>(_menuRefresh.Request));
        }
    }

    /// <summary>判断是否有顶层菜单处于打开状态；只能在 UI 线程调用。</summary>
    private bool IsAnyTopMenuOpen()
    {
        if (_fileMenu is { IsSubMenuOpen: true })
            return true;

        foreach (AtomMenuItem menu in _contributedMenus)
        {
            if (menu.IsSubMenuOpen)
                return true;
        }

        return false;
    }

    /// <summary>顶层菜单关闭后恢复被延后的菜单刷新请求。</summary>
    private void OnTopMenuPropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property != Avalonia.Controls.MenuItem.IsSubMenuOpenProperty
            || sender is not AtomMenuItem menu
            || menu.IsSubMenuOpen)
        {
            return;
        }

        _menuRefresh.ResumeIfPending();
    }

    /// <summary>在 UI 线程刷新壳文案与菜单，并隔离刷新异常。</summary>
    private void RefreshMenuOnUiThread()
    {
        if (_disposed)
            return;

        try
        {
            RefreshChromeTexts();
            RebuildMenu();
        }
        catch (Exception ex)
        {
            s_logger.LogError(ex, "刷新壳菜单失败。");
        }
    }

    /// <summary>读取当前焦点元素；窗口尚未挂到平台或焦点管理器缺席时为 <see langword="null"/>。</summary>
    private IInputElement? GetFocusedElement() => FocusManager?.GetFocusedElement();

    /// <summary>把未处理的按键交给快捷键处理器，解析为已处理时立即标记事件已处理。</summary>
    /// <param name="sender">事件源，本方法不使用。</param>
    /// <param name="e">键盘事件参数。</param>
    /// <remarks>
    /// 焦点控件先处理：<see cref="KeyEventArgs.Handled"/> 已为 <see langword="true"/> 时不再调用分发器；
    /// 否则由 <see cref="ShellKeyboardShortcutHandler"/> 同步解析并异步启动执行，本方法不等待命令完成，也不硬编码任何快捷键。
    /// </remarks>
    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Handled || _shortcuts is null || _disposed)
            return;

        _shortcuts.TryHandle(e.Key, e.KeyModifiers, () => e.Handled = true);
    }

    /// <summary>有合法习惯记录时按记录恢复几何并改为手动定位；否则保留 1280×800 居中。</summary>
    /// <remarks>
    /// 只在构造期读一次习惯；记录缺失、非法、过小或与主屏工作区相交不足时都不改默认几何。
    /// <c>RenderScaling</c> 在窗口挂到平台之前可能取不到真实值，取不到时按 1 处理，与几何类的归一化一致。
    /// </remarks>
    private void ApplyRestoredGeometry()
    {
        if (_habits is null)
            return;

        double scaling = GetRenderScaling();
        IHabitService habits = _habits.Value;

        if (WindowGeometry.TryRestore(habits, TryGetWorkingArea(), scaling, out WindowGeometry? geometry)
            && geometry is { } restored)
        {
            Width = restored.Width;
            Height = restored.Height;
            Position = restored.ToPixelPosition(scaling);
            WindowStartupLocation = WindowStartupLocation.Manual;
        }
    }

    /// <summary>关闭时记录 Normal 状态的窗口几何并刷盘。</summary>
    /// <param name="sender">窗口，本方法不使用。</param>
    /// <param name="e">关闭事件参数，本方法不使用。</param>
    /// <remarks>
    /// 习惯服务缺席时跳过；最大化、最小化与全屏时 <see cref="WindowGeometry.Capture"/> 返回 <see langword="null"/>，
    /// 不把全屏尺寸写回。这是唯一写盘的地方，窗口拖动与缩放期间不写盘。
    /// </remarks>
    private void OnWindowClosing(object? sender, WindowClosingEventArgs e)
    {
        if (_habits is null)
            return;

        IHabitService habits = _habits.Value;
        WindowGeometry? geometry = WindowGeometry.Capture(
            WindowState, Width, Height, Position, GetRenderScaling());

        if (geometry is null)
            return;

        geometry.Save(habits);
        habits.Flush();
    }

    /// <summary>读取当前渲染缩放；取不到或值非法时按 1 处理。</summary>
    private double GetRenderScaling()
    {
        try
        {
            double scaling = RenderScaling;

            return double.IsFinite(scaling) && scaling > 0 ? scaling : 1.0;
        }
        catch (Exception ex)
        {
            s_logger.LogDebug(ex, "读取渲染缩放失败，窗口几何按 1 倍缩放处理。");

            return 1.0;
        }
    }

    /// <summary>读取主屏工作区的像素矩形；取不到时为 <see langword="null"/>，几何校验退化为尺寸校验。</summary>
    private PixelRect? TryGetWorkingArea()
    {
        try
        {
            return Screens.Primary is { } primary ? primary.WorkingArea : null;
        }
        catch (Exception ex)
        {
            s_logger.LogDebug(ex, "读取主屏工作区失败，窗口几何只做尺寸校验。");

            return null;
        }
    }

    /// <summary>首个可见帧之后写一次 <c>first.frame</c> 时间戳，退出每帧路径。</summary>
    /// <param name="sender">窗口，本方法不使用。</param>
    /// <param name="e">事件参数，本方法不使用。</param>
    /// <remarks>
    /// <see cref="TopLevel.Opened"/> 在窗口显示时触发；把写日志排到 <see cref="DispatcherPriority.Background"/>，
    /// 让首帧的布局与合成先完成。只由 <c>_firstFrameLogged</c> 放行一次，不订阅渲染循环。
    /// </remarks>
    private void OnFirstFrameOpened(object? sender, EventArgs e)
    {
        if (_firstFrameLogged)
            return;

        _firstFrameLogged = true;
        Dispatcher.UIThread.Post(WriteFirstFrameLog, DispatcherPriority.Background);
    }

    private static void WriteFirstFrameLog()
    {
        string timestamp = DateTimeOffset.UtcNow.ToString(
            "yyyy-MM-dd'T'HH:mm:ss.fffffff'Z'", CultureInfo.InvariantCulture);
        try
        {
            Console.Error.WriteLine($"first.frame={timestamp}");
        }
        catch (IOException)
        {
            // stderr 不可用不影响首帧显示。
        }
        catch (ObjectDisposedException)
        {
            // 输出流已关闭，同上。
        }
    }

    /// <summary>把窗口、标题栏与内容框的底绑到 <c>ColorBgLayout</c>，随明暗自动更新。</summary>
    /// <remarks>
    /// AtomUI 的 Window 模板默认用 <c>ColorBgContainer</c> 铺满内容区，壳要在标题栏、菜单栏与状态栏露出
    /// <c>surface.window</c>，因此显式绑这三个背景；右侧面板再单独用 <c>ColorBgContainer</c> 盖回面板底。
    /// 用动态资源而不是读一次颜色，主题切换时由资源系统刷新，不在 C# 里写亮暗两套分支。
    /// </remarks>
    private void BindWindowBackgrounds()
    {
        this.Bind(AtomUIWindow.ContentFrameBackgroundProperty,
            new DynamicResourceExtension(SharedTokenKind.ColorBgLayout));
        this.Bind(AtomUIWindow.TitleBarFrameBackgroundProperty,
            new DynamicResourceExtension(SharedTokenKind.ColorBgLayout));
        this.Bind(TemplatedControl.BackgroundProperty,
            new DynamicResourceExtension(SharedTokenKind.ColorBgLayout));
    }

    /// <summary>停止菜单刷新并退订本地化、菜单、命令与键表事件，释放对槽位管理器与服务引用的持有。</summary>
    /// <remarks>
    /// 控件树在窗口关闭时由 Avalonia 回收，本方法停止刷新调度器并释放命令与键表订阅；重复调用被 <c>_disposed</c> 挡住，
    /// 因此不会重复退订，也不会在释放后继续访问控件或事件；首次调用必须发生在 Avalonia UI 线程，
    /// 由壳插件的停止路径通过 <c>Dispatcher.UIThread.InvokeAsync</c> 切回，其他线程调用时明确抛出。
    /// </remarks>
    /// <exception cref="InvalidOperationException">在非 UI 线程上首次调用。</exception>
    public void Dispose()
    {
        if (_disposed)
            return;

        if (!Dispatcher.UIThread.CheckAccess())
            throw new InvalidOperationException(
                "ShellWindow.Dispose 只能在 Avalonia UI 线程上调用；壳插件停止路径负责切回 UI 线程。");

        _disposed = true;
        _menuRefresh.Stop();
        _commandSubscription?.Dispose();
        _commandSubscription = null;
        _keybindingSubscription?.Dispose();
        _keybindingSubscription = null;
        if (_shortcuts is not null)
        {
            KeyDown -= OnKeyDown;
            _shortcuts.Stop();
        }

        _localization.LanguageChanged -= OnLanguageChanged;
        _menuRegistry.Changed -= OnMenuRegistryChanged;
        DetachContributedMenuHandlers();
        _fileMenu.PropertyChanged -= OnTopMenuPropertyChanged;
        _toolbarPanel.SlotManager = null;
        _viewportPanel.SlotManager = null;
        _panel.SlotManager = null;
        _statusBarPanel.SlotManager = null;
    }

    /// <summary>语言切换后请求合并的 UI 线程菜单与文案刷新，不重建窗口。</summary>
    private void OnLanguageChanged(object? sender, EventArgs e) => _menuRefresh.Request();

    /// <summary>按当前语言逐项改写已有控件的文本，不创建或替换任何控件。</summary>
    /// <remarks>
    /// 「文件」菜单的顶层与语言项、占位项、状态栏五段与就绪消息、视口/面板空态都只改 <c>Text</c>/<c>Header</c>；
    /// 当前语言项通过 <see cref="AtomMenuItem.IsEnabled"/> 置灰，真实视口内容与页签标题属于 Feature，不在这里改写。
    /// </remarks>
    private void RefreshChromeTexts()
    {
        if (_disposed)
            return;

        Title = _localization.Get(ShellStringKeys.WindowTitle);
        _fileMenu.Header = _localization.Get(ShellStringKeys.MenuFile);
        _languageZhItem.Header = _localization.Get(ShellStringKeys.MenuLanguageZh);
        _languageEnItem.Header = _localization.Get(ShellStringKeys.MenuLanguageEn);
        _placeholderItem.Header = _localization.Get(ShellStringKeys.MenuPlaceholderItem);
        RefreshLanguageMenuState();

        foreach ((string key, AtomTextBlock block) in _statusSegments)
            block.Text = FormatStatus(key);

        _readyText.Text = _localization.Get(ShellStringKeys.StatusReady);
        _viewportPanel.RefreshTexts();
        _panel.RefreshTexts();
    }

    /// <summary>把当前语言对应的菜单项置灰，另一项保持可点击。</summary>
    /// <remarks>
    /// AtomUI 的 <c>MenuItem</c> 支持 <see cref="Control.IsEnabled"/>，这里用它表达“当前语言”而不引入新控件；
    /// 当前语言不是中英任意一项时两项都保持可用。
    /// </remarks>
    private void RefreshLanguageMenuState()
    {
        string current = _localization.Current.Name;
        _languageZhItem.IsEnabled = !string.Equals(current, "zh-CN", StringComparison.Ordinal);
        _languageEnItem.IsEnabled = !string.Equals(current, "en-US", StringComparison.Ordinal);
    }

    /// <summary>贡献工具栏、视口、辅助面板与状态栏四个一级槽位。</summary>
    /// <param name="registry">槽位管理器提供的注册面。</param>
    /// <remarks>
    /// 四个槽位只在窗口构造期各贡献一次；<see cref="ShellModule.Module"/> 用 <see cref="Lazy{T}"/> 缓存窗口，
    /// 重复取壳不会重复执行这里，因此不会触发 <c>SlotManager</c> 的重名异常。
    /// </remarks>
    private static void ContributeSlots(IAttachmentRegistry registry)
    {
        registry.ContributeSlot(ShellSlots.Toolbar, "工具栏");
        registry.ContributeSlot(ShellSlots.Viewport, "图像视口");
        registry.ContributeSlot(ShellSlots.Panel, "辅助面板");
        registry.ContributeSlot(ShellSlots.StatusBar, "状态栏");
    }

    /// <summary>创建绑定工具栏槽位的图标按钮面板。</summary>
    /// <param name="slotManager">与另外三个面板共享的槽位管理器。</param>
    /// <returns>只显示图标、标题进 ToolTip 的工具栏面板。</returns>
    private static ToolbarSlotPanel CreateToolbarPanel(ISlotManager slotManager) =>
        new(slotManager);

    /// <summary>创建状态栏中段的插件读数槽位。</summary>
    /// <param name="slotManager">与另外三个面板共享的槽位管理器。</param>
    /// <returns>横向排列的状态栏槽位面板。</returns>
    /// <remarks>
    /// 状态栏槽位承载插件贡献的读数片段；M1 没有读数插件，槽位保持为空，左右两侧仍由壳的占位与临时消息构成。
    /// </remarks>
    private static SlotPanel CreateStatusBarPanel(ISlotManager slotManager) => new()
    {
        SlotName = ShellSlots.StatusBar,
        SlotManager = slotManager,
        Orientation = Orientation.Horizontal,
        VerticalAlignment = VerticalAlignment.Center,
        Margin = new Thickness(12, 0),
    };

    /// <summary>拼装窗口的 Dock 布局：菜单与工具栏在上、状态栏在下、视口与辅助面板填满中间。</summary>
    /// <returns>窗口根控件。</returns>
    /// <remarks>
    /// 辅助面板固定占 320 像素宽，布局变更只改这里；M1 不提供可拖拽分隔条，也不提供面板收起。
    /// </remarks>
    private Control BuildLayout()
    {
        AtomMenu menu = _menu;

        var toolbar = new Border
        {
            Child = _toolbarPanel,
            Padding = new Thickness(8, 4),
            BorderThickness = new Thickness(0, 0, 0, 1),
        };
        // 同级分隔用 line.divider；面板与视口之间是跨级边界，用 line.border。
        toolbar.Bind(Border.BorderBrushProperty,
            new DynamicResourceExtension(SharedTokenKind.ColorBorderSecondary));

        var viewport = new Border
        {
            Child = _viewportPanel,
        };

        var panel = new Border
        {
            Child = _panel,
            MinWidth = 320,
            BorderThickness = new Thickness(1, 0, 0, 0),
        };
        panel.Bind(Border.BorderBrushProperty,
            new DynamicResourceExtension(SharedTokenKind.ColorBorder));
        panel.Bind(Border.BackgroundProperty,
            new DynamicResourceExtension(SharedTokenKind.ColorBgContainer));

        Grid.SetColumn(panel, 1);

        var body = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,320"),
        };

        body.Children.Add(viewport);
        body.Children.Add(panel);

        Border status = BuildStatusBar();

        var root = new DockPanel();
        DockPanel.SetDock(menu, Dock.Top);
        root.Children.Add(menu);
        DockPanel.SetDock(toolbar, Dock.Top);
        root.Children.Add(toolbar);
        DockPanel.SetDock(status, Dock.Bottom);
        root.Children.Add(status);
        root.Children.Add(body);

        return root;
    }

    /// <summary>构造菜单栏：「文件」由壳提供，其余顶层菜单与菜单项来自 <see cref="IMenuRegistry"/>。</summary>
    /// <remarks>
    /// 「文件」里的语言切换是壳自有的非插件功能；插件贡献的菜单与菜单项由注册表提供，壳按 <c>Order</c> 排序后经
    /// <see cref="ShellMenuProjector"/> 按命令注册表、键表与本地化服务解析标题、可用性与手势，再过滤不可见项，不硬编码任何插件的 Id。
    /// </remarks>
    private void BuildMenu()
    {
        _menu = new AtomMenu();
        // 菜单栏属于 surface.window；菜单模板默认也可能铺面板色，显式绑回窗口底。
        _menu.Bind(TemplatedControl.BackgroundProperty,
            new DynamicResourceExtension(SharedTokenKind.ColorBgLayout));

        // ponytail: 语言菜单项是壳自有的最小实现；更多语言或正式语言菜单归后续任务。
        _fileMenu = new AtomMenuItem
        {
            Header = _localization.Get(ShellStringKeys.MenuFile),
        };

        _languageZhItem = new AtomMenuItem
        {
            Header = _localization.Get(ShellStringKeys.MenuLanguageZh),
        };
        _languageZhItem.Click += async (_, _) => await _localization.SetLanguageAsync("zh-CN");

        _languageEnItem = new AtomMenuItem
        {
            Header = _localization.Get(ShellStringKeys.MenuLanguageEn),
        };
        _languageEnItem.Click += async (_, _) => await _localization.SetLanguageAsync("en-US");

        _placeholderItem = new AtomMenuItem
        {
            Header = _localization.Get(ShellStringKeys.MenuPlaceholderItem),
            IsEnabled = false,
        };

        _fileMenu.Items.Add(_languageZhItem);
        _fileMenu.Items.Add(_languageEnItem);
        _fileMenu.Items.Add(_placeholderItem);
        _fileMenu.PropertyChanged += OnTopMenuPropertyChanged;
        RefreshLanguageMenuState();

        RebuildMenu();
    }

    /// <summary>按当前注册表与语言重建整棵菜单树；不重建窗口或其它控件。</summary>
    /// <remarks>
    /// 菜单是壳的 chrome，重建只替换 <see cref="AtomMenu"/> 的子项；插件面板、工具条与视口不受影响。
    /// </remarks>
    private void RebuildMenu()
    {
        if (_disposed)
            return;

        DetachContributedMenuHandlers();
        _menu.Items.Clear();
        _menu.Items.Add(_fileMenu);
        AppendContributedMenus();
    }

    /// <summary>把注册表中的顶层菜单与菜单项追加到菜单栏。</summary>
    private void AppendContributedMenus()
    {
        IReadOnlyList<ShellMenuModel> menus = ShellMenuProjector.Project(
            _menuRegistry,
            _commands,
            _keybindings,
            _localization,
            s_logger);

        foreach (ShellMenuModel model in menus)
        {
            var menu = new AtomMenuItem
            {
                Header = model.Title,
                IsEnabled = model.IsEnabled,
            };

            foreach (ShellMenuItemModel item in model.Items)
                menu.Items.Add(CreateMenuItem(item));

            menu.PropertyChanged += OnTopMenuPropertyChanged;
            _contributedMenus.Add(menu);
            _menu.Items.Add(menu);
        }
    }

    /// <summary>移除旧贡献顶层菜单的属性变化订阅。</summary>
    private void DetachContributedMenuHandlers()
    {
        foreach (AtomMenuItem menu in _contributedMenus)
            menu.PropertyChanged -= OnTopMenuPropertyChanged;

        _contributedMenus.Clear();
    }

    /// <summary>按已解析模型创建一个菜单项；可执行项点击时只调用命令注册表。</summary>
    /// <param name="item">已解析的菜单项模型。</param>
    /// <returns>可加入顶层菜单的 AtomUI 菜单项。</returns>
    private AtomMenuItem CreateMenuItem(ShellMenuItemModel item)
    {
        var menuItem = new AtomMenuItem
        {
            Header = BuildMenuHeader(item.Title, item.Gesture),
            IsEnabled = item.IsEnabled,
        };

        if (item.IsEnabled)
        {
            menuItem.Click += async (_, _) =>
                await ShellMenuCommandInvoker.ExecuteAsync(_commands, item.CommandId, s_logger);
        }

        return menuItem;
    }

    /// <summary>菜单项标题；有手势文本时在标题右侧以弱化文本显示。</summary>
    private static object BuildMenuHeader(string title, string? gesture)
    {
        if (string.IsNullOrWhiteSpace(gesture))
            return title;

        var panel = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 16,
        };
        panel.Children.Add(new AtomTextBlock { Text = title });
        panel.Children.Add(new AtomTextBlock
        {
            Text = gesture,
            Opacity = 0.55,
        });
        return panel;
    }

    /// <summary>菜单注册表变化后请求合并刷新。</summary>
    private void OnMenuRegistryChanged(object? sender, EventArgs e) => _menuRefresh.Request();

    /// <summary>构造状态栏：左侧五段规格占位、中间插件读数槽位、右侧临时消息区。</summary>
    /// <returns>状态栏控件。</returns>
    /// <remarks>
    /// 五段依次是坐标、像素值、位深、缩放与校准单位；M1 没有真实读数插件，因此标签后只接占位值。
    /// 中段绑定 <see cref="ShellSlots.StatusBar"/>，供插件贡献读数片段；左右两侧是壳的固定内容。
    /// </remarks>
    private Border BuildStatusBar()
    {
        // ponytail: 五段占位是交互规格 §2 要求的 M1 占位；真实读数由独立插件贡献到 statusbar 槽位，
        // 第一批读数插件接入后撤掉壳的占位。
        var segments = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 18,
        };

        _statusSegments =
        [
            CreateStatusSegment(ShellStringKeys.StatusCoordinate),
            CreateStatusSegment(ShellStringKeys.StatusPixel),
            CreateStatusSegment(ShellStringKeys.StatusDepth),
            CreateStatusSegment(ShellStringKeys.StatusZoom),
            CreateStatusSegment(ShellStringKeys.StatusCalibration),
        ];

        foreach (var (_, block) in _statusSegments)
            segments.Children.Add(block);

        _statusBarPanel = CreateStatusBarPanel(_slotManager);

        _readyText = new AtomTextBlock
        {
            Text = _localization.Get(ShellStringKeys.StatusReady),
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center,
        };
        _readyText.Bind(AtomTextBlock.ForegroundProperty,
            new DynamicResourceExtension(SharedTokenKind.ColorTextSecondary));

        var grid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"),
        };

        grid.Children.Add(segments);
        Grid.SetColumn(_statusBarPanel, 1);
        grid.Children.Add(_statusBarPanel);
        Grid.SetColumn(_readyText, 2);
        grid.Children.Add(_readyText);

        var status = new Border
        {
            Child = grid,
            Padding = new Thickness(12, 4),
            BorderThickness = new Thickness(0, 1, 0, 0),
        };
        status.Bind(Border.BorderBrushProperty,
            new DynamicResourceExtension(SharedTokenKind.ColorBorderSecondary));
        return status;
    }

    /// <summary>创建一个状态栏段的文本控件。</summary>
    /// <param name="labelKey">标签资源键。</param>
    /// <returns>键与该文本控件的配对，供语言切换时原地改 <c>Text</c>。</returns>
    private (string Key, AtomTextBlock Block) CreateStatusSegment(string labelKey)
    {
        var block = new AtomTextBlock
        {
            Text = FormatStatus(labelKey),
            VerticalAlignment = VerticalAlignment.Center,
        };
        // 状态栏文字按设计用 T2，不再用透明度模拟弱化，避免与 token 色层错位。
        block.Bind(AtomTextBlock.ForegroundProperty,
            new DynamicResourceExtension(SharedTokenKind.ColorTextSecondary));
        return (labelKey, block);
    }

    /// <summary>把状态栏标签与占位值拼成显示文本。</summary>
    /// <param name="labelKey">标签资源键。</param>
    /// <returns>形如 <c>坐标 --</c> 的占位文本。</returns>
    private string FormatStatus(string labelKey) => $"{_localization.Get(labelKey)} --";
}
