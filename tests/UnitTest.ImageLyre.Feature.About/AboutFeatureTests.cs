using System.Globalization;
using System.Reflection;
using Avalonia.Threading;
using Cangming.PicoPlugins.Avalonias.Core;
using Cangming.PicoPlugins.Core;
using Cangming.PicoPlugins.Core.Modules;
using Cangming.PicoPlugins.Core.Support;
using FluentAssertions;
using ImageLyre.Contracts;
using ImageLyre.Contracts.Commands;
using ImageLyre.Contracts.Keyboard;
using ImageLyre.Feature.About;
using ImageLyre.Localization;
using ImageLyre.Shell.Attachments;
using ImageLyre.Shell.Contracts.Menus;
using ImageLyre.Shell.Menus;
using ImageLyre.UI.Headless.Tests;
using Xunit;

namespace UnitTest.ImageLyre.Feature.About;

/// <summary>关于 Feature 的菜单与命令注册、中英双语文案口径、单实例开窗与失败回滚。</summary>
public sealed class AboutFeatureTests : HeadlessUiTestBase
{
    private const string AboutCommandId = "lyre.help.about";

    private static AboutWindow GetWindow(AboutFeature feature)
    {
        FieldInfo field = typeof(AboutFeature)
            .GetField("_window", BindingFlags.Instance | BindingFlags.NonPublic)!;

        return (AboutWindow)field.GetValue(feature)!;
    }

    private static AboutWindow OpenWindow(AboutFeature feature, FakeCommandRegistry commands)
    {
        commands.ExecuteAsync(AboutCommandId).GetAwaiter().GetResult();

        return GetWindow(feature);
    }

    private static async Task<AboutFeature> CreateInjectedAsync(
        LocalizationService localization,
        IMenuRegistry menus,
        FakeCommandRegistry commands)
    {
        var feature = new AboutFeature();

        await ((ISupportUsingIoC)feature).InjectAsync(new Lazy<IIoCManager>(new FakeIoC(localization, menus)));
        await ((ISupportUsingModule)feature).InjectAsync(
            new Lazy<IModulesManager>(new FakeModulesManager(commands)));

        return feature;
    }

    private static async Task<(AboutFeature Feature, MenuRegistry Menus, FakeCommandRegistry Commands)> CreateStartedAsync()
    {
        var localization = new LocalizationService();
        var menus = new MenuRegistry();
        var commands = new FakeCommandRegistry();
        AboutFeature feature = await CreateInjectedAsync(localization, menus, commands);

        await feature.StartServiceAsync();

        return (feature, menus, commands);
    }

    [Fact(DisplayName = "1.启动后注册 help 菜单与 about 菜单项")]
    public async Task Test001()
    {
        // Arrange & Act
        (AboutFeature _, MenuRegistry menus, FakeCommandRegistry _) = await CreateStartedAsync();

        // Assert
        menus.Menus.Should().ContainSingle().Which.Should().Be(new MenuDefinition("help", AboutStringKeys.MenuHelp, 100));

        MenuItemDefinition item = menus.GetItems("help").Should().ContainSingle().Subject;
        item.Should().Be(new MenuItemDefinition("help", "about", AboutStringKeys.MenuAbout, AboutCommandId));
    }

    [Fact(DisplayName = "2.停止后帮助菜单与关于项一并撤销")]
    public async Task Test002()
    {
        // Arrange
        (AboutFeature feature, MenuRegistry menus, FakeCommandRegistry _) = await CreateStartedAsync();

        // Act
        await feature.StopServiceAsync();

        // Assert
        menus.Menus.Should().BeEmpty();
        menus.GetItems("help").Should().BeEmpty();
    }

