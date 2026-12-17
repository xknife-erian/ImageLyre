using System.Globalization;
using System.Reflection;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Cangming.PicoPlugins;
using Cangming.PicoPlugins.Core;
using Cangming.PicoPlugins.Core.Modules;
using Cangming.PicoPlugins.Core.Support;
using FluentAssertions;
using ImageLyre.Contracts;
using ImageLyre.Contracts.Commands;
using ImageLyre.Contracts.Habits;
using ImageLyre.Contracts.Keyboard;
using ImageLyre.Feature.CommandPalette;
using ImageLyre.Feature.CommandPalette.Internal;
using ImageLyre.Localization;
using ImageLyre.Shell.Contracts.Keybinding;
using ImageLyre.UI.Headless.Tests;
using Xunit;
using AvaloniaKey = Avalonia.Input.Key;
using AvaloniaPhysicalKey = Avalonia.Input.PhysicalKey;
using AvaloniaRawInputModifiers = Avalonia.Input.RawInputModifiers;
using AvaloniaWindow = Avalonia.Controls.Window;

namespace UnitTest.ImageLyre.Feature.CommandPalette;

/// <summary>命令面板 Feature 的插件声明、命令与文案注册、启动回滚、窗口开关、焦点归还、停止/释放与在途续体。</summary>
[Collection("HeadlessUi")]
public sealed class CommandPaletteFeatureTests : HeadlessUiTestBase
{
    private const string PaletteCommandId = "lyre.commands.palette";
    private const string RecentCommandId = "lyre.commands.recent";

    private sealed record FeatureHarness(
        CommandPaletteFeature Feature,
        FakeCommandRegistry Commands,
        LocalizationService Localization,
        FakeKeybindingService? Keybindings,
        FakeHabitService? Habits);

    private static async Task<CommandPaletteFeature> CreateInjectedAsync(
        LocalizationService localization,
        FakeCommandRegistry commands,
        Func<AvaloniaWindow?>? ownerProvider = null,
        FakeImeState? ime = null,
        FakeKeybindingService? keybindings = null,
        FakeHabitService? habits = null)
    {
        var feature = new CommandPaletteFeature(ownerProvider, ime);
        await ((ISupportUsingIoC)feature).InjectAsync(new Lazy<IIoCManager>(new FakeIoC(localization)));
        await ((ISupportUsingModule)feature).InjectAsync(
            new Lazy<IModulesManager>(() => new FakeModulesManager(commands, keybindings, habits)));
        return feature;
    }

    private static async Task<FeatureHarness> CreateStartedAsync(
        FakeCommandRegistry? commands = null,
        Func<AvaloniaWindow?>? ownerProvider = null,
        FakeImeState? ime = null,
        FakeKeybindingService? keybindings = null,
        FakeHabitService? habits = null)
    {
        var localization = new LocalizationService();
        commands ??= new FakeCommandRegistry();
        CommandPaletteFeature feature = await CreateInjectedAsync(
            localization,
            commands,
            ownerProvider,
            ime,
            keybindings,
            habits);
        await feature.StartServiceAsync();
        return new FeatureHarness(feature, commands, localization, keybindings, habits);
    }

    [Fact(DisplayName = "1.插件声明为 lyre.feature.commandpalette 与「命令面板」")]
    public void Test001()
    {
        // Arrange & Act
        var attribute = (PluginAttribute?)Attribute.GetCustomAttribute(
            typeof(CommandPaletteFeature),
            typeof(PluginAttribute));

        // Assert
        attribute.Should().NotBeNull();
        attribute!.Id.Should().Be("lyre.feature.commandpalette");
        attribute.Name.Should().Be("命令面板");
    }

    [Fact(DisplayName = "2.依赖声明要求命令注册表、可选键表与习惯服务并声明启动先后")]
    public void Test002()
    {
        // Arrange
        var feature = new CommandPaletteFeature();

        // Act
        IReadOnlyList<ModuleDependency> dependencies = feature.GetDeclaredDependencies();
        IReadOnlyList<Type> startupOrder = feature.GetDeclaredStartupOrder();

        // Assert
        dependencies.Should().Equal(
            new ModuleDependency(typeof(ICommandRegistry), true),
            new ModuleDependency(typeof(IKeybindingService), false),
            new ModuleDependency(typeof(IHabitService), false));
        startupOrder.Should().Equal(
            typeof(ICommandRegistry),
            typeof(IKeybindingService),
            typeof(IHabitService));
    }

