using FluentAssertions;
using ImageLyre.Bootstrap.Installing;
using Xunit;

namespace ImageLyre.Bootstrap.Tests.Installing;

/// <summary>守住 zip 根部清单、版本格式、宿主区间的接受与拒绝边界。</summary>
public sealed class PluginCompatibilityPolicyTests
{
    private static readonly Version Host = new(1, 5, 0, 0);

    [Fact(DisplayName = "1.合法 v1 清单通过，含 lyre 区间边界")]
    public void Test001()
    {
        using var scope = new InstallingTestScope();
        string zip = scope.CreateZip(
            scope.PackageId,
            InstallingTestScope.ValidManifest(scope.PackageId, minimum: "1.0.0", maximum: "2.0.0"));

        CompatibilityDecision decision = PluginCompatibilityPolicy.Check(zip, Host);

        decision.IsCompatible.Should().BeTrue();
        decision.PackageId.Should().Be(scope.PackageId);
        decision.PackageVersion.Should().Be("1.2.3.4");
    }

    [Fact(DisplayName = "2.v 缺失按 1；显式 v=2 拒绝")]
    public void Test002()
    {
        using var scope = new InstallingTestScope();
        string missing = scope.CreateZip(scope.PackageId, InstallingTestScope.ValidManifest(scope.PackageId));
        string versionTwo = scope.CreateZip(
            "lyre.test.v2",
            InstallingTestScope.ValidManifest("lyre.test.v2", manifestVersion: 2));
        string versionThree = scope.CreateZip(
            "lyre.test.v3",
            InstallingTestScope.ValidManifest("lyre.test.v3", manifestVersion: 3));

        PluginCompatibilityPolicy.Check(missing, Host).IsCompatible.Should().BeTrue();
        CompatibilityDecision rejected = PluginCompatibilityPolicy.Check(versionTwo, Host);
        rejected.IsCompatible.Should().BeFalse();
        rejected.RejectionCode.Should().Be("UnsupportedManifestVersion");
        PluginCompatibilityPolicy.Check(versionThree, Host).RejectionCode.Should().Be("UnsupportedManifestVersion");
    }

    [Fact(DisplayName = "3.id/version 为空、嵌套清单、坏 zip 都拒绝")]
    public void Test003()
    {
        using var scope = new InstallingTestScope();
        string missingId = scope.CreateZip("lyre.test.id", """{"version":"1.0.0.0"}""");
        string missingVersion = scope.CreateZip("lyre.test.version", """{"id":"lyre.test.version"}""");
        string nested = scope.CreateZip(
            "lyre.test.nested",
            InstallingTestScope.ValidManifest("lyre.test.nested"),
            includeRootManifest: false,
            manifestEntryName: "nested/plugin.json");
        string broken = Path.Combine(scope.Root, "lyre.test.broken.zip");
        File.WriteAllText(broken, "not a zip");

        PluginCompatibilityPolicy.Check(missingId, Host).RejectionCode.Should().Be("MissingId");
        PluginCompatibilityPolicy.Check(missingVersion, Host).RejectionCode.Should().Be("MissingVersion");
        PluginCompatibilityPolicy.Check(nested, Host).RejectionCode.Should().Be("ManifestMissing");
        PluginCompatibilityPolicy.Check(broken, Host).RejectionCode.Should().Be("InvalidZip");
    }

    [Fact(DisplayName = "4.清单 64 KiB 上限生效")]
    public void Test004()
    {
        using var scope = new InstallingTestScope();
        string huge = "{\"id\":\"lyre.test.huge\",\"version\":\"1.0.0.0\",\"pad\":\"" + new string('x', 70_000) + "\"}";
        string zip = scope.CreateZip("lyre.test.huge", huge);

        CompatibilityDecision decision = PluginCompatibilityPolicy.Check(zip, Host);

        decision.IsCompatible.Should().BeFalse();
        decision.RejectionCode.Should().Be("ManifestTooLarge");
    }

    [Fact(DisplayName = "5.宿主区间是包含边界，越界拒绝")]
    public void Test005()
    {
        using var scope = new InstallingTestScope();
        string inRange = scope.CreateZip(
            "lyre.test.inrange",
            InstallingTestScope.ValidManifest("lyre.test.inrange", minimum: "1.5.0", maximum: "1.5.0"));
        string tooNew = scope.CreateZip(
            "lyre.test.toonew",
            InstallingTestScope.ValidManifest("lyre.test.toonew", minimum: "1.6.0"));

        CompatibilityDecision accepted = PluginCompatibilityPolicy.Check(inRange, Host);
        CompatibilityDecision rejected = PluginCompatibilityPolicy.Check(tooNew, Host);

        accepted.IsCompatible.Should().BeTrue();
        rejected.RejectionCode.Should().Be("HostOutOfRange");
        rejected.Reason.Should().Contain("1.5.0.0");
    }

    [Fact(DisplayName = "6.min>max、非法版本、requiresHost 非对象都拒绝")]
    public void Test006()
    {
        using var scope = new InstallingTestScope();
        string reversed = scope.CreateZip(
            "lyre.test.reversed",
            InstallingTestScope.ValidManifest("lyre.test.reversed", minimum: "2.0.0", maximum: "1.0.0"));
        string invalid = scope.CreateZip(
            "lyre.test.invalid",
            InstallingTestScope.ValidManifest("lyre.test.invalid", minimum: "not-a-version"));
        string badShape = scope.CreateZip(
            "lyre.test.shape",
            """{"id":"lyre.test.shape","version":"1.0.0.0","lyre":{"requiresHost":[]}}""");

        PluginCompatibilityPolicy.Check(reversed, Host).RejectionCode.Should().Be("InvalidHostRange");
        PluginCompatibilityPolicy.Check(invalid, Host).RejectionCode.Should().Be("InvalidHostRange");
        PluginCompatibilityPolicy.Check(badShape, Host).RejectionCode.Should().Be("InvalidHostRange");
    }

    [Fact(DisplayName = "7.lyre 缺失接受，requiresHost 缺省两侧无界")]
    public void Test007()
    {
        using var scope = new InstallingTestScope();
        string noLyre = scope.CreateZip(
            "lyre.test.nolyre",
            """{"id":"lyre.test.nolyre","version":"1.0.0.0"}""");
        string noRange = scope.CreateZip(
            "lyre.test.norange",
            """{"id":"lyre.test.norange","version":"1.0.0.0","lyre":{}}""");

        PluginCompatibilityPolicy.Check(noLyre, Host).IsCompatible.Should().BeTrue();
        PluginCompatibilityPolicy.Check(noRange, Host).IsCompatible.Should().BeTrue();
    }

    [Fact(DisplayName = "8.plugin.json version 必须四段，三段在 Stage 前以 VersionNotFourPart 拒绝")]
    public void Test008()
    {
        using var scope = new InstallingTestScope();
        string zip = scope.CreateZip(
            "lyre.test.threepart",
            InstallingTestScope.ValidManifest("lyre.test.threepart", version: "1.0.0"));

        CompatibilityDecision decision = PluginCompatibilityPolicy.Check(zip, Host);

        decision.IsCompatible.Should().BeFalse();
        decision.RejectionCode.Should().Be("VersionNotFourPart");
        decision.Reason.Should().Contain("四段");
        decision.Reason.Should().Contain("cangming 0.1.12.1204");
    }
}
