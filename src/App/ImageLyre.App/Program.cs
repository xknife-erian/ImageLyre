using System.Runtime.CompilerServices;
using AtomUI;
using AtomUI.Desktop.Controls;
using Avalonia;
using ImageLyre.App.Cli;
using ImageLyre.App.Startup;
using ImageLyre.Bootstrap.Startup;
using ImageLyre.Bootstrap.Welcome;
using ImageLyre.Localization;
using ImageLyre.Presentation.Desktop;
using ImageLyre.Presentation.Desktop.Localization;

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

        return CliHost.RunAsync(options, Console.Out, Console.Error, CancellationToken.None).GetAwaiter().GetResult();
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
    /// 单独成方法并禁止内联，是为了让 <see cref="Main"/> 的 CLI 分支在 JIT 期也不必解析 Avalonia 与 AtomUI 的类型引用，
    /// 从而把“无界面分支不初始化 Avalonia”固定在代码形状上，而不只依赖运行期恰好没有走到这一支。
    /// AtomUI 的控件包与设计语言登记在 <see cref="DesktopEntry.ConfigureAtomUI"/>，本方法只把它接进 AppBuilder，
    /// 便于测试与替换；日志工厂交给 Presentation 建立 Host 之用，本身不持有可释放资源。
    /// </remarks>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static int RunDesktop(string[] args, WelcomeSession? welcome)
    {
        var localization = new LocalizationService();
        localization.AddSource(new AppStringSource());
        var loggerFactory = new StderrLoggerFactory(Console.Error);
        StartupTiming.Mark("本地化与日志工厂已就绪");

        AppBuilder builder = AppBuilder.Configure<App>(() => new App(localization, loggerFactory, welcome))
            .UseAtomUIPlatformDetect(AtomUIWindowingPlatform.Auto)
            .UseAtomUI(DesktopEntry.ConfigureAtomUI);
        StartupTiming.Mark("AppBuilder 已配置");

        return builder.StartWithClassicDesktopLifetime(args);
    }
}
