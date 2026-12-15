using System.Globalization;
using Avalonia.Threading;
using Cangming.Logs;
using Cangming.PicoPlugins;
using Cangming.PicoPlugins.Avalonias.Core;
using Cangming.PicoPlugins.Core;
using Cangming.PicoPlugins.Core.Features;
using Cangming.PicoPlugins.Core.Modules;
using Cangming.PicoPlugins.Core.Support;
using Cangming.Toolkit.Ordering;
using ImageLyre.Contracts;
using ImageLyre.Contracts.Diagnostics;
using ImageLyre.Contracts.Governance;
using ImageLyre.Contracts.Platform;
using ImageLyre.Feature.Plugins.Internal;
using ImageLyre.Governance;
using ImageLyre.Shell.Attachments;
using ImageLyre.Shell.Contracts;
using ImageLyre.Shell.Contracts.Menus;
using Microsoft.Extensions.Logging;

namespace ImageLyre.Feature.Plugins;

/// <summary>G2 的插件治理面板：三页签快照、刷新入口与受限提示。</summary>
/// <remarks>
/// 平台能力与性能监控都是可选消费：治理面板必须在能力缺失时仍能显示受限状态，不能依赖它正在报告的能力；
/// After 只表达「提供者存在时先启动」。插件清单、依赖树与诊断都来自宿主共享的只读 <see cref="IPluginGovernance"/>。
/// 本 Feature 不执行任何写操作，也不引用任何 Module。
/// </remarks>
[Plugin(id: "lyre.feature.plugins", name: "插件面板")]
public sealed class PluginsFeature : BasePicoFeatures, ILocalizationSource, ISupportUsingIoC
{
    private static readonly ILogger s_logger = LogHub.For(typeof(PluginsFeature));

    private static readonly IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> s_texts =
        new Dictionary<string, IReadOnlyDictionary<string, string>>(StringComparer.Ordinal)
        {
            ["zh-CN"] = new Dictionary<string, string>(StringComparer.Ordinal)
            {
                [PluginsStringKeys.PanelTitle] = "插件治理",
                [PluginsStringKeys.TabPlugins] = "插件",
                [PluginsStringKeys.TabDependencies] = "依赖",
                [PluginsStringKeys.TabRuntime] = "运行",
                [PluginsStringKeys.HeaderPlugins] = "Id | 名称 | 状态 | Module | 来源 | 契约 | 依赖 | 分级 | 失败原因",
                [PluginsStringKeys.HeaderDependencies] = "边 | 契约 | 标记",
                [PluginsStringKeys.HeaderRuntime] = "读数 | 值",
                [PluginsStringKeys.Refresh] = "刷新插件状态",
                [PluginsStringKeys.Restricted] = "受限：",
                [PluginsStringKeys.Unavailable] = "不可用",
                [PluginsStringKeys.PlatformUnavailable] = "不可用（平台能力缺席）",
                [PluginsStringKeys.MenuPlugins] = "插件",
                [PluginsStringKeys.MenuRefresh] = "刷新治理面板",
                [PluginsStringKeys.StatusBarPrefix] = "受限：",
                [GovernancePanelRuntimeKeys.Os] = "操作系统",
                [GovernancePanelRuntimeKeys.Memory] = "内存",
                [GovernancePanelRuntimeKeys.Threads] = "线程",
                [GovernancePanelRuntimeKeys.Cpu] = "CPU",
                [GovernancePanelRuntimeKeys.Uptime] = "运行时长",
            },
            ["en-US"] = new Dictionary<string, string>(StringComparer.Ordinal)
            {
                [PluginsStringKeys.PanelTitle] = "Plugin Governance",
                [PluginsStringKeys.TabPlugins] = "Plugins",
                [PluginsStringKeys.TabDependencies] = "Dependencies",
                [PluginsStringKeys.TabRuntime] = "Runtime",
                [PluginsStringKeys.HeaderPlugins] = "Id | Name | State | Module | Origin | Contracts | Deps | Grade | Failure",
                [PluginsStringKeys.HeaderDependencies] = "Edge | Contract | Marker",
                [PluginsStringKeys.HeaderRuntime] = "Reading | Value",
                [PluginsStringKeys.Refresh] = "Refresh plugin status",
                [PluginsStringKeys.Restricted] = "Restricted:",
                [PluginsStringKeys.Unavailable] = "Unavailable",
                [PluginsStringKeys.PlatformUnavailable] = "Unavailable (platform capability missing)",
                [PluginsStringKeys.MenuPlugins] = "Plugins",
                [PluginsStringKeys.MenuRefresh] = "Refresh governance panel",
                [PluginsStringKeys.StatusBarPrefix] = "Restricted:",
                [GovernancePanelRuntimeKeys.Os] = "Operating system",
                [GovernancePanelRuntimeKeys.Memory] = "Memory",
                [GovernancePanelRuntimeKeys.Threads] = "Threads",
                [GovernancePanelRuntimeKeys.Cpu] = "CPU",
                [GovernancePanelRuntimeKeys.Uptime] = "Uptime",
            },
        };

