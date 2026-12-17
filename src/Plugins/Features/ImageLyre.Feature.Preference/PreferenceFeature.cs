using System.Collections.Immutable;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Threading;
using Cangming.Logs;
using Cangming.PicoPlugins;
using Cangming.PicoPlugins.Core;
using Cangming.PicoPlugins.Core.Features;
using Cangming.PicoPlugins.Core.Modules;
using Cangming.PicoPlugins.Core.Support;
using ImageLyre.Contracts;
using ImageLyre.Contracts.Commands;
using ImageLyre.Contracts.Keyboard;
using ImageLyre.Contracts.Preferences;
using ImageLyre.Feature.Preference.Internal;
using ImageLyre.Shell.Contracts.Menus;
using Microsoft.Extensions.Logging;

namespace ImageLyre.Feature.Preference;

/// <summary>首选项 Feature：贡献「工具 → 首选项」菜单并注册 <c>lyre.tools.preferences</c> 命令，执行时打开主题化首选项窗口。</summary>
/// <remarks>
/// <para>
/// 菜单由宿主级 <see cref="IMenuRegistry"/> 登记，壳按注册表渲染；本 Feature 不引用壳插件，也不创建菜单控件。
/// 菜单与命令都只登记在 <see cref="OnStartAsync"/>，注册顺序为“文案源 → 命令 → 菜单 → 菜单项”，此时壳窗口尚未构造，
/// 注册项因此一定会出现在首帧菜单里。
/// </para>
/// <para>
/// 首选项服务经 <c>DeclareDependencies</c> 声明的模块依赖取得，不依赖容器：<c>Build</c> 首次取服务时才让
/// 首选项服务扫描插件清单，因此本 Feature 自己的 <see cref="IPreferenceManifest"/> 在那一刻已被插件管理器实例化。
/// </para>
/// <para>
/// 生命周期：停止时释放命令句柄、撤销菜单与菜单项注册，并在 UI 线程关闭已打开的首选项窗口；释放时只释放命令与菜单句柄，不触碰
/// 窗口、控件或 Dispatcher。窗口按需创建，关闭即丢弃，不缓存控件；模块契约以 <see cref="Lazy{T}"/> 访问器
/// 交给窗口与保存会话，避免在场字段长期缓存 <c>Use.Value</c>。
/// </para>
/// </remarks>
[Plugin(id: "lyre.feature.preference", name: "首选项")]
public sealed class PreferenceFeature : BasePicoFeatures, ILocalizationSource, ISupportUsingIoC, IPreferenceManifest
{
    private static readonly ILogger s_logger = LogHub.For(typeof(PreferenceFeature));
    private const string CommandId = "lyre.tools.preferences";

    private static readonly IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> s_texts =
        new Dictionary<string, IReadOnlyDictionary<string, string>>(StringComparer.Ordinal)
        {
            ["zh-CN"] = new Dictionary<string, string>(StringComparer.Ordinal)
            {
                [PreferenceStringKeys.MenuTools] = "工具",
                [PreferenceStringKeys.MenuPreferences] = "首选项",
                [PreferenceStringKeys.WindowTitle] = "首选项",
                [PreferenceStringKeys.GeneralGroup] = "通用",
                [PreferenceStringKeys.Save] = "保存",
                [PreferenceStringKeys.Close] = "关闭",
                [PreferenceStringKeys.SaveSucceeded] = "已保存",
                [PreferenceStringKeys.SaveFailed] = "保存失败",
                [PreferenceStringKeys.EmptyGroup] = "此分组没有可编辑的项",
                [PreferenceStringKeys.EmptyTree] = "没有首选项",
            },
            ["en-US"] = new Dictionary<string, string>(StringComparer.Ordinal)
            {
                [PreferenceStringKeys.MenuTools] = "Tools",
                [PreferenceStringKeys.MenuPreferences] = "Preferences",
                [PreferenceStringKeys.WindowTitle] = "Preferences",
                [PreferenceStringKeys.GeneralGroup] = "General",
                [PreferenceStringKeys.Save] = "Save",
                [PreferenceStringKeys.Close] = "Close",
                [PreferenceStringKeys.SaveSucceeded] = "Saved",
                [PreferenceStringKeys.SaveFailed] = "Save failed",
                [PreferenceStringKeys.EmptyGroup] = "No editable items in this group",
                [PreferenceStringKeys.EmptyTree] = "No preferences",
            },
        };

    private readonly PreferenceFeatureContext _context;
    private readonly bool _demoEnabled;
    private readonly PreferenceDemoManifest _demoManifest = new();

    private ILocalizationService? _localization;
    private IMenuRegistry? _menus;
    private IDisposable? _menuHandle;
    private IDisposable? _itemHandle;
    private IDisposable? _commandHandle;
    private PreferenceWindow? _window;
    private bool _disposed;

    /// <summary>创建一个只完成上下文装配的首选项 Feature。</summary>
    /// <remarks>示例清单开关从环境变量 <c>LYRE_PREFERENCES_DEMO</c> 读取，未设置为关闭。</remarks>
    public PreferenceFeature()
        : this(demoEnabled: PreferenceDemoOptions.IsEnabledFromEnvironment())
    {
    }

