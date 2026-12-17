using FluentAssertions;
using ImageLyre.Bootstrap.Diagnostics;
using ImageLyre.Bootstrap.Startup;
using ImageLyre.Contracts.Diagnostics;
using ImageLyre.Contracts.Governance;
using ImageLyre.Governance;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Xunit;

namespace ImageLyre.Bootstrap.Tests.Startup;

/// <summary>守住 T04 宿主服务注册与 critical 启动失败载荷：同一注册入口在 Desktop/CLI 可用且不伪造空保护。</summary>
public sealed class HostDiagnosticsIntegrationTests
{
    [Fact(DisplayName = "1.共享注册入口提供保护、操作可用性、自检与启动载荷服务")]
    public async Task Test001()
    {
        // Arrange
        using var temp = new TempDirectory();
        ReleaseManifestReadResult manifest = CreateManifest("lyre.shell.workbench");
        var options = new SelfCheckDiagnosticsOptions { LaunchId = "launch-registration", LogDirectory = "logs" };
        var store = new StartupPayloadStore(temp.Path);
        var services = new ServiceCollection();
        services.AddSingleton<StartupReport>();

        // Act
        HostDiagnosticsRegistration.Add(services, manifest, options, store);
        using ServiceProvider provider = services.BuildServiceProvider();
        IPluginProtectionPolicy policy = provider.GetRequiredService<IPluginProtectionPolicy>();
        IPluginOperationAvailability availability = provider.GetRequiredService<IPluginOperationAvailability>();
        IReadOnlyList<PluginOperationAvailability> operations = availability.GetOperations("lyre.shell.workbench");

        // Assert
        policy.PolicyVersion.Should().Be("lyre.release-manifest/v2");
        policy.IsCritical("lyre.shell.workbench").Should().BeTrue();
        operations.Should().HaveCount(Enum.GetValues<PluginOperation>().Length);
        operations.Should().OnlyContain(operation => !operation.IsAvailable);
        provider.GetRequiredService<ISelfCheckDiagnostics>().Should().BeOfType<SelfCheckDiagnostics>();
        provider.GetRequiredService<StartupPayloadStore>().Should().BeSameAs(store);
        SelfCheckDiagnosticsOptions registered =
            provider.GetRequiredService<SelfCheckDiagnosticsOptions>();
        registered.BuildHash.Should().NotBeNullOrWhiteSpace();
        registered.StartupReportPath.Should().Be(store.FilePath);
        SelfCheckSnapshot snapshot = await provider.GetRequiredService<ISelfCheckDiagnostics>()
            .CaptureAsync(TestContext.Current.CancellationToken);
        snapshot.BuildHash.Should().Be(registered.BuildHash);
        snapshot.StartupReportPath.Should().Be(store.FilePath);
    }

    [Fact(DisplayName = "2.critical 缺失时 HostPlan 启动失败并把 lyre.startup/v1 失败载荷写入实际状态目录")]
    public async Task Test002()
    {
        // Arrange
        using var temp = new TempDirectory();
        var store = new StartupPayloadStore(temp.Path);
        var options = new SelfCheckDiagnosticsOptions
        {
            LaunchId = "launch-critical",
            LogDirectory = "C:\\actual-logs",
            LogDirectoryUnavailableReason = "实际目录不可写",
        };
        ReleaseManifestReadResult manifest = CreateManifest("lyre.shell.workbench");
        var loggerFactory = new RecordingLoggerFactory();
        using IHost host = BootstrapHostBuilder.Build(
            loggerFactory,
            HostMode.Headless,
            services =>
            {
                HostDiagnosticsRegistration.Add(services, manifest, options, store);
            },
            args: []);

        // Act
        Func<Task> start = () => host.StartAsync(TestContext.Current.CancellationToken);
        await start.Should().ThrowAsync<InvalidOperationException>()
            .WithMessage("*host.plugins.start*");
        StartupPayloadReadResult read = await store.ReadAsync(TestContext.Current.CancellationToken);

        // Assert
        read.Success.Should().BeTrue();
        StartupPayload payload = read.Payload!;
        payload.Schema.Should().Be("lyre.startup/v1");
        payload.Success.Should().BeFalse();
        payload.LaunchId.Should().Be("launch-critical");
        payload.LogDirectory.Should().Be("C:\\actual-logs");
        payload.LogDirectoryFallbackReason.Should().Be("实际目录不可写");
        payload.FailedStepId.Should().Be("host.plugins.start");
        payload.RootCauseMessage.Should().Contain("lyre.shell.workbench").And.Contain("缺失");
        payload.BuildHash.Should().NotBeNullOrWhiteSpace();
        payload.StartupReportPath.Should().Be(store.FilePath);
        File.Exists(payload.StartupReportPath!).Should().BeTrue();
        File.ReadAllText(payload.StartupReportPath!).Should().Contain(payload.LaunchId);
        SelfCheckSnapshot failedSnapshot = await host.Services.GetRequiredService<ISelfCheckDiagnostics>()
            .CaptureAsync(TestContext.Current.CancellationToken);
        failedSnapshot.BuildHash.Should().Be(payload.BuildHash);
        failedSnapshot.StartupReportPath.Should().Be(store.FilePath);
        payload.Steps.Should().Contain(step =>
            step.Id == "host.plugins.start" &&
            step.Outcome == StepOutcome.Failed.ToString());

        await host.StopAsync(TestContext.Current.CancellationToken);
    }

