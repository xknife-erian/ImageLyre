using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Cangming.PicoPlugins.Core;
using ImageLyre.Bootstrap;
using ImageLyre.Bootstrap.Startup;
using ImageLyre.Contracts;
using ImageLyre.Contracts.Governance;
using ImageLyre.Governance;
using ImageLyre.Shell.Contracts.Menus;
using ImageLyre.Shell.Menus;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace ImageLyre.Presentation.Desktop.Startup;

/// <summary>桌面启动的宿主入口：创建欢迎窗、构建并启动 Generic Host，再在 UI 线程执行 PresentationPlan。</summary>
/// <remarks>
/// <para>
/// 执行顺序固定为四段：显示欢迎窗 → 构建并启动 Host（注册本地化与菜单注册表）→ 用共享执行器跑 PresentationPlan →
/// 挂上冒烟回调与兜底关停。欢迎窗先于 Host 启动出现，是因为它只依赖本地化，可以在插件启动期覆盖空窗；
/// 取壳与附着必须在 Host 启动之后，因为它们依赖插件产物。
/// </para>
/// <para>
/// 线程：本方法由 <c>App.OnFrameworkInitializationCompleted</c> 在 UI 线程调用，欢迎窗创建与 <c>MainWindow</c> 赋值发生在第一个
/// <c>await</c> 之前，因此经典桌面生命周期仍能显示它；<c>Task.Yield</c> 之后的宿主启动与 PresentationPlan 都在主循环启动后的
/// UI 线程上执行，启动失败时的关窗不会再触发主循环启动前的退出。
/// </para>
/// <para>
/// 关停：<see cref="IClassicDesktopStyleApplicationLifetime.ShutdownRequested"/> 先取消本次退出，等待
/// <see cref="DesktopShutdown.StopAsync"/> 完成后才再次调用 <c>Shutdown()</c>，因此进程不会先于插件停止退出；
/// 取消后的重入由 <c>exitAllowed</c> 放行。<c>desktop.Exit</c> 与主窗体 <c>Closed</c> 只作兜底，触发同一个可等待的关停。
/// </para>
/// <para>
/// 失败：任何启动期异常都先用执行器的报告定位失败步骤，再关闭已构造的壳窗体、关停宿主，把原因写 stderr 与日志并显示在欢迎窗上；
/// <see cref="StepOutcome.Degraded"/> 由执行器记录后继续，不阻断主窗体显示。
/// </para>
/// </remarks>
public static class DesktopStartup
{
    /// <summary>在 UI 线程上启动桌面宿主、装配主窗体并接管桌面生命周期。</summary>
    /// <param name="desktop">经典桌面生命周期，用于替换 <see cref="IClassicDesktopStyleApplicationLifetime.MainWindow"/> 与订阅退出。</param>
    /// <param name="localization">本次启动共用的本地化服务，欢迎窗、壳与 Feature 都从它取文案。</param>
    /// <param name="loggerFactory">宿主日志工厂，由 App 创建并传入，Bootstrap 用它初始化日志门面。</param>
    /// <returns>启动编排完成的任务；所有启动期异常在内部处理，不向调用方传播。</returns>
    /// <exception cref="ArgumentNullException">任一参数为 <see langword="null"/>。</exception>
    /// <remarks>
    /// 欢迎窗在第一个 <c>await</c> 之前创建并挂到 <see cref="IClassicDesktopStyleApplicationLifetime.MainWindow"/>，
    /// 因此调用方必须以同步方式进入本方法（fire-and-forget 也可），不能先等待别的异步动作再转交，
    /// 否则经典桌面生命周期会先显示一个空桌面。
    /// </remarks>
    public static async Task RunAsync(
        IClassicDesktopStyleApplicationLifetime desktop,
        ILocalizationService localization,
        ILoggerFactory loggerFactory)
    {
        ArgumentNullException.ThrowIfNull(desktop);
        ArgumentNullException.ThrowIfNull(localization);
        ArgumentNullException.ThrowIfNull(loggerFactory);

        ILogger logger = loggerFactory.CreateLogger("ImageLyre.Presentation.Desktop.DesktopStartup");
        var shutdown = new DesktopShutdown(loggerFactory);

        // ShutdownRequested 先取消退出再等待关停；exitAllowed 只由“关停完成后的再次 Shutdown”使用，避免递归取消。
        var shutdownGate = new Lock();
        bool stopping = false;
        bool exitAllowed = false;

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

        var welcome = new WelcomeWindow(localization);
        desktop.MainWindow = welcome;             // 不显式 Show：经典桌面生命周期会显示它

        // 让经典桌面生命周期先显示欢迎窗并进入主循环，再开始 Host 与 Presentation 的异步工作；
        // 否则启动期失败的关窗可能发生在主循环之前，被当成“最后一个窗口关闭”而提前结束进程。
        await Task.Yield();

        // 启动期间桌面可能已经退出：门闩已钉在 Stopped，这里不能再建宿主或窗口。
        if (!shutdown.TryBegin())
            return;

        DesktopBootstrapContext? context = null;
        try
        {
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
                    services.AddSingleton(manifest);
                    services.AddSingleton<IPluginGovernance>(provider => new PluginGovernance(
                        provider.GetRequiredService<IPluginManager>(),
                        governanceSink,
                        manifest.Manifest,
                        manifest.Diagnostic));
                },
                args: []);

