using System.Diagnostics;
using System.IO.Pipes;
using System.Text;
using Avalonia.Threading;
using ImageLyre.Bootstrap.Welcome;

namespace ImageLyre.Welcome;

/// <summary>拉起 App、托管命名管道并把 READY/FAILED 转成启动画面的状态。</summary>
/// <remarks>
/// Welcome 是管道服务端，App 是客户端；连接失败或对端提前退出都只影响画面，不改变主进程自身的启动逻辑。
/// 失败窗口保留到用户退出；`LYRE_SMOKE_CLOSE_MS` 可让命令行冒烟自动关闭它。
/// </remarks>
internal sealed class WelcomeLauncher
{
    private static readonly TimeSpan s_connectTimeout = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan s_readTimeout = TimeSpan.FromSeconds(30);

    private readonly WelcomeSplashWindow _splash;
    private readonly Action<int> _setExitCode;
    private WelcomeLogLocation? _logLocation;

    internal WelcomeLauncher(WelcomeSplashWindow splash, Action<int> setExitCode)
    {
        ArgumentNullException.ThrowIfNull(splash);
        ArgumentNullException.ThrowIfNull(setExitCode);
        _splash = splash;
        _setExitCode = setExitCode;
    }

    internal async Task RunAsync()
    {
        string appPath = ResolveAppPath();
        if (!File.Exists(appPath))
        {
            Fail($"启动失败：找不到主程序 {appPath}");
            return;
        }

        string session = Guid.NewGuid().ToString("N");
        string pipeName = WelcomeProtocol.PipeName(session);
        using var server = new NamedPipeServerStream(
            pipeName,
            PipeDirection.In,
            1,
            PipeTransmissionMode.Byte,
            PipeOptions.Asynchronous);

        using Process process = StartApp(appPath, session);
        Console.Error.WriteLine($"欢迎：已拉起主进程 pid={process.Id}，session={session}");

        Task connectTask = server.WaitForConnectionAsync();
        Task exitTask = process.WaitForExitAsync();
        Task completed = await Task.WhenAny(connectTask, exitTask, Task.Delay(s_connectTimeout));

        if (completed == exitTask)
        {
            await FailEarlyAsync(process, "主进程在连接启动通道前退出");
            return;
        }

        if (completed != connectTask)
        {
            Fail("启动失败：主进程未在超时内连接启动通道");
            return;
        }

        await connectTask;
        await ReadMessagesAsync(server, process);
    }

    private async Task ReadMessagesAsync(NamedPipeServerStream server, Process process)
    {
        using var reader = new StreamReader(
            server,
            new UTF8Encoding(encoderShouldEmitUTF8Identifier: false),
            detectEncodingFromByteOrderMarks: false,
            leaveOpen: true);

        while (true)
        {
            Task<string?> readTask = reader.ReadLineAsync();
            Task completed = await Task.WhenAny(readTask, process.WaitForExitAsync(), Task.Delay(s_readTimeout));
            if (completed != readTask)
            {
                await FailEarlyAsync(process, "主进程提前退出或启动消息超时");
                return;
            }

            string? line = await readTask;
            if (line is null)
            {
                await FailEarlyAsync(process, "主进程提前退出");
                return;
            }

            if (string.Equals(line, WelcomeProtocol.Ready, StringComparison.Ordinal))
            {
                WelcomeClock.Log("READY");
                _setExitCode(0);
                Dispatcher.UIThread.Post(() => _splash.Close());
                return;
            }

            if (line.StartsWith(WelcomeProtocol.LogDirectoryPrefix, StringComparison.Ordinal))
            {
                if (WelcomeProtocol.TryParseLogDirectoryLine(line, out WelcomeLogLocation? location) &&
                    location is not null)
                {
                    _logLocation = location;
                }

                continue;
            }

            if (line.StartsWith(WelcomeProtocol.FailedPrefix, StringComparison.Ordinal))
            {
                string reason = WelcomeProtocol.Decode(line[WelcomeProtocol.FailedPrefix.Length..]);
                Fail($"启动失败：{(string.IsNullOrWhiteSpace(reason) ? "主进程报告失败" : reason)}");
                await LogExitAsync(process);
                return;
            }

            if (line.StartsWith(WelcomeProtocol.MessagePrefix, StringComparison.Ordinal))
            {
                string message = WelcomeProtocol.Decode(line[WelcomeProtocol.MessagePrefix.Length..]);
                if (!string.IsNullOrWhiteSpace(message))
                {
                    Console.Error.WriteLine($"欢迎：状态={message}");
                    Dispatcher.UIThread.Post(() => _splash.SetStatus(message));
                }
            }
        }
    }

