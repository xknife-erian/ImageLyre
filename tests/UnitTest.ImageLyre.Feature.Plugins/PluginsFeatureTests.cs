using System.Globalization;
using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Cangming.PicoPlugins;
using Cangming.PicoPlugins.Core;
using Cangming.PicoPlugins.Core.Modules;
using Cangming.PicoPlugins.Core.Support;
using FluentAssertions;
using ImageLyre.Contracts;
using ImageLyre.Contracts.Diagnostics;
using ImageLyre.Contracts.Governance;
using ImageLyre.Feature.Plugins;
using ImageLyre.Localization;
using ImageLyre.Shell.Contracts.PluginCenter;
using ImageLyre.UI.Headless.Tests;
using Xunit;

namespace UnitTest.ImageLyre.Feature.Plugins;

/// <summary>守住插件中心 Feature 的内容提供者生命周期、纯投影、报告服务、中英文案与窗口基本生命周期。</summary>
[Collection("HeadlessUi")]
public sealed class PluginsFeatureTests : HeadlessUiTestBase
{
    [Fact(DisplayName = "1.插件声明保持 lyre.feature.plugins 且显示名为插件中心")]
    public void Test001()
    {
        var attribute = (PluginAttribute?)Attribute.GetCustomAttribute(
            typeof(PluginsFeature),
            typeof(PluginAttribute));

        attribute.Should().NotBeNull();
        attribute!.Id.Should().Be("lyre.feature.plugins");
        attribute.Name.Should().Be("插件中心");
    }

    [Fact(DisplayName = "2.有宿主时注册内容提供者，停止/释放撤销；CLI 无 host 时启动成功且不注册")]
    public async Task Test002()
    {
        // Arrange
        var host = new FakePluginCenterHost();
        (PluginsFeature feature, FakeGovernance _, FakeProtectionPolicy _, FakeOperationAvailability _, FakeSelfCheck _, FakeSlotDiagnostics _, LocalizationService _) =
            CreateFeature(host: host);

        // Act
        bool started = await feature.StartServiceAsync();

        // Assert
        started.Should().BeTrue();
        host.RegisterCalls.Should().Be(1);
        host.CurrentProvider.Should().BeSameAs(feature);
        host.ActiveProviderCount.Should().Be(1);
        await feature.StopServiceAsync();
        host.ActiveProviderCount.Should().Be(0);
        feature.Dispose();

        // Arrange & Act：CLI/无界面宿主没有 IPluginCenterHost
        (PluginsFeature noHostFeature, FakeGovernance _, FakeProtectionPolicy _, FakeOperationAvailability _, FakeSelfCheck _, FakeSlotDiagnostics _, LocalizationService _) =
            CreateFeature(host: null);
        bool noHostStarted = await noHostFeature.StartServiceAsync();

        // Assert
        noHostStarted.Should().BeTrue();
        noHostFeature.Window.Should().BeNull();
        await noHostFeature.StopServiceAsync();
        noHostFeature.Dispose();
    }