    [Fact(DisplayName = "3.正常启动写入成功载荷，保留已完成的 HostPlan 步骤")]
    public async Task Test003()
    {
        // Arrange
        using var temp = new TempDirectory();
        var store = new StartupPayloadStore(temp.Path);
        var options = new SelfCheckDiagnosticsOptions { LaunchId = "launch-success" };
        ReleaseManifestReadResult manifest = new(
            new ReleaseManifest(
                ReleaseManifest.CurrentSchema,
                [new RequiredContract("ImageLyre.Contracts.Platform.IPlatformCapabilities", "平台能力是前置。")],
                [],
                [],
                []),
            null);
        var loggerFactory = new RecordingLoggerFactory();
        using IHost host = BootstrapHostBuilder.Build(
            loggerFactory,
            HostMode.Headless,
            services => HostDiagnosticsRegistration.Add(services, manifest, options, store),
            args: []);

        // Act
        await host.StartAsync(TestContext.Current.CancellationToken);
        StartupPayloadReadResult read = await store.ReadAsync(TestContext.Current.CancellationToken);

        // Assert
        read.Success.Should().BeTrue();
        read.Payload!.Success.Should().BeTrue();
        read.Payload.LaunchId.Should().Be("launch-success");
        read.Payload.FailedStepId.Should().BeNull();
        read.Payload.BuildHash.Should().NotBeNullOrWhiteSpace();
        read.Payload.StartupReportPath.Should().Be(store.FilePath);
        File.Exists(read.Payload.StartupReportPath!).Should().BeTrue();
        SelfCheckSnapshot successSnapshot = await host.Services.GetRequiredService<ISelfCheckDiagnostics>()
            .CaptureAsync(TestContext.Current.CancellationToken);
        successSnapshot.BuildHash.Should().Be(read.Payload.BuildHash);
        successSnapshot.StartupReportPath.Should().Be(store.FilePath);
        read.Payload.Steps.Should().Contain(step => step.Id == "host.plugins.start" && step.Outcome == "Completed");
        await host.StopAsync(TestContext.Current.CancellationToken);
    }

    [Fact(DisplayName = "4.发行清单不可用时共享注册入口拒绝注册，不建立空保护策略")]
    public void Test004()
    {
        // Arrange
        using var temp = new TempDirectory();
        var services = new ServiceCollection();
        ReleaseManifestReadResult manifest = ReleaseManifestReader.Read(null);

        // Act
        Action register = () => HostDiagnosticsRegistration.Add(
            services,
            manifest,
            new SelfCheckDiagnosticsOptions(),
            new StartupPayloadStore(temp.Path));

        // Assert
        register.Should().Throw<InvalidOperationException>()
            .WithMessage("*LYRE-PROTECT-001*");
    }

    [Fact(DisplayName = "5.后续注册覆盖载荷存储时，成功载荷与自检快照仍指向实际落盘文件")]
    public async Task Test005()
    {
        // Arrange：组合根先注册 storeA，再由后续配置覆盖为 storeB
        using var tempA = new TempDirectory();
        using var tempB = new TempDirectory();
        var storeA = new StartupPayloadStore(tempA.Path);
        var storeB = new StartupPayloadStore(tempB.Path);
        var options = new SelfCheckDiagnosticsOptions { LaunchId = "launch-override" };
        ReleaseManifestReadResult manifest = new(
            new ReleaseManifest(
                ReleaseManifest.CurrentSchema,
                [new RequiredContract("ImageLyre.Contracts.Platform.IPlatformCapabilities", "平台能力是前置。")],
                [],
                [],
                []),
            null);
        var loggerFactory = new RecordingLoggerFactory();
        using IHost host = BootstrapHostBuilder.Build(
            loggerFactory,
            HostMode.Headless,
            services =>
            {
                HostDiagnosticsRegistration.Add(services, manifest, options, storeA);
                services.AddSingleton(storeB);
            },
            args: []);

        // Act
        await host.StartAsync(TestContext.Current.CancellationToken);

        // Assert
        StartupPayloadReadResult read = await storeB.ReadAsync(TestContext.Current.CancellationToken);
        read.Success.Should().BeTrue();
        read.Payload!.StartupReportPath.Should().Be(storeB.FilePath);
        File.Exists(read.Payload.StartupReportPath!).Should().BeTrue();
        File.Exists(storeA.FilePath).Should().BeFalse();
        SelfCheckSnapshot snapshot = await host.Services.GetRequiredService<ISelfCheckDiagnostics>()
            .CaptureAsync(TestContext.Current.CancellationToken);
        snapshot.StartupReportPath.Should().Be(storeB.FilePath);
        snapshot.BuildHash.Should().Be(read.Payload.BuildHash);
        await host.StopAsync(TestContext.Current.CancellationToken);
    }

    private static ReleaseManifestReadResult CreateManifest(string criticalPluginId) =>
        new(
            new ReleaseManifest(
                ReleaseManifest.CurrentSchema,
                [new RequiredContract("ImageLyre.Contracts.Platform.IPlatformCapabilities", "平台能力是前置。")],
                [],
                [criticalPluginId],
                [criticalPluginId]),
            null);

    private sealed class TempDirectory : IDisposable
    {
        internal TempDirectory()
        {
            Path = System.IO.Path.Combine(
                System.IO.Path.GetTempPath(),
                "ImageLyre.Tests",
                Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path);
        }

        internal string Path { get; }

        public void Dispose()
        {
            try
            {
                if (Directory.Exists(Path))
                    Directory.Delete(Path, recursive: true);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // 临时目录清理失败不影响测试结论。
            }
        }
    }
}
