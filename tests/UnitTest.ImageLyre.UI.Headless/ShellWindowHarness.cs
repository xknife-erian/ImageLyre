using Cangming.PicoPlugins.Core;
using Cangming.PicoPlugins.Core.Features;
using ImageLyre.Contracts;
using ImageLyre.Localization;
using ImageLyre.Module.Shell;
using ImageLyre.Shell.Contracts;
using ImageLyre.Shell.Contracts.Menus;
using ImageLyre.Shell.Menus;

namespace ImageLyre.UI.Headless.Tests;

/// <summary>按宿主取壳的同一顺序装配真实 <see cref="ShellWindow"/>，供 headless 测试复用。</summary>
/// <remarks>
/// <para>
/// 顺序与 <c>MainWindowFactory</c> 一致：先注入槽位管理器与 IoC 访问器，再启动壳注册文案源，
/// 最后 <see cref="ShellModule.Build"/> 取壳；取壳会贡献四个一级槽位并构造窗口。
/// </para>
/// <para>
/// 不启动完整 HostPlan：headless 会话没有 <c>IClassicDesktopStyleApplicationLifetime</c>，
/// <c>DesktopStartup</c> 无法直接使用；本类覆盖到 <c>ShellModule.Build()</c> 为止，插件扫描与 HostPlan 是已知缺口。
/// </para>
/// </remarks>
internal sealed class ShellWindowHarness : IDisposable
{
    private readonly ShellModule _module;
    private bool _disposed;

    private ShellWindowHarness(ShellModule module, IWorkbenchShell shell, LocalizationService localization)
    {
        _module = module;
        Shell = shell;
        Window = (ShellWindow)shell;
        Localization = localization;
    }

    /// <summary>壳插件交出的产物；测试用它断言“取到的是真实壳窗口”。</summary>
    public IWorkbenchShell Shell { get; }

    /// <summary>强类型窗口，供控件树与 Close/Dispose 使用。</summary>
    public ShellWindow Window { get; }

    /// <summary>本次会话的本地化服务；T03 的语言切换测试会复用它。</summary>
    public LocalizationService Localization { get; }

    /// <summary>在调用方线程上装配并返回壳窗口；必须在 Avalonia UI 线程执行。</summary>
    /// <returns>已完成四个槽位贡献、尚未 Show 的壳窗口。</returns>
    /// <remarks>
    /// 本方法不调用 <see cref="Avalonia.Controls.Window.Show"/>；显示与 <c>Dispatcher.UIThread.RunJobs()</c>
    /// 由测试体控制，便于先读构造期文本，再验证显示后的视觉树。
    /// </remarks>
    public static ShellWindowHarness Create()
    {
        var localization = new LocalizationService();
        var menus = new MenuRegistry();
        var ioc = new TestIoC(localization, menus);
        var slots = new SlotManager();
        var module = new ShellModule();

        module.InjectAsync(new Lazy<ISlotManager>(() => slots)).GetAwaiter().GetResult();
        module.InjectAsync(new Lazy<IIoCManager>(() => ioc)).GetAwaiter().GetResult();

        // 与宿主启动插件等价：ShellModule.OnStartAsync 先注册 ShellStringSource，缺了它标题会取到资源键。
        if (!module.StartServiceAsync().GetAwaiter().GetResult())
            throw new InvalidOperationException("壳插件启动失败：ShellModule.StartServiceAsync 返回 false。");

        IWorkbenchShell shell = module.Build().Value;
        return new ShellWindowHarness(module, shell, localization);
    }

    /// <inheritdoc />
    /// <remarks>先关窗再退订壳事件，最后释放模块；重复调用被 <c>_disposed</c> 挡住。</remarks>
    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;

        if (Window.IsVisible)
            Window.Close();

        Window.Dispose();
        _module.Dispose();
    }

    /// <summary>只解析壳需要的两个宿主服务，避免为测试引入完整容器。</summary>
    private sealed class TestIoC(ILocalizationService localization, IMenuRegistry menus) : IIoCManager
    {
        public object? Resolve(Type serviceType) =>
            serviceType == typeof(ILocalizationService) ? localization
            : serviceType == typeof(IMenuRegistry) ? menus
            : null;

        public TService? Resolve<TService>() where TService : notnull => (TService?)Resolve(typeof(TService));

        public TService? ResolveKeyed<TService>(object serviceKey) where TService : notnull => default;
    }
}
