using Cangming.PicoPlugins.Core;
using FluentAssertions;
using ImageLyre.Bootstrap.Startup;
using ImageLyre.Contracts.Governance;
using Xunit;

namespace ImageLyre.Bootstrap.Tests.Startup;

/// <summary>守住插件失败的纯分类：只有 Failed 状态映射为 Degraded 结果，其余状态映射为 Completed。</summary>
public sealed class StartPluginsStepTests
{
    [Fact(DisplayName = "1.只有 Failed 插件产生降级诊断与 Degraded 结果，Running 与 Stopped 插件不产生")]
    public void Test001()
    {
        // Act
        StepResult result = StartPluginsStep.CreateResult(
        [
            ("lyre.capability.platform", PluginState.Running),
            ("lyre.test.broken", PluginState.Failed),
            ("lyre.capability.performance", PluginState.Stopped),
        ]);

        // Assert
        result.Outcome.Should().Be(StepOutcome.Degraded);
        result.Diagnostics.Should().ContainSingle()
            .Which.Should().BeEquivalentTo(new StepDiagnostic(
                "lyre.test.broken",
                "插件启动状态为 Failed，已降级继续。"));
    }

    [Fact(DisplayName = "2.没有 Failed 插件时结果为 Completed 且不带诊断")]
    public void Test002()
    {
        // Act
        StepResult result = StartPluginsStep.CreateResult(
        [
            ("lyre.capability.platform", PluginState.Running),
            ("lyre.capability.performance", PluginState.Stopped),
        ]);

        // Assert
        result.Outcome.Should().Be(StepOutcome.Completed);
        result.Error.Should().BeNull();
        result.Diagnostics.Should().BeNull();
    }

    [Fact(DisplayName = "3.critical 插件缺失或失败时显式返回 Failed 并带 LYRE-PROTECT-002 诊断")]
    public void Test003()
    {
        // Arrange
        IPluginProtectionPolicy policy = new TestPolicy(
            protectedPlugins: ["lyre.shell.workbench"],
            criticalPlugins: ["lyre.shell.workbench"]);

        // Act
        StepResult missing = StartPluginsStep.CreateResult([], policy);
        StepResult failed = StartPluginsStep.CreateResult(
            [("lyre.shell.workbench", PluginState.Failed)],
            policy);

        // Assert
        missing.Outcome.Should().Be(StepOutcome.Failed);
        missing.Error.Should().BeOfType<InvalidOperationException>()
            .Which.Message.Should().Contain("lyre.shell.workbench").And.Contain("缺失");
        missing.Diagnostics.Should().Contain(diagnostic =>
            diagnostic.Module == "lyre.shell.workbench" &&
            diagnostic.Message.Contains(PluginProtectionDiagnosticCodes.ProtectedPluginUnavailable));
        failed.Outcome.Should().Be(StepOutcome.Failed);
        failed.Error!.Message.Should().Contain("lyre.shell.workbench").And.Contain("失败");
    }

    [Fact(DisplayName = "4.protected 非关键插件失败只降级，不阻断启动")]
    public void Test004()
    {
        // Arrange
        IPluginProtectionPolicy policy = new TestPolicy(
            protectedPlugins: ["lyre.feature.plugins", "lyre.shell.workbench"],
            criticalPlugins: ["lyre.shell.workbench"]);

        // Act
        StepResult result = StartPluginsStep.CreateResult(
            [
                ("lyre.shell.workbench", PluginState.Running),
                ("lyre.feature.plugins", PluginState.Failed),
            ],
            policy);

        // Assert
        result.Outcome.Should().Be(StepOutcome.Degraded);
        result.Error.Should().BeNull();
        result.Diagnostics.Should().Contain(diagnostic =>
            diagnostic.Module == "lyre.feature.plugins" &&
            diagnostic.Message.Contains(PluginProtectionDiagnosticCodes.ProtectedPluginUnavailable));
    }

    [Fact(DisplayName = "5.critical 插件存在且 Running 时不阻断，缺失 protected 非关键插件只产生降级诊断")]
    public void Test005()
    {
        // Arrange
        IPluginProtectionPolicy policy = new TestPolicy(
            protectedPlugins: ["lyre.shell.workbench", "lyre.feature.about"],
            criticalPlugins: ["lyre.shell.workbench"]);

        // Act
        StepResult result = StartPluginsStep.CreateResult(
            [("lyre.shell.workbench", PluginState.Running)],
            policy);

        // Assert
        result.Outcome.Should().Be(StepOutcome.Degraded);
        result.Diagnostics.Should().ContainSingle()
            .Which.Module.Should().Be("lyre.feature.about");
    }

    private sealed class TestPolicy(string[] protectedPlugins, string[] criticalPlugins) : IPluginProtectionPolicy
    {
        public string PolicyVersion => "test";

        public IReadOnlyList<string> ProtectedPlugins => protectedPlugins;

        public IReadOnlyList<string> CriticalPlugins => criticalPlugins;

        public bool IsProtected(string pluginId) => protectedPlugins.Contains(pluginId, StringComparer.Ordinal);

        public bool IsCritical(string pluginId) => criticalPlugins.Contains(pluginId, StringComparer.Ordinal);
    }
}
