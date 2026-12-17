using System.Diagnostics;
using System.Globalization;
using AtomUI;
using AtomUI.Theme;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Threading;
using Cangming.PicoPlugins.Core;
using ImageLyre.Bootstrap;
using ImageLyre.Bootstrap.Diagnostics;
using ImageLyre.Bootstrap.Startup;
using ImageLyre.Bootstrap.Welcome;
using ImageLyre.Contracts;
using ImageLyre.Contracts.Diagnostics;
using ImageLyre.Contracts.Governance;
using ImageLyre.Governance;
using ImageLyre.Shell.Contracts.PluginCenter;
using ImageLyre.Shell.Contracts.Menus;
using ImageLyre.Shell.Contracts.Theming;
using ImageLyre.Shell.Menus;
using ImageLyre.Shell.Theme;
using ImageLyre.Shell.Theme.Preferences;
using ImageLyre.Shell.Theme.Services;
using ImageLyre.UI.Desktop.Diagnostics;
using ImageLyre.UI.Desktop.PluginCenter;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace ImageLyre.UI.Desktop.Startup;

/// <summary>桌面启动的宿主入口：构建并启动 Generic Host，再在 UI 线程执行 PresentationPlan。</summary>
/// <remarks>
/// <para>
/// 执行顺序固定为四段：同步创建轻量启动画面并挂主窗口 → 构建并启动 Host（注册本地化与菜单注册表）→
/// 用共享执行器跑 PresentationPlan → 取壳、显示主窗体、关闭启动画面并挂上冒烟回调与兜底关停。
/// 启动画面不是欢迎页；只有异常路径才把它转为失败提示，保证失败时不只剩日志。
/// </para>
/// <para>
/// 线程：本方法由 <c>App.OnFrameworkInitializationCompleted</c> 在 UI 线程调用；<c>Task.Yield</c> 之后宿主启动与
/// PresentationPlan 都在主循环启动后的 UI 线程上执行，启动失败时把启动画面转为失败提示与关窗不会触发主循环启动前的退出。
/// </para>
/// <para>
/// 关停：<see cref="IClassicDesktopStyleApplicationLifetime.ShutdownRequested"/> 先取消本次退出，等待
/// <see cref="DesktopShutdown.StopAsync"/> 完成后才再次调用 <c>Shutdown()</c>，因此进程不会先于插件停止退出；
/// 取消后的重入由 <c>exitAllowed</c> 放行。<c>desktop.Exit</c> 与主窗体 <c>Closed</c> 只作兜底，触发同一个可等待的关停。
/// </para>
/// <para>
/// 失败：任何启动期异常都先用执行器的报告定位失败步骤，再关闭已构造的壳窗体、把启动画面转为失败提示、关停宿主，
/// 并把退出码置 1；启动画面关闭后由既有的 <c>ShutdownRequested</c>/<c>ExitArbiter</c> 语义干净退出。
/// <see cref="StepOutcome.Degraded"/> 由执行器记录后继续，不阻断主窗体显示。
/// </para>
/// </remarks>
public static class DesktopStartup
{
    /// <summary>在 UI 线程上启动桌面宿主、装配主窗体并接管桌面生命周期。</summary>
    /// <param name="desktop">经典桌面生命周期，用于替换 <see cref="IClassicDesktopStyleApplicationLifetime.MainWindow"/> 与订阅退出。</param>
    /// <param name="localization">本次启动共用的本地化服务，失败窗口、壳与 Feature 都从它取文案。</param>
    /// <param name="loggerFactory">宿主日志工厂，由 App 创建并传入，Bootstrap 用它初始化日志门面。</param>
    /// <param name="welcome">Welcome 拉起的会话；为空表示调试直连，使用进程内启动画面。</param>
    /// <param name="diagnosticsOptions">宿主自检与启动载荷共享的环境选项；为空时使用默认值。</param>
    /// <returns>启动编排完成的任务；所有启动期异常在内部处理，不向调用方传播。</returns>
    /// <exception cref="ArgumentNullException">任一必需参数为 <see langword="null"/>。</exception>
    /// <remarks>
    /// 有 Welcome 会话时不创建进程内启动画面，阶段进度与结果经命名管道发给独立的 Welcome 进程；
    /// 无会话时保留原生进程内启动画面。启动期在第一个 <c>await</c> 之前同步创建进程内启动画面。
    /// </remarks>
    public static async Task RunAsync(
        IClassicDesktopStyleApplicationLifetime desktop,
        ILocalizationService localization,
        ILoggerFactory loggerFactory,
        WelcomeSession? welcome = null,
        SelfCheckDiagnosticsOptions? diagnosticsOptions = null)
    {
        ArgumentNullException.ThrowIfNull(desktop);
        ArgumentNullException.ThrowIfNull(localization);
        ArgumentNullException.ThrowIfNull(loggerFactory);

        IWelcomeNotifier? notifier = welcome?.Notifier;
        bool externalSplash = welcome is not null;
        SelfCheckDiagnosticsOptions effectiveOptions = diagnosticsOptions ?? new SelfCheckDiagnosticsOptions();
        if (string.IsNullOrWhiteSpace(effectiveOptions.LaunchId))
            effectiveOptions = effectiveOptions with { LaunchId = Guid.NewGuid().ToString("N") };
        string? logDirectory = effectiveOptions.LogDirectory;
        string? logFallbackReason = effectiveOptions.LogDirectoryUnavailableReason;

        // 调试直连才创建进程内启动画面；Welcome 模式下画面归独立进程，避免双画面。
        StartupTiming.Mark("桌面编排开始");
        StartupSplashWindow? splash = null;
        long splashCreatedAt = 0;
        if (!externalSplash)
        {
            splash = new StartupSplashWindow(localization);
            splashCreatedAt = Stopwatch.GetTimestamp();
            double entryToSplash = StartupTiming.MillisecondsSinceProcessEntry();
            desktop.MainWindow = splash;
            Console.Error.WriteLine(
                $"启动耗时：进程入口→启动画面创建完成={entryToSplash.ToString("F1", CultureInfo.InvariantCulture)} 毫秒");
            StartupTiming.Dump("启动分段");
        }

        ILogger logger = loggerFactory.CreateLogger("ImageLyre.UI.Desktop.DesktopStartup");
        var shutdown = new DesktopShutdown(loggerFactory);

        // ShutdownRequested 先取消退出再等待关停；exitAllowed 只由“关停完成后的再次 Shutdown”使用，避免递归取消。
        var shutdownGate = new Lock();
        bool stopping = false;
        bool exitAllowed = false;
        int exitCode = 0;

        desktop.ShutdownRequested += (_, e) => {
            lock (shutdownGate)
            {
                if (exitAllowed)
                    return;

                e.Cancel = true;
                if (stopping)
                    return;

                stopping = true;
            }

            _ = StopThenShutdownAsync();
        };

        // desktop.Exit 与主窗体 Closed 只作兜底：它们触发同一个可等待的关停，但不负责发起退出。
        desktop.Exit += (_, _) => _ = StopQuietlyAsync(shutdown, logger);

        // 先让出一次 UI 线程，让桌面主循环进入运行态，再开始 Host 与 Presentation 的异步工作。
        await Task.Yield();

        // 启动期间桌面可能已经退出：门闩已钉在 Stopped，这里不能再建宿主或窗口。
        if (!shutdown.TryBegin())
            return;

        DesktopBootstrapContext? context = null;
        try
        {
            notifier?.Message("正在准备运行环境…");

            // 记录型工厂必须包在 LogHub.Initialize 之前，构造失败的 Error 才进得了治理 sink。
            var governanceSink = new GovernanceDiagnosticSink();
            ILoggerFactory hostLoggerFactory = new GovernanceLoggerFactory(loggerFactory, governanceSink);
            ReleaseManifestReadResult manifest = ReleaseManifestReader.Read(
                Path.Combine(AppContext.BaseDirectory, "release.manifest.json"));

            IHost host = BootstrapHostBuilder.Build(
                hostLoggerFactory,
                HostMode.Desktop,
                services => {
                    services.AddSingleton<ILocalizationService>(localization);
                    services.AddSingleton<IMenuRegistry>(new MenuRegistry());
                    services.AddSingleton<IGovernanceDiagnosticSink>(governanceSink);
                    services.AddSingleton<IThemeService>(CreateThemeService());
                    HostDiagnosticsRegistration.Add(services, manifest, effectiveOptions);
                    services.AddSingleton<IPluginGovernance>(provider => new PluginGovernance(
                        provider.GetRequiredService<IPluginManager>(),
                        governanceSink,
                        manifest.Manifest,
                        manifest.Diagnostic));
                    services.AddSingleton<SlotDiagnosticsAdapter>();
                    services.AddSingleton<ISlotDiagnostics>(provider =>
                        provider.GetRequiredService<SlotDiagnosticsAdapter>());
                    services.AddSingleton<IPluginCenterHost, PluginCenterHost>();
                },
                args: []);

            if (!shutdown.AttachHost(host))
            {
                // 关停先于宿主登记：宿主从未启动，直接释放即可，不能留给已经结束的关停路径。
                host.Dispose();
                return;
            }

            notifier?.Message("正在启动插件…");
            await host.StartAsync();

            if (shutdown.IsStopped)
                return;

            // 启动完成后刷新一次治理快照：面板与 CLI 读的是同一实例，先有快照再挂窗口。
            host.Services.GetRequiredService<IPluginGovernance>().Refresh();

            IPluginManager pluginManager = host.Services.GetRequiredService<IPluginManager>();
            StartupReport report = host.Services.GetRequiredService<StartupReport>();
            SlotDiagnosticsAdapter slotDiagnostics = host.Services.GetRequiredService<SlotDiagnosticsAdapter>();
            context = new DesktopBootstrapContext(desktop, pluginManager, splash, slotDiagnostics);

            // Host 与 Presentation 共用同一份报告：失败步骤与回滚标记落在同一个按组聚合的视图里。
            notifier?.Message("正在装配界面…");
            await new BootstrapPlanRunner<DesktopBootstrapContext>(PresentationPlan.Create(), report, logger)
                .RunAsync(context, CancellationToken.None);

            Window shellWindow = context.ShellWindow
                ?? throw new InvalidOperationException("PresentationPlan 执行完成但没有取出壳窗体。");

            if (splash is not null)
            {
                long mainDisplayedAt = Stopwatch.GetTimestamp();
                double splashToMain = Stopwatch.GetElapsedTime(splashCreatedAt, mainDisplayedAt).TotalMilliseconds;
                double entryToMain = StartupTiming.MillisecondsSinceProcessEntry();
                Console.Error.WriteLine(
                    $"启动耗时：启动画面创建→主窗体显示={splashToMain.ToString("F1", CultureInfo.InvariantCulture)} 毫秒");
                Console.Error.WriteLine(
                    $"启动耗时：进程入口→主窗体显示={entryToMain.ToString("F1", CultureInfo.InvariantCulture)} 毫秒");
            }

            if (!shutdown.AttachShell(shellWindow))
            {
                DesktopStopPlan.CloseShell(shellWindow);
                return;
            }

            // 主窗体已经显示，通知独立 Welcome 关闭它的启动画面。
            SendLogDirectory(notifier, logDirectory, logFallbackReason);
            notifier?.Ready();

            // Closed 只作兜底：关停动作自己也会关闭壳窗体，ExitArbiter 幂等，已进入关停时不再重复发起。
            shellWindow.Closed += (_, _) => {
                if (!shutdown.IsStopped)
                    _ = StopQuietlyAsync(shutdown, logger);
            };

            DesktopSmokeHooks.CloseAfterDelay(shellWindow);
            DesktopSmokeHooks.Governance(host.Services.GetRequiredService<IPluginGovernance>());
        }
        catch (Exception ex)
        {
            // 失败原因同时写 stderr、日志与 Welcome；进程内模式再把启动画面转为失败提示。
            Console.Error.WriteLine($"启动失败：{ex}");
            logger.LogError(ex, "桌面启动失败。");
            DesktopStopPlan.CloseShell(context?.ShellWindow);
            SendLogDirectory(notifier, logDirectory, logFallbackReason);
            notifier?.Failed(ex.Message);

            if (splash is not null)
            {
                // 壳可能已被显示并关闭，不能把已关闭窗体留在 MainWindow 上，否则经典桌面生命周期会再 Show 一次并抛
                // “Cannot re-show a closed window”；失败时复用启动画面，不另建窗口。
                if (splash.PlatformImpl is not null)
                    desktop.MainWindow = splash;

                DesktopSmokeHooks.CloseAfterDelay(splash);
                splash.ShowFailure(ex, logDirectory, logFallbackReason);
                Environment.ExitCode = 1;
                exitCode = 1;
                Console.Error.WriteLine($"启动画面已转为失败状态：{splash.StatusText}");

                await StopQuietlyAsync(shutdown, logger);
                return;
            }

            // Welcome 模式没有进程内窗口：发完 FAILED 后关停宿主并退出，由 Welcome 显示原因。
            Environment.ExitCode = 1;
            exitCode = 1;
            await StopQuietlyAsync(shutdown, logger);
            desktop.Shutdown(exitCode);
        }

        async Task StopThenShutdownAsync()
        {
            try
            {
                await shutdown.StopAsync();
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "桌面关停未正常完成，继续退出。");
            }
            finally
            {
                lock (shutdownGate)
                    exitAllowed = true;

                desktop.Shutdown(exitCode);
            }
        }
    }

    /// <summary>用 AtomUI 当前主题目录与 TOML 偏好创建主题服务单例。</summary>
    /// <returns>已绑定存储、AtomUI 端口、目录快照与初始选择的主题服务。</returns>
    /// <remarks>
    /// 主题管理器在 Avalonia 初始化后、本方法执行前已可用，因此这里投影 <c>IThemeManager.Themes</c> 并读取一次偏好；
    /// 事件派发走 <see cref="Dispatcher.UIThread.Post(Action, DispatcherPriority)"/>，服务本身不引用 Avalonia。
    /// </remarks>
    private static IThemeService CreateThemeService()
    {
        IThemeManager manager = Application.Current?.GetThemeManager()
            ?? throw new InvalidOperationException("AtomUI 主题管理器尚未初始化，无法注册 IThemeService。");

        var store = TomlThemePreferenceStore.CreateDefault();
        ThemePreferenceState preference = store.Load();
        ThemeOption[] themes = manager.Themes
            .Select(info => new ThemeOption(
                info.Id,
                info.Name,
                string.Equals(info.Id, LyreThemeCatalog.ThemeId, StringComparison.Ordinal)))
            .ToArray();

        return new AtomThemeService(
            store,
            new AtomUiThemeApplyPort(),
            themes,
            new ThemeChoice(preference.ThemeId, preference.Appearance),
            action => Dispatcher.UIThread.Post(action));
    }

    /// <summary>等待唯一一次关停，并把失败收敛为日志；供失败路径与兜底事件共用。</summary>
    /// <param name="shutdown">本次启动的关停收口。</param>
    /// <param name="logger">失败日志出口。</param>
    /// <returns>关停完成的任务；异常在内部记录，不向调用方传播。</returns>
    private static async Task StopQuietlyAsync(DesktopShutdown shutdown, ILogger logger)
    {
        try
        {
            await shutdown.StopAsync();
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "桌面关停失败。");
        }
    }

    private static void SendLogDirectory(
        IWelcomeNotifier? notifier,
        string? logDirectory,
        string? fallbackReason)
    {
        if (notifier is null || string.IsNullOrWhiteSpace(logDirectory))
            return;

        notifier.LogDirectory(logDirectory, fallbackReason);
    }
}
