using System.Runtime.CompilerServices;
using AtomUI;
using AtomUI.Desktop.Controls;
using Avalonia;
using Cangming.Logs.NLog;
using ImageLyre.App.Cli;
using ImageLyre.App.Startup;
using ImageLyre.Bootstrap;
using ImageLyre.Bootstrap.Diagnostics;
using ImageLyre.Bootstrap.Startup;
using ImageLyre.Bootstrap.Welcome;
using ImageLyre.Localization;
using ImageLyre.Shell.Theme;
using ImageLyre.Shell.Theme.Preferences;
using ImageLyre.UI.Desktop;
using ImageLyre.UI.Desktop.Localization;
using Microsoft.Extensions.Logging;
using NLog.Extensions.Logging;

namespace ImageLyre.App;

/// <summary>进程入口：先解析命令，再决定走桌面宿主还是 CLI。</summary>
/// <remarks>
/// <para>
/// 命令行参数由 <see cref="StartupOptions.Parse"/> 解析；桌面命令在 <see cref="RunDesktop"/> 里创建本地化服务与日志工厂并启动
/// AtomUI 桌面生命周期，其余命令交给 <see cref="CliHost.RunAsync"/> 并在无界面条件下返回它的退出码。
/// </para>
/// <para>
/// <see cref="Main"/> 本身不引用任何 Avalonia 类型，<see cref="RunDesktop"/> 另加 <see cref="MethodImplOptions.NoInlining"/>
/// 隔离 JIT 期的方法解析，因此 CLI 分支不会初始化 Avalonia，也不会创建窗口。
/// </para>
/// <para>
/// 退出码：CLI 命令按 <see cref="CliHost"/> 的 0/2/1 约定返回，桌面分支返回 Avalonia 经典桌面生命周期的退出码。
/// </para>
/// </remarks>
public static class Program
{
    /// <summary>进程入口。</summary>
    /// <param name="args">命令行参数，原样交给 <see cref="StartupOptions.Parse"/> 与桌面生命周期。</param>
    /// <returns>进程退出码。</returns>
    [STAThread]
    public static int Main(string[] args)
    {
        StartupTiming.MarkProcessEntry();
        BootstrapHostBuilder.SetDefaultHostVersion(
            typeof(Program).Assembly.GetName().Version ?? new Version(1, 0, 0, 0));

        // Welcome 只附加自己的两个参数；先剥离，后续严格白名单才不会把它们当成未知命令。
        WelcomeLaunchArguments launch = WelcomeLaunchArguments.Parse(args);
        WelcomeSession? welcome = null;
        if (launch.Session is { } session)
        {
            WelcomeClient? client = WelcomeClient.TryConnect(session, launch.SplashPid);
            welcome = new WelcomeSession(session.ToString("N"), client);
        }

        TryConfigureUtf8Console();

        StartupOptions options = StartupOptions.Parse(launch.Remaining, sessionMode: welcome is not null);

        if (options.Command == StartupCommand.Desktop)
            return RunDesktop(launch.Remaining, welcome);

        return RunCli(options);
    }

    /// <summary>运行 CLI 命令；文件日志只写 ImageLyre.Cli 目录，stdout 保持命令结果。</summary>
    /// <param name="options">已解析的启动参数。</param>
    /// <returns>CLI 退出码。</returns>
    private static int RunCli(StartupOptions options)
    {
        LoggingSetup logging = CreateLogging(
            "ImageLyre.Cli",
            mirrorDiagnosticsToStderr: options.Command is StartupCommand.Plugins
                or StartupCommand.PluginsCommand or StartupCommand.Platform);
        ILoggerFactory loggerFactory = logging.LoggerFactory;
        try
        {
            var diagnosticsOptions = new SelfCheckDiagnosticsOptions
            {
                LogDirectory = logging.LogDirectory,
                LogDirectoryUnavailableReason = logging.FallbackReason,
                LaunchId = Guid.NewGuid().ToString("N"),
                BuildHash = SelfCheckDiagnostics.ComputeBuildHash(),
                StartupReportPath = new StartupPayloadStore().FilePath,
                RawArguments = options.RawArguments,
            };
            return CliHost.RunAsync(
                options,
                Console.Out,
                Console.Error,
                CancellationToken.None,
                loggerFactory,
                diagnosticsOptions).GetAwaiter().GetResult();
        }
        finally
        {
            FlushLogging();
            loggerFactory.Dispose();
        }
    }

