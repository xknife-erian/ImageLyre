using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Cangming.PicoPlugins;
using Cangming.PicoPlugins.Core;
using Cangming.PicoPlugins.Default;
using FluentAssertions;
using Xunit;

namespace ImageLyre.Bootstrap.Tests.Startup;

/// <summary>用真实 App 进程守住文件准入：干净作用域、禁用跨重启、恢复、损坏状态策略与非法环境变量。</summary>
/// <remarks>
/// 本类不直接构造 Bootstrap Host，而是运行已构建的 <c>ImageLyre.App.exe --plugins</c>；这样十个真实插件、
/// 真实扫描前缀和真实状态文件都在同一进程里走一遍，避免测试替身把准入过滤测成假通过。
/// </remarks>
public sealed class PluginAdmissionBootstrapTests
{
    private const string PluginId = "lyre.test.broken";

    [Fact(DisplayName = "1.干净用户目录下准入初始化不写 state/installed，十个插件照常启动")]
    public async Task Test001()
    {
        using var scope = new AdmissionScope();

        AppRun run = await RunPluginsAsync(scope, "FailStartup");

        run.ExitCode.Should().Be(0, run.AllOutput);
        ParsePluginCount(run).Should().Be(10);
        Directory.Exists(scope.StateRoot).Should().BeFalse("纯启动不得创建 state");
        Directory.Exists(scope.InstalledRoot).Should().BeFalse("纯启动不得创建 installed");
        Directory.Exists(Path.Combine(scope.PluginRoot, "scan-cache")).Should().BeTrue("启动仍应生成 scan-cache");
    }

    [Fact(DisplayName = "2.SetDeniedAsync 写入后重启同一作用域，Broken 插件不再出现")]
    public async Task Test002()
    {
        using var scope = new AdmissionScope();
        FilePluginAdmissionPolicy policy = await CreatePolicyAsync(scope);
        AdmissionWriteResult write = await policy.SetDeniedAsync(
            PluginId, denied: true, TestContext.Current.CancellationToken);

        write.Outcome.Should().Be(AdmissionWriteOutcome.Success, write.Message);
        File.ReadAllText(scope.StateFile).Should().Contain(PluginId);

        AppRun run = await RunPluginsAsync(scope, "FailStartup");

        run.ExitCode.Should().Be(0, run.AllOutput);
        ParsePluginCount(run).Should().Be(9);
        run.StandardOutput.Should().NotContain(PluginId);
        Directory.Exists(scope.InstalledRoot).Should().BeFalse();
    }

    [Fact(DisplayName = "3.SetDeniedAsync 恢复启用后重启，Broken 插件重新出现")]
    public async Task Test003()
    {
        using var scope = new AdmissionScope();
        FilePluginAdmissionPolicy policy = await CreatePolicyAsync(scope);
        AdmissionWriteResult denied = await policy.SetDeniedAsync(
            PluginId, denied: true, TestContext.Current.CancellationToken);

        denied.Outcome.Should().Be(AdmissionWriteOutcome.Success, denied.Message);
        AppRun deniedRun = await RunPluginsAsync(scope, "FailStartup");
        deniedRun.ExitCode.Should().Be(0, deniedRun.AllOutput);
        ParsePluginCount(deniedRun).Should().Be(9);
        deniedRun.StandardOutput.Should().NotContain(PluginId);

        FilePluginAdmissionPolicy reopened = await CreatePolicyAsync(scope);
        AdmissionWriteResult allowed = await reopened.SetDeniedAsync(
            PluginId, denied: false, TestContext.Current.CancellationToken);

        allowed.Outcome.Should().Be(AdmissionWriteOutcome.Success, allowed.Message);
        AppRun run = await RunPluginsAsync(scope, "FailStartup");
        run.ExitCode.Should().Be(0, run.AllOutput);
        ParsePluginCount(run).Should().Be(10);
        run.StandardOutput.Should().Contain(PluginId);
    }

    [Fact(DisplayName = "4.损坏状态按 FailStartup 拒绝启动；AllowAll 照常，DenyAll 因 critical 缺失按 T04 规则失败")]
    public async Task Test004()
    {
        using var scope = new AdmissionScope();
        scope.WriteCorruptState();

        AppRun failed = await RunPluginsAsync(scope, "FailStartup");
        failed.ExitCode.Should().NotBe(0);
        failed.AllOutput.Should().Contain("准入状态不可用");

        AppRun allowed = await RunPluginsAsync(scope, "AllowAll");
        allowed.ExitCode.Should().Be(0, allowed.AllOutput);
        ParsePluginCount(allowed).Should().Be(10);

        AppRun denied = await RunPluginsAsync(scope, "DenyAll");
        denied.ExitCode.Should().NotBe(0, denied.AllOutput);
        denied.AllOutput.Should().Contain("LYRE-PROTECT-002");
    }