    [Fact(DisplayName = "3.插件页用户层按核心/其他分组，只显示用户字段；诊断详情含技术与操作原因，空态文案精确")]
    public void Test003()
    {
        // Arrange
        var localization = CreateLocalization();
        var policy = new FakeProtectionPolicy("lyre.feature.plugins", "lyre.feature.about")
            .WithCritical("lyre.feature.plugins");
        var operations = new FakeOperationAvailability { Reason = "R0 只读原因" };
        PluginSnapshot snapshot = Snapshot(
            Plugin("lyre.feature.plugins", "插件中心", "Failed", protectedByPolicy: true),
            Plugin("lyre.feature.about", "关于", "Running", protectedByPolicy: true));

        // Act
        PluginCenterPluginPage page = PluginCenterModel.BuildPluginPage(snapshot, policy, localization);
        string detail = PluginCenterModel.BuildPluginDetail(
            snapshot.Plugins[0],
            policy,
            operations,
            localization);

        // Assert
        page.ShowEmptyThirdParty.Should().BeTrue();
        page.CoreRows.Should().HaveCount(2);
        page.OtherRows.Should().BeEmpty();
        page.CoreRows.Select(row => row.Name).Should().Equal("插件中心", "关于");
        page.CoreRows[0].State.Should().Be("失败");
        page.CoreRows[0].FailureReason.Should().Be("失败原因文本");
        page.CoreRows[0].IsCore.Should().BeTrue();
        page.CoreRows.Select(row => row.Name).Should().NotContain("lyre.feature.plugins");
        localization.Get(PluginsStringKeys.EmptyThirdParty)
            .Should().Be("本版本仅包含内置核心插件，不支持安装、停用或卸载第三方插件");
        detail.Should().Contain("lyre.feature.plugins");
        detail.Should().Contain("Module");
        detail.Should().Contain("依赖数：2");
        detail.Should().Contain("分级：B");
        detail.Should().Contain("提供契约：ImageLyre.Contracts.Diagnostics.ISelfCheckDiagnostics");
        detail.Should().Contain("启动关键：是");
        detail.Should().Contain("受保护：是");
        detail.Should().Contain("R0 只读原因");
        detail.Should().NotContain("Origin");
        page.ShowEmptyThirdParty.Should().BeTrue();

        // Act & Assert：存在非核心插件时不再显示“仅包含核心插件”空态
        PluginSnapshot withOther = Snapshot(
            Plugin("lyre.feature.plugins", "插件中心", "Running", protectedByPolicy: true),
            Plugin("lyre.test.other", "其他插件", "Running", protectedByPolicy: false));
        PluginCenterPluginPage otherPage = PluginCenterModel.BuildPluginPage(withOther, policy, localization);
        otherPage.OtherRows.Should().ContainSingle().Which.Name.Should().Be("其他插件");
        otherPage.ShowEmptyThirdParty.Should().BeFalse();
    }

    [Fact(DisplayName = "4.健康结论按失败、受限、诊断与正常依次判定并列出受影响能力")]
    public void Test004()
    {
        // Act & Assert
        PluginCenterModel.EvaluateHealth(Snapshot(Plugin("a", "A", "Running", true)))
            .Health.Should().Be(PluginCenterHealth.Normal);
        PluginCenterModel.EvaluateHealth(Snapshot(Plugin("a", "A", "Failed", true)))
            .Health.Should().Be(PluginCenterHealth.Failed);
        PluginSnapshot restricted = new(
            DateTimeOffset.UtcNow,
            [Plugin("a", "A", "Running", true)],
            [],
            [],
            new RestrictedModeStatus(true, ["Missing.Contract"], "缺少提供方"));
        PluginCenterHealthResult restrictedResult = PluginCenterModel.EvaluateHealth(restricted);
        restrictedResult.Health.Should().Be(PluginCenterHealth.Restricted);
        restrictedResult.Affected.Should().Contain("Missing.Contract");
        PluginSnapshot degraded = new(
            DateTimeOffset.UtcNow,
            [Plugin("a", "A", "Running", true)],
            [],
            [new GovernanceDiagnostic("LYRE-GOV-001", "诊断", "a", null)],
            new RestrictedModeStatus(false, [], null));
        PluginCenterModel.EvaluateHealth(degraded).Health.Should().Be(PluginCenterHealth.Degraded);
    }

