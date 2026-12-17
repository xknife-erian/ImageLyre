using Avalonia.Controls.ApplicationLifetimes;
using Cangming.PicoPlugins.Core;
using FluentAssertions;
using ImageLyre.Bootstrap;
using ImageLyre.Bootstrap.Startup;
using ImageLyre.Contracts.Diagnostics;
using ImageLyre.UI.Desktop.Diagnostics;
using ImageLyre.UI.Desktop.Startup;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace ImageLyre.UI.Desktop.Tests.Startup;

/// <summary>守住 T04 槽位创建步骤把实际槽位管理器接入 T03 诊断适配器，供后续窗口与报告读取。</summary>
public sealed class SlotDiagnosticsAttachTests
{
    [Fact(DisplayName = "1.创建槽位步骤调用 SlotDiagnosticsAdapter.Attach，随后可采集到该槽位")]
    public async Task Test001()
    {
        // Arrange
        using IHost host = BootstrapHostBuilder.Build(
            NullLoggerFactory.Instance,
            HostMode.Headless,
            configure: null,
            args: []);
        using var adapter = new SlotDiagnosticsAdapter();
        var context = new DesktopBootstrapContext(
            new ClassicDesktopStyleApplicationLifetime(),
            host.Services.GetRequiredService<IPluginManager>(),
            splash: null,
            adapter);
        var step = new CreateSlotManagerStep();
        adapter.IsAttached.Should().BeFalse();

        // Act
        StepResult result = await step.ExecuteAsync(context, TestContext.Current.CancellationToken);
        context.SlotManager!.ContributeSlot("alpha", "Alpha");
        SlotTableSnapshot snapshot = await adapter.CaptureAsync(TestContext.Current.CancellationToken);

        // Assert
        result.Outcome.Should().Be(StepOutcome.Completed);
        adapter.IsAttached.Should().BeTrue();
        snapshot.ErrorCode.Should().BeNull();
        snapshot.Rows.Should().ContainSingle().Which.SlotName.Should().Be("alpha");
    }

}