    [Fact(DisplayName = "3.每个命令面板文案键在中英两套文案里都有非空且不同的值，未知键返回 false")]
    public async Task Test003()
    {
        // Arrange
        FeatureHarness harness = await CreateStartedAsync();
        string[] keys =
        [
            .. typeof(CommandPaletteStringKeys)
               .GetFields(BindingFlags.Public | BindingFlags.Static)
               .Where(field => field.IsLiteral && field.FieldType == typeof(string))
               .Select(field => (string)field.GetRawConstantValue()!),
        ];

        // Act & Assert
        foreach (string key in keys)
        {
            harness.Feature.TryGet(key, CultureInfo.GetCultureInfo("zh-CN"), out string zh).Should().BeTrue(key);
            zh.Should().NotBeNullOrWhiteSpace(key);
            harness.Feature.TryGet(key, CultureInfo.GetCultureInfo("en-US"), out string en).Should().BeTrue(key);
            en.Should().NotBeNullOrWhiteSpace(key);
            en.Should().NotBe(zh, $"{key} 的英文文案不能与中文相同");
        }

        harness.Feature.TryGet(
                "lyre.feature.commandpalette.missing",
                CultureInfo.GetCultureInfo("zh-CN"),
                out string unknown)
            .Should().BeFalse();
        unknown.Should().BeEmpty();
        harness.Feature.TryGet(CommandPaletteStringKeys.CommandTitle, null!, out string nullCulture)
            .Should().BeFalse();
        nullCulture.Should().BeEmpty();
    }

    [Fact(DisplayName = "4.启动按顺序注册两个 User 命令，描述符含默认键、标题类别描述键与中英文 Keywords")]
    public async Task Test004()
    {
        // Arrange
        FeatureHarness harness = await CreateStartedAsync();
        CommandPaletteFeature feature = harness.Feature;
        FakeCommandRegistry commands = harness.Commands;

        // Act
        IReadOnlyList<CommandDescriptor> registered = commands.ActiveCommands;
        CommandDescriptor palette = registered.Should().ContainSingle(
            command => command.CommandId == PaletteCommandId).Subject;
        CommandDescriptor recent = registered.Should().ContainSingle(
            command => command.CommandId == RecentCommandId).Subject;
        bool paletteTitleResolved = CommandDisplayText.TryResolveTitle(
            harness.Localization,
            palette,
            out string paletteTitle);
        bool paletteDescriptionResolved = CommandDisplayText.TryResolveDescription(
            harness.Localization,
            palette,
            out string paletteDescription);
        bool recentTitleResolved = CommandDisplayText.TryResolveTitle(
            harness.Localization,
            recent,
            out string recentTitle);

        // Assert
        commands.RegisterCalls.Select(command => command.CommandId)
            .Should().Equal(PaletteCommandId, RecentCommandId);
        palette.Surfaces.Should().Be(CommandSurface.User);
        palette.TitleKey.Should().Be(CommandPaletteStringKeys.CommandTitle);
        palette.CategoryKey.Should().Be(CommandPaletteStringKeys.CommandCategory);
        palette.DescriptionKey.Should().Be(CommandPaletteStringKeys.CommandDescription);
        palette.DisplayName.Should().Be("Command Palette");
        palette.Description.Should().NotBe(palette.DisplayName);
        palette.DefaultShortcut.Should().Be(new KeyCombination(KeyCode.K, ModifierKeys.Control));
        palette.Keywords.Should().Contain("命令面板").And.Contain("command palette");
        recent.Surfaces.Should().Be(CommandSurface.User);
        recent.TitleKey.Should().Be(CommandPaletteStringKeys.RecentCommandTitle);
        recent.CategoryKey.Should().Be(CommandPaletteStringKeys.CommandCategory);
        recent.DescriptionKey.Should().Be(CommandPaletteStringKeys.RecentCommandDescription);
        recent.DisplayName.Should().Be("Recent Commands");
        recent.Description.Should().NotBe(recent.DisplayName);
        recent.DefaultShortcut.Should().Be(new KeyCombination(KeyCode.D9, ModifierKeys.Control));
        recent.Keywords.Should().Contain("最近命令").And.Contain("recent");
        paletteTitleResolved.Should().BeTrue();
        paletteTitle.Should().Be("命令面板");
        paletteDescriptionResolved.Should().BeTrue();
        paletteDescription.Should().Be("打开命令面板并搜索、执行命令");
        recentTitleResolved.Should().BeTrue();
        recentTitle.Should().Be("最近命令");
        feature.TryGet(CommandPaletteStringKeys.CommandTitle, CultureInfo.GetCultureInfo("zh-CN"), out string sourceTitle)
            .Should().BeTrue();
        sourceTitle.Should().Be("命令面板");
    }

