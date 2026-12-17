using FluentAssertions;
using ImageLyre.App.Cli;
using ImageLyre.App.Startup;
using ImageLyre.Bootstrap.Diagnostics;
using ImageLyre.Contracts.Governance;
using Microsoft.Extensions.DependencyInjection;
using System.Diagnostics;
using System.Text.Json;
using Xunit;

namespace ImageLyre.App.Tests;

/// <summary>守住 CLI 三条命令的输出、退出码、stderr 分流与参数错误回显。</summary>
public sealed class CliHostTests
{
    private static readonly string s_expectedVersion =
        typeof(StartupOptions).Assembly.GetName().Version?.ToString() ?? "0.0.0.0";

    #region 成功命令

    [Fact(DisplayName = "1.--version 输出产品名与程序集版本并返回 0，stderr 为空")]
    public async Task Test001()
    {
        // Arrange
        var output = new StringWriter();
        var error = new StringWriter();

        // Act
        int exitCode = await CliHost.RunAsync(
            StartupOptions.Parse(["--version"]),
            output,
            error,
            CancellationToken.None);

        // Assert
        exitCode.Should().Be(0);
        output.ToString().Should().Be($"ImageLyre {s_expectedVersion}{Environment.NewLine}");
        error.ToString().Should().BeEmpty();
    }

    [Fact(DisplayName = "2.--help 列出三条命令与 0/1/2 退出码并返回 0")]
    public async Task Test002()
    {
        // Arrange
        var output = new StringWriter();
        var error = new StringWriter();

        // Act
        int exitCode = await CliHost.RunAsync(
            StartupOptions.Parse(["--help"]),
            output,
            error,
            CancellationToken.None);

        // Assert
        exitCode.Should().Be(0);
        string text = output.ToString();
        text.Should().Contain("--version");
        text.Should().Contain("--plugins");
        text.Should().Contain("--help");
        text.Should().Contain("  0  命令执行成功");
        text.Should().Contain("  1  运行期失败（例如插件启动失败）");
        text.Should().Contain("  2  未知或冲突的命令行参数");
        error.ToString().Should().BeEmpty();
    }

    [Fact(DisplayName = "3.--plugins 列出壳、两个能力插件、动作条件、命令、键表与分发模块及故障样本并返回 0，诊断日志只走 stderr")]
    public async Task Test003()
    {
        // Arrange
        var output = new StringWriter();
        var error = new StringWriter();

        // Act
        int exitCode = await CliHost.RunAsync(
            StartupOptions.Parse(["--plugins"]),
            output,
            error,
            CancellationToken.None);

        // Assert
        exitCode.Should().Be(0);
        string text = output.ToString();
        text.Should().Contain("Id: lyre.shell.workbench");
        text.Should().Contain("名称: 工作台壳");
        text.Should().Contain("Id: lyre.capability.platform");
        text.Should().Contain("名称: 平台能力");
        text.Should().Contain("Id: lyre.capability.performance");
        text.Should().Contain("名称: 性能监控");
        text.Should().Contain("Id: lyre.module.keybindings");
        text.Should().Contain("名称: 快捷键键表");
        text.Should().Contain("Id: lyre.module.keybindingdispatch");
        text.Should().Contain("名称: 快捷键分发");
        text.Should().Contain("Id: lyre.test.broken");
        text.Should().Contain("名称: 故障样本");
        text.Should().Contain("状态: Failed");
        text.Should().Contain("状态: Running");
        text.Should().Contain("Feature: 否");
        text.Should().Contain("共 10 个插件，其中 Feature 0 个");
        text.Should().NotContain("HasUiRoute");
        error.ToString().Should().Contain("HasUiRoute=False");
        error.ToString().Should().Contain("能力插件 2 个");
    }

    #endregion

