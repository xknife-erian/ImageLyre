using FluentAssertions;
using ImageLyre.Contracts.Governance;
using Xunit;

namespace ImageLyre.Governance.Tests;

/// <summary>守住 v2 保护策略的版本、两轴查询与未知插件默认非保护。</summary>
public sealed class PluginProtectionPolicyTests
{
    [Fact(DisplayName = "1.策略版本取清单 schema，protected 与 critical 按清单查询且未知 Id 默认非保护")]
    public void Test001()
    {
        // Arrange
        ReleaseManifest manifest = CreateManifest(
            ["lyre.shell.workbench", "lyre.feature.about"],
            ["lyre.shell.workbench"]);

        // Act
        var policy = new PluginProtectionPolicy(manifest);

        // Assert
        policy.PolicyVersion.Should().Be("lyre.release-manifest/v2");
        policy.ProtectedPlugins.Should().Equal("lyre.shell.workbench", "lyre.feature.about");
        policy.CriticalPlugins.Should().Equal("lyre.shell.workbench");
        policy.IsProtected("lyre.shell.workbench").Should().BeTrue();
        policy.IsCritical("lyre.shell.workbench").Should().BeTrue();
        policy.IsProtected("lyre.feature.about").Should().BeTrue();
        policy.IsCritical("lyre.feature.about").Should().BeFalse();
        policy.IsProtected("lyre.unknown").Should().BeFalse();
        policy.IsCritical("lyre.unknown").Should().BeFalse();
        policy.IsProtected(" ").Should().BeFalse();
        policy.IsProtected(null!).Should().BeFalse();
    }

    [Fact(DisplayName = "2.protected 与 critical 两轴独立，不互相推导")]
    public void Test002()
    {
        // Arrange
        ReleaseManifest manifest = CreateManifest(["lyre.protected.only"], ["lyre.critical.only"]);
        var policy = new PluginProtectionPolicy(manifest);

        // Act & Assert
        policy.IsProtected("lyre.protected.only").Should().BeTrue();
        policy.IsCritical("lyre.protected.only").Should().BeFalse();
        policy.IsProtected("lyre.critical.only").Should().BeFalse();
        policy.IsCritical("lyre.critical.only").Should().BeTrue();
    }

    [Fact(DisplayName = "3.策略只接受 v2 清单，v1 构造被拒绝")]
    public void Test003()
    {
        // Arrange
        ReleaseManifest manifest = CreateManifest(["lyre.protected"], ["lyre.critical"])
            with { Schema = "lyre.release-manifest/v1" };

        // Act
        Action act = () => new PluginProtectionPolicy(manifest);

        // Assert
        act.Should().Throw<ArgumentException>().WithParameterName("manifest");
    }

    private static ReleaseManifest CreateManifest(
        IReadOnlyList<string> protectedPlugins,
        IReadOnlyList<string> criticalPlugins) =>
        new(
            "lyre.release-manifest/v2",
            [new RequiredContract("ImageLyre.Contracts.Platform.IPlatformCapabilities", "平台能力是其他能力的前置")],
            ["lyre.shell.workbench"],
            protectedPlugins,
            criticalPlugins);
}