    [Fact(DisplayName = "5.LYRE_PLUGIN_ADMISSION_FAILURE 非法值直接失败而不是猜测")]
    public async Task Test005()
    {
        using var scope = new AdmissionScope();

        AppRun run = await RunPluginsAsync(scope, "NotARealBehavior");

        run.ExitCode.Should().NotBe(0);
        run.AllOutput.Should().Contain("LYRE_PLUGIN_ADMISSION_FAILURE");
    }

    private static async Task<FilePluginAdmissionPolicy> CreatePolicyAsync(AdmissionScope scope)
    {
        var policy = new FilePluginAdmissionPolicy(scope.CreateOptions());
        await policy.InitializeAsync(TestContext.Current.CancellationToken);
        return policy;
    }

    private static async Task<AppRun> RunPluginsAsync(AdmissionScope scope, string failureBehavior)
    {
        string appExe = Path.Combine(
            AdmissionScope.RepoRoot, "src", "App", "ImageLyre.App", "bin", "Debug", "net10.0", "ImageLyre.App.exe");
        File.Exists(appExe).Should().BeTrue($"需要先构建 App：{appExe}");

        var startInfo = new ProcessStartInfo(appExe)
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
            WorkingDirectory = AdmissionScope.RepoRoot,
        };
        startInfo.ArgumentList.Add("--plugins");
        startInfo.Environment["LYRE_PLUGIN_USER_DATA"] = scope.UserDataRoot;
        startInfo.Environment["LYRE_PLUGIN_PROFILE"] = scope.Profile;
        startInfo.Environment["LYRE_PLUGIN_HOST_BUILD"] = scope.HostBuild;
        startInfo.Environment["LYRE_PLUGIN_ADMISSION_FAILURE"] = failureBehavior;

        using var process = Process.Start(startInfo) ?? throw new InvalidOperationException("无法启动 App 探针。");
        Task<string> stdout = process.StandardOutput.ReadToEndAsync();
        Task<string> stderr = process.StandardError.ReadToEndAsync();

        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(
            timeout.Token,
            TestContext.Current.CancellationToken);
        try
        {
            await process.WaitForExitAsync(linked.Token);
        }
        catch (OperationCanceledException)
        {
            process.Kill(entireProcessTree: true);
            throw new TimeoutException($"App --plugins 未在 60 秒内退出：{scope.UserDataRoot}");
        }

        return new AppRun(process.ExitCode, await stdout, await stderr);
    }

    private static int ParsePluginCount(AppRun run)
    {
        Match match = Regex.Match(run.AllOutput, @"共\s+(\d+)\s+个插件");
        match.Success.Should().BeTrue($"--plugins 输出没有插件计数：{run.AllOutput}");
        return int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture);
    }

    private sealed record AppRun(int ExitCode, string StandardOutput, string StandardError)
    {
        internal string AllOutput => StandardOutput + "\n" + StandardError;
    }

    private sealed class AdmissionScope : IDisposable
    {
        internal static readonly string RepoRoot = FindRepoRoot();

        internal AdmissionScope()
        {
            // App 是沙箱子进程，写系统 %TEMP% 会被拒绝；测试输出目录既干净又与应用进程共享可写权限。
            UserDataRoot = Path.Combine(
                AppContext.BaseDirectory, "admission-tests", Guid.NewGuid().ToString("N"));
            Profile = "test";
            HostBuild = "headless";
        }

        internal string UserDataRoot { get; }

        internal string Profile { get; }

        internal string HostBuild { get; }

        internal string PluginRoot => Path.Combine(UserDataRoot, ".cangming", "plugin");

        internal string StateRoot => Path.Combine(PluginRoot, "state");

        internal string InstalledRoot => Path.Combine(PluginRoot, "installed");

        internal string StateFile => Path.Combine(
            StateRoot, "imagelyre", Profile, HostBuild, "Cangming.PicoPlugins", "v2", "state.json");

        internal PicoPluginsOptions CreateOptions() => new()
        {
            StableAppId = "imagelyre",
            Profile = Profile,
            HostBuildId = HostBuild,
            UserDataRoot = UserDataRoot,
        };

        internal void WriteCorruptState()
        {
            string? directory = Path.GetDirectoryName(StateFile);
            directory.Should().NotBeNull();
            Directory.CreateDirectory(directory!);
            File.WriteAllText(StateFile, "{ this is not valid json", Encoding.UTF8);
        }

        public void Dispose()
        {
            try
            {
                if (Directory.Exists(UserDataRoot))
                    Directory.Delete(UserDataRoot, recursive: true);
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

        private static string FindRepoRoot()
        {
            DirectoryInfo? directory = new(AppContext.BaseDirectory);
            while (directory is not null)
            {
                if (File.Exists(Path.Combine(directory.FullName, "src", "ImageLyre.slnx")))
                    return directory.FullName;

                directory = directory.Parent;
            }

            throw new InvalidOperationException($"找不到仓库根，测试基目录为 {AppContext.BaseDirectory}");
        }
    }
}