    [Fact(DisplayName = "16.plugins 默认输出 lyre.cli/v1 JSON 信封与治理快照")]
    public async Task Test016()
    {
        // Act
        (int exitCode, string text, _) = await RunAppAsync("plugins");

        // Assert
        exitCode.Should().Be(0);
        text.Should().StartWith("{");
        text.Should().NotContain("\r");
        using JsonDocument document = JsonDocument.Parse(text);
        JsonElement root = document.RootElement;
        root.GetProperty("schema").GetString().Should().Be("lyre.cli/v1");
        root.GetProperty("command").GetString().Should().Be("plugins");
        root.GetProperty("ok").GetBoolean().Should().BeTrue();
        root.GetProperty("warnings").GetArrayLength().Should().Be(0);
        root.GetProperty("error").ValueKind.Should().Be(JsonValueKind.Null);
        JsonElement data = root.GetProperty("data");
        data.GetProperty("plugins").GetArrayLength().Should().Be(14);
        data.GetProperty("restricted").GetProperty("isRestricted").GetBoolean().Should().BeFalse();
        data.GetProperty("capturedAt").GetString().Should().NotBeNullOrWhiteSpace();
    }

    [Fact(DisplayName = "17.platform 默认输出 lyre.cli/v1 JSON 与八项能力矩阵")]
    public async Task Test017()
    {
        // Act
        (int exitCode, string text, _) = await RunAppAsync("platform");

        // Assert
        exitCode.Should().Be(0);
        using JsonDocument document = JsonDocument.Parse(text);
        JsonElement root = document.RootElement;
        root.GetProperty("schema").GetString().Should().Be("lyre.cli/v1");
        root.GetProperty("command").GetString().Should().Be("platform");
        root.GetProperty("ok").GetBoolean().Should().BeTrue();
        JsonElement data = root.GetProperty("data");
        data.GetProperty("os").GetString().Should().NotBeNullOrWhiteSpace();
        data.GetProperty("capabilities").GetArrayLength().Should().Be(8);
    }

    [Fact(DisplayName = "18.plugins --text 与 platform --text 输出人读文本")]
    public async Task Test018()
    {
        (int pluginsExit, string pluginsOutput, _) = await RunAppAsync("plugins", "--text");
        (int platformExit, string platformOutput, _) = await RunAppAsync("platform", "--text");

        pluginsExit.Should().Be(0);
        platformExit.Should().Be(0);
        pluginsOutput.Should().Contain("插件治理");
        pluginsOutput.Should().Contain("lyre.shell.workbench");
        platformOutput.Should().Contain("平台能力");
        platformOutput.Should().Contain("SystemTray");
    }

    [Fact(DisplayName = "19.plugins 的多余参数返回 2")]
    public async Task Test019()
    {
        var output = new StringWriter();
        var error = new StringWriter();

        int exitCode = await CliHost.RunAsync(
            StartupOptions.Parse(["plugins", "extra"]), output, error, CancellationToken.None);

        exitCode.Should().Be(2);
        output.ToString().Should().BeEmpty();
        error.ToString().Should().Contain("plugins extra");
    }

