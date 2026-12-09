using System.Diagnostics;
using System.Globalization;
using System.Text;
using FluentAssertions;
using ImageLyre.App.Startup;
using Xunit;

namespace ImageLyre.App.Tests;

/// <summary>守住组合根的文件日志：CLI 的 stdout 只有结果，文件里必须出现进程名与命令日志。</summary>
public sealed class LoggingPipelineTests
{
    private static readonly string s_expectedVersion =
        typeof(StartupOptions).Assembly.GetName().Version?.ToString() ?? "0.0.0.0";

    [Fact(DisplayName = "1.--version 启动 NLog 后 stdout 保持单行，文件日志写入 ImageLyre.Cli")]
    public async Task Test001()
    {
        using var scope = new LogScope();

        AppRun run = await RunAppAsync(scope.LogDirectory, "--version");

        run.ExitCode.Should().Be(0, run.AllOutput);
        run.StandardOutput.Should().Be($"ImageLyre {s_expectedVersion}{Environment.NewLine}");
        run.StandardError.Should().BeEmpty();

        string[] csvFiles = Directory.GetFiles(scope.LogDirectory, "*.csv", SearchOption.AllDirectories);
        csvFiles.Should().ContainSingle("CLI 必须落一份 CSV 日志");
        File.ReadAllText(csvFiles[0]).Should().Contain("ImageLyre.Cli");
    }

    private static async Task<AppRun> RunAppAsync(string logDirectory, params string[] arguments)
    {
        string app = Path.Combine(AppContext.BaseDirectory, "ImageLyre.App.dll");
        File.Exists(app).Should().BeTrue($"需要先构建 App：{app}");

        var startInfo = new ProcessStartInfo("dotnet")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };
        startInfo.Environment["LYRE_LOG_DIR"] = logDirectory;
        startInfo.ArgumentList.Add(app);
        foreach (string argument in arguments)
            startInfo.ArgumentList.Add(argument);

        using Process process = Process.Start(startInfo)
            ?? throw new InvalidOperationException("无法启动 ImageLyre.App 子进程。");
        Task<string> outputTask = process.StandardOutput.ReadToEndAsync();
        Task<string> errorTask = process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync(TestContext.Current.CancellationToken);

        return new AppRun(process.ExitCode, await outputTask, await errorTask);
    }

    private sealed record AppRun(int ExitCode, string StandardOutput, string StandardError)
    {
        internal string AllOutput => StandardOutput + "\n" + StandardError;
    }

    private sealed class LogScope : IDisposable
    {
        internal LogScope()
        {
            LogDirectory = Path.Combine(
                AppContext.BaseDirectory, "log-tests", Guid.NewGuid().ToString("N", CultureInfo.InvariantCulture));
            System.IO.Directory.CreateDirectory(LogDirectory);
        }

        internal string LogDirectory { get; }

        public void Dispose()
        {
            try
            {
                if (System.IO.Directory.Exists(LogDirectory))
                    System.IO.Directory.Delete(LogDirectory, recursive: true);
            }
            catch (IOException)
            {
                // 临时目录清理失败不影响用例结论。
            }
            catch (UnauthorizedAccessException)
            {
                // 同上。
            }
        }
    }
}