    /// <summary>把控制台输出固定为 UTF-8，避免随系统代码页漂移。</summary>
    /// <remarks>
    /// <para>
    /// CLI 输出含中文且被 Agent 直接读取，若跟随控制台代码页（例如 936），在 UTF-8 终端里会变成乱码，
    /// 与 CLI 契约「不依赖 locale 与 TTY」冲突；桌面分支的启动日志同样写 stderr，统一成 UTF-8 后
    /// 冒烟脚本与现场排障读到的是同一份编码。
    /// </para>
    /// <para>
    /// 无控制台时（双击启动、管道已关闭）设置编码会抛 <see cref="IOException"/> 或
    /// <see cref="System.Security.SecurityException"/>，忽略即可：此时没有输出目标，编码也无意义。
    /// </para>
    /// </remarks>
    private static void TryConfigureUtf8Console()
    {
        try
        {
            var utf8 = new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
            Console.OutputEncoding = utf8;
            Console.InputEncoding = utf8;
        }
        catch (IOException)
        {
            // 没有控制台，保持默认。
        }
        catch (System.Security.SecurityException)
        {
            // 受限于宿主策略，保持默认。
        }
    }

    /// <summary>创建本地化服务与日志工厂，启动 AtomUI 桌面宿主。</summary>
    /// <param name="args">原样传给 Avalonia 生命周期的命令行参数。</param>
    /// <returns>Avalonia 经典桌面生命周期的退出码。</returns>
    /// <remarks>
    /// <para>
    /// 单独成方法并禁止内联，是为了让 <see cref="Main"/> 的 CLI 分支在 JIT 期也不必解析 Avalonia 与 AtomUI 的类型引用，
    /// 从而把“无界面分支不初始化 Avalonia”固定在代码形状上，而不只依赖运行期恰好没有走到这一支。
    /// AtomUI 的控件包与设计语言登记在 <see cref="DesktopEntry.ConfigureAtomUI"/>，本方法只把它接进 AppBuilder，
    /// 便于测试与替换；NLog 工厂由组合根本方法创建并在桌面生命周期结束后刷新、释放。
    /// </para>
    /// <para>
    /// 主题在同一个 <c>UseAtomUI</c> 回调里按“注册主题包 → 指定首帧选择 → 挂提交日志”的顺序接线，
    /// 三件事都发生在 <c>StartWithClassicDesktopLifetime</c> 之前，因此首个可见帧已经是 Lyre Lab；
    /// 不允许先挂 Daybreak Blue 再在生命周期回调里补切，那会在首帧暴露默认主题。
    /// </remarks>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static int RunDesktop(string[] args, WelcomeSession? welcome)
    {
        LoggingSetup logging = CreateLogging("ImageLyre", mirrorDiagnosticsToStderr: true);
        ILoggerFactory loggerFactory = logging.LoggerFactory;
        try
        {
            var localization = new LocalizationService();
            localization.AddSource(new AppStringSource());
            StartupTiming.Mark("本地化与日志工厂已就绪");
            var diagnosticsOptions = new SelfCheckDiagnosticsOptions
            {
                LogDirectory = logging.LogDirectory,
                LogDirectoryUnavailableReason = logging.FallbackReason,
                LaunchId = Guid.NewGuid().ToString("N"),
                SessionId = welcome?.SessionId,
                WelcomeSessionAssociated = welcome is not null,
                BuildHash = SelfCheckDiagnostics.ComputeBuildHash(),
                StartupReportPath = new StartupPayloadStore().FilePath,
                RawArguments = args,
            };

            // ponytail: 单文件同步读，缺失/损坏由存储层回落默认；读偏好必须早于 AppBuilder，不能等宿主启动后补切。
            ThemePreferenceState preference = TomlThemePreferenceStore.CreateDefault().Load();
            StartupTiming.Mark("主题偏好已读取");

            AppBuilder builder = AppBuilder.Configure<App>(
                    () => new App(localization, loggerFactory, welcome, diagnosticsOptions))
                .UseAtomUIPlatformDetect(AtomUIWindowingPlatform.Auto)
                .UseAtomUI(atomUI =>
                {
                    DesktopEntry.ConfigureAtomUI(atomUI);
                    // 主题包先注册，WithInitialTheme 才能按 Id 解析；选择在首帧前编译，不先挂默认主题再补切。
                    LyreThemeCatalog.Register(atomUI);
                    atomUI.WithInitialTheme(LyreThemeCatalog.CreateSelection(preference));
                    LyreThemeCatalog.LogCommitOnStartup(atomUI);
                });
            StartupTiming.Mark("AppBuilder 已配置");

            return builder.StartWithClassicDesktopLifetime(args);
        }
        finally
        {
            FlushLogging();
            loggerFactory.Dispose();
        }
    }

