using FluentAssertions;
using ImageLyre.Contracts.Governance;
using Xunit;

namespace ImageLyre.Governance.Tests;

/// <summary>守住 critical 缺失/失败阻断启动、protected 非关键失败只降级，以及非法用户操作拒绝。</summary>
public sealed class PluginProtectionRulesTests
{
    [Fact(DisplayName = "1.critical 插件启动失败阻断启动并产生 LYRE-PROTECT-002")]
    public void Test001()
    {
        // Arrange
        IPluginProtectionPolicy policy = CreatePolicy(
            protectedPlugins: ["lyre.shell.workbench", "lyre.feature.about"],
            criticalPlugins: ["lyre.shell.workbench"]);

        // Act
        PluginProtectionEvaluation evaluation = PluginProtectionRules.Evaluate(
            policy,
            presentPluginIds: ["lyre.shell.workbench", "lyre.feature.about"],
            failedPluginIds: ["lyre.shell.workbench"]);

        // Assert
        evaluation.BlocksStartup.Should().BeTrue();
        evaluation.Diagnostics.Should().ContainSingle();
        evaluation.Diagnostics[0].Code.Should().Be(PluginProtectionDiagnosticCodes.ProtectedPluginUnavailable);
        evaluation.Diagnostics[0].PluginId.Should().Be("lyre.shell.workbench");
        evaluation.Diagnostics[0].Message.Should().Contain("lyre.shell.workbench").And.Contain("失败");
    }

    [Fact(DisplayName = "2.critical 插件缺失阻断启动并产生 LYRE-PROTECT-002")]
    public void Test002()
    {
        // Arrange
        IPluginProtectionPolicy policy = CreatePolicy(
            protectedPlugins: ["lyre.shell.workbench", "lyre.feature.about"],
            criticalPlugins: ["lyre.shell.workbench"]);

        // Act
        PluginProtectionEvaluation evaluation = PluginProtectionRules.Evaluate(
            policy,
            presentPluginIds: ["lyre.feature.about"],
            failedPluginIds: []);

        // Assert
        evaluation.BlocksStartup.Should().BeTrue();
        evaluation.Diagnostics.Should().ContainSingle();
        evaluation.Diagnostics[0].Code.Should().Be(PluginProtectionDiagnosticCodes.ProtectedPluginUnavailable);
        evaluation.Diagnostics[0].PluginId.Should().Be("lyre.shell.workbench");
        evaluation.Diagnostics[0].Message.Should().Contain("lyre.shell.workbench").And.Contain("缺失");
    }

    [Fact(DisplayName = "3.protected 非关键插件失败只降级，不阻断启动并产生 LYRE-PROTECT-002")]
    public void Test003()
    {
        // Arrange
        IPluginProtectionPolicy policy = CreatePolicy(
            protectedPlugins: ["lyre.shell.workbench", "lyre.feature.about"],
            criticalPlugins: ["lyre.shell.workbench"]);

        // Act
        PluginProtectionEvaluation evaluation = PluginProtectionRules.Evaluate(
            policy,
            presentPluginIds: ["lyre.shell.workbench", "lyre.feature.about"],
            failedPluginIds: ["lyre.feature.about"]);

        // Assert
        evaluation.BlocksStartup.Should().BeFalse();
        evaluation.Diagnostics.Should().ContainSingle();
        evaluation.Diagnostics[0].Code.Should().Be(PluginProtectionDiagnosticCodes.ProtectedPluginUnavailable);
        evaluation.Diagnostics[0].PluginId.Should().Be("lyre.feature.about");
        evaluation.Diagnostics[0].Message.Should().Contain("lyre.feature.about").And.Contain("失败");
    }