    private readonly PluginsFeatureContext _context;
    private IPluginGovernance? _governance;
    private ILocalizationService? _localization;
    private IMenuRegistry? _menus;
    private Lazy<IPlatformCapabilities>? _platform;
    private Lazy<IPerformanceMonitor>? _performance;
    private PluginsPanel? _panel;
    private IDisposable? _menuHandle;
    private IDisposable? _itemHandle;
    private bool _subscribed;

    /// <summary>创建一个只完成上下文装配的插件面板 Feature。</summary>
    /// <remarks>构造函数不求值治理、文案或菜单服务，也不创建控件。</remarks>
    public PluginsFeature() : base()
    {
        _context = new PluginsFeatureContext();
        UseContext(_context);
    }

    /// <summary>声明运行页需要的平台与性能契约，以及平台能力的启动先后。</summary>
    protected override void DeclareDependencies(IModuleDeclarationBuilder modules)
    {
        // 治理面板要在能力缺失时仍能显示受限状态，因此只能可选消费；After 仅在提供者存在时约束启动先后。
        modules.Optional<IPlatformCapabilities>();
        modules.Optional<IPerformanceMonitor>();
        modules.After<IPlatformCapabilities>();
        modules.After<IPerformanceMonitor>();
    }

    /// <summary>保存宿主 IoC 的延迟引用。</summary>
    public Task<IPicoPlugin> InjectAsync(Lazy<IIoCManager> iocLazy)
    {
        _context.SetIoC(iocLazy);
        return Task.FromResult<IPicoPlugin>(this);
    }

    /// <summary>注册文案源、插件菜单并订阅治理与语言变化。</summary>
    protected override Task<bool> OnStartAsync()
    {
        _governance = _context.Governance;
        _localization = _context.Localization;
        _menus = _context.Menus;

        try
        {
            _platform = _context.Platform;
            _performance = _context.Performance;
            _menuHandle = _menus.RegisterMenu(new MenuDefinition("plugins", PluginsStringKeys.MenuPlugins, 50));
            _itemHandle = _menus.RegisterItem(new MenuItemDefinition(
                "plugins",
                "refresh",
                PluginsStringKeys.MenuRefresh,
                0,
                RefreshGovernanceAsync,
                CommandId: "lyre.plugins.refresh"));

            _governance.Changed += OnGovernanceChanged;
            _subscribed = true;
            _localization.LanguageChanged += OnLanguageChanged;
            _localization.AddSource(this);

            s_logger.LogInformation("插件面板 Feature 已启动，插件菜单已注册。");
            return Task.FromResult(true);
        }
        catch
        {
            Unsubscribe();
            UnregisterMenus();
            throw;
        }
    }

    /// <summary>停止时撤销菜单并退订治理与语言事件。</summary>
    protected override Task<bool> OnStopAsync()
    {
        Unsubscribe();
        UnregisterMenus();
        return base.OnStopAsync();
    }

    /// <summary>释放时再次退订与撤销菜单。</summary>
    protected override void OnDispose()
    {
        Unsubscribe();
        UnregisterMenus();
        base.OnDispose();
    }

