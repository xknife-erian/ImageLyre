using FluentAssertions;
using ImageLyre.Contracts.Governance;
using ImageLyre.Governance;
using Xunit;

namespace ImageLyre.App.Tests;

/// <summary>守住随宿主分发到输出目录的 release.manifest.json 为 v2 且保护名单正确。</summary>
public sealed class ReleaseManifestTests
{
    private static readonly string[] s_expectedProtected =
    [
        "lyre.shell.workbench",
        "lyre.feature.plugins",
        "lyre.feature.about",
        "lyre.feature.commandpalette",
        "lyre.feature.preference",
        "lyre.module.actionconditions",
        "lyre.module.commands",
        "lyre.module.habits",
        "lyre.module.keybindingdispatch",
        "lyre.module.keybindings",
        "lyre.module.preferences",
        "lyre.capability.platform",
        "lyre.capability.performance",
    ];

    [Fact(DisplayName = "1.分发清单为 v2，包含 13 个 protected、3 个 critical 且不含故障样本")]
    public void Test001()
    {
        // Act
        ReleaseManifestReadResult result = ReleaseManifestReader.Read(
            Path.Combine(AppContext.BaseDirectory, "release.manifest.json"));

        // Assert
        result.Diagnostic.Should().BeNull();
        result.ProtectionDiagnostic.Should().BeNull();
        result.Manifest.Should().NotBeNull();
        ReleaseManifest manifest = result.Manifest!;
        manifest.Schema.Should().Be("lyre.release-manifest/v2");
        manifest.OfficialPlugins.Should().HaveCount(5);
        manifest.ProtectedPlugins.Should().BeEquivalentTo(s_expectedProtected);
        manifest.CriticalPlugins.Should().Equal(
            "lyre.shell.workbench",
            "lyre.module.commands",
            "lyre.module.actionconditions");
        manifest.ProtectedPlugins.Should().NotContain("lyre.test.broken");
        manifest.CriticalPlugins.Should().OnlyContain(id => manifest.ProtectedPlugins.Contains(id));
    }

    [Fact(DisplayName = "2.分发清单生成保护策略后可查询两轴且未知插件默认非保护")]
    public void Test002()
    {
        // Arrange
        ReleaseManifest manifest = ReleaseManifestReader.Read(
            Path.Combine(AppContext.BaseDirectory, "release.manifest.json")).Manifest!;
        var policy = new PluginProtectionPolicy(manifest);

        // Act & Assert
        policy.PolicyVersion.Should().Be("lyre.release-manifest/v2");
        policy.IsProtected("lyre.feature.plugins").Should().BeTrue();
        policy.IsCritical("lyre.feature.plugins").Should().BeFalse();
        policy.IsCritical("lyre.shell.workbench").Should().BeTrue();
        policy.IsProtected("lyre.unknown").Should().BeFalse();
        policy.IsCritical("lyre.unknown").Should().BeFalse();
    }
}