    [Fact(DisplayName = "5.第二个命令注册失败时释放第一个句柄并保留已注册文案源")]
    public async Task Test005()
    {
        // Arrange
        var localization = new LocalizationService();
        var commands = new FakeCommandRegistry
        {
            FailRegisterOnCall = 2,
        };
        CommandPaletteFeature feature = await CreateInjectedAsync(localization, commands);

        // Act
        Func<Task> start = () => feature.StartServiceAsync();
        var failure = await start.Should().ThrowAsync<InvalidOperationException>();

        // Assert
        failure.Which.Message.Should().Contain("命令注册失败");
        commands.RegisterCalls.Select(command => command.CommandId)
            .Should().Equal(PaletteCommandId, RecentCommandId);
        commands.ActiveCommands.Should().BeEmpty();
        localization.Get(CommandPaletteStringKeys.CommandTitle).Should().Be("命令面板");
    }

    [Fact(DisplayName = "6.停止释放命令句柄、保留文案源并标记最近存储不再活动，重复停止幂等")]
    public async Task Test006()
    {
        // Arrange
        var localization = new LocalizationService();
        var commands = new FakeCommandRegistry();
        CommandPaletteFeature feature = await CreateInjectedAsync(localization, commands);
        await feature.StartServiceAsync();

        // Act
        bool firstStop = await feature.StopServiceAsync();
        bool secondStop = await feature.StopServiceAsync();

        // Assert
        firstStop.Should().BeTrue();
        secondStop.Should().BeTrue();
        commands.ActiveCommands.Should().BeEmpty();
        feature.RecentStore.Should().NotBeNull();
        feature.RecentStore!.IsActive.Should().BeFalse();
        localization.Get(CommandPaletteStringKeys.CommandTitle).Should().Be("命令面板");
    }

    [Fact(DisplayName = "7.执行两个命令在 UI 线程打开同一窗口并切换普通与最近模式，返回成功结果")]
    public async Task Test007()
    {
        await RunOnHeadlessUiAsync(() =>
        {
            // Arrange
            FeatureHarness harness = CreateStartedAsync().GetAwaiter().GetResult();
            CommandPaletteFeature feature = harness.Feature;

            // Act
            CommandResult first = harness.Commands.ExecuteAsync(PaletteCommandId).GetAwaiter().GetResult();
            CommandPaletteWindow firstWindow = feature.PaletteWindow!;
            CommandPaletteMode firstMode = firstWindow.Mode;
            CommandResult second = harness.Commands.ExecuteAsync(PaletteCommandId).GetAwaiter().GetResult();
            CommandPaletteWindow secondWindow = feature.PaletteWindow!;
            firstWindow.SearchTextBox.Text = "alpha";
            Dispatcher.UIThread.RunJobs();
            CommandResult recent = harness.Commands.ExecuteAsync(RecentCommandId).GetAwaiter().GetResult();

            // Assert
            first.IsSuccess.Should().BeTrue();
            second.IsSuccess.Should().BeTrue();
            recent.IsSuccess.Should().BeTrue();
            firstMode.Should().Be(CommandPaletteMode.Palette);
            secondWindow.Should().BeSameAs(firstWindow);
            firstWindow.Mode.Should().Be(CommandPaletteMode.Recent);
            firstWindow.SearchTextBox.Text.Should().BeEmpty();
            firstWindow.IsVisible.Should().BeTrue();

            feature.StopServiceAsync().GetAwaiter().GetResult();
            Dispatcher.UIThread.RunJobs();
            feature.Dispose();
        });
    }

