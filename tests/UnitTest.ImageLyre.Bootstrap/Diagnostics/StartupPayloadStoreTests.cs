using System.Text;
using System.Text.Json;
using FluentAssertions;
using ImageLyre.Bootstrap.Diagnostics;
using ImageLyre.Contracts.Diagnostics;
using Xunit;

namespace ImageLyre.Bootstrap.Tests.Diagnostics;

/// <summary>守住固定 startup-last.json 的原子写、schema 校验与失败降级。</summary>
public sealed class StartupPayloadStoreTests
{
    [Fact(DisplayName = "1.WriteAsync 原子替换固定文件并可被 ReadAsync 读回")]
    public async Task Test001()
    {
        using var temp = new TempDirectory();
        var store = new StartupPayloadStore(temp.Path);
        StartupPayload first = CreatePayload("launch-1", "first");
        StartupPayload second = CreatePayload("launch-2", "second");

        StartupPayloadWriteResult firstResult = await store.WriteAsync(first, TestContext.Current.CancellationToken);
        StartupPayloadWriteResult secondResult = await store.WriteAsync(second, TestContext.Current.CancellationToken);
        StartupPayloadReadResult read = await store.ReadAsync(TestContext.Current.CancellationToken);

        firstResult.Success.Should().BeTrue();
        secondResult.Success.Should().BeTrue();
        store.FilePath.Should().Be(Path.Combine(temp.Path, "startup-last.json"));
        read.Success.Should().BeTrue();
        read.Payload.Should().NotBeNull();
        read.Payload!.LaunchId.Should().Be("launch-2");
        read.Payload.RootCauseMessage.Should().Be("second");
        read.Payload.Schema.Should().Be("lyre.startup/v1");
        Directory.GetFiles(temp.Path, "*.tmp").Should().BeEmpty();

        string json = File.ReadAllText(store.FilePath);
        using JsonDocument document = JsonDocument.Parse(json);
        document.RootElement.GetProperty("schema").GetString().Should().Be("lyre.startup/v1");
        document.RootElement.GetProperty("launchId").GetString().Should().Be("launch-2");
    }

    [Fact(DisplayName = "2.WriteAsync 在目标被目录占据时返回失败且不抛、不留下临时文件")]
    public async Task Test002()
    {
        using var temp = new TempDirectory();
        var store = new StartupPayloadStore(temp.Path);
        Directory.CreateDirectory(Path.Combine(temp.Path, "startup-last.json"));

        Func<Task> write = async () =>
        {
            StartupPayloadWriteResult result = await store.WriteAsync(
                CreatePayload("launch-3", "write-failed"),
                TestContext.Current.CancellationToken);
            result.Success.Should().BeFalse();
            result.ErrorCode.Should().Be("LYRE-SELF-005");
            result.Reason.Should().NotBeNullOrWhiteSpace();
        };

        await write.Should().NotThrowAsync();
        Directory.Exists(Path.Combine(temp.Path, "startup-last.json")).Should().BeTrue();
        Directory.GetFiles(temp.Path, "*.tmp").Should().BeEmpty();
    }

    [Fact(DisplayName = "3.ReadAsync 对缺失、损坏与 schema 不匹配的文件返回失败结果")]
    public async Task Test003()
    {
        using var temp = new TempDirectory();
        var store = new StartupPayloadStore(temp.Path);

        StartupPayloadReadResult missing = await store.ReadAsync(TestContext.Current.CancellationToken);
        File.WriteAllText(store.FilePath, "{not-json", new UTF8Encoding(false));
        StartupPayloadReadResult corrupt = await store.ReadAsync(TestContext.Current.CancellationToken);
        File.WriteAllText(
            store.FilePath,
            """{"schema":"lyre.startup/v2","launchId":"x","capturedAt":"2026-12-17T00:00:00Z","success":true,"steps":[]}""",
            new UTF8Encoding(false));
        StartupPayloadReadResult wrongSchema = await store.ReadAsync(TestContext.Current.CancellationToken);

        missing.Success.Should().BeFalse();
        missing.Payload.Should().BeNull();
        missing.Reason.Should().NotBeNullOrWhiteSpace();
        corrupt.Success.Should().BeFalse();
        corrupt.Payload.Should().BeNull();
        corrupt.Reason.Should().NotBeNullOrWhiteSpace();
        wrongSchema.Success.Should().BeFalse();
        wrongSchema.Payload.Should().BeNull();
    }

    [Fact(DisplayName = "4.默认状态目录固定为 LocalAppData\\ImageLyre，文件名为 startup-last.json")]
    public void Test004()
    {
        string expected = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "ImageLyre");

        StartupPayloadStore.DefaultStateDirectory.Should().Be(expected);
        new StartupPayloadStore().StateDirectory.Should().Be(expected);
        new StartupPayloadStore().FilePath.Should().Be(Path.Combine(expected, "startup-last.json"));
    }

    private static StartupPayload CreatePayload(string launchId, string message) => new()
    {
        LaunchId = launchId,
        CapturedAt = new DateTimeOffset(2026, 12, 17, 10, 20, 30, TimeSpan.Zero),
        Success = false,
        RootCauseType = nameof(InvalidOperationException),
        RootCauseMessage = message,
        FailedStepId = "plugins.start",
        LogDirectory = "C:\\logs",
        LogDirectoryFallbackReason = "实际目录不可写",
        StartupReportPath = "C:\\reports\\startup.json",
        BuildHash = "hash-1",
        SessionId = "session-1",
        Steps =
        [
            new StartupStepSnapshot(
                "plugins.start",
                "plugins",
                "Host",
                "Failed",
                5.5,
                nameof(InvalidOperationException),
                RolledBack: false,
                Diagnostics: []),
        ],
    };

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
