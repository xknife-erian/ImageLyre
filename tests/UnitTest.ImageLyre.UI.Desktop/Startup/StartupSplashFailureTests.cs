using FluentAssertions;
using ImageLyre.Bootstrap.Welcome;
using ImageLyre.UI.Desktop;
using Xunit;

namespace ImageLyre.UI.Desktop.Tests.Startup;

/// <summary>守住进程内启动画面的失败摘要：呈现根因、失败步骤与实际日志目录，缺失载荷时保留最小原因。</summary>
public sealed class StartupSplashFailureTests
{
    [Fact(DisplayName = "1.启动画面失败摘要显示根因、失败步骤与实际日志目录")]
    public void Test001()
    {
        var summary = new WelcomeStartupSummary(
            Available: true,
            Succeeded: false,
            LaunchId: "launch-1",
            RootCauseType: "System.InvalidOperationException",
            RootCauseMessage: "核心插件启动失败",
            FailedStepId: "plugins.start",
            LogDirectory: "C:\\logical-logs",
            LogDirectoryFallbackReason: null,
            StartupReportPath: "C:\\reports\\startup.json",
            BuildHash: "hash-1",
            ReadError: null);

        string detail = StartupSplashWindow.ComposeFailureDetail(summary, "D:\\actual-logs", "回退原因");

        detail.Should().Contain("根因：System.InvalidOperationException：核心插件启动失败");
        detail.Should().Contain("失败步骤：plugins.start");
        detail.Should().Contain("实际日志目录：D:\\actual-logs");
        detail.Should().Contain("日志回退原因：回退原因");
    }

    [Fact(DisplayName = "2.启动载荷不可用时启动画面仍显示最小原因与未知日志目录")]
    public void Test002()
    {
        var summary = new WelcomeStartupSummary(
            Available: false,
            Succeeded: false,
            LaunchId: null,
            RootCauseType: null,
            RootCauseMessage: null,
            FailedStepId: null,
            LogDirectory: null,
            LogDirectoryFallbackReason: null,
            StartupReportPath: null,
            BuildHash: null,
            ReadError: "启动载荷不存在。");

        string detail = StartupSplashWindow.ComposeFailureDetail(summary);

        detail.Should().Contain("启动载荷不可用：启动载荷不存在。");
        detail.Should().Contain("实际日志目录：未知。");
    }
}
