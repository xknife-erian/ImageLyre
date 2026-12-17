using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Threading;
using Cangming.Logs;
using Cangming.PicoPlugins;
using Cangming.PicoPlugins.Core;
using Cangming.PicoPlugins.Core.Features;
using Cangming.PicoPlugins.Avalonias.Core;
using Cangming.PicoPlugins.Core.Modules;
using Cangming.PicoPlugins.Core.Support;
using Cangming.Toolkit.Ordering;
using ImageLyre.Shell.Attachments;
using ImageLyre.Shell.Contracts;
using ImageLyre.Contracts;
using ImageLyre.Contracts.Commands;
using ImageLyre.Contracts.Keyboard;
using ImageLyre.Shell.Contracts.Menus;
using Microsoft.Extensions.Logging;

namespace ImageLyre.Feature.About;

/// <summary>关于 Feature：向菜单注册表贡献「帮助 → 关于」并注册 <c>lyre.help.about</c> 命令，执行时打开只读的关于窗口。</summary>
/// <remarks>
/// <para>
/// 菜单由宿主级 <see cref="IMenuRegistry"/> 登记，壳按注册表渲染；Feature 不引用壳插件，也不创建菜单控件。
/// 命令注册表经模块契约 <c>Require</c> 与 <c>After</c> 声明；菜单项只声明 CommandId，由壳经它执行，工具条按钮也经它执行同一命令，
/// 不在本 Feature 保留第二条开窗路径。注册动作只发生在 <see cref="OnStartAsync"/>，此时壳窗口尚未构造，因此注册项一定会出现在首帧菜单里。
/// </para>
/// <para>
/// 生命周期：停止时释放工具栏命令适配器与命令注册句柄、撤销菜单与菜单项注册，并在 UI 线程关闭已打开的关于窗口；释放时只释放同一批
/// 非 UI 句柄，不触碰窗口、控件或 Dispatcher。窗口按需创建，关闭即丢弃，不缓存控件；工具栏适配器在附着时创建，停止或释放后只能禁用与空操作。
/// </para>
/// </remarks>
[Plugin(id: "lyre.feature.about", name: "关于")]
public sealed class AboutFeature : BasePicoFeatures, ILocalizationSource, ISupportUsingIoC
{
    private static readonly ILogger s_logger = LogHub.For(typeof(AboutFeature));
    private const string CommandId = "lyre.help.about";

    private static readonly IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> s_texts =
        new Dictionary<string, IReadOnlyDictionary<string, string>>(StringComparer.Ordinal)
        {
            ["zh-CN"] = new Dictionary<string, string>(StringComparer.Ordinal)
            {
                [AboutStringKeys.MenuHelp] = "帮助",
                [AboutStringKeys.MenuAbout] = "关于",
                [AboutStringKeys.CommandCategory] = "帮助",
                [AboutStringKeys.CommandDescription] = "查看关于 ImageLyre 的产品、版本与许可证信息",
                [AboutStringKeys.ToolbarTitle] = "关于",
                [AboutStringKeys.WindowTitle] = "关于 ImageLyre",
                [AboutStringKeys.LabelProduct] = "产品",
                [AboutStringKeys.LabelVersion] = "版本",
                [AboutStringKeys.LabelRuntime] = "运行时",
                [AboutStringKeys.LabelOperatingSystem] = "操作系统",
                [AboutStringKeys.LabelLicense] = "许可证",
                [AboutStringKeys.LicenseName] = "木兰宽松许可证 v2.0",
                [AboutStringKeys.Copyright] = "© 2022-2026 稀布老咖。保留所有权利。",
                [AboutStringKeys.Close] = "关闭",
            },
            ["en-US"] = new Dictionary<string, string>(StringComparer.Ordinal)
            {
                [AboutStringKeys.MenuHelp] = "Help",
                [AboutStringKeys.MenuAbout] = "About",
                [AboutStringKeys.CommandCategory] = "Help",
                [AboutStringKeys.CommandDescription] = "View product, version, and license information about ImageLyre",
                [AboutStringKeys.ToolbarTitle] = "About",
                [AboutStringKeys.WindowTitle] = "About ImageLyre",
                [AboutStringKeys.LabelProduct] = "Product",
                [AboutStringKeys.LabelVersion] = "Version",
                [AboutStringKeys.LabelRuntime] = "Runtime",
                [AboutStringKeys.LabelOperatingSystem] = "Operating system",
                [AboutStringKeys.LabelLicense] = "License",
                [AboutStringKeys.LicenseName] = "Mulan Permissive Software License v2.0",
                [AboutStringKeys.Copyright] = "© 2022-2026 稀布老咖. All rights reserved.",
                [AboutStringKeys.Close] = "Close",
            },
        };

    private readonly AboutFeatureContext _context;
    private ILocalizationService? _localization;
    private IMenuRegistry? _menus;
    private ICommandRegistry? _commands;
    private IDisposable? _menuHandle;
    private IDisposable? _itemHandle;
    private IDisposable? _commandHandle;
    private CommandRegistryICommand? _toolbarCommand;
    private AboutWindow? _window;
    private bool _disposed;

