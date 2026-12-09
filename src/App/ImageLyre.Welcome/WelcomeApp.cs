using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;

namespace ImageLyre.Welcome;

/// <summary>Welcome 的 Avalonia 应用：创建原生启动画面并启动 launcher。</summary>
public sealed class WelcomeApp : Application
{
    internal static int LastExitCode { get; private set; }

    private int _exitCode;
    private WelcomeSplashWindow? _splash;



    /// <inheritdoc />
    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            _splash = new WelcomeSplashWindow();
            desktop.MainWindow = _splash;
            _splash.Opened += async (_, _) => await StartLauncherAsync(_splash);
            _splash.Closed += (_, _) =>
            {
                WelcomeClock.Log("总耗时");
                LastExitCode = _exitCode;
                if (_exitCode != 0)
                    Environment.ExitCode = _exitCode;
                desktop.Shutdown(_exitCode);
            };
        }

        base.OnFrameworkInitializationCompleted();
    }

    private async Task StartLauncherAsync(WelcomeSplashWindow splash)
    {
        WelcomeClock.Log("首帧");
        try
        {
            var launcher = new WelcomeLauncher(
                splash,
                code =>
                {
                    _exitCode = code;
                    LastExitCode = code;
                    if (code != 0)
                        Environment.ExitCode = code;
                });
            await launcher.RunAsync();
        }
        catch (Exception ex)
        {
            _exitCode = 1;
            LastExitCode = 1;
            Environment.ExitCode = 1;
            WelcomeLog.Error("launcher 异常", ex);
            splash.ShowFailure($"启动失败：{ex.Message}");
            Console.Error.WriteLine($"欢迎：launcher 异常：{ex}");
        }
    }
}
