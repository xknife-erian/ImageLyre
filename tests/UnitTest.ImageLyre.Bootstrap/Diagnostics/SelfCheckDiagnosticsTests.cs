using System.Text;
using FluentAssertions;
using ImageLyre.Bootstrap.Diagnostics;
using ImageLyre.Bootstrap.Startup;
using ImageLyre.Contracts.Diagnostics;
using Xunit;

namespace ImageLyre.Bootstrap.Tests.Diagnostics;

/// <summary>守住宿主自检快照的字段、可用性、启动投影与实际日志目录读取。</summary>
public sealed class SelfCheckDiagnosticsTests
{
    private static readonly DateTimeOffset s_capturedAt = new(2026, 12, 17, 10, 20, 30, TimeSpan.Zero);

    [Fact(DisplayName = "1.CaptureAsync 投影启动报告、启动耗时、宿主事实、模式开关与实际日志目录")]
    public async Task Test001()
    {
        using var temp = new TempDirectory();
        string logDirectory = temp.CreateDirectory("actual-logs");
        string olderLog = temp.WriteFile("actual-logs/log-2026-12-16.csv", "old\n");
        string newerLog = temp.WriteFile("actual-logs/log-2026-12-17.csv", "a\nb\n");
        File.SetLastWriteTimeUtc(olderLog, new DateTime(2026, 12, 16, 1, 0, 0, DateTimeKind.Utc));
        File.SetLastWriteTimeUtc(newerLog, new DateTime(2026, 12, 17, 1, 0, 0, DateTimeKind.Utc));

        var report = new StartupReport();
        report.Add(new StepRecord(
            "startup.step",
            "host",
            StepPhase.Host,
            StepOutcome.Degraded,
            TimeSpan.FromMilliseconds(12.5),
            nameof(InvalidOperationException),
            RolledBack: true,
            Diagnostics: [new StepDiagnostic("module.one", "降级原因")]));
        var options = new SelfCheckDiagnosticsOptions
        {
            LogDirectory = logDirectory,
            LaunchId = "launch-1",
            SessionId = "session-1",
            WelcomeSessionAssociated = true,
            AppVersion = "1.2.3",
            BuildConfig = "Debug",
            BuildHash = "hash-1",
            GitCommit = "abcdef1",
            GitBranch = "main",
            ExecutablePath = "C:\\Users\\secret\\ImageLyre.App.exe",
            ProcessId = 4321,
            ProcessStartTime = s_capturedAt.AddMinutes(-1),
            OperatingSystem = "Test OS",
            RuntimeVersion = ".NET Test",
            ProcessArchitecture = "X64",
            WorkingSetBytes = 12345678,
            ThreadCount = 7,
            RawArguments = ["--dev", "--session", "secret-session", "C:\\Users\\secret\\file.txt"],
            StartupReportPath = "C:\\Users\\secret\\startup-report.json",
            StartupElapsedMs = 42.5,
        };
        var service = new SelfCheckDiagnostics(report, options, new FixedTimeProvider(s_capturedAt));

        SelfCheckSnapshot snapshot = await service.CaptureAsync(CancellationToken.None);

        snapshot.SchemaVersion.Should().Be("lyre.selfcheck/v1");
        snapshot.CapturedAt.Should().Be(s_capturedAt);
        snapshot.LaunchId.Should().Be("launch-1");
        snapshot.SessionId.Should().Be("session-1");
        snapshot.WelcomeSessionAssociated.Should().BeTrue();
        snapshot.AppVersion.Should().Be("1.2.3");
        snapshot.BuildConfig.Should().Be("Debug");
        snapshot.BuildHash.Should().Be("hash-1");
        snapshot.GitCommit.Should().Be("abcdef1");
        snapshot.GitBranch.Should().Be("main");
        snapshot.OsDescription.Should().Be("Test OS");
        snapshot.RuntimeVersion.Should().Be(".NET Test");
        snapshot.ProcessArchitecture.Should().Be("X64");
        snapshot.ProcessId.Should().Be(4321);
        snapshot.ProcessStartTime.Should().Be(s_capturedAt.AddMinutes(-1));
        snapshot.ExecutablePath.Should().Be("C:\\Users\\secret\\ImageLyre.App.exe");
        snapshot.WorkingSetBytes.Should().Be(12345678);
        snapshot.ThreadCount.Should().Be(7);
        snapshot.StartupElapsedMs.Should().Be(42.5);
        snapshot.ModeSwitches.Should().Equal("--dev");
        snapshot.ModeSwitches.Should().NotContain("--session");
        snapshot.ModeSwitches.Should().NotContain("secret-session");
        snapshot.StartupSteps.Should().ContainSingle();
        snapshot.StartupSteps[0].Should().BeEquivalentTo(new StartupStepSnapshot(
            "startup.step",
            "host",
            "Host",
            "Degraded",
            12.5,
            nameof(InvalidOperationException),
            RolledBack: true,
            Diagnostics: [new StartupStepDiagnostic("module.one", "降级原因")]));
        snapshot.LogDirectory.Should().Be(logDirectory);
        snapshot.RecentLogFile.Should().Be(Path.GetFullPath(newerLog));
        snapshot.StartupReportPath.Should().Be("C:\\Users\\secret\\startup-report.json");
        snapshot.Issues.Should().BeEmpty();
        snapshot.Availability.Should().Contain(entry =>
            entry.Field == "Git" && entry.State == SelfCheckAvailabilityState.Available);
        snapshot.Availability.Should().Contain(entry =>
            entry.Field == "LogDirectory" && entry.State == SelfCheckAvailabilityState.Available);
    }