    [Fact(DisplayName = "4.protected 非关键插件缺失只产生诊断，不阻断启动")]
    public void Test004()
    {
        // Arrange
        IPluginProtectionPolicy policy = CreatePolicy(
            protectedPlugins: ["lyre.shell.workbench", "lyre.feature.about"],
            criticalPlugins: ["lyre.shell.workbench"]);

        // Act
        PluginProtectionEvaluation evaluation = PluginProtectionRules.Evaluate(
            policy,
            presentPluginIds: ["lyre.shell.workbench"],
            failedPluginIds: []);

        // Assert
        evaluation.BlocksStartup.Should().BeFalse();
        evaluation.Diagnostics.Should().ContainSingle();
        evaluation.Diagnostics[0].PluginId.Should().Be("lyre.feature.about");
        evaluation.Diagnostics[0].Message.Should().Contain("缺失");
    }

    [Fact(DisplayName = "5.非保护插件失败不产生保护诊断也不阻断启动")]
    public void Test005()
    {
        // Arrange
        IPluginProtectionPolicy policy = CreatePolicy(
            protectedPlugins: ["lyre.shell.workbench"],
            criticalPlugins: ["lyre.shell.workbench"]);

        // Act
        PluginProtectionEvaluation evaluation = PluginProtectionRules.Evaluate(
            policy,
            presentPluginIds: ["lyre.shell.workbench", "lyre.other"],
            failedPluginIds: ["lyre.other"]);

        // Assert
        evaluation.BlocksStartup.Should().BeFalse();
        evaluation.Diagnostics.Should().BeEmpty();
    }

    [Fact(DisplayName = "6.critical 与 protected 两轴独立，仅有 critical 的失败同样阻断启动")]
    public void Test006()
    {
        // Arrange
        IPluginProtectionPolicy policy = CreatePolicy(
            protectedPlugins: ["lyre.protected.only"],
            criticalPlugins: ["lyre.critical.only"]);

        // Act
        PluginProtectionEvaluation evaluation = PluginProtectionRules.Evaluate(
            policy,
            presentPluginIds: ["lyre.protected.only", "lyre.critical.only"],
            failedPluginIds: ["lyre.critical.only"]);

        // Assert
        evaluation.BlocksStartup.Should().BeTrue();
        evaluation.Diagnostics.Should().ContainSingle();
        evaluation.Diagnostics[0].PluginId.Should().Be("lyre.critical.only");
    }

    [Fact(DisplayName = "7.受保护插件的禁用与卸载操作被拒绝并产生 LYRE-PROTECT-003，其他操作不被策略拒绝")]
    public void Test007()
    {
        // Arrange
        IPluginProtectionPolicy policy = CreatePolicy(
            protectedPlugins: ["lyre.feature.about"],
            criticalPlugins: ["lyre.feature.about"]);

        // Act
        PluginProtectionDiagnostic? disable = PluginProtectionRules.RejectOperation(
            policy,
            "lyre.feature.about",
            PluginOperation.Disable);
        PluginProtectionDiagnostic? uninstall = PluginProtectionRules.RejectOperation(
            policy,
            "lyre.feature.about",
            PluginOperation.Uninstall);
        PluginProtectionDiagnostic? update = PluginProtectionRules.RejectOperation(
            policy,
            "lyre.feature.about",
            PluginOperation.Update);
        PluginProtectionDiagnostic? unknown = PluginProtectionRules.RejectOperation(
            policy,
            "lyre.unknown",
            PluginOperation.Uninstall);

        // Assert
        disable.Should().NotBeNull();
        disable!.Code.Should().Be(PluginProtectionDiagnosticCodes.OperationDenied);
        disable.PluginId.Should().Be("lyre.feature.about");
        disable.Message.Should().Contain("Disable");
        uninstall.Should().NotBeNull();
        uninstall!.Code.Should().Be(PluginProtectionDiagnosticCodes.OperationDenied);
        update.Should().BeNull();
        unknown.Should().BeNull();
    }

    private static IPluginProtectionPolicy CreatePolicy(
        IReadOnlyList<string> protectedPlugins,
        IReadOnlyList<string> criticalPlugins) =>
        new PluginProtectionPolicy(new ReleaseManifest(
            "lyre.release-manifest/v2",
            [new RequiredContract("ImageLyre.Contracts.Platform.IPlatformCapabilities", "平台能力是其他能力的前置")],
            ["lyre.shell.workbench"],
            protectedPlugins,
            criticalPlugins));
}
