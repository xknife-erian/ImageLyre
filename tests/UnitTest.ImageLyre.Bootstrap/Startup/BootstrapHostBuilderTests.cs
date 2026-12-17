using Cangming.PicoPlugins;
using Cangming.PicoPlugins.Core;
using FluentAssertions;
using ImageLyre.Bootstrap.Installing;
using ImageLyre.Bootstrap.Startup;
using ImageLyre.Contracts.Governance;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using System.Reflection;
using Xunit;

namespace ImageLyre.Bootstrap.Tests.Startup;

/// <summary>守住 Generic Host 构建器：IHost 可构建、日志工厂与插件管理器同源、重复构建不因静态状态失败。</summary>
public sealed class BootstrapHostBuilderTests
{
    [Fact(DisplayName = "1.无界面模式构建 IHost，日志工厂与插件管理器都来自同一容器")]
    public void Test001()
    {
        // Arrange
        var loggerFactory = new RecordingLoggerFactory();

        // Act
        using IHost host = BootstrapHostBuilder.Build(
            loggerFactory,
            HostMode.Headless,
            configure: services => services.AddSingleton<IPluginProtectionPolicy>(new NoProtectionPolicy()),
            args: []);

        // Assert
        host.Services.GetRequiredService<ILoggerFactory>().Should().BeSameAs(loggerFactory);
        host.Services.GetRequiredService<IPluginManager>().Should().NotBeNull();
        PicoPluginSettings.HasUiRoute.Should().BeFalse();
        loggerFactory.Messages.Should().Contain("HasUiRoute=False");
    }

    [Fact(DisplayName = "2.构建并启动 IHost 时 HostPlan 只执行 plugins 组，报告记录该步且宿主服务唯一")]
    public async Task Test002()
    {
        // Arrange
        var loggerFactory = new RecordingLoggerFactory();
        using IHost host = BootstrapHostBuilder.Build(
            loggerFactory,
            HostMode.Headless,
            configure: services => services.AddSingleton<IPluginProtectionPolicy>(new NoProtectionPolicy()),
            args: []);

        // Act
        await host.StartAsync(TestContext.Current.CancellationToken);
        try
        {
            // Assert
            StartupReport report = host.Services.GetRequiredService<StartupReport>();
            report.Records.Select(record => record.Group).Should().Equal("plugins", "host-services");
            report.Records.Select(record => record.Id).Should().Equal("host.plugins.start", "host.install.audit");
            report.Records.Select(record => record.Outcome).Should().Equal(StepOutcome.Completed, StepOutcome.Completed);
            host.Services.GetServices<IHostedService>().Should().ContainSingle()
                .Which.Should().BeOfType<AppBootstrapService>();
            loggerFactory.Messages.Should().Contain("能力插件 0 个");
            loggerFactory.Messages.Should().Contain("安装审计：count=0");
        }
        finally
        {
            await host.StopAsync(TestContext.Current.CancellationToken);
        }
    }

    [Fact(DisplayName = "3.同一进程重复构建并启停两个宿主，插件管理器各自独立且都能启动")]
    public async Task Test003()
    {
        // Arrange
        var loggerFactory = new RecordingLoggerFactory();

        // Act & Assert
        IPluginManager first = await RunHostAsync(loggerFactory);
        IPluginManager second = await RunHostAsync(loggerFactory);
        second.Should().NotBeSameAs(first);

        loggerFactory.Messages.Should().Contain("HasUiRoute=False");
    }

    [Fact(DisplayName = "4.桌面模式构建 IHost 时 HasUiRoute=True 并写入传入日志工厂")]
    public void Test004()
    {
        // Arrange
        var loggerFactory = new RecordingLoggerFactory();

        // Act
        using IHost host = BootstrapHostBuilder.Build(loggerFactory, HostMode.Desktop, configure: null, args: []);

        // Assert
        PicoPluginSettings.HasUiRoute.Should().BeTrue();
        loggerFactory.Messages.Should().Contain("HasUiRoute=True");
    }

    [Fact(DisplayName = "5.构建时设置插件数据作用域：app=imagelyre、默认 profile=prod、hostBuild=stable")]
    public void Test005()
    {
        // Arrange
        var loggerFactory = new RecordingLoggerFactory();

        // Act
        using IHost host = BootstrapHostBuilder.Build(
            loggerFactory,
            HostMode.Headless,
            configure: services => services.AddSingleton<IPluginProtectionPolicy>(new NoProtectionPolicy()),
            args: []);

        // Assert
        PicoPluginSettings.Options.StableAppId.Should().Be("imagelyre");
        PicoPluginSettings.Options.Profile.Should().Be("prod");
        PicoPluginSettings.Options.HostBuildId.Should().Be("stable");
        loggerFactory.Messages.Should().Contain("插件作用域 app=imagelyre profile=prod hostBuild=stable");
    }