    [Fact(DisplayName = "2.CaptureAsync 对缺失的报告、日志、Git 与构建哈希给出可用性原因与封闭码")]
    public async Task Test002()
    {
        var options = new SelfCheckDiagnosticsOptions
        {
            LaunchId = "launch-2",
            AppVersion = "1.0",
            BuildConfig = "Debug",
            ExecutablePath = "C:\\ImageLyre.App.exe",
            StartupElapsedMs = 1,
        };
        var service = new SelfCheckDiagnostics(null, options, new FixedTimeProvider(s_capturedAt));

        SelfCheckSnapshot snapshot = await service.CaptureAsync(CancellationToken.None);

        snapshot.SessionId.Should().BeNull();
        snapshot.WelcomeSessionAssociated.Should().BeFalse();
        snapshot.GitCommit.Should().BeNull();
        snapshot.GitBranch.Should().BeNull();
        snapshot.LogDirectory.Should().BeNull();
        snapshot.StartupSteps.Should().BeEmpty();
        snapshot.Availability.Should().Contain(entry =>
            entry.Field == "Git" &&
            entry.State == SelfCheckAvailabilityState.Unavailable &&
            !string.IsNullOrWhiteSpace(entry.Reason));
        snapshot.Availability.Should().Contain(entry =>
            entry.Field == "LogDirectory" &&
            entry.State == SelfCheckAvailabilityState.Unavailable &&
            !string.IsNullOrWhiteSpace(entry.Reason));
        snapshot.Availability.Should().Contain(entry =>
            entry.Field == "StartupReport" &&
            entry.State == SelfCheckAvailabilityState.Unavailable);
        snapshot.Availability.Should().Contain(entry =>
            entry.Field == "WelcomeSession" &&
            entry.State == SelfCheckAvailabilityState.NotApplicable);
        snapshot.Issues.Should().Contain(issue => issue.Code == "LYRE-SELF-002" && issue.Field == "LogDirectory");
        snapshot.Issues.Should().Contain(issue => issue.Code == "LYRE-SELF-003" && issue.Field == "StartupReport");
        snapshot.Issues.Should().Contain(issue => issue.Code == "LYRE-SELF-004" && issue.Field == "Git");
        snapshot.Issues.Select(issue => issue.Code).Should().OnlyContain(code => SelfCheckDiagnosticCodes.All.Contains(code));
    }

    [Fact(DisplayName = "3.ReadRecentLogAsync 按字节与行数裁剪尾部并返回截断标记")]
    public async Task Test003()
    {
        using var temp = new TempDirectory();
        string logDirectory = temp.CreateDirectory("logs");
        temp.WriteFile("logs/log-2026-12-17.csv", "one\ntwo\nthree\n");
        var service = new SelfCheckDiagnostics(
            new StartupReport(),
            new SelfCheckDiagnosticsOptions { LogDirectory = logDirectory, LaunchId = "launch-3", StartupElapsedMs = 0 },
            new FixedTimeProvider(s_capturedAt));

        LogTailResult byBytes = await service.ReadRecentLogAsync(10, 8, CancellationToken.None);
        LogTailResult byLines = await service.ReadRecentLogAsync(2, 100, CancellationToken.None);

        byBytes.Available.Should().BeTrue();
        byBytes.BytesRead.Should().Be(8);
        byBytes.Truncated.Should().BeTrue();
        byBytes.ErrorCode.Should().Be("LYRE-SELF-002");
        byBytes.Lines.Should().Equal("three");
        byLines.Available.Should().BeTrue();
        byLines.Truncated.Should().BeTrue();
        byLines.ErrorCode.Should().Be("LYRE-SELF-002");
        byLines.Lines.Should().Equal("two", "three");
    }