    [Fact(DisplayName = "3.每个关于文案键在中英两套文案里都有非空且不同的值")]
    public async Task Test003()
    {
        // Arrange
        (AboutFeature feature, MenuRegistry _, FakeCommandRegistry _) = await CreateStartedAsync();
        string[] keys =
        [
            .. typeof(AboutStringKeys)
               .GetFields(BindingFlags.Public | BindingFlags.Static)
               .Where(field => field.IsLiteral && field.FieldType == typeof(string))
               .Select(field => (string)field.GetRawConstantValue()!),
        ];

        // Act & Assert
        foreach (string key in keys)
        {
            feature.TryGet(key, CultureInfo.GetCultureInfo("zh-CN"), out string zh).Should().BeTrue(key);
            zh.Should().NotBeNullOrWhiteSpace(key);
            feature.TryGet(key, CultureInfo.GetCultureInfo("en-US"), out string en).Should().BeTrue(key);
            en.Should().NotBeNullOrWhiteSpace(key);
            en.Should().NotBe(zh, $"{key} 的英文文案不能与中文相同");
        }
    }

    [Fact(DisplayName = "4.未知键与空参数返回 false 且文案为空")]
    public async Task Test004()
    {
        // Arrange
        (AboutFeature feature, MenuRegistry _, FakeCommandRegistry _) = await CreateStartedAsync();

        // Act
        bool unknown = feature.TryGet("lyre.feature.about.missing", CultureInfo.GetCultureInfo("zh-CN"), out string unknownValue);
        bool nullCulture = feature.TryGet(AboutStringKeys.Close, null!, out string nullCultureValue);

        // Assert
        unknown.Should().BeFalse();
        unknownValue.Should().BeEmpty();
        nullCulture.Should().BeFalse();
        nullCultureValue.Should().BeEmpty();
    }

    [Fact(DisplayName = "5.关闭按钮与版权文案在中英下取到确定值")]
    public async Task Test005()
    {
        // Arrange
        (AboutFeature feature, MenuRegistry _, FakeCommandRegistry _) = await CreateStartedAsync();

        // Act
        feature.TryGet(AboutStringKeys.Close, CultureInfo.GetCultureInfo("zh-CN"), out string zhClose).Should().BeTrue();
        feature.TryGet(AboutStringKeys.Close, CultureInfo.GetCultureInfo("en-US"), out string enClose).Should().BeTrue();
        feature.TryGet(AboutStringKeys.Copyright, CultureInfo.GetCultureInfo("zh-CN"), out string copyright).Should().BeTrue();

        // Assert
        zhClose.Should().Be("关闭");
        enClose.Should().Be("Close");
        copyright.Should().Be("© 2022-2026 稀布老咖。保留所有权利。");
    }

    [Fact(DisplayName = "6.启动中菜单项注册失败时逆序清理已注册菜单与命令并保留文案源")]
    public async Task Test006()
    {
        // Arrange
        var localization = new LocalizationService();
        var innerMenus = new MenuRegistry();
        var menus = new FakeMenuRegistry(innerMenus)
        {
            RegisterItemException = new InvalidOperationException("菜单项注册失败。"),
        };
        var commands = new FakeCommandRegistry();
        AboutFeature feature = await CreateInjectedAsync(localization, menus, commands);

        // Act
        Func<Task> start = () => feature.StartServiceAsync();
        var failure = await start.Should().ThrowAsync<InvalidOperationException>();

        // Assert
        failure.Which.Message.Should().Contain("菜单项注册失败");
        menus.Calls.Should().Equal("menu:help", "item:about");
        menus.Menus.Should().BeEmpty();
        menus.GetItems("help").Should().BeEmpty();
        commands.RegisterCalls.Should().ContainSingle().Which.CommandId.Should().Be(AboutCommandId);
        commands.ActiveCommands.Should().BeEmpty();
        localization.Get(AboutStringKeys.MenuAbout).Should().Be("关于", "文案源没有移除接口，启动失败后的残留属于既有缺口");
    }