    /// <summary>创建一个只完成上下文装配的关于 Feature。</summary>
    /// <remarks>构造函数不解析服务、不注册菜单，也不创建窗口。</remarks>
    public AboutFeature()
    {
        _context = new AboutFeatureContext();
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

    /// <summary>关于 Feature 依赖命令注册表模块。</summary>
    /// <param name="modules">依赖声明构建器。</param>
    /// <remarks>
    /// <c>Require</c> 表达提供方必须存在与启动失败判据；<c>After</c> 保证本 Feature 启动时命令注册表已启动，
    /// 因为 <see cref="OnStartAsync"/> 会登记命令。两个声明都不保证启动失败后提供方的停止顺序，停止期只释放本 Feature
    /// 已取得的句柄。
    /// </remarks>
    protected override void DeclareDependencies(IModuleDeclarationBuilder modules)
    {
        modules.Require<ICommandRegistry>();
        modules.After<ICommandRegistry>();
    }

    /// <summary>注册关于文案源、<c>lyre.help.about</c> 命令与「帮助 → 关于」菜单；注册失败时按逆序回滚已登记资源。</summary>
    /// <returns>恒为 <see langword="true"/>。</returns>
    /// <remarks>
    /// 注册顺序固定为“文案源 → 命令 → 菜单 → 菜单项”：先让标题与描述键可解析，再登记命令，最后挂菜单项；
    /// 菜单只能挂在已注册的顶层菜单上，因此顶层菜单先于菜单项登记。任一步抛异常时按逆序释放菜单句柄与命令句柄并继续抛出；
    /// 文案源没有移除接口，其残留属于已知缺口。
    /// </remarks>
    protected override Task<bool> OnStartAsync()
    {
        _localization = _context.Localization;
        _menus = _context.Menus;

        try
        {
            _commands = _context.Commands.Value;
            _localization.AddSource(this);
            _commandHandle = _commands.RegisterCommand(CreateCommandDescriptor());
            _menuHandle = _menus.RegisterMenu(new MenuDefinition("help", AboutStringKeys.MenuHelp, 100));
            _itemHandle = _menus.RegisterItem(
                new MenuItemDefinition("help", "about", AboutStringKeys.MenuAbout, CommandId));

            s_logger.LogInformation("关于 Feature 已启动，帮助菜单已注册。");
            return Task.FromResult(true);
        }
        catch
        {
            UnregisterMenus();
            UnregisterCommand();
            throw;
        }
    }

    /// <summary>向工具条附一个「关于」按钮，与插件面板共用工具条槽位，演示多个 Feature 分别贡献。</summary>
    /// <param name="registry">本次启动的附着注册表。</param>
    public override void RegisterAttachments(IAttachmentRegistry registry)
    {
        ArgumentNullException.ThrowIfNull(registry);

        if (_commands is null || _localization is null)
            throw new InvalidOperationException("关于 Feature 尚未启动，不能附着控件。");

        DisposeToolbarCommand();
        _toolbarCommand = new CommandRegistryICommand(
            _commands,
            CommandId,
            onError: ex => s_logger.LogError(ex, "关于工具栏命令执行失败。"));
        var button = new ToolbarButtonAttachment(
            _localization.Get(AboutStringKeys.ToolbarTitle),
            _toolbarCommand,
            Icon: "M11 7h2v2h-2zm0 4h2v6h-2zm1-9C6.48 2 2 6.48 2 12s4.48 10 10 10 10-4.48 10-10S17.52 2 12 2zm0 18c-4.41 0-8-3.59-8-8s3.59-8 8-8 8 3.59 8 8-3.59 8-8 8z")
        {
            GroupId = "help",
            Order = new NumberOrderRule(OrderType.AscendingByNumber, 200),
        };
        registry.AttachToSlot(ShellSlots.Toolbar, button);
    }

    /// <summary>停止时释放命令句柄、撤销菜单与菜单项注册，并在 UI 线程关闭已打开的关于窗口。</summary>
    /// <returns>恒为 <see langword="true"/>；重复调用幂等。</returns>
    protected override async Task<bool> OnStopAsync()
    {
        DisposeToolbarCommand();
        UnregisterCommand();
        UnregisterMenus();
        await CloseWindowAsync();

        return true;
    }

    /// <summary>释放时再次释放命令句柄与菜单句柄；不关闭窗口、不触碰控件或 Dispatcher。</summary>
    protected override void OnDispose()
    {
        _disposed = true;
        DisposeToolbarCommand();
        UnregisterCommand();
        UnregisterMenus();

        base.OnDispose();
    }

    /// <summary>按指定语言取关于文案。</summary>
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

    /// <summary>构造 <c>lyre.help.about</c> 的命令描述符。</summary>
    /// <returns>命令描述符；执行体只调用开窗核心并返回成功结果。</returns>
    private CommandDescriptor CreateCommandDescriptor() => new()
    {
        CommandId = CommandId,
        DisplayName = "About",
        TitleKey = AboutStringKeys.MenuAbout,
        Surfaces = CommandSurface.User,
        Category = "Help",
        CategoryKey = AboutStringKeys.CommandCategory,
        Description = "View product, version, and license information about ImageLyre",
        DescriptionKey = AboutStringKeys.CommandDescription,
        Keywords = ["帮助", "关于", "help", "about"],
        DefaultShortcut = new KeyCombination(KeyCode.F1),
        ExecuteAsync = async (_, _) =>
        {
            await OpenAboutWindowAsync();
            return CommandResult.Success();
        },
    };

    /// <summary>打开关于窗口；已打开时激活既有窗口而不重复创建。</summary>
    /// <returns>窗口关闭后完成的任务。</returns>
    private async Task OpenAboutWindowAsync()
    {
        if (_disposed)
            return;

        if (_window is { } existing)
        {
            existing.Activate();
            return;
        }

        var window = new AboutWindow(
            _localization ?? throw new InvalidOperationException("关于 Feature 尚未启动，不能打开窗口。"));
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

    /// <summary>在 UI 线程关闭已打开的关于窗口；重复调用与无窗口调用均安全。</summary>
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

    /// <summary>释放工具栏命令适配器；重复调用幂等。</summary>
    private void DisposeToolbarCommand()
    {
        _toolbarCommand?.Dispose();
        _toolbarCommand = null;
    }
}
