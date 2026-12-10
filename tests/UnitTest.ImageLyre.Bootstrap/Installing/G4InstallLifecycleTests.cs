using FluentAssertions;
using ImageLyre.Bootstrap.Installing;
using Xunit;

namespace ImageLyre.Bootstrap.Tests.Installing;

/// <summary>用真实插件包与真实 App 进程守住 G4 安装生命周期：安装、升级、降级、区间拒绝与两次失败自动回滚。</summary>
/// <remarks>
/// <para>
/// 每个用例都从空作用域开始：先用宿主 <see cref="PluginInstallService.Stage"/> 暂存 zip，再运行
/// <c>ImageLyre.App.exe --plugins</c> 让 cangming 的启动链完成激活与结算，最后只读公开投影与
/// <c>--plugins</c> 文本断言。测试不调用 <c>Activate</c>/<c>Commit</c>/<c>Rollback</c>，也不读
/// <c>.records</c>；自动回滚必须表现为两次失败启动后目录与状态的公开变化。
/// </para>
/// <para>
/// <c>--plugins</c> 只输出 Id、名称、状态与是否 Feature，版本以安装根 <c>plugin.json</c> 的公开投影为准。
/// </para>
/// </remarks>
public sealed class G4InstallLifecycleTests
{
    // FluentAssertions 把 because 当格式字符串，拒绝原因里的花括号必须先转义，否则诊断会被格式异常吞掉。
    private static string Why(string? detail) =>
        (detail ?? string.Empty).Replace("{", "{{", StringComparison.Ordinal).Replace("}", "}}", StringComparison.Ordinal);

    [Fact(DisplayName = "1.安装 v1 后重启，--plugins 出现 lyre.test.install，投影版本为 1.0.0.0")]
    public async Task Test001_InstallV1ThenRestartShowsPlugin()
    {
        using var scope = new G4LifecycleScope();
        PluginStageOutcome staged = scope.Stage("1.0.0");

        staged.Accepted.Should().BeTrue(Why(staged.Reason));
        staged.PackageId.Should().Be(G4LifecycleScope.PackageId);
        staged.Version.Should().Be("1.0.0.0");

        AppPluginsRun run = await scope.RunPluginsAsync();

        run.ExitCode.Should().Be(0, run.AllOutput);
        AppPluginListing? plugin = run.FindPlugin(G4LifecycleScope.PluginId);
        plugin.Should().NotBeNull($"--plugins 没有列出夹具插件：{run.AllOutput}");
        plugin!.State.Should().Be("Running", run.AllOutput);

        InstalledPluginProjection? installed = scope.FindInstalled();
        installed.Should().NotBeNull("安装后公开投影应包含夹具包");
        installed!.Version.Should().Be("1.0.0.0");
    }

    [Fact(DisplayName = "2.从 v1 升级到 v2 后重启，--plugins 仍为 Running，投影版本为 2.0.0.0")]
    public async Task Test002_UpgradeToV2ThenRestartShowsVersionTwo()
    {
        using var scope = new G4LifecycleScope();
        scope.Stage("1.0.0").Accepted.Should().BeTrue();
        AppPluginsRun firstRun = await scope.RunPluginsAsync();
        firstRun.ExitCode.Should().Be(0, firstRun.AllOutput);
        firstRun.FindPlugin(G4LifecycleScope.PluginId)!.State.Should().Be("Running", firstRun.AllOutput);
        scope.FindInstalled()!.Version.Should().Be("1.0.0.0");

        PluginStageOutcome upgrade = scope.Stage("2.0.0");
        upgrade.Accepted.Should().BeTrue(Why(upgrade.Reason));
        upgrade.Version.Should().Be("2.0.0.0");

        AppPluginsRun secondRun = await scope.RunPluginsAsync();

        secondRun.ExitCode.Should().Be(0, secondRun.AllOutput);
        AppPluginListing? plugin = secondRun.FindPlugin(G4LifecycleScope.PluginId);
        plugin.Should().NotBeNull(secondRun.AllOutput);
        plugin!.State.Should().Be("Running", secondRun.AllOutput);
        InstalledPluginProjection? installed = scope.FindInstalled();
        installed.Should().NotBeNull("升级后公开投影应仍只有夹具包");
        installed!.Version.Should().Be("2.0.0.0");
    }