    /// <summary>附着面板页、刷新按钮与受限时的状态栏片段。</summary>
    public override void RegisterAttachments(IAttachmentRegistry registry)
    {
        ArgumentNullException.ThrowIfNull(registry);

        if (_governance is null || _localization is null)
            throw new InvalidOperationException("插件面板尚未启动，不能附着控件。");

        Lazy<IPlatformCapabilities>? platform = _platform;
        Lazy<IPerformanceMonitor>? performance = _performance;
        _panel = new PluginsPanel(
            _localization,
            _governance,
            () => platform?.Value,
            () => performance?.Value);
        _panel.Root.Loaded += (_, _) => RefreshPanel();

        var toolbar = new ToolbarButtonAttachment(
            _localization.Get(PluginsStringKeys.Refresh),
            new RefreshCommand(() => _governance.Refresh()),
            Icon: "M17.65 6.35C16.2 4.9 14.21 4 12 4c-4.42 0-7.99 3.58-7.99 8s3.57 8 7.99 8c3.73 0 6.84-2.55 7.73-6h-2.08c-.82 2.33-3.04 4-5.65 4-3.31 0-6-2.69-6-6s2.69-6 6-6c1.66 0 3.14.69 4.22 1.78L13 11h7V4l-2.35 2.35z")
        {
            GroupId = "governance",
            Order = new NumberOrderRule(OrderType.AscendingByNumber, 100),
        };

        var pane = new DockPaneAttachment(
            _localization.Get(PluginsStringKeys.PanelTitle),
            _panel.Root)
        {
            Order = new NumberOrderRule(OrderType.AscendingByNumber, 100),
        };

        registry.AttachToSlot(ShellSlots.Toolbar, toolbar);
        registry.AttachToSlot(ShellSlots.Panel, pane);

        RestrictedModeStatus restricted = _governance.Snapshot.Restricted;
        if (restricted.IsRestricted)
        {
            // ponytail: v1 没有替换/撤销能力，状态栏片段只在启动时受限时附着；G3 再改成可刷新。
            var status = new StatusBarAttachment(
                $"{_localization.Get(PluginsStringKeys.StatusBarPrefix)} {string.Join("、", restricted.MissingContracts)}")
            {
                Order = new NumberOrderRule(OrderType.AscendingByNumber, 100),
            };
            registry.AttachToSlot(ShellSlots.StatusBar, status);
            s_logger.LogInformation(
                "插件面板检测到受限模式，状态栏片段已附着：{Contracts}",
                string.Join("、", restricted.MissingContracts));
        }
    }

    /// <inheritdoc />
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

    private Task RefreshGovernanceAsync()
    {
        _governance?.Refresh();
        Dispatcher.UIThread.Post(() =>
        {
            if (_subscribed)
                RefreshPanel();
        });
        return Task.CompletedTask;
    }

    private void OnGovernanceChanged(object? sender, EventArgs e) =>
        Dispatcher.UIThread.Post(() =>
        {
            if (_subscribed)
                RefreshPanel();
        });

    private void OnLanguageChanged(object? sender, EventArgs e) =>
        Dispatcher.UIThread.Post(() =>
        {
            if (_subscribed)
                RefreshPanel();
        });

    /// <summary>刷新面板并记录契约求值异常，不让单个提供者失败打断界面事件链。</summary>
    private void RefreshPanel()
    {
        try
        {
            _panel?.Refresh();
        }
        catch (Exception ex)
        {
            s_logger.LogError(ex, "插件面板刷新失败。");
        }
    }

    private void Unsubscribe()
    {
        if (!_subscribed)
            return;

        if (_governance is not null)
            _governance.Changed -= OnGovernanceChanged;
        if (_localization is not null)
            _localization.LanguageChanged -= OnLanguageChanged;

        _subscribed = false;
    }

    private void UnregisterMenus()
    {
        _itemHandle?.Dispose();
        _itemHandle = null;
        _menuHandle?.Dispose();
        _menuHandle = null;
    }
}