    [Fact(DisplayName = "8.非 UI 线程执行命令时切回 UI 线程创建并显示窗口")]
    public async Task Test008()
    {
        await RunOnHeadlessUiAsync(() =>
        {
            // Arrange
            FeatureHarness harness = CreateStartedAsync().GetAwaiter().GetResult();
            CommandPaletteFeature feature = harness.Feature;
            CommandResult? result = null;
            Exception? error = null;

            // Act
            var thread = new Thread(() =>
            {
                try
                {
                    result = harness.Commands.ExecuteAsync(PaletteCommandId).GetAwaiter().GetResult();
                }
                catch (Exception ex)
                {
                    error = ex;
                }
            })
            {
                IsBackground = true,
            };
            thread.Start();
            while (thread.IsAlive)
            {
                Dispatcher.UIThread.RunJobs();
                Thread.Yield();
            }

            thread.Join();
            Dispatcher.UIThread.RunJobs();

            // Assert
            error.Should().BeNull();
            result!.IsSuccess.Should().BeTrue();
            feature.PaletteWindow.Should().NotBeNull();
            feature.PaletteWindow!.IsVisible.Should().BeTrue();

            feature.StopServiceAsync().GetAwaiter().GetResult();
            Dispatcher.UIThread.RunJobs();
            feature.Dispose();
        });
    }

    [Fact(DisplayName = "9.Esc 关闭窗口后把焦点归还打开前的控件")]
    public async Task Test009()
    {
        await RunOnHeadlessUiAsync(() =>
        {
            // Arrange
            var owner = new AvaloniaWindow
            {
                Width = 320,
                Height = 200,
            };
            var focusTarget = new TextBox();
            owner.Content = focusTarget;
            owner.Show();
            Dispatcher.UIThread.RunJobs();
            focusTarget.Focus().Should().BeTrue();
            var ime = new FakeImeState();
            FeatureHarness harness = CreateStartedAsync(
                ownerProvider: () => owner,
                ime: ime).GetAwaiter().GetResult();
            CommandPaletteFeature feature = harness.Feature;
            harness.Commands.ExecuteAsync(PaletteCommandId).GetAwaiter().GetResult();
            CommandPaletteWindow window = feature.PaletteWindow!;
            window.IsSearchBoxFocused.Should().BeTrue();

            // Act
            window.KeyPress(AvaloniaKey.Escape, AvaloniaRawInputModifiers.None, AvaloniaPhysicalKey.None, null);
            Dispatcher.UIThread.RunJobs();

            // Assert
            window.IsVisible.Should().BeFalse();
            feature.PaletteWindow.Should().BeNull();
            focusTarget.IsFocused.Should().BeTrue();

            feature.StopServiceAsync().GetAwaiter().GetResult();
            feature.Dispose();
            owner.Close();
            Dispatcher.UIThread.RunJobs();
        });
    }

    [Fact(DisplayName = "10.非 UI 线程停止时切回 UI 线程关闭窗口并释放句柄")]
    public async Task Test010()
    {
        await RunOnHeadlessUiAsync(() =>
        {
            // Arrange
            FeatureHarness harness = CreateStartedAsync().GetAwaiter().GetResult();
            CommandPaletteFeature feature = harness.Feature;
            harness.Commands.ExecuteAsync(PaletteCommandId).GetAwaiter().GetResult();
            CommandPaletteWindow window = feature.PaletteWindow!;
            bool stopped = false;
            Exception? stopError = null;

            // Act
            var thread = new Thread(() =>
            {
                try
                {
                    stopped = feature.StopServiceAsync().GetAwaiter().GetResult();
                }
                catch (Exception ex)
                {
                    stopError = ex;
                }
            })
            {
                IsBackground = true,
            };
            thread.Start();
            while (thread.IsAlive)
            {
                Dispatcher.UIThread.RunJobs();
                Thread.Yield();
            }

            thread.Join();
            Dispatcher.UIThread.RunJobs();

            // Assert
            stopError.Should().BeNull();
            stopped.Should().BeTrue();
            window.IsVisible.Should().BeFalse();
            harness.Commands.ActiveCommands.Should().BeEmpty();
            feature.Dispose();
        });
    }

