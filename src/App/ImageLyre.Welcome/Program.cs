using System.Text;
using Avalonia;

namespace ImageLyre.Welcome;

/// <summary>独立启动画面进程入口；三端使用 Avalonia 原生窗口与命名管道。</summary>
internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        WelcomeClock.MarkEntry();
        TryConfigureUtf8Console();
        int exitCode = AppBuilder.Configure<WelcomeApp>()
            .UsePlatformDetect()
            .StartWithClassicDesktopLifetime(args);
        return WelcomeApp.LastExitCode != 0
                   ? WelcomeApp.LastExitCode
                   : exitCode != 0
                       ? exitCode
                       : Environment.ExitCode;
    }

    private static void TryConfigureUtf8Console()
    {
        try
        {
            Console.OutputEncoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
        }
        catch (IOException)
        {
            // 没有控制台时保持默认，不影响启动。
        }
        catch (System.Security.SecurityException)
        {
            // 受宿主策略限制时保持默认。
        }
    }
}