    [Fact(DisplayName = "20.critical 插件缺失时 plugins 命令返回 1，stderr 报告启动失败并写入启动载荷")]
    public async Task Test020()
    {
        // Arrange
        string stateDirectory = Path.Combine(
            Path.GetTempPath(),
            "ImageLyre.Tests",
            Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(stateDirectory);
        var output = new StringWriter();
        var error = new StringWriter();
        try
        {
            // Act
            int exitCode = await CliHost.RunAsync(
                StartupOptions.Parse(["plugins"]),
                output,
                error,
                TestContext.Current.CancellationToken,
                diagnosticsOptions: new SelfCheckDiagnosticsOptions
                {
                    LaunchId = "cli-critical",
                    LogDirectory = stateDirectory,
                },
                configureServices: services =>
                {
                    services.AddSingleton<IPluginProtectionPolicy>(new MissingCriticalPolicy());
                    services.AddSingleton(new StartupPayloadStore(stateDirectory));
                });

            // Assert
            exitCode.Should().Be(1);
            output.ToString().Should().BeEmpty();
            error.ToString().Should().Contain("运行失败").And.Contain("host.plugins.start");
            string payloadPath = Path.Combine(stateDirectory, StartupPayloadStore.FileName);
            File.Exists(payloadPath).Should().BeTrue();
            StartupPayloadReadResult read = await new StartupPayloadStore(stateDirectory)
                .ReadAsync(TestContext.Current.CancellationToken);
            read.Success.Should().BeTrue();
            read.Payload!.BuildHash.Should().NotBeNullOrWhiteSpace();
            read.Payload.StartupReportPath.Should().Be(payloadPath);
            File.Exists(read.Payload.StartupReportPath!).Should().BeTrue();
        }
        finally
        {
            if (Directory.Exists(stateDirectory))
                Directory.Delete(stateDirectory, recursive: true);
        }
    }

    private sealed class MissingCriticalPolicy : IPluginProtectionPolicy
    {
        public string PolicyVersion => "test";

        public IReadOnlyList<string> ProtectedPlugins => [];

        public IReadOnlyList<string> CriticalPlugins => ["lyre.missing.critical"];

        public bool IsProtected(string pluginId) => false;

        public bool IsCritical(string pluginId) => pluginId == "lyre.missing.critical";
    }

    private static async Task<(int ExitCode, string Output, string Error)> RunAppAsync(params string[] arguments)
    {
        string app = Path.Combine(AppContext.BaseDirectory, "ImageLyre.App.dll");
        var startInfo = new ProcessStartInfo("dotnet")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        startInfo.ArgumentList.Add(app);
        foreach (string argument in arguments)
            startInfo.ArgumentList.Add(argument);

        using Process process = Process.Start(startInfo)
            ?? throw new InvalidOperationException("无法启动 ImageLyre.App 子进程。");
        Task<string> outputTask = process.StandardOutput.ReadToEndAsync();
        Task<string> errorTask = process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync();

        return (process.ExitCode, await outputTask, await errorTask);
    }

    #region 参数错误与运行失败

    [Fact(DisplayName = "4.未知参数返回 2，stderr 回显参数原文，stdout 为空")]
    public async Task Test004()
    {
        // Arrange
        var output = new StringWriter();
        var error = new StringWriter();

        // Act
        int exitCode = await CliHost.RunAsync(
            StartupOptions.Parse(["--bogus"]),
            output,
            error,
            CancellationToken.None);

        // Assert
        exitCode.Should().Be(2);
        output.ToString().Should().BeEmpty();
        error.ToString().Should().Contain("未知或冲突的参数：--bogus");
        error.ToString().Should().Contain("用法：ImageLyre");
    }

    [Fact(DisplayName = "5.两个命令冲突时返回 2，stderr 回显完整原始参数")]
    public async Task Test005()
    {
        // Arrange
        var output = new StringWriter();
        var error = new StringWriter();

        // Act
        int exitCode = await CliHost.RunAsync(
            StartupOptions.Parse(["--version", "--plugins"]),
            output,
            error,
            CancellationToken.None);

        // Assert
        exitCode.Should().Be(2);
        output.ToString().Should().BeEmpty();
        error.ToString().Should().Contain("未知或冲突的参数：--version --plugins");
    }

    [Fact(DisplayName = "6.运行期写入失败时向 stderr 报告原因并返回 1")]
    public async Task Test006()
    {
        // Arrange
        var output = new StringWriter();
        output.Dispose();
        var error = new StringWriter();

        // Act
        int exitCode = await CliHost.RunAsync(
            StartupOptions.Parse(["--version"]),
            output,
            error,
            CancellationToken.None);

        // Assert
        exitCode.Should().Be(1);
        error.ToString().Should().Contain("运行失败");
        error.ToString().Should().Contain("ObjectDisposedException");
    }

    [Fact(DisplayName = "7.桌面命令误入 CLI 时抛 ArgumentException 并指明参数名")]
    public async Task Test007()
    {
        // Act
        var act = async () => await CliHost.RunAsync(
            StartupOptions.Parse([], sessionMode: true),
            new StringWriter(),
            new StringWriter(),
            CancellationToken.None);

        // Assert
        var exception = await act.Should().ThrowAsync<ArgumentException>();
        exception.Which.Message.Should().Contain("桌面命令");
        exception.Which.ParamName.Should().Be("options");
    }

    #endregion
}