    [Fact(DisplayName = "11.OnDispose 在后台线程不触碰 UI，窗口仍保持打开且命令句柄已释放")]
    public async Task Test011()
    {
        await RunOnHeadlessUiAsync(() =>
        {
            // Arrange
            FeatureHarness harness = CreateStartedAsync().GetAwaiter().GetResult();
            CommandPaletteFeature feature = harness.Feature;
            harness.Commands.ExecuteAsync(PaletteCommandId).GetAwaiter().GetResult();
            CommandPaletteWindow window = feature.PaletteWindow!;
            Exception? disposeError = null;

            // Act
            var thread = new Thread(() =>
            {
                try
                {
                    feature.Dispose();
                }
                catch (Exception ex)
                {
                    disposeError = ex;
                }
            })
            {
                IsBackground = true,
            };
            thread.Start();
            thread.Join(TimeSpan.FromSeconds(5)).Should().BeTrue("OnDispose 不应等待 UI 线程");
            Dispatcher.UIThread.RunJobs();

            // Assert
            disposeError.Should().BeNull();
            window.IsVisible.Should().BeTrue("OnDispose 不得触碰窗口或 Dispatcher");
            harness.Commands.ActiveCommands.Should().BeEmpty();
            feature.RecentStore!.IsActive.Should().BeFalse();

            window.Close();
            Dispatcher.UIThread.RunJobs();
        });
    }

    [Fact(DisplayName = "12.停止后在途执行续体不访问习惯服务也不改动最近记录")]
    public async Task Test012()
    {
        await RunOnHeadlessUiAsync(() =>
        {
            // Arrange
            var completion = new TaskCompletionSource<CommandResult>();
            var commands = new FakeCommandRegistry();
            commands.RegisterCommand(CreateSlowCommand(completion.Task));
            var habits = new FakeHabitService();
            FeatureHarness harness = CreateStartedAsync(
                commands: commands,
                habits: habits).GetAwaiter().GetResult();
            CommandPaletteFeature feature = harness.Feature;
            harness.Commands.ExecuteAsync(PaletteCommandId).GetAwaiter().GetResult();
            CommandPaletteWindow window = feature.PaletteWindow!;
            window.SearchTextBox.Text = "slow";
            Dispatcher.UIThread.RunJobs();

            // Act
            window.KeyPress(AvaloniaKey.Enter, AvaloniaRawInputModifiers.None, AvaloniaPhysicalKey.None, null);
            Dispatcher.UIThread.RunJobs();
            feature.StopServiceAsync().GetAwaiter().GetResult();
            Dispatcher.UIThread.RunJobs();
            int callsAfterStop = habits.Calls.Count;
            completion.SetResult(CommandResult.Success());
            Dispatcher.UIThread.RunJobs();

            // Assert
            window.IsVisible.Should().BeFalse();
            feature.RecentStore!.IsActive.Should().BeFalse();
            habits.Calls.Should().HaveCount(callsAfterStop);
            feature.Dispose();
        });
    }

