using System.Collections.Immutable;
using Cangming.PicoPlugins;
using Cangming.PicoPlugins.Core;
using Cangming.PicoPlugins.Core.Features;
using Cangming.PicoPlugins.Core.Modules;
using ImageLyre.Contracts;
using ImageLyre.Contracts.Habits;
using ImageLyre.Localization;
using ImageLyre.Module.Shell;
using ImageLyre.Shell.Contracts;
using ImageLyre.Shell.Contracts.Menus;
using ImageLyre.Shell.Menus;

namespace ImageLyre.UI.Headless.Tests;

/// <summary>按宿主取壳的同一顺序装配真实 <see cref="ShellWindow"/>，供 headless 测试复用。</summary>
/// <remarks>
/// <para>
/// 顺序与桌面启动链一致：先注入模块管理器与 IoC 访问器，再启动壳注册文案源与主题菜单，
/// 随后注入槽位管理器，最后 <see cref="ShellModule.Build"/> 取壳；取壳会贡献四个一级槽位并构造窗口。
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

    private ShellWindowHarness(
        ShellModule module,
        IWorkbenchShell shell,
        LocalizationService localization,
        MenuRegistry menus,
        SlotManager slots)
    {
        _module = module;
        Shell = shell;
        Window = (ShellWindow)shell;
        Localization = localization;
        Menus = menus;
        Slots = slots;
    }

    /// <summary>壳插件交出的产物；测试用它断言“取到的是真实壳窗口”。</summary>
    public IWorkbenchShell Shell { get; }

    /// <summary>强类型窗口，供控件树与 Close/Dispose 使用。</summary>
    public ShellWindow Window { get; }

    /// <summary>本次会话的本地化服务；T03 的语言切换测试会复用它。</summary>
    public LocalizationService Localization { get; }

    /// <summary>本次会话的菜单注册表，供停止后断言主题菜单已撤销。</summary>
    public MenuRegistry Menus { get; }

    /// <summary>本次会话的槽位管理器，供断言四个一级槽位仍贡献且重复取壳不重复贡献。</summary>
    public SlotManager Slots { get; }

    /// <summary>被测壳模块，供多次取壳与显式停止/释放用例调用。</summary>
    public ShellModule Module => _module;

    /// <summary>在调用方线程上装配并返回壳窗口；必须在 Avalonia UI 线程执行。</summary>
    /// <param name="habits">可选的习惯服务；不传时壳按无提供者处理，窗口用默认几何。</param>
    /// <returns>已完成四个槽位贡献、尚未 Show 的壳窗口。</returns>
    /// <remarks>
    /// 本方法不调用 <see cref="Avalonia.Controls.Window.Show"/>；显示与 <c>Dispatcher.UIThread.RunJobs()</c>
    /// 由测试体控制，便于先读构造期文本，再验证显示后的视觉树。
    /// </remarks>
    public static ShellWindowHarness Create(IHabitService? habits = null)
    {
        ShellModuleParts parts = CreateParts(habits);
        IWorkbenchShell shell = parts.Module.Build().Value;
        return new ShellWindowHarness(parts.Module, shell, parts.Localization, parts.Menus, parts.Slots);
    }

    /// <summary>装配并启动壳模块，但不取壳；供“非 UI 线程求值失败”用例在 UI 线程准备被测对象。</summary>
    /// <param name="habits">可选的习惯服务；不传时模块管理器对 <see cref="IHabitService"/> 返回空构建器。</param>
    /// <returns>已完成模块管理器与 IoC 注入、已启动、已注入槽位管理器的壳模块。</returns>
    internal static ShellModule CreateStartedModule(IHabitService? habits = null) =>
        CreateParts(habits).Module;

    private static ShellModuleParts CreateParts(IHabitService? habits)
    {
        var localization = new LocalizationService();
        var menus = new MenuRegistry();
        var ioc = new TestIoC(localization, menus);
        var slots = new SlotManager();
        var modules = new TestModulesManager(habits);
        var module = new ShellModule();

        module.InjectAsync(new Lazy<IModulesManager>(() => modules)).GetAwaiter().GetResult();
        module.InjectAsync(new Lazy<IIoCManager>(() => ioc)).GetAwaiter().GetResult();
        // 与宿主启动插件等价：ShellModule.OnStartAsync 先注册 ShellStringSource，缺了它标题会取到资源键。
        if (!module.StartServiceAsync().GetAwaiter().GetResult())
            throw new InvalidOperationException("壳插件启动失败：ShellModule.StartServiceAsync 返回 false。");

        // 槽位管理器由桌面 Presentation 阶段在插件启动后注入，再取壳。
        module.InjectAsync(new Lazy<ISlotManager>(() => slots)).GetAwaiter().GetResult();
        return new ShellModuleParts(module, localization, menus, slots);
    }

    /// <inheritdoc />
    /// <remarks>
    /// 先关窗，再按宿主停止顺序调用 <see cref="ShellModule.StopServiceAsync"/>，接着释放模块；
    /// 窗口的显式 <see cref="IDisposable.Dispose"/> 保留为幂等兜底，重复调用被 <c>_disposed</c> 挡住。
    /// </remarks>
    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;

        if (Window.IsVisible)
            Window.Close();

        _module.StopServiceAsync().GetAwaiter().GetResult();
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

    /// <summary>只提供 <see cref="IHabitService"/> 的可选模块管理器桩，其余契约一律视为缺席。</summary>
    private sealed class TestModulesManager(IHabitService? habits) : IModulesManager
    {
        public IImmutableList<(PluginInfo Info, IPicoPlugin Plugin)> Modules { get; } =
            ImmutableList<(PluginInfo Info, IPicoPlugin Plugin)>.Empty;

        public bool IsAllModulesStarted => true;

        public IModuleBuilder<T>? FindModuleBuilder<T>() where T : class =>
            habits is not null && typeof(T) == typeof(IHabitService)
                ? (IModuleBuilder<T>)(object)new HabitModuleBuilder(habits)
                : null;
    }

    private sealed class HabitModuleBuilder(IHabitService habits) : IModuleBuilder<IHabitService>
    {
        public Lazy<IHabitService> Build(params object[] args) => new(() => habits);
    }

    private sealed record ShellModuleParts(
        ShellModule Module,
        LocalizationService Localization,
        MenuRegistry Menus,
        SlotManager Slots);
}