    /// <summary>创建首选项 Feature，并显式指定验收示例清单的开关。</summary>
    /// <param name="demoEnabled">是否在清单里返回验收示例记录。</param>
    internal PreferenceFeature(bool demoEnabled)
    {
        _demoEnabled = demoEnabled;
        _context = new PreferenceFeatureContext();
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

    /// <summary>首选项 Feature 依赖首选项服务与命令注册表模块。</summary>
    /// <param name="modules">依赖声明构建器。</param>
    /// <remarks>
    /// <c>Require</c> 只表达提供方必须存在与启动失败判据；首选项服务在打开窗口时经上下文的 <see cref="Lazy{T}"/> 求值，
    /// 因此不声明其启动先后；命令注册表在启动期登记命令，声明 <c>After</c> 以保证启动时已就绪。两个声明都不保证停止期提供方的停止顺序。
    /// </remarks>
    protected override void DeclareDependencies(IModuleDeclarationBuilder modules)
    {
        modules.Require<IPreferencesService>();
        modules.Require<ICommandRegistry>();
        modules.After<ICommandRegistry>();
    }

    /// <summary>注册首选项文案源、<c>lyre.tools.preferences</c> 命令与「工具 → 首选项」菜单；注册失败时按逆序回滚已登记资源。</summary>
    /// <returns>恒为 <see langword="true"/>。</returns>
    /// <remarks>
    /// 注册顺序固定为“文案源 → 命令 → 菜单 → 菜单项”：先让标题键可解析，再登记命令，最后挂菜单项；
    /// 菜单只能挂在已注册的顶层菜单上，因此顶层菜单先于菜单项登记。任一步抛异常时按逆序释放菜单句柄与命令句柄并继续抛出；
    /// 文案源没有移除接口，其残留属于已知缺口。
    /// </remarks>
    protected override Task<bool> OnStartAsync()
    {
        _localization = _context.Localization;
        _menus = _context.Menus;

        try
        {
            _localization.AddSource(this);
            _commandHandle = _context.Commands.Value.RegisterCommand(CreateCommandDescriptor());
            _menuHandle = _menus.RegisterMenu(new MenuDefinition("tools", PreferenceStringKeys.MenuTools, 50));
            _itemHandle = _menus.RegisterItem(
                new MenuItemDefinition("tools", "preferences", PreferenceStringKeys.MenuPreferences, CommandId));

            s_logger.LogInformation("首选项 Feature 已启动，工具菜单已注册。");
            return Task.FromResult(true);
        }
        catch
        {
            UnregisterMenus();
            UnregisterCommand();
            throw;
        }
    }

    /// <summary>停止时释放命令句柄、撤销菜单注册，并在 UI 线程关闭已打开的首选项窗口。</summary>
    /// <returns>恒为 <see langword="true"/>；重复调用幂等。</returns>
    protected override async Task<bool> OnStopAsync()
    {
        UnregisterCommand();
        UnregisterMenus();
        await CloseWindowAsync();

        return true;
    }

    /// <summary>释放时再次释放命令与菜单句柄；不关闭窗口、不触碰控件或 Dispatcher。</summary>
    protected override void OnDispose()
    {
        _disposed = true;
        UnregisterCommand();
        UnregisterMenus();

        base.OnDispose();
    }

    /// <summary>按指定语言取首选项文案。</summary>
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

    /// <summary>获取本 Feature 声明的默认首选项记录。</summary>
    /// <returns>
    /// 示例开关关闭时为空字典；打开时返回 <see cref="PreferenceDemoManifest"/> 的「示例」与「示例/子分组」记录。
    /// </returns>
    public IImmutableDictionary<string, DefaultPreferenceRecord> GetDefaultPreferenceRecords() =>
        _demoEnabled
            ? _demoManifest.GetDefaultPreferenceRecords()
            : ImmutableDictionary<string, DefaultPreferenceRecord>.Empty;

    /// <summary>构造 <c>lyre.tools.preferences</c> 命令描述符。</summary>
    /// <returns>命令描述符；执行体只打开首选项窗口并返回成功结果。</returns>
    private CommandDescriptor CreateCommandDescriptor() => new()
    {
        CommandId = CommandId,
        DisplayName = "Preferences",
        TitleKey = PreferenceStringKeys.MenuPreferences,
        Surfaces = CommandSurface.User,
        Keywords = ["工具", "首选项", "设置", "tools", "preferences", "settings"],
        DefaultShortcut = new KeyCombination(KeyCode.Comma, ModifierKeys.Control),
        ExecuteAsync = async (_, _) =>
        {
            await ShowPreferencesAsync();
            return CommandResult.Success();
        },
    };

    /// <summary>打开首选项窗口；已打开时激活既有窗口而不重复创建。</summary>
    /// <returns>窗口关闭后完成的任务。</returns>
    private async Task ShowPreferencesAsync()
    {
        if (_disposed)
            return;

        if (_window is { } existing)
        {
            existing.Activate();
            return;
        }

        var window = new PreferenceWindow(
            _context.Preferences,
            _localization ?? throw new InvalidOperationException("首选项 Feature 尚未启动，不能打开窗口。"));
        _window = window;
        window.Closed += (_, _) => _window = null;

        Window? owner = (Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)
            ?.MainWindow;

        if (owner is null)
        {
            window.Show();
            return;
        }

        await window.ShowDialog(owner);
    }

    /// <summary>在 UI 线程关闭已打开的首选项窗口；重复调用与无窗口调用均安全。</summary>
    private async Task CloseWindowAsync()
    {
        if (_window is not { } window)
            return;

        if (Dispatcher.UIThread.CheckAccess())
            window.Close();
        else
            await Dispatcher.UIThread.InvokeAsync(window.Close);

        _window = null;
    }

    /// <summary>撤销菜单与菜单项注册；重复调用幂等。</summary>
    private void UnregisterMenus()
    {
        _itemHandle?.Dispose();
        _itemHandle = null;
        _menuHandle?.Dispose();
        _menuHandle = null;
    }

    /// <summary>释放命令注册句柄；重复调用幂等。</summary>
    private void UnregisterCommand()
    {
        _commandHandle?.Dispose();
        _commandHandle = null;
    }
}