    [Fact(DisplayName = "4.ReadRecentLogAsync 在日志目录或日志文件缺失时返回不可用且不重算默认目录")]
    public async Task Test004()
    {
        using var temp = new TempDirectory();
        string missingDirectory = Path.Combine(temp.Path, "missing-logs");
        var service = new SelfCheckDiagnostics(
            new StartupReport(),
            new SelfCheckDiagnosticsOptions { LogDirectory = missingDirectory, LaunchId = "launch-4", StartupElapsedMs = 0 },
            new FixedTimeProvider(s_capturedAt));

        LogTailResult missingDirectoryResult = await service.ReadRecentLogAsync(10, 1024, CancellationToken.None);
        string emptyDirectory = temp.CreateDirectory("empty-logs");
        var emptyService = new SelfCheckDiagnostics(
            new StartupReport(),
            new SelfCheckDiagnosticsOptions { LogDirectory = emptyDirectory, LaunchId = "launch-4b", StartupElapsedMs = 0 },
            new FixedTimeProvider(s_capturedAt));
        LogTailResult emptyResult = await emptyService.ReadRecentLogAsync(10, 1024, CancellationToken.None);

        missingDirectoryResult.Available.Should().BeFalse();
        missingDirectoryResult.ErrorCode.Should().Be("LYRE-SELF-002");
        missingDirectoryResult.Reason.Should().NotBeNullOrWhiteSpace();
        missingDirectoryResult.LogFile.Should().BeNull();
        Directory.Exists(missingDirectory).Should().BeFalse("服务只读，不得为读取日志创建目录");
        emptyResult.Available.Should().BeFalse();
        emptyResult.ErrorCode.Should().Be("LYRE-SELF-002");
        emptyResult.Reason.Should().NotBeNullOrWhiteSpace();
    }

    [Fact(DisplayName = "5.CaptureAsync 与 ReadRecentLogAsync 响应预先取消的令牌")]
    public async Task Test005()
    {
        using var temp = new TempDirectory();
        string logDirectory = temp.CreateDirectory("logs");
        var service = new SelfCheckDiagnostics(
            new StartupReport(),
            new SelfCheckDiagnosticsOptions { LogDirectory = logDirectory, LaunchId = "launch-5", StartupElapsedMs = 0 },
            new FixedTimeProvider(s_capturedAt));
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();

        Func<Task> capture = () => service.CaptureAsync(cancellation.Token);
        Func<Task> read = () => service.ReadRecentLogAsync(10, 1024, cancellation.Token);

        await capture.Should().ThrowAsync<OperationCanceledException>();
        await read.Should().ThrowAsync<OperationCanceledException>();
    }

    [Fact(DisplayName = "6.CaptureAsync 在启动报告存在但尚未写入日志时标记最近日志为不可用")]
    public async Task Test006()
    {
        using var temp = new TempDirectory();
        string logDirectory = temp.CreateDirectory("logs");
        var report = new StartupReport();
        var service = new SelfCheckDiagnostics(
            report,
            new SelfCheckDiagnosticsOptions { LogDirectory = logDirectory, LaunchId = "launch-6", StartupElapsedMs = 0 },
            new FixedTimeProvider(s_capturedAt));

        SelfCheckSnapshot snapshot = await service.CaptureAsync(CancellationToken.None);

        snapshot.LogDirectory.Should().Be(logDirectory);
        snapshot.RecentLogFile.Should().BeNull();
        snapshot.Availability.Should().Contain(entry =>
            entry.Field == "RecentLogFile" &&
            entry.State == SelfCheckAvailabilityState.Unavailable &&
            !string.IsNullOrWhiteSpace(entry.Reason));
    }

    [Fact(DisplayName = "7.构建哈希入口返回当前进程可执行文件的非空 SHA-256，并可被自检快照沿用")]
    public async Task Test007()
    {
        // Act
        string? buildHash = SelfCheckDiagnostics.ComputeBuildHash();
        var service = new SelfCheckDiagnostics(
            null,
            new SelfCheckDiagnosticsOptions
            {
                LaunchId = "launch-7",
                BuildHash = buildHash,
                StartupElapsedMs = 0,
            },
            new FixedTimeProvider(s_capturedAt));
        SelfCheckSnapshot snapshot = await service.CaptureAsync(CancellationToken.None);

        // Assert
        buildHash.Should().NotBeNullOrWhiteSpace();
        buildHash.Should().MatchRegex("^[0-9a-f]{64}$");
        snapshot.BuildHash.Should().Be(buildHash);
    }

    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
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

        internal string CreateDirectory(string relativePath)
        {
            string path = System.IO.Path.Combine(Path, relativePath);
            Directory.CreateDirectory(path);
            return path;
        }

        internal string WriteFile(string relativePath, string content)
        {
            string path = System.IO.Path.Combine(Path, relativePath);
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path)!);
            File.WriteAllText(path, content, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            return path;
        }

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