    [Fact(DisplayName = "3.从 v2 降级到 v1（区间允许）后重启，--plugins 为 Running，投影版本为 1.0.0.0")]
    public async Task Test003_DowngradeToV1ThenRestartShowsVersionOne()
    {
        using var scope = new G4LifecycleScope();
        scope.Stage("1.0.0").Accepted.Should().BeTrue();
        (await scope.RunPluginsAsync()).ExitCode.Should().Be(0);
        scope.Stage("2.0.0").Accepted.Should().BeTrue();
        (await scope.RunPluginsAsync()).ExitCode.Should().Be(0);
        scope.FindInstalled()!.Version.Should().Be("2.0.0.0");

        PluginStageOutcome downgrade = scope.Stage("1.0.0");
        downgrade.Accepted.Should().BeTrue(Why(downgrade.Reason));
        downgrade.Version.Should().Be("1.0.0.0");

        AppPluginsRun run = await scope.RunPluginsAsync();

        run.ExitCode.Should().Be(0, run.AllOutput);
        AppPluginListing? plugin = run.FindPlugin(G4LifecycleScope.PluginId);
        plugin.Should().NotBeNull(run.AllOutput);
        plugin!.State.Should().Be("Running", run.AllOutput);
        InstalledPluginProjection? installed = scope.FindInstalled();
        installed.Should().NotBeNull("降级后公开投影应仍只有夹具包");
        installed!.Version.Should().Be("1.0.0.0");
    }

    [Fact(DisplayName = "4.区间拒绝：v3 声明 max=2.0.0 时 Stage 返回 HostOutOfRange 且安装根无 v3")]
    public void Test004_HostRangeRejectsV3BeforeCreatingInstallRoot()
    {
        using var scope = new G4LifecycleScope();

        // 宿主 3.0.0.0 已高于包声明的上限 2.0.0.0；拒绝必须发生在 cangming Stage 之前。
        PluginStageOutcome rejected = scope.Stage(
            "3.0.0",
            maximumHost: "2.0.0",
            hostVersion: new Version(3, 0, 0, 0));

        rejected.Accepted.Should().BeFalse();
        rejected.RejectionCode.Should().Be("HostOutOfRange", rejected.Reason);
        rejected.Version.Should().Be("3.0.0.0");
        scope.InspectInstalled().Should().BeEmpty();
        Directory.Exists(scope.ScopeRoot).Should().BeFalse("拒绝发生在 Stage 之前，不应创建受管安装根");
        File.Exists(Path.Combine(scope.CurrentPackageDirectory, "plugin.json"))
            .Should().BeFalse("拒绝后安装根不得出现 v3 当前目录");
    }

    [Fact(DisplayName = "5.自动回滚：v2 成功后装 v3，两次启动失败，第三次回到 v2 Running")]
    public async Task Test005_TwoFailedStartsRollBackV3ToV2()
    {
        using var scope = new G4LifecycleScope();

        PluginStageOutcome v2 = scope.Stage("2.0.0");
        v2.Accepted.Should().BeTrue(Why(v2.Reason));
        AppPluginsRun baseline = await scope.RunPluginsAsync();
        baseline.ExitCode.Should().Be(0, baseline.AllOutput);
        baseline.FindPlugin(G4LifecycleScope.PluginId)!.State.Should().Be("Running", baseline.AllOutput);
        scope.FindInstalled()!.Version.Should().Be("2.0.0.0");

        PluginStageOutcome v3 = scope.Stage("3.0.0", includeFailMarker: true);
        v3.Accepted.Should().BeTrue(Why(v3.Reason));

        AppPluginsRun firstFailure = await scope.RunPluginsAsync();
        firstFailure.ExitCode.Should().Be(0, firstFailure.AllOutput);
        AppPluginListing? firstAttempt = firstFailure.FindPlugin(G4LifecycleScope.PluginId);
        firstAttempt.Should().NotBeNull(firstFailure.AllOutput);
        firstAttempt!.State.Should().Be("Failed", firstFailure.AllOutput);
        scope.FindInstalled()!.Version.Should().Be("3.0.0.0", "第一次失败只记录，仍保留 v3 等待第二次启动");

        AppPluginsRun secondFailure = await scope.RunPluginsAsync();
        secondFailure.ExitCode.Should().Be(0, secondFailure.AllOutput);
        AppPluginListing? secondAttempt = secondFailure.FindPlugin(G4LifecycleScope.PluginId);
        secondAttempt.Should().NotBeNull(secondFailure.AllOutput);
        secondAttempt!.State.Should().Be("Failed", secondFailure.AllOutput);
        InstalledPluginProjection? restored = scope.FindInstalled();
        restored.Should().NotBeNull("第二次失败后应自动回滚到 v2");
        restored!.Version.Should().Be("2.0.0.0", "第二次启动失败后安装根当前目录必须恢复为 v2");

        AppPluginsRun thirdRun = await scope.RunPluginsAsync();
        thirdRun.ExitCode.Should().Be(0, thirdRun.AllOutput);
        AppPluginListing? recovered = thirdRun.FindPlugin(G4LifecycleScope.PluginId);
        recovered.Should().NotBeNull(thirdRun.AllOutput);
        recovered!.State.Should().Be("Running", "自动回滚后第三次启动应运行 v2");
        scope.FindInstalled()!.Version.Should().Be("2.0.0.0");
    }
}
