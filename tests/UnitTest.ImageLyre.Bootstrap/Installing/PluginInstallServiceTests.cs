using FluentAssertions;
using ImageLyre.Bootstrap.Installing;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace ImageLyre.Bootstrap.Tests.Installing;

/// <summary>守住 Stage 结果、Skipped、投影特殊目录与 previous/staged 的逐包判断。</summary>
public sealed class PluginInstallServiceTests
{
    private static readonly Version Host = new(1, 5, 0, 0);

    [Fact(DisplayName = "1.合法包通过兼容校验并暂存到实际 scope root")]
    public void Test001()
    {
        using var scope = new InstallingTestScope();
        string zip = scope.CreateZip(
            scope.PackageId,
            InstallingTestScope.ValidManifest(scope.PackageId, minimum: "1.0.0", maximum: "2.0.0"));
        var service = new PluginInstallService(scope.CreateOptions(), Host, NullLogger<PluginInstallService>.Instance);

        PluginStageOutcome outcome = service.Stage(zip);

        outcome.Accepted.Should().BeTrue(outcome.Reason);
        outcome.Skipped.Should().BeFalse();
        outcome.PackageId.Should().Be(scope.PackageId);
        outcome.Version.Should().Be("1.2.3.4");
        outcome.ContentDigest.Should().NotBeNullOrWhiteSpace();
        outcome.StagingDirectory.Should().NotBeNullOrWhiteSpace();
        outcome.StagingDirectory.Should().StartWith(scope.ScopeRoot);
        Directory.Exists(scope.ScopeRoot).Should().BeTrue();
        service.InspectInstalled().Should().BeEmpty();
    }

    [Fact(DisplayName = "2.同版本同摘要第二次 Stage 返回 Skipped，不产生新暂存目录")]
    public void Test002()
    {
        using var scope = new InstallingTestScope();
        string zip = scope.CreateZip(scope.PackageId, InstallingTestScope.ValidManifest(scope.PackageId));
        var service = new PluginInstallService(scope.CreateOptions(), Host, NullLogger<PluginInstallService>.Instance);

        PluginStageOutcome first = service.Stage(zip);
        PluginStageOutcome second = service.Stage(zip);

        first.Accepted.Should().BeTrue(first.Reason);
        second.Accepted.Should().BeTrue(second.Reason);
        second.Skipped.Should().BeTrue();
        second.StagingDirectory.Should().BeEmpty();
        second.PackageId.Should().Be(scope.PackageId);
        second.ContentDigest.Should().Be(first.ContentDigest);
    }

    [Fact(DisplayName = "3.投影只枚举包目录，跳过 records/staging/previous，按包判断 staged")]
    public void Test003()
    {
        using var scope = new InstallingTestScope();
        scope.CreateMarker();
        string packageDirectory = scope.WritePackageManifest(scope.PackageId, "2.3.4.5");
        string otherDirectory = scope.WritePackageManifest("lyre.test.other", "1.0.0.0");

        Directory.CreateDirectory(Path.Combine(scope.ScopeRoot, ".records"));
        Directory.CreateDirectory(Path.Combine(scope.ScopeRoot, ".staging", scope.PackageId + "-" + Guid.NewGuid().ToString("N")));
        Directory.CreateDirectory(Path.Combine(scope.ScopeRoot, ".staging", "lyre.test.other-" + Guid.NewGuid().ToString("N")));
        Directory.CreateDirectory(Path.Combine(scope.ScopeRoot, scope.PackageId + ".previous-1.0.0.0-" + Guid.NewGuid().ToString("N")));
        Directory.CreateDirectory(Path.Combine(scope.ScopeRoot, scope.PackageId + ".previous-failed-" + Guid.NewGuid().ToString("N")));

        var service = new PluginInstallService(scope.CreateOptions(), Host, NullLogger<PluginInstallService>.Instance);
        IReadOnlyList<InstalledPluginProjection> projection = service.InspectInstalled();

        projection.Should().HaveCount(2);
        projection.Select(item => item.PackageId).Should().Equal("lyre.test.install", "lyre.test.other");
        InstalledPluginProjection item = projection.Single(entry => entry.PackageId == scope.PackageId);
        item.Version.Should().Be("2.3.4.5");
        item.Directory.Should().Be(packageDirectory);
        item.HasPreviousVersion.Should().BeTrue();
        item.HasStagedTransaction.Should().BeTrue();
        projection.Single(entry => entry.PackageId == "lyre.test.other").HasStagedTransaction.Should().BeTrue();
        projection.Any(entry => entry.PackageId is ".records" or ".staging").Should().BeFalse();
        Directory.Exists(otherDirectory).Should().BeTrue();
    }

    [Fact(DisplayName = "4.兼容校验拒绝时不调用 Stage，也不创建实际根")]
    public void Test004()
    {
        using var scope = new InstallingTestScope();
        string zip = scope.CreateZip(
            scope.PackageId,
            """{"id":"lyre.test.install","version":"1.0.0.0","lyre":{"requiresHost":{"min":"9.0.0"}}}""");
        var service = new PluginInstallService(scope.CreateOptions(), Host, NullLogger<PluginInstallService>.Instance);

        PluginStageOutcome outcome = service.Stage(zip);

        outcome.Accepted.Should().BeFalse();
        outcome.RejectionCode.Should().Be("HostOutOfRange");
        Directory.Exists(scope.BaseRoot).Should().BeFalse();
        service.InspectInstalled().Should().BeEmpty();
    }

    [Fact(DisplayName = "5.已写坏 marker 时投影为空而不是读私有记录")]
    public void Test005()
    {
        using var scope = new InstallingTestScope();
        Directory.CreateDirectory(scope.ScopeRoot);
        File.WriteAllText(Path.Combine(scope.ScopeRoot, PluginInstallPaths.ScopeFileName), "{ bad");
        var service = new PluginInstallService(scope.CreateOptions(), Host, NullLogger<PluginInstallService>.Instance);

        service.InspectInstalled().Should().BeEmpty();
    }
}
