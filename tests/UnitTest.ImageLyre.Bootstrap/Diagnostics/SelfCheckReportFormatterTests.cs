using System.Text;
using System.Text.Json;
using FluentAssertions;
using ImageLyre.Contracts.Diagnostics;
using Xunit;

namespace ImageLyre.Bootstrap.Tests.Diagnostics;

/// <summary>守住自检摘要脱敏、不导出完整参数与支持包的勾选、上限和原子写出。</summary>
public sealed class SelfCheckReportFormatterTests
{
    private static readonly DateTimeOffset s_capturedAt = new(2026, 12, 17, 10, 20, 30, TimeSpan.Zero);

    [Fact(DisplayName = "1.摘要 JSON 脱敏用户名/主机名/会话/路径，只保留白名单模式开关")]
    public void Test001()
    {
        string userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        string sensitivePath = Path.Combine(userProfile, "secret", "file.txt");
        SelfCheckSnapshot snapshot = CreateSensitiveSnapshot(userProfile, sensitivePath);

        string json = SelfCheckReportFormatter.FormatSummaryJson(snapshot);
        string text = SelfCheckReportFormatter.FormatSummaryText(snapshot);

        using JsonDocument document = JsonDocument.Parse(json);
        document.RootElement.GetProperty("schema").GetString().Should().Be("lyre.selfcheck/v1");
        document.RootElement.GetProperty("modeSwitches").EnumerateArray().Select(item => item.GetString())
            .Should().Equal("--dev");
        json.Should().NotContain(Environment.UserName);
        json.Should().NotContain(Environment.MachineName);
        json.Should().NotContain("secret-session");
        json.Should().NotContain(sensitivePath);
        json.Should().NotContain("--session");
        json.Should().NotContain("C:\\Users\\");
        text.Should().NotContain(Environment.UserName);
        text.Should().NotContain(Environment.MachineName);
        text.Should().NotContain("secret-session");
        text.Should().NotContain(sensitivePath);
        text.Should().NotContain("--session");
        text.Should().NotContain("raw-log-line");
    }

    [Fact(DisplayName = "2.支持包默认不勾选日志尾且文件名带时间戳与构建哈希")]
    public void Test002()
    {
        SelfCheckSnapshot snapshot = CreateSimpleSnapshot();
        var logTail = new LogTailResult(
            Available: true,
            LogFile: "C:\\logs\\log.csv",
            BytesRead: 20,
            Lines: ["secret-log-line"],
            Truncated: false,
            ErrorCode: null,
            Reason: null);

        SelfCheckSupportPackagePreview preview = SelfCheckReportFormatter.PreviewSupportPackage(snapshot, logTail);

        preview.Success.Should().BeTrue();
        preview.IncludesLogTail.Should().BeFalse();
        preview.LogLineCount.Should().Be(0);
        preview.LogByteCount.Should().Be(0);
        preview.FileName.Should().Contain("20261217-102030");
        preview.FileName.Should().Contain("hash-1");
        preview.Content.Should().NotContain("secret-log-line");
        preview.TotalBytes.Should().Be(Encoding.UTF8.GetByteCount(preview.Content));
        using JsonDocument document = JsonDocument.Parse(preview.Content);
        document.RootElement.GetProperty("includesLogTail").GetBoolean().Should().BeFalse();
    }

    [Fact(DisplayName = "3.勾选日志时按行/字节上限裁剪并标记截断")]
    public void Test003()
    {
        SelfCheckSnapshot snapshot = CreateSimpleSnapshot();
        var logTail = new LogTailResult(
            Available: true,
            LogFile: "C:\\logs\\log.csv",
            BytesRead: 30,
            Lines: ["alpha", "beta", "gamma"],
            Truncated: false,
            ErrorCode: null,
            Reason: null);
        var options = new SelfCheckSupportPackageOptions(
            IncludeLogTail: true,
            MaxLogLines: 2,
            MaxLogBytes: 9,
            MaxTotalBytes: SelfCheckReportFormatter.MaxSupportPackageBytes);

        SelfCheckSupportPackagePreview preview = SelfCheckReportFormatter.PreviewSupportPackage(snapshot, logTail, options);

        preview.Success.Should().BeTrue();
        preview.IncludesLogTail.Should().BeTrue();
        preview.LogTruncated.Should().BeTrue();
        preview.LogLineCount.Should().Be(1);
        preview.LogByteCount.Should().Be(5);
        using JsonDocument document = JsonDocument.Parse(preview.Content);
        JsonElement log = document.RootElement.GetProperty("logTail");
        log.GetProperty("truncated").GetBoolean().Should().BeTrue();
        log.GetProperty("lines").EnumerateArray().Select(item => item.GetString()).Should().Equal("gamma");
    }