    [Fact(DisplayName = "6.Build 设置安装根、启用 plugin.json 并注册安装服务")]
    public void Test006()
    {
        string? previousInstallRoot = Environment.GetEnvironmentVariable("LYRE_PLUGIN_INSTALL_ROOT");
        string? previousManifest = PicoPluginSettings.PluginManifestFileName;
        string installRoot = Path.Combine(Path.GetTempPath(), "lyre-t08-tests", Guid.NewGuid().ToString("N"));
        Environment.SetEnvironmentVariable("LYRE_PLUGIN_INSTALL_ROOT", installRoot);

        try
        {
            var loggerFactory = new RecordingLoggerFactory();
            using IHost host = BootstrapHostBuilder.Build(
            loggerFactory,
            HostMode.Headless,
            configure: services => services.AddSingleton<IPluginProtectionPolicy>(new NoProtectionPolicy()),
            args: []);

            PicoPluginSettings.Options.InstallRoot.Should().Be(installRoot);
            PicoPluginSettings.PluginManifestFileName.Should().Be("plugin.json");
            host.Services.GetRequiredService<IPluginInstallService>().Should().NotBeNull();
        }
        finally
        {
            Environment.SetEnvironmentVariable("LYRE_PLUGIN_INSTALL_ROOT", previousInstallRoot);
            PicoPluginSettings.PluginManifestFileName = previousManifest;
        }
    }

    [Fact(DisplayName = "7.HostPlan 的 host-services 安装审计在空根下记录 count=0")]
    public async Task Test007()
    {
        var loggerFactory = new RecordingLoggerFactory();
        using IHost host = BootstrapHostBuilder.Build(
            loggerFactory,
            HostMode.Headless,
            configure: services => services.AddSingleton<IPluginProtectionPolicy>(new NoProtectionPolicy()),
            args: []);
        await host.StartAsync(TestContext.Current.CancellationToken);
        try
        {
            StartupReport report = host.Services.GetRequiredService<StartupReport>();
            report.ForGroup("host-services").Select(record => record.Id).Should().Equal("host.install.audit");
            report.ForGroup("host-services").Select(record => record.Outcome).Should().Equal(StepOutcome.Completed);
            loggerFactory.Messages.Should().Contain("安装审计：count=0");
        }
        finally
        {
            await host.StopAsync(TestContext.Current.CancellationToken);
        }
    }

    [Fact(DisplayName = "8.显式 hostVersion 注入安装服务")]
    public void Test008()
    {
        var loggerFactory = new RecordingLoggerFactory();
        using IHost host = BootstrapHostBuilder.Build(
            loggerFactory,
            HostMode.Headless,
            configure: services => services.AddSingleton<IPluginProtectionPolicy>(new NoProtectionPolicy()),
            args: [],
            hostVersion: new Version(4, 5, 6, 7));

        IPluginInstallService service = host.Services.GetRequiredService<IPluginInstallService>();
        FieldInfo? field = typeof(PluginInstallService).GetField(
            "_hostVersion",
            BindingFlags.Instance | BindingFlags.NonPublic);
        field.Should().NotBeNull();
        field!.GetValue(service).Should().Be(new Version(4, 5, 6, 7));
    }

    private static async Task<IPluginManager> RunHostAsync(RecordingLoggerFactory loggerFactory)
    {
        IHost host = BootstrapHostBuilder.Build(
            loggerFactory,
            HostMode.Headless,
            configure: services => services.AddSingleton<IPluginProtectionPolicy>(new NoProtectionPolicy()),
            args: []);
        try
        {
            await host.StartAsync(TestContext.Current.CancellationToken);
            IPluginManager manager = host.Services.GetRequiredService<IPluginManager>();
            host.Services.GetRequiredService<IPluginManager>().Should().BeSameAs(manager);
            manager.Plugins.Should().BeEmpty();
            return manager;
        }
        finally
        {
            await host.StopAsync(TestContext.Current.CancellationToken);
            host.Dispose();
        }
    }

    private sealed class NoProtectionPolicy : IPluginProtectionPolicy
    {
        public string PolicyVersion => "test";

        public IReadOnlyList<string> ProtectedPlugins => [];

        public IReadOnlyList<string> CriticalPlugins => [];

        public bool IsProtected(string pluginId) => false;

        public bool IsCritical(string pluginId) => false;
    }
}