    [Fact(DisplayName = "7.OnStop 在 UI 线程关闭已打开的关于窗口")]
    public async Task Test007()
    {
        await RunOnHeadlessUiAsync(() =>
        {
            // Arrange
            (AboutFeature feature, MenuRegistry _, FakeCommandRegistry commands) = CreateStartedAsync().GetAwaiter().GetResult();
            AboutWindow window = OpenWindow(feature, commands);
            window.IsVisible.Should().BeTrue();

            // Act
            bool stopped = feature.StopServiceAsync().GetAwaiter().GetResult();

            // Assert
            stopped.Should().BeTrue();
            Dispatcher.UIThread.RunJobs();
            window.IsVisible.Should().BeFalse();

            feature.Dispose();
        });
    }

    [Fact(DisplayName = "8.非 UI 线程触发 OnStop 也切回 UI 线程关闭关于窗口")]
    public async Task Test008()
    {
        await RunOnHeadlessUiAsync(() =>
        {
            // Arrange
            (AboutFeature feature, MenuRegistry _, FakeCommandRegistry commands) = CreateStartedAsync().GetAwaiter().GetResult();
            AboutWindow window = OpenWindow(feature, commands);
            bool stopped = false;
            Exception? stopError = null;

            // Act
            var stopThread = new Thread(() =>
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

            stopThread.Start();
            while (stopThread.IsAlive)
            {
                Dispatcher.UIThread.RunJobs();
                Thread.Yield();
            }
            stopThread.Join();

            // Assert
            stopError.Should().BeNull();
            stopped.Should().BeTrue();
            window.IsVisible.Should().BeFalse();

            feature.Dispose();
        });
    }

    [Fact(DisplayName = "9.OnDispose 不触碰 UI，已打开的关于窗口保持打开且命令句柄被释放")]
    public async Task Test009()
    {
        await RunOnHeadlessUiAsync(() =>
        {
            // Arrange
            (AboutFeature feature, MenuRegistry _, FakeCommandRegistry commands) = CreateStartedAsync().GetAwaiter().GetResult();
            AboutWindow window = OpenWindow(feature, commands);
            Exception? disposeError = null;

            // Act
            var disposeThread = new Thread(() =>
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
            disposeThread.Start();
            disposeThread.Join(TimeSpan.FromSeconds(5)).Should().BeTrue("OnDispose 不应等待 UI 线程");
            Dispatcher.UIThread.RunJobs();

            // Assert
            disposeError.Should().BeNull();
            window.IsVisible.Should().BeTrue("OnDispose 不得触碰窗口或 Dispatcher");
            commands.ActiveCommands.Should().BeEmpty("OnDispose 必须释放命令句柄");

            window.Close();
            Dispatcher.UIThread.RunJobs();
        });
    }

    [Fact(DisplayName = "10.启动后注册 lyre.help.about 命令，停止后句柄注销")]
    public async Task Test010()
    {
        // Arrange
        (AboutFeature feature, MenuRegistry _, FakeCommandRegistry commands) = await CreateStartedAsync();
        IReadOnlyList<CommandDescriptor> beforeStop = commands.ActiveCommands;

        // Act
        await feature.StopServiceAsync();

        // Assert
        beforeStop.Should().ContainSingle().Which.CommandId.Should().Be(AboutCommandId);
        commands.RegisterCalls.Should().ContainSingle().Which.CommandId.Should().Be(AboutCommandId);
        commands.ActiveCommands.Should().BeEmpty();
    }

    [Fact(DisplayName = "11.命令描述符的 Id、消费面、本地化键与 F1 快捷键口径正确")]
    public async Task Test011()
    {
        // Arrange
        (AboutFeature _, MenuRegistry _, FakeCommandRegistry commands) = await CreateStartedAsync();

        // Act
        CommandDescriptor descriptor = commands.ActiveCommands.Should().ContainSingle().Subject;

        // Assert
        descriptor.CommandId.Should().Be(AboutCommandId);
        descriptor.Surfaces.Should().Be(CommandSurface.User);
        descriptor.TitleKey.Should().Be(AboutStringKeys.MenuAbout);
        descriptor.DisplayName.Should().Be("About");
        descriptor.CategoryKey.Should().Be("lyre.feature.about.command.category");
        descriptor.Category.Should().Be("Help");
        descriptor.DescriptionKey.Should().Be("lyre.feature.about.command.description");
        descriptor.Description.Should().Be("View product, version, and license information about ImageLyre");
        descriptor.DefaultShortcut.Should().Be(new KeyCombination(KeyCode.F1));
        descriptor.Keywords.Should().Equal("帮助", "关于", "help", "about");
    }

    [Fact(DisplayName = "12.直接执行命令描述符打开关于窗口并返回成功，不回调命令注册表")]
    public async Task Test012()
    {
        await RunOnHeadlessUiAsync(() =>
        {
            // Arrange
            (AboutFeature feature, MenuRegistry _, FakeCommandRegistry commands) = CreateStartedAsync().GetAwaiter().GetResult();
            CommandDescriptor descriptor = commands.ActiveCommands.Should().ContainSingle().Subject;

            // Act
            CommandResult result = descriptor.ExecuteAsync(null, CancellationToken.None).GetAwaiter().GetResult();
            AboutWindow window = GetWindow(feature);

            // Assert
            result.Should().Be(CommandResult.Success());
            window.IsVisible.Should().BeTrue();
            commands.ExecuteCalls.Should().BeEmpty("命令执行体只负责开窗，不得再经注册表执行自身");

            feature.Dispose();
            window.Close();
            Dispatcher.UIThread.RunJobs();
        });
    }

    [Fact(DisplayName = "13.菜单项只声明 CommandId，执行该 CommandId 经命令注册表打开关于窗口")]
    public async Task Test013()
    {
        await RunOnHeadlessUiAsync(() =>
        {
            // Arrange
            (AboutFeature feature, MenuRegistry menus, FakeCommandRegistry commands) = CreateStartedAsync().GetAwaiter().GetResult();
            MenuItemDefinition item = menus.GetItems("help").Single(entry => entry.Id == "about");
            item.CommandId.Should().Be(AboutCommandId);

            // Act
            commands.ExecuteAsync(item.CommandId).GetAwaiter().GetResult();

            // Assert
            commands.ExecuteCalls.Should().ContainSingle()
                .Which.Should().Be(new CommandExecuteCall(AboutCommandId, null));
            GetWindow(feature).IsVisible.Should().BeTrue();

            feature.StopServiceAsync().GetAwaiter().GetResult();
            Dispatcher.UIThread.RunJobs();
            feature.Dispose();
        });
    }

    [Fact(DisplayName = "14.工具条按钮点击经命令注册表执行并打开关于窗口")]
    public async Task Test014()
    {
        await RunOnHeadlessUiAsync(() =>
        {
            // Arrange
            (AboutFeature feature, MenuRegistry _, FakeCommandRegistry commands) = CreateStartedAsync().GetAwaiter().GetResult();
            var attachments = new CapturingAttachmentRegistry();
            feature.RegisterAttachments(attachments);
            ToolbarButtonAttachment button = attachments.Attachments
                .Should().ContainSingle().Subject.Attachment.Should().BeOfType<ToolbarButtonAttachment>().Subject;

            // Act
            button.Command.Execute(null);

            // Assert
            commands.ExecuteCalls.Should().ContainSingle()
                .Which.Should().Be(new CommandExecuteCall(AboutCommandId, null));
            GetWindow(feature).IsVisible.Should().BeTrue();

            feature.StopServiceAsync().GetAwaiter().GetResult();
            Dispatcher.UIThread.RunJobs();
            feature.Dispose();
        });
    }

    [Fact(DisplayName = "15.同一命令连续执行两次只保留一个关于窗口")]
    public async Task Test015()
    {
        await RunOnHeadlessUiAsync(() =>
        {
            // Arrange
            (AboutFeature feature, MenuRegistry _, FakeCommandRegistry commands) = CreateStartedAsync().GetAwaiter().GetResult();

            // Act
            CommandResult firstResult = commands.ExecuteAsync(AboutCommandId).GetAwaiter().GetResult();
            AboutWindow firstWindow = GetWindow(feature);
            CommandResult secondResult = commands.ExecuteAsync(AboutCommandId).GetAwaiter().GetResult();

            // Assert
            firstResult.IsSuccess.Should().BeTrue();
            secondResult.IsSuccess.Should().BeTrue();
            commands.ExecuteCalls.Should().HaveCount(2);
            GetWindow(feature).Should().BeSameAs(firstWindow);
            firstWindow.IsVisible.Should().BeTrue();

            feature.StopServiceAsync().GetAwaiter().GetResult();
            Dispatcher.UIThread.RunJobs();
            feature.Dispose();
        });
    }

    [Fact(DisplayName = "16.命令注册失败时不留下菜单与孤儿命令，文案源残留")]
    public async Task Test016()
    {
        // Arrange
        var localization = new LocalizationService();
        var menus = new MenuRegistry();
        var commands = new FakeCommandRegistry
        {
            RegisterException = new InvalidOperationException("命令注册失败。"),
        };
        AboutFeature feature = await CreateInjectedAsync(localization, menus, commands);

        // Act
        Func<Task> start = () => feature.StartServiceAsync();
        var failure = await start.Should().ThrowAsync<InvalidOperationException>();

        // Assert
        failure.Which.Message.Should().Contain("命令注册失败");
        menus.Menus.Should().BeEmpty();
        menus.GetItems("help").Should().BeEmpty();
        commands.RegisterCalls.Should().ContainSingle().Which.CommandId.Should().Be(AboutCommandId);
        commands.ActiveCommands.Should().BeEmpty();
        localization.Get(AboutStringKeys.MenuAbout).Should().Be("关于", "文案源没有移除接口，启动失败后的残留属于既有缺口");
    }

    [Fact(DisplayName = "17.停止与释放后命令句柄释放幂等且不重复注册")]
    public async Task Test017()
    {
        // Arrange
        (AboutFeature feature, MenuRegistry _, FakeCommandRegistry commands) = await CreateStartedAsync();

        // Act
        await feature.StopServiceAsync();
        feature.Dispose();
        feature.Dispose();

        // Assert
        commands.ActiveCommands.Should().BeEmpty();
        commands.RegisterCalls.Should().ContainSingle().Which.CommandId.Should().Be(AboutCommandId);
    }

    [Fact(DisplayName = "18.命令分类与描述键在中英下取到不同且非空的文案")]
    public async Task Test018()
    {
        // Arrange
        (AboutFeature feature, MenuRegistry _, FakeCommandRegistry _) = await CreateStartedAsync();
        CultureInfo zh = CultureInfo.GetCultureInfo("zh-CN");
        CultureInfo en = CultureInfo.GetCultureInfo("en-US");

        // Act
        feature.TryGet("lyre.feature.about.command.category", zh, out string zhCategory).Should().BeTrue();
        feature.TryGet("lyre.feature.about.command.category", en, out string enCategory).Should().BeTrue();
        feature.TryGet("lyre.feature.about.command.description", zh, out string zhDescription).Should().BeTrue();
        feature.TryGet("lyre.feature.about.command.description", en, out string enDescription).Should().BeTrue();

        // Assert
        zhCategory.Should().Be("帮助");
        enCategory.Should().Be("Help");
        zhDescription.Should().Be("查看关于 ImageLyre 的产品、版本与许可证信息");
        enDescription.Should().Be("View product, version, and license information about ImageLyre");
    }

    [Fact(DisplayName = "19.声明 ICommandRegistry 为必需依赖并声明在其之后启动")]
    public void Test019()
    {
        // Arrange
        var feature = new AboutFeature();

        // Act
        IReadOnlyList<ModuleDependency> dependencies = feature.GetDeclaredDependencies();
        IReadOnlyList<Type> order = feature.GetDeclaredStartupOrder();

        // Assert
        dependencies.Should().ContainSingle()
            .Which.Should().Be(new ModuleDependency(typeof(ICommandRegistry), true));
        order.Should().Equal(typeof(ICommandRegistry));
    }

    [Fact(DisplayName = "20.AboutFeatureContext.Commands 以 Lazy 暴露 ICommandRegistry")]
    public void Test020()
    {
        // Arrange
        PropertyInfo? property = typeof(AboutFeatureContext).GetProperty("Commands");

        // Act & Assert
        property.Should().NotBeNull("模块契约访问属性必须存在");
        property!.PropertyType.Should().Be(typeof(Lazy<ICommandRegistry>));
    }

    [Fact(DisplayName = "21.工具栏按钮使用共享 CommandRegistryICommand 且保留标题、图标、分组与排序")]
    public async Task Test021()
    {
        await RunOnHeadlessUiAsync(() =>
        {
            // Arrange
            (AboutFeature feature, MenuRegistry _, FakeCommandRegistry commands) = CreateStartedAsync().GetAwaiter().GetResult();
            var attachments = new CapturingAttachmentRegistry();

            // Act
            feature.RegisterAttachments(attachments);

            // Assert
            ToolbarButtonAttachment button = attachments.Attachments
                .Should().ContainSingle().Subject.Attachment.Should().BeOfType<ToolbarButtonAttachment>().Subject;
            button.Command.Should().BeOfType<CommandRegistryICommand>();
            button.Title.Should().Be("关于");
            button.Icon.Should().StartWith("M11 7h2v2h-2");
            button.GroupId.Should().Be("help");
            button.Command.CanExecute(null).Should().BeTrue();
            button.Command.Execute(null);
            commands.ExecuteCalls.Should().ContainSingle()
                .Which.Should().Be(new CommandExecuteCall(AboutCommandId, null));
            GetWindow(feature).IsVisible.Should().BeTrue();

            feature.StopServiceAsync().GetAwaiter().GetResult();
            Dispatcher.UIThread.RunJobs();
            feature.Dispose();
        });
    }

    [Fact(DisplayName = "22.命令注销后工具栏禁用，Feature 停止后按钮点击不再执行命令")]
    public async Task Test022()
    {
        await RunOnHeadlessUiAsync(() =>
        {
            // Arrange
            (AboutFeature feature, MenuRegistry _, FakeCommandRegistry commands) = CreateStartedAsync().GetAwaiter().GetResult();
            var attachments = new CapturingAttachmentRegistry();
            feature.RegisterAttachments(attachments);
            ToolbarButtonAttachment button = attachments.Attachments
                .Should().ContainSingle().Subject.Attachment.Should().BeOfType<ToolbarButtonAttachment>().Subject;
            button.Command.CanExecute(null).Should().BeTrue();

            // Act
            commands.UnregisterCommand(AboutCommandId);
            bool disabledAfterUnregister = button.Command.CanExecute(null);
            feature.StopServiceAsync().GetAwaiter().GetResult();
            int callsAfterStop = commands.ExecuteCalls.Count;
            button.Command.Execute(null);

            // Assert
            disabledAfterUnregister.Should().BeFalse();
            button.Command.CanExecute(null).Should().BeFalse();
            commands.ExecuteCalls.Should().HaveCount(callsAfterStop);
            feature.Dispose();
        });
    }

    [Fact(DisplayName = "23.关于 Feature 不再包含手写 ShowAboutCommand 包装类型")]
    public void Test023()
    {
        // Act
        Type? legacy = typeof(AboutFeature).Assembly.GetType("ImageLyre.Feature.About.Internal.ShowAboutCommand");

        // Assert
        legacy.Should().BeNull();
    }
}
