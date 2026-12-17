using System.Text;
using FluentAssertions;
using ImageLyre.Bootstrap.Diagnostics;
using ImageLyre.Bootstrap.Welcome;
using ImageLyre.Contracts.Diagnostics;
using Xunit;

namespace ImageLyre.Bootstrap.Tests.Diagnostics;

/// <summary>守住 Welcome 读取固定启动载荷、最小失败摘要与日志目录管道协议。</summary>
public sealed class WelcomeStartupProtocolTests
{
    [Fact(DisplayName = "1.WelcomeProtocol 读取启动载荷并在缺失/损坏时返回最小原因")]
    public async Task Test001()
    {
        using var temp = new TempDirectory();
        var store = new StartupPayloadStore(temp.Path);
        var payload = new StartupPayload
        {
            LaunchId = "launch-1",
            CapturedAt = new DateTimeOffset(2026, 12, 17, 10, 20, 30, TimeSpan.Zero),
            Success = false,
            RootCauseType = "System.UnauthorizedAccessException",
            RootCauseMessage = "拒绝访问",
            FailedStepId = "plugins.start",
            LogDirectory = "D:\\fallback-logs",
            LogDirectoryFallbackReason = "状态目录不可写",
            StartupReportPath = "D:\\fallback-logs\\startup-report.json",
            BuildHash = "hash-1",
        };
        StartupPayloadWriteResult written = await store.WriteAsync(payload, TestContext.Current.CancellationToken);

        WelcomeStartupSummary summary = WelcomeProtocol.ReadStartupSummary(store.FilePath);
        WelcomeStartupSummary missing = WelcomeProtocol.ReadStartupSummary(
            Path.Combine(temp.Path, "missing-startup-last.json"));
        File.WriteAllText(store.FilePath, "{not-json", new UTF8Encoding(false));
        WelcomeStartupSummary corrupt = WelcomeProtocol.ReadStartupSummary(store.FilePath);

        written.Success.Should().BeTrue();
        summary.Available.Should().BeTrue();
        summary.Succeeded.Should().BeFalse();
        summary.LaunchId.Should().Be("launch-1");
        summary.RootCauseType.Should().Be("System.UnauthorizedAccessException");
        summary.RootCauseMessage.Should().Be("拒绝访问");
        summary.FailedStepId.Should().Be("plugins.start");
        summary.LogDirectory.Should().Be("D:\\fallback-logs");
        summary.LogDirectoryFallbackReason.Should().Be("状态目录不可写");
        summary.StartupReportPath.Should().Be("D:\\fallback-logs\\startup-report.json");
        summary.BuildHash.Should().Be("hash-1");
        missing.Available.Should().BeFalse();
        missing.ReadError.Should().NotBeNullOrWhiteSpace();
        corrupt.Available.Should().BeFalse();
        corrupt.ReadError.Should().NotBeNullOrWhiteSpace();
    }

    [Fact(DisplayName = "2.FormatFailureDetail 显示根因、失败步骤、实际日志目录与回退原因")]
    public void Test002()
    {
        var summary = new WelcomeStartupSummary(
            Available: true,
            Succeeded: false,
            LaunchId: "launch-2",
            RootCauseType: "System.InvalidOperationException",
            RootCauseMessage: "核心插件启动失败",
            FailedStepId: "plugins.start",
            LogDirectory: "C:\\logs",
            LogDirectoryFallbackReason: null,
            StartupReportPath: "C:\\logs\\startup-report.json",
            BuildHash: "hash-2",
            ReadError: null);

        string detail = WelcomeProtocol.FormatFailureDetail(summary, "D:\\actual-logs", "主日志目录不可写");
        string missingDetail = WelcomeProtocol.FormatFailureDetail(
            new WelcomeStartupSummary(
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
                ReadError: "启动载荷不存在。"));

        detail.Should().Contain("根因：System.InvalidOperationException：核心插件启动失败");
        detail.Should().Contain("失败步骤：plugins.start");
        detail.Should().Contain("实际日志目录：D:\\actual-logs");
        detail.Should().Contain("日志回退原因：主日志目录不可写");
        missingDetail.Should().Contain("启动载荷不可用：启动载荷不存在。");
        missingDetail.Should().Contain("实际日志目录：未知。");
    }

    [Fact(DisplayName = "3.LOGDIR 协议行可往返解析并拒绝非法载荷")]
    public void Test003()
    {
        string line = WelcomeProtocol.LogDirectoryLine("D:\\actual-logs", "主目录不可写");

        bool parsed = WelcomeProtocol.TryParseLogDirectoryLine(line, out WelcomeLogLocation? location);
        bool malformed = WelcomeProtocol.TryParseLogDirectoryLine(
            WelcomeProtocol.LogDirectoryPrefix + WelcomeProtocol.Encode("{not-json"),
            out WelcomeLogLocation? malformedLocation);
        bool missingValue = WelcomeProtocol.TryParseLogDirectoryLine(
            WelcomeProtocol.LogDirectoryPrefix + WelcomeProtocol.Encode("{}"),
            out WelcomeLogLocation? missingLocation);

        line.Should().StartWith("LOGDIR ");
        parsed.Should().BeTrue();
        location.Should().Be(new WelcomeLogLocation("D:\\actual-logs", "主目录不可写"));
        malformed.Should().BeFalse();
        malformedLocation.Should().BeNull();
        missingValue.Should().BeFalse();
        missingLocation.Should().BeNull();
    }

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
            catch (IOException)
            {
                // 清理失败不影响结论。
            }
            catch (UnauthorizedAccessException)
            {
                // 同上。
            }
        }
    }
}