    [Fact(DisplayName = "13.Dispose 后在途执行续体不访问习惯服务")]
    public async Task Test013()
    {
        await RunOnHeadlessUiAsync(() =>
        {
            // Arrange
            var completion = new TaskCompletionSource<CommandResult>();
            var commands = new FakeCommandRegistry();
            commands.RegisterCommand(CreateSlowCommand(completion.Task));
            var habits = new FakeHabitService();
            FeatureHarness harness = CreateStartedAsync(
                commands: commands,
                habits: habits).GetAwaiter().GetResult();
            CommandPaletteFeature feature = harness.Feature;
            harness.Commands.ExecuteAsync(PaletteCommandId).GetAwaiter().GetResult();
            CommandPaletteWindow window = feature.PaletteWindow!;
            window.SearchTextBox.Text = "slow";
            Dispatcher.UIThread.RunJobs();
            window.KeyPress(AvaloniaKey.Enter, AvaloniaRawInputModifiers.None, AvaloniaPhysicalKey.None, null);
            Dispatcher.UIThread.RunJobs();

            // Act
            feature.Dispose();
            int callsAfterDispose = habits.Calls.Count;
            completion.SetResult(CommandResult.Success());
            Dispatcher.UIThread.RunJobs();

            // Assert
            feature.RecentStore!.IsActive.Should().BeFalse();
            habits.Calls.Should().HaveCount(callsAfterDispose);

            window.Close();
            Dispatcher.UIThread.RunJobs();
        });
    }

    [Fact(DisplayName = "14.停止时在 UI 线程刷盘最近记录")]
    public async Task Test014()
    {
        await RunOnHeadlessUiAsync(() =>
        {
            // Arrange
            var habits = new FakeHabitService();
            int uiThreadId = Environment.CurrentManagedThreadId;
            FeatureHarness harness = CreateStartedAsync(habits: habits).GetAwaiter().GetResult();
            CommandPaletteFeature feature = harness.Feature;
            feature.RecentStore!.Record("lyre.test.pending");

            // Act
            feature.StopServiceAsync().GetAwaiter().GetResult();
            Dispatcher.UIThread.RunJobs();

            // Assert
            habits.Calls.Should().ContainInOrder(
                "set:[commandpalette.recent]",
                "flush");
            habits.Calls.Last().Should().Be("flush");
            habits.ThreadIds.Should().OnlyContain(id => id == uiThreadId);
            feature.Dispose();
        });
    }

    [Fact(DisplayName = "15.上下文以 Lazy 暴露命令、键表与习惯服务，本地化直接暴露且不提供菜单属性")]
    public void Test015()
    {
        // Arrange & Act
        Type commandsType = typeof(CommandPaletteFeatureContext)
            .GetProperty(nameof(CommandPaletteFeatureContext.Commands))!
            .PropertyType;
        Type keybindingsType = typeof(CommandPaletteFeatureContext)
            .GetProperty(nameof(CommandPaletteFeatureContext.Keybindings))!
            .PropertyType;
        Type habitsType = typeof(CommandPaletteFeatureContext)
            .GetProperty(nameof(CommandPaletteFeatureContext.Habits))!
            .PropertyType;
        Type localizationType = typeof(CommandPaletteFeatureContext)
            .GetProperty(nameof(CommandPaletteFeatureContext.Localization))!
            .PropertyType;

        // Assert
        commandsType.Should().Be(typeof(Lazy<ICommandRegistry>));
        keybindingsType.Should().Be(typeof(Lazy<IKeybindingService>));
        habitsType.Should().Be(typeof(Lazy<IHabitService>));
        localizationType.Should().Be(typeof(ILocalizationService));
        typeof(CommandPaletteFeatureContext).GetProperty("Menus").Should().BeNull();
    }

    [Fact(DisplayName = "16.打开窗口抛异常时命令返回失败结果而不是向调用方抛出")]
    public async Task Test016()
    {
        await RunOnHeadlessUiAsync(() =>
        {
            // Arrange
            FeatureHarness harness = CreateStartedAsync(
                ownerProvider: () => throw new InvalidOperationException("拥有者不可用")).GetAwaiter().GetResult();

            // Act
            CommandResult result = harness.Commands.ExecuteAsync(PaletteCommandId).GetAwaiter().GetResult();

            // Assert
            result.IsSuccess.Should().BeFalse();
            result.ErrorMessage.Should().Be("无法打开命令面板");
            harness.Feature.PaletteWindow.Should().BeNull();

            harness.Feature.StopServiceAsync().GetAwaiter().GetResult();
            harness.Feature.Dispose();
        });
    }

    private static CommandDescriptor CreateSlowCommand(Task<CommandResult> completion) => new()
    {
        CommandId = "lyre.test.slow",
        DisplayName = "A Slow",
        ExecuteAsync = (_, _) => completion,
    };
}