    [Fact(DisplayName = "5.报告摘要默认不读日志，支持包仅在显式勾选日志尾时读取并按上限预览/导出")]
    public async Task Test005()
    {
        // Arrange
        var selfCheck = new FakeSelfCheck
        {
            Tail = new LogTailResult(
                true,
                "C:\\logs\\test.csv",
                30,
                ["SECRET-LOG-LINE-1", "SECRET-LOG-LINE-2", "SECRET-LOG-LINE-3"],
                true,
                SelfCheckDiagnosticCodes.LogUnavailable,
                "截断"),
        };
        var report = new PluginCenterReportService(selfCheck);
        string temporary = Path.Combine(
            Path.GetTempPath(),
            "ImageLyre.Tests",
            Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(temporary);
        try
        {
            // Act：摘要与默认预览不读取日志
            string? summary = await report.FormatSummaryAsync(TestContext.Current.CancellationToken);
            SelfCheckSupportPackagePreview? noLog = await report.PreviewAsync(
                SelfCheckSupportPackageOptions.Default,
                TestContext.Current.CancellationToken);

            // Assert
            summary.Should().Contain("lyre.selfcheck/v1").And.NotContain("SECRET-LOG-LINE-1");
            selfCheck.LogTailCalls.Should().Be(0);
            noLog.Should().NotBeNull();
            noLog!.IncludesLogTail.Should().BeFalse();
            noLog.Content.Should().NotContain("SECRET-LOG-LINE-1");
            noLog.Success.Should().BeTrue();

            // Act：显式勾选日志尾时按行/字节上限读取并带截断标记
            var options = new SelfCheckSupportPackageOptions(
                IncludeLogTail: true,
                MaxLogLines: 1,
                MaxLogBytes: 64);
            SelfCheckSupportPackagePreview? withLog = await report.PreviewAsync(
                options,
                TestContext.Current.CancellationToken);

            // Assert
            selfCheck.LogTailCalls.Should().Be(1);
            selfCheck.LastMaxLines.Should().Be(1);
            selfCheck.LastMaxBytes.Should().Be(64);
            withLog.Should().NotBeNull();
            withLog!.IncludesLogTail.Should().BeTrue();
            withLog.LogTruncated.Should().BeTrue();
            withLog.LogLineCount.Should().Be(1);
            withLog.Content.Should().Contain("SECRET-LOG-LINE-3");
            withLog.Content.Should().NotContain("SECRET-LOG-LINE-1");
            withLog.Content.Should().Contain("lyre.selfcheck/v1");

            // Act：导出已预览支持包到输出目录
            SelfCheckReportWriteResult export = await report.ExportAsync(
                withLog,
                temporary,
                TestContext.Current.CancellationToken);

            // Assert
            export.Success.Should().BeTrue();
            export.FilePath.Should().NotBeNull();
            File.Exists(export.FilePath!).Should().BeTrue();
            File.ReadAllText(export.FilePath!).Should().Contain("lyre.selfcheck/v1");
        }
        finally
        {
            if (Directory.Exists(temporary))
                Directory.Delete(temporary, recursive: true);
        }
    }

    [Fact(DisplayName = "6.中英文案键完整、前缀一致且两套文本都非空")]
    public void Test006()
    {
        var zh = new CultureInfo("zh-CN");
        var en = new CultureInfo("en-US");

        foreach (string key in PluginsStringSource.AllKeys)
        {
            key.Should().StartWith("lyre.feature.plugins.");
            PluginsStringSource.TryGet(key, zh, out string zhText).Should().BeTrue("zh 缺少 {0}", key);
            PluginsStringSource.TryGet(key, en, out string enText).Should().BeTrue("en 缺少 {0}", key);
            zhText.Should().NotBeNullOrWhiteSpace();
            enText.Should().NotBeNullOrWhiteSpace();
        }
    }

    [Fact(DisplayName = "7.窗口无拥有者时显示、同实例复用、关闭清空并可被 Feature 停止关闭")]
    public async Task Test007()
    {
        await RunOnHeadlessUiAsync(async () =>
        {
            // Arrange
            (PluginsFeature feature, FakeGovernance _, FakeProtectionPolicy _, FakeOperationAvailability _, FakeSelfCheck selfCheck, FakeSlotDiagnostics _, LocalizationService localization) =
                CreateFeature(host: new FakePluginCenterHost());
            (await feature.StartServiceAsync()).Should().BeTrue();
            // Act
            await feature.OpenAsync(CancellationToken.None);
            PluginCenterWindow? window = feature.Window;
            await feature.OpenAsync(CancellationToken.None);

            // Assert
            window.Should().NotBeNull();
            window!.IsVisible.Should().BeTrue();
            feature.Window.Should().BeSameAs(window);
            window.Title.Should().Be("插件中心");
            string[] texts = [.. window.GetVisualDescendants().OfType<TextBlock>().Select(block => block.Text ?? string.Empty)];
            texts.Should().Contain("本版本仅包含内置核心插件，不支持安装、停用或卸载第三方插件");
            texts.Should().Contain("内置核心");
            Button[] buttons = [.. window.GetVisualDescendants().OfType<Button>()];
            buttons.Where(button => button.Content is string text && text.Contains("停用", StringComparison.Ordinal))
                .Should().BeEmpty();
            buttons.Where(button => button.Content is string text && text.Contains("卸载", StringComparison.Ordinal))
                .Should().BeEmpty();
            buttons.Where(button => button.Content is string text && text.Contains("更新", StringComparison.Ordinal))
                .Should().BeEmpty();
            selfCheck.CaptureCalls.Should().BeGreaterThan(0);

            // Act：关闭窗口与停止 Feature
            window.Close();
            Dispatcher.UIThread.RunJobs();
            feature.Window.Should().BeNull();
            await feature.StopServiceAsync();
            feature.Dispose();
        });
    }

    [Fact(DisplayName = "8.语言切换重建窗口标题，概览页显示旧运行五项并标注性能监控缺席")]
    public async Task Test008()
    {
        await RunOnHeadlessUiAsync(async () =>
        {
            // Arrange
            (PluginsFeature feature, FakeGovernance _, FakeProtectionPolicy _, FakeOperationAvailability _, FakeSelfCheck _, FakeSlotDiagnostics _, LocalizationService localization) =
                CreateFeature(host: new FakePluginCenterHost());
            (await feature.StartServiceAsync()).Should().BeTrue();
            await feature.OpenAsync(CancellationToken.None);
            PluginCenterWindow window = feature.Window!;

            // Act：语言切换
            localization.SetLanguageAsync("en-US").GetAwaiter().GetResult();
            Dispatcher.UIThread.RunJobs();

            // Assert
            window.Title.Should().Be("Plugin Center");
            localization.SetLanguageAsync("zh-CN").GetAwaiter().GetResult();
            Dispatcher.UIThread.RunJobs();

            // Act：切到“诊断→概览/自检”
            Button overview = window.GetVisualDescendants().OfType<Button>()
                .First(button => button.Content?.ToString() == "概览/自检");
            overview.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            Dispatcher.UIThread.RunJobs();
            string[] texts = [.. window.GetVisualDescendants().OfType<TextBlock>().Select(block => block.Text ?? string.Empty)];

            // Assert
            texts.Should().Contain(text => text.Contains("操作系统"));
            texts.Should().Contain(text => text.Contains("内存（工作集）"));
            texts.Should().Contain(text => text.Contains("线程"));
            texts.Should().Contain(text => text.Contains("CPU"));
            texts.Should().Contain(text => text.Contains("运行时长"));
            texts.Should().Contain(text => text.Contains("不可用（性能监控未提供）"));
            texts.Should().Contain(text => text.Contains("来源：宿主自检"));
            window.Close();
            Dispatcher.UIThread.RunJobs();
            await feature.StopServiceAsync();
            feature.Dispose();
        });
    }

    [Fact(DisplayName = "9.槽位页展示基础表四列并按 Changed 合并重读一次")]
    public async Task Test009()
    {
        await RunOnHeadlessUiAsync(async () =>
        {
            // Arrange
            (PluginsFeature feature, FakeGovernance _, FakeProtectionPolicy _, FakeOperationAvailability _, FakeSelfCheck _, FakeSlotDiagnostics slots, LocalizationService _) =
                CreateFeature(host: new FakePluginCenterHost());
            slots.Snapshot = new SlotTableSnapshot(
                DateTimeOffset.UtcNow,
                [new SlotTableRow("alpha", "Alpha", 1, [AttachmentKind.ToolbarButton])],
                null,
                null);
            (await feature.StartServiceAsync()).Should().BeTrue();
            await feature.OpenAsync(CancellationToken.None);
            PluginCenterWindow window = feature.Window!;
            slots.CaptureCalls.Should().Be(1);
            Button slotsNav = window.GetVisualDescendants().OfType<Button>()
                .First(button => button.Content?.ToString() == "槽位");

            // Act：切页并制造连续事件
            slotsNav.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            Dispatcher.UIThread.RunJobs();
            for (int index = 0; index < 5; index++)
                slots.RaiseChanged();
            for (int spin = 0; spin < 20 && slots.CaptureCalls < 2; spin++)
                Dispatcher.UIThread.RunJobs();

            // Assert
            string[] texts = [.. window.GetVisualDescendants().OfType<TextBlock>().Select(block => block.Text ?? string.Empty)];
            texts.Should().Contain(text => text.Contains("槽位名") && text.Contains("附件数"));
            texts.Should().Contain(text => text.Contains("alpha") && text.Contains("Alpha") && text.Contains("ToolbarButton"));
            slots.CaptureCalls.Should().Be(2);
            window.Close();
            Dispatcher.UIThread.RunJobs();
            await feature.StopServiceAsync();
            feature.Dispose();
        });
    }

    [Fact(DisplayName = "10.自检与槽位服务缺失时窗口打开不崩，对应页面显示不可用")]
    public async Task Test010()
    {
        await RunOnHeadlessUiAsync(async () =>
        {
            // Arrange
            (PluginsFeature feature, FakeGovernance _, FakeProtectionPolicy _, FakeOperationAvailability _, FakeSelfCheck _, FakeSlotDiagnostics _, LocalizationService _) =
                CreateFeature(host: new FakePluginCenterHost(), includeOptionalServices: false);
            (await feature.StartServiceAsync()).Should().BeTrue();
            await feature.OpenAsync(CancellationToken.None);
            PluginCenterWindow window = feature.Window!;

            // Act：概览显示自检缺失
            Button overview = window.GetVisualDescendants().OfType<Button>()
                .First(button => button.Content?.ToString() == "概览/自检");
            overview.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            Dispatcher.UIThread.RunJobs();
            string[] overviewTexts = [.. window.GetVisualDescendants().OfType<TextBlock>().Select(block => block.Text ?? string.Empty)];
            overviewTexts.Should().Contain(text => text.Contains("不可用（宿主自检未提供）"));

            // Act：槽位显示诊断服务缺失
            Button slots = window.GetVisualDescendants().OfType<Button>()
                .First(button => button.Content?.ToString() == "槽位");
            slots.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            Dispatcher.UIThread.RunJobs();
            string[] slotTexts = [.. window.GetVisualDescendants().OfType<TextBlock>().Select(block => block.Text ?? string.Empty)];
            slotTexts.Should().Contain(text => text.Contains("槽位诊断不可用"));

            window.Close();
            Dispatcher.UIThread.RunJobs();
            await feature.StopServiceAsync();
            feature.Dispose();
        });
    }

    private static (PluginsFeature Feature, FakeGovernance Governance, FakeProtectionPolicy Policy, FakeOperationAvailability Operations, FakeSelfCheck SelfCheck, FakeSlotDiagnostics Slots, LocalizationService Localization)
        CreateFeature(FakePluginCenterHost? host = null, bool includeOptionalServices = true)
    {
        var localization = new LocalizationService();
        var governance = new FakeGovernance
        {
            Snapshot = Snapshot(Plugin("lyre.feature.plugins", "插件中心", "Running", true)),
        };
        var policy = new FakeProtectionPolicy("lyre.feature.plugins").WithCritical("lyre.feature.plugins");
        var operations = new FakeOperationAvailability();
        var selfCheck = new FakeSelfCheck();
        var slots = new FakeSlotDiagnostics();
        var ioc = new FakeIoC()
            .Add<ILocalizationService>(localization)
            .Add<IPluginGovernance>(governance)
            .Add<IPluginProtectionPolicy>(policy)
            .Add<IPluginOperationAvailability>(operations);
        if (includeOptionalServices)
        {
            ioc.Add<ISelfCheckDiagnostics>(selfCheck);
            ioc.Add<ISlotDiagnostics>(slots);
        }
        if (host is not null)
            ioc.Add<IPluginCenterHost>(host);

        var feature = new PluginsFeature();
        ((ISupportUsingIoC)feature).InjectAsync(new Lazy<IIoCManager>(() => ioc)).GetAwaiter().GetResult();
        ((ISupportUsingModule)feature).InjectAsync(
                new Lazy<IModulesManager>(() => new FakeModulesManager()))
            .GetAwaiter().GetResult();
        return (feature, governance, policy, operations, selfCheck, slots, localization);
    }

    private static LocalizationService CreateLocalization()
    {
        var localization = new LocalizationService();
        localization.AddSource(new PluginsFeature());
        return localization;
    }

    private static PluginSnapshot Snapshot(params PluginRecord[] plugins) => new(
        DateTimeOffset.UtcNow,
        plugins,
        [],
        [],
        new RestrictedModeStatus(false, [], null));

    private static PluginRecord Plugin(
        string id,
        string name,
        string state,
        bool protectedByPolicy) => new(
        id,
        name,
        "1.2.3",
        state,
        IsModule: true,
        Origin: "Official",
        Assembly: "Test.Assembly",
        ProvidedContracts: ["ImageLyre.Contracts.Diagnostics.ISelfCheckDiagnostics"],
        DependencyCount: 2,
        Grade: "B",
        FailureReason: state == "Failed" ? "失败原因文本" : null);
}