    [Fact(DisplayName = "4.总大小超限时预览标记 LYRE-SELF-005 且拒绝写出")]
    public void Test004()
    {
        SelfCheckSnapshot snapshot = CreateSimpleSnapshot();
        var options = new SelfCheckSupportPackageOptions(MaxTotalBytes: 32);

        SelfCheckSupportPackagePreview preview = SelfCheckReportFormatter.PreviewSupportPackage(snapshot, null, options);

        preview.Success.Should().BeFalse();
        preview.Issues.Should().Contain(issue => issue.Code == "LYRE-SELF-005");
    }

    [Fact(DisplayName = "5.WriteSupportPackageAsync 原子写出预览并在目标不可写时返回 LYRE-SELF-005")]
    public async Task Test005()
    {
        using var temp = new TempDirectory();
        SelfCheckSupportPackagePreview preview = SelfCheckReportFormatter.PreviewSupportPackage(
            CreateSimpleSnapshot(),
            null);

        SelfCheckReportWriteResult written = await SelfCheckReportFormatter.WriteSupportPackageAsync(
            preview,
            temp.Path,
            TestContext.Current.CancellationToken);
        string expectedPath = Path.Combine(temp.Path, preview.FileName);
        string blockingFile = Path.Combine(temp.Path, "not-a-directory");
        File.WriteAllText(blockingFile, "x", new UTF8Encoding(false));
        SelfCheckReportWriteResult failed = await SelfCheckReportFormatter.WriteSupportPackageAsync(
            preview,
            blockingFile,
            TestContext.Current.CancellationToken);

        written.Success.Should().BeTrue();
        written.FilePath.Should().Be(expectedPath);
        File.Exists(expectedPath).Should().BeTrue();
        File.ReadAllText(expectedPath, Encoding.UTF8).Should().Be(preview.Content);
        Directory.GetFiles(temp.Path, "*.tmp").Should().BeEmpty();
        failed.Success.Should().BeFalse();
        failed.ErrorCode.Should().Be("LYRE-SELF-005");
        failed.Reason.Should().NotBeNullOrWhiteSpace();
        failed.Issues.Should().Contain(issue => issue.Code == "LYRE-SELF-005");
    }

    [Fact(DisplayName = "6.FilterModeSwitches 丢弃会话值、路径与未知参数")]
    public void Test006()
    {
        IReadOnlyList<string> result = SelfCheckReportFormatter.FilterModeSwitches(
            ["--dev", "--session", "secret", "--splash-pid", "123", "C:\\Users\\secret\\file.txt", "--text", "--unknown"]);

        result.Should().Equal("--dev", "--text");
    }

    private static SelfCheckSnapshot CreateSimpleSnapshot() => new()
    {
        CapturedAt = s_capturedAt,
        LaunchId = "launch-1",
        AppVersion = "1.2.3",
        BuildConfig = "Debug",
        BuildHash = "hash-1",
        GitCommit = "abc123",
        GitBranch = "main",
        OsDescription = "Test OS",
        RuntimeVersion = ".NET Test",
        ProcessArchitecture = "X64",
        ProcessId = 100,
        ProcessStartTime = s_capturedAt.AddMinutes(-1),
        ExecutablePath = "C:\\ImageLyre.App.exe",
        StartupSteps = [],
        StartupElapsedMs = 12.3,
        WorkingSetBytes = 1234,
        ThreadCount = 3,
        LogDirectory = "C:\\logs",
        RecentLogFile = "C:\\logs\\log.csv",
        StartupReportPath = "C:\\reports\\startup.json",
        Issues = [],
        Availability = [],
    };

    private static SelfCheckSnapshot CreateSensitiveSnapshot(string userProfile, string sensitivePath)
    {
        var snapshot = CreateSimpleSnapshot() with
        {
            SessionId = "secret-session",
            WelcomeSessionAssociated = true,
            ExecutablePath = Path.Combine(userProfile, "bin", "ImageLyre.App.exe"),
            LogDirectory = Path.Combine(userProfile, "logs"),
            RecentLogFile = sensitivePath,
            StartupReportPath = Path.Combine(userProfile, "reports", "startup.json"),
            ModeSwitches = ["--dev", "--session", "secret-session", sensitivePath],
            Issues =
            [
                new SelfCheckIssue(
                    "LYRE-SELF-004",
                    $"无法读取 {sensitivePath}，主机 {Environment.MachineName}，用户 {Environment.UserName}",
                    "Git"),
            ],
            StartupSteps =
            [
                new StartupStepSnapshot(
                    "plugins.start",
                    "plugins",
                    "Host",
                    "Degraded",
                    1.5,
                    null,
                    RolledBack: false,
                    Diagnostics: [new StartupStepDiagnostic("module.one", $"路径 {sensitivePath}")]),
            ],
        };
        return snapshot;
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