    private async Task FailEarlyAsync(Process process, string reason)
    {
        try
        {
            await process.WaitForExitAsync();
        }
        catch
        {
            // 进程查询失败不改变失败展示。
        }

        string suffix = process.HasExited ? $"（退出码 {process.ExitCode}）" : string.Empty;
        Fail($"启动失败：{reason}{suffix}");
    }

    private static async Task LogExitAsync(Process process)
    {
        try
        {
            await process.WaitForExitAsync();
            Console.Error.WriteLine($"欢迎：主进程退出码={process.ExitCode}");
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"欢迎：读取主进程退出码失败：{ex.GetType().Name}：{ex.Message}");
        }
    }

    private void Fail(string reason)
    {
        WelcomeLog.Error(reason);
        Console.Error.WriteLine($"欢迎：{reason}");
        _setExitCode(1);
        WelcomeStartupSummary summary = WelcomeProtocol.ReadStartupSummary();
        string? logDirectory = _logLocation?.LogDirectory ?? summary.LogDirectory;
        string? fallbackReason = _logLocation?.FallbackReason ?? summary.LogDirectoryFallbackReason;
        string detail = WelcomeProtocol.FormatFailureDetail(summary, logDirectory, fallbackReason);
        Dispatcher.UIThread.Post(() => _splash.ShowFailure(reason, detail, logDirectory));
    }

    private static Process StartApp(string appPath, string session)
    {
        var startInfo = new ProcessStartInfo(appPath)
        {
            WorkingDirectory = Path.GetDirectoryName(appPath) ?? AppContext.BaseDirectory,
            UseShellExecute = false,
        };
        startInfo.ArgumentList.Add(WelcomeProtocol.SessionOption);
        startInfo.ArgumentList.Add(session);
        startInfo.ArgumentList.Add(WelcomeProtocol.SplashPidOption);
        startInfo.ArgumentList.Add(Environment.ProcessId.ToString(System.Globalization.CultureInfo.InvariantCulture));

        return Process.Start(startInfo)
            ?? throw new InvalidOperationException("无法创建主进程。");
    }

    private static string ResolveAppPath()
    {
        string? configured = Environment.GetEnvironmentVariable("LYRE_APP_PATH");
        if (!string.IsNullOrWhiteSpace(configured))
        {
            if (Path.IsPathRooted(configured))
                return configured;

            string besideWelcome = Path.Combine(AppContext.BaseDirectory, configured);
            if (File.Exists(besideWelcome))
                return besideWelcome;

            string besideWorkingDirectory = Path.Combine(Directory.GetCurrentDirectory(), configured);
            return File.Exists(besideWorkingDirectory)
                       ? besideWorkingDirectory
                       : Path.GetFullPath(configured);
        }

        string besideApp = Path.Combine(AppContext.BaseDirectory, "ImageLyre.App.exe");
        if (File.Exists(besideApp))
            return besideApp;

        // 调试 profile 把工作目录指向 App 输出；正常发布时 Welcome 与 App 同目录。
        return Path.Combine(Directory.GetCurrentDirectory(), "ImageLyre.App.exe");
    }
}