    /// <summary>在进程退出前刷新 NLog 异步队列；失败不阻断退出。</summary>
    private static void FlushLogging()
    {
        try
        {
            NLog.LogManager.Flush(TimeSpan.FromSeconds(2));
        }
        catch
        {
            // 日志刷新失败不改变进程退出码。
        }
    }

    /// <summary>创建所属进程的 NLog 工厂并装配 cangming 默认文件管线。</summary>
    /// <param name="application">进程日志应用名，决定默认目录。</param>
    /// <returns>组合根持有的日志工厂；装配失败时返回空工厂，绝不阻断启动。</returns>
    /// <remarks>
    /// <para>
    /// `LYRE_LOG_DIR` 显式指定目录时直接使用该目录；未指定时由 <see cref="DefaultLogging"/> 解析
    /// <c>%LocalAppData%\\&lt;application&gt;\\logs</c>，目录不可写则回退临时目录。
    /// 桌面与 CLI 使用不同 application，避免两个进程争同一份 CSV 与轮转锁。
    /// </para>
    /// <para>
    /// 日志管线是诊断设施而不是启动前置条件：工厂创建、目录解析或 NLog 装配失败都只向 stderr 留一行，
    /// 返回的工厂仍可交给 Bootstrap，Bootstrap 的兼容守卫会保证 <c>LogHub</c> 可用。
    /// </para>
    /// </remarks>
    private static LoggingSetup CreateLogging(string application, bool mirrorDiagnosticsToStderr = false)
    {
        ILoggerFactory loggerFactory;
        try
        {
            loggerFactory = LoggerFactory.Create(builder => builder.AddNLog());
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"日志工厂创建失败：{ex.GetType().Name}：{ex.Message}");
            return new LoggingSetup(
                Microsoft.Extensions.Logging.Abstractions.NullLoggerFactory.Instance,
                null,
                $"日志工厂创建失败：{ex.GetType().Name}：{ex.Message}");
        }

        string? configuredDirectory = Environment.GetEnvironmentVariable("LYRE_LOG_DIR");
        string expectedDirectory = string.IsNullOrWhiteSpace(configuredDirectory)
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), application, "logs")
            : configuredDirectory;
        var options = new LogDefaultOptions(
            Directory: string.IsNullOrWhiteSpace(configuredDirectory) ? null : configuredDirectory);
        string? logDirectory = null;
        string? fallbackReason = null;
        try
        {
            string directory = DefaultLogging.Initialize(application, loggerFactory, options);
            logDirectory = directory;
            if (!string.Equals(
                Path.GetFullPath(directory),
                Path.GetFullPath(expectedDirectory),
                StringComparison.OrdinalIgnoreCase))
            {
                fallbackReason = $"日志目录不可用，已回退到临时目录：{directory}";
            }

            if (mirrorDiagnosticsToStderr)
                MirrorDiagnosticsToStderr();
            loggerFactory.CreateLogger("ImageLyre.Logging").LogInformation("日志目录：{Directory}", directory);
        }
        catch (Exception ex)
        {
            // ponytail: 日志装配失败只记录诊断；等组合根有专门的支持包/自检通道后改为结构化上报。
            Console.Error.WriteLine($"日志管线初始化失败：{ex.GetType().Name}：{ex.Message}");
            fallbackReason = $"日志管线初始化失败：{ex.GetType().Name}：{ex.Message}";
        }

        return new LoggingSetup(loggerFactory, logDirectory, fallbackReason);
    }

    private sealed record LoggingSetup(
        ILoggerFactory LoggerFactory,
        string? LogDirectory,
        string? FallbackReason);

    /// <summary>把 NLog 事件同时写到 stderr，保住桌面与插件 CLI 的现场诊断与冒烟文本。</summary>
    /// <remarks>
    /// 只给会启动 Host 的分支启用：`--version`/`--help` 不写 stderr，stdout 仍只含命令结果。
    /// 这不是另一套日志工厂，而是 DefaultLogging 配置上的附加 Target；失败时保持文件日志继续工作。
    /// </remarks>
    private static void MirrorDiagnosticsToStderr()
    {
        try
        {
            NLog.Config.LoggingConfiguration? config = NLog.LogManager.Configuration;
            if (config is null)
                return;

            var target = new NLog.Targets.ColoredConsoleTarget("LyreStderr")
            {
                StdErr = true,
                Layout = "${message}",
            };
            config.AddTarget(target);
            config.AddRuleForAllLevels(target);
            NLog.LogManager.ReconfigExistingLoggers();
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"日志 stderr 镜像装配失败：{ex.GetType().Name}：{ex.Message}");
        }
    }
}
