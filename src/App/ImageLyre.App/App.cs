using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using ImageLyre.Bootstrap.Startup;
using ImageLyre.Bootstrap.Diagnostics;
using ImageLyre.Bootstrap.Welcome;
using ImageLyre.Contracts;
using ImageLyre.UI.Desktop.Startup;
using Microsoft.Extensions.Logging;

namespace ImageLyre.App;

/// <summary>ImageLyre 的 Avalonia 应用：只把桌面生命周期、本地化与日志出口转交给 Presentation 的桌面入口。</summary>
/// <remarks>
/// <para>
/// 宿主分派在 <see cref="Program.Main"/> 完成，本类因此只在桌面分支被构造；桌面编排全部由
/// <see cref="DesktopStartup.RunAsync"/> 承担，本类不持有编排状态，也不引用 Bootstrap 或任何插件类型。
/// </para>
/// <para>
/// 转交是 fire-and-forget：<see cref="DesktopStartup.RunAsync"/> 在内部捕获全部启动期异常，
/// 正常路径等壳窗口就绪后再挂主窗体，失败路径把启动画面转为失败提示；不会把未观察的任务异常留给进程。
/// </para>
/// </remarks>
public sealed partial class App : Application
{
    private readonly ILocalizationService _localization;
    private readonly ILoggerFactory _loggerFactory;
    private readonly WelcomeSession? _welcome;
    private readonly SelfCheckDiagnosticsOptions? _diagnosticsOptions;

    /// <summary>创建应用实例。</summary>
    /// <param name="localization">本地化服务，主界面与启动画面共用同一实例。</param>
    /// <param name="loggerFactory">宿主日志工厂，转交给 Presentation 用于构建 Generic Host。</param>
    /// <param name="welcome">Welcome 拉起的会话；调试直连为 <see langword="null"/>。</param>
    /// <param name="diagnosticsOptions">宿主自检与启动载荷共享的环境选项；为 <see langword="null"/> 时由 Presentation 使用默认值。</param>
    /// <exception cref="ArgumentNullException"><paramref name="localization"/> 或 <paramref name="loggerFactory"/> 为 <see langword="null"/>。</exception>
    public App(
        ILocalizationService localization,
        ILoggerFactory loggerFactory,
        WelcomeSession? welcome = null,
        SelfCheckDiagnosticsOptions? diagnosticsOptions = null)
    {
        ArgumentNullException.ThrowIfNull(localization);
        ArgumentNullException.ThrowIfNull(loggerFactory);

        _localization = localization;
        _loggerFactory = loggerFactory;
        _welcome = welcome;
        _diagnosticsOptions = diagnosticsOptions;
        StartupTiming.Mark("App 已构造");
    }

    /// <inheritdoc />
    /// <remarks>
    /// 本方法只判断生命周期类型并转交桌面入口，不创建窗口、不启动宿主；<c>base</c> 调用保持在最后，
    /// 因为 AtomUI 的源生成代码依赖基类在生命周期完成后补本地化与启动图宿主。
    /// </remarks>
    public override void OnFrameworkInitializationCompleted()
    {
        StartupTiming.Mark("生命周期回调开始");
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            _ = DesktopStartup.RunAsync(desktop, _localization, _loggerFactory, _welcome, _diagnosticsOptions);

        base.OnFrameworkInitializationCompleted();
    }
}