            if (!shutdown.AttachHost(host))
            {
                // 关停先于宿主登记：宿主从未启动，直接释放即可，不能留给已经结束的关停路径。
                host.Dispose();
                return;
            }

            await host.StartAsync();

            if (shutdown.IsStopped)
                return;

            // 启动完成后刷新一次治理快照：面板与 CLI 读的是同一实例，先有快照再挂窗口。
            host.Services.GetRequiredService<IPluginGovernance>().Refresh();

            IPluginManager pluginManager = host.Services.GetRequiredService<IPluginManager>();
            StartupReport report = host.Services.GetRequiredService<StartupReport>();
            context = new DesktopBootstrapContext(desktop, pluginManager, welcome);

            // Host 与 Presentation 共用同一份报告：失败步骤与回滚标记落在同一个按组聚合的视图里。
            await new BootstrapPlanRunner<DesktopBootstrapContext>(PresentationPlan.Create(), report, logger)
                .RunAsync(context, CancellationToken.None);

            Window shellWindow = context.ShellWindow
                ?? throw new InvalidOperationException("PresentationPlan 执行完成但没有取出壳窗体。");

            if (!shutdown.AttachShell(shellWindow))
            {
                DesktopStopPlan.CloseShell(shellWindow);
                return;
            }

            // Closed 只作兜底：关停动作自己也会关闭壳窗体，ExitArbiter 幂等，已进入关停时不再重复发起。
            shellWindow.Closed += (_, _) => {
                if (!shutdown.IsStopped)
                    _ = StopQuietlyAsync(shutdown, logger);
            };

            DesktopSmokeHooks.CloseAfterDelay(shellWindow);
            DesktopSmokeHooks.OpenMenu(shellWindow);
            DesktopSmokeHooks.SwitchLanguage(shellWindow, localization);
            DesktopSmokeHooks.Governance(host.Services.GetRequiredService<IPluginGovernance>());
        }
        catch (Exception ex)
        {
            // T13：Host 已启动但取壳失败时，先关闭壳再停插件，不能留下半启动进程。
            // 失败原因同时写 stderr 与日志，命令行冒烟与诊断能看到；WinExe 双击仍可能丢 stderr。
            Console.Error.WriteLine($"启动失败：{ex}");
            logger.LogError(ex, "桌面启动失败。");
            DesktopStopPlan.CloseShell(context?.ShellWindow);

            // 失败界面的宿主是欢迎窗：壳可能已被显示并关闭，不能把已关闭窗体留在 MainWindow 上，
            // 否则经典桌面生命周期启动时会对它再 Show 一次并抛“Cannot re-show a closed window”。
            if (welcome.PlatformImpl is not null)
                desktop.MainWindow = welcome;

            await StopQuietlyAsync(shutdown, logger);
            DesktopSmokeHooks.CloseAfterDelay(welcome);
            welcome.ShowFailure(ex);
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

                desktop.Shutdown();
            }
        }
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
}
