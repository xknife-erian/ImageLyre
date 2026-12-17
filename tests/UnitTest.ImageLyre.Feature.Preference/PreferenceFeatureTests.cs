using System.Globalization;
using System.Reflection;
using Avalonia.Threading;
using Cangming.PicoPlugins;
using Cangming.PicoPlugins.Core;
using Cangming.PicoPlugins.Core.Modules;
using Cangming.PicoPlugins.Core.Support;
using FluentAssertions;
using ImageLyre.Contracts;
using ImageLyre.Contracts.Commands;
using ImageLyre.Contracts.Keyboard;
using ImageLyre.Contracts.Preferences;
using ImageLyre.Feature.Preference;
using ImageLyre.Feature.Preference.Internal;
using ImageLyre.Localization;
using ImageLyre.Shell.Contracts.Menus;
using ImageLyre.Shell.Menus;
using ImageLyre.UI.Headless.Tests;
using Xunit;

namespace UnitTest.ImageLyre.Feature.Preference;

/// <summary>首选项 Feature 的插件声明、菜单与命令注册、依赖声明、窗口生命周期与中英文案口径。</summary>
public sealed class PreferenceFeatureTests : HeadlessUiTestBase
{
    private const string PreferencesCommandId = "lyre.tools.preferences";

    private static (PreferenceFeature Feature, MenuRegistry Menus, FakePreferencesService Service, FakeCommandRegistry Commands)
        CreateStartedWithPreferences()
    {
        var localization = new LocalizationService();
        var menus = new MenuRegistry();
        var service = new FakePreferencesService();
        var commands = new FakeCommandRegistry();
        var feature = new PreferenceFeature(demoEnabled: false);

        ((ISupportUsingIoC)feature).InjectAsync(new Lazy<IIoCManager>(new FakeIoC(localization, menus)))
            .GetAwaiter().GetResult();
        ((ISupportUsingModule)feature).InjectAsync(
                new Lazy<IModulesManager>(() => new FakeModulesManager(service, commands)))
            .GetAwaiter().GetResult();
        feature.StartServiceAsync().GetAwaiter().GetResult().Should().BeTrue();

        return (feature, menus, service, commands);
    }

    private static PreferenceWindow GetWindow(PreferenceFeature feature)
    {
        FieldInfo field = typeof(PreferenceFeature)
            .GetField("_window", BindingFlags.Instance | BindingFlags.NonPublic)!;

        return (PreferenceWindow)field.GetValue(feature)!;
    }

    private static PreferenceWindow OpenWindow(PreferenceFeature feature, FakeCommandRegistry commands)
    {
        commands.ExecuteAsync(PreferencesCommandId).GetAwaiter().GetResult();

        return GetWindow(feature);
    }

    private static async Task<(PreferenceFeature Feature, MenuRegistry Menus, FakeCommandRegistry Commands)> CreateStartedAsync()
    {
        var localization = new LocalizationService();
        var menus = new MenuRegistry();
        var service = new FakePreferencesService();
        var commands = new FakeCommandRegistry();
        var ioc = new FakeIoC(localization, menus);
        var feature = new PreferenceFeature(demoEnabled: false);

        await ((ISupportUsingIoC)feature).InjectAsync(new Lazy<IIoCManager>(ioc));
        await ((ISupportUsingModule)feature).InjectAsync(
            new Lazy<IModulesManager>(() => new FakeModulesManager(service, commands)));
        await feature.StartServiceAsync();

        return (feature, menus, commands);
    }

    [Fact(DisplayName = "1.启动后注册 tools 菜单与 lyre.tools.preferences 菜单项")]
    public async Task Test001()
    {
        // Arrange & Act
        (PreferenceFeature _, MenuRegistry menus, FakeCommandRegistry _) = await CreateStartedAsync();

        // Assert
        menus.Menus.Should().ContainSingle()
            .Which.Should().Be(new MenuDefinition("tools", PreferenceStringKeys.MenuTools, 50));

        MenuItemDefinition item = menus.GetItems("tools").Should().ContainSingle().Subject;
        item.Should().Be(
            new MenuItemDefinition("tools", "preferences", PreferenceStringKeys.MenuPreferences, PreferencesCommandId));
    }

    [Fact(DisplayName = "2.停止后工具菜单与首选项项一并撤销")]
    public async Task Test002()
    {
        // Arrange
        (PreferenceFeature feature, MenuRegistry menus, FakeCommandRegistry commands) = await CreateStartedAsync();

        // Act
        await feature.StopServiceAsync();

        // Assert
        menus.Menus.Should().BeEmpty();
        menus.GetItems("tools").Should().BeEmpty();
        commands.ActiveCommands.Should().BeEmpty();
    }

    [Fact(DisplayName = "3.每个首选项文案键在中英两套文案里都有非空且不同的值")]
    public async Task Test003()
    {
        // Arrange
        (PreferenceFeature feature, MenuRegistry _, FakeCommandRegistry _) = await CreateStartedAsync();
        string[] keys =
        [
            .. typeof(PreferenceStringKeys)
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

    [Fact(DisplayName = "4.未知键返回 false 且文案为空")]
    public async Task Test004()
    {
        // Arrange
        (PreferenceFeature feature, MenuRegistry _, FakeCommandRegistry _) = await CreateStartedAsync();

        // Act
        bool unknown = feature.TryGet(
            "lyre.feature.preference.missing", CultureInfo.GetCultureInfo("zh-CN"), out string unknownValue);

        // Assert
        unknown.Should().BeFalse();
        unknownValue.Should().BeEmpty();
    }

    [Fact(DisplayName = "5.插件声明为 lyre.feature.preference 与「首选项」")]
    public void Test005()
    {
        // Arrange & Act
        var attribute = (PluginAttribute?)Attribute.GetCustomAttribute(
            typeof(PreferenceFeature), typeof(PluginAttribute));

        // Assert
        attribute.Should().NotBeNull();
        attribute!.Id.Should().Be("lyre.feature.preference");
        attribute.Name.Should().Be("首选项");
    }

    [Fact(DisplayName = "6.依赖声明要求必需的 IPreferencesService 与 ICommandRegistry 并声明在命令注册表之后启动")]
    public void Test006()
    {
        // Arrange
        var feature = new PreferenceFeature(demoEnabled: false);

        // Act
        IReadOnlyList<ModuleDependency> dependencies = feature.GetDeclaredDependencies();

        // Assert
        dependencies.Should().Equal(
            new ModuleDependency(typeof(IPreferencesService), true),
            new ModuleDependency(typeof(ICommandRegistry), true));
        feature.GetDeclaredStartupOrder().Should().Equal(typeof(ICommandRegistry));
    }

    [Fact(DisplayName = "7.OnStart 菜单项注册失败时逆序清理已注册菜单与命令并保留文案源")]
    public async Task Test007()
    {
        // Arrange
        var localization = new LocalizationService();
        var innerMenus = new MenuRegistry();
        var menus = new FakeMenuRegistry(innerMenus)
        {
            RegisterItemException = new InvalidOperationException("菜单项注册失败。"),
        };
        var service = new FakePreferencesService();
        var commands = new FakeCommandRegistry();
        var feature = new PreferenceFeature(demoEnabled: false);
        await ((ISupportUsingIoC)feature).InjectAsync(new Lazy<IIoCManager>(new FakeIoC(localization, menus)));
        await ((ISupportUsingModule)feature).InjectAsync(
            new Lazy<IModulesManager>(() => new FakeModulesManager(service, commands)));

        // Act
        Func<Task> start = () => feature.StartServiceAsync();
        var failure = await start.Should().ThrowAsync<InvalidOperationException>();

        // Assert
        failure.Which.Message.Should().Contain("菜单项注册失败");
        menus.Calls.Should().Equal("menu:tools", "item:preferences");
        menus.Menus.Should().BeEmpty();
        menus.GetItems("tools").Should().BeEmpty();
        commands.RegisterCalls.Should().ContainSingle().Which.CommandId.Should().Be(PreferencesCommandId);
        commands.ActiveCommands.Should().BeEmpty();
        localization.Get(PreferenceStringKeys.MenuPreferences).Should().Be("首选项", "文案源没有移除接口，启动失败后的残留属于既有缺口");
    }

    [Fact(DisplayName = "8.PreferenceFeatureContext 的 Preferences 与 Commands 均以 Lazy 暴露")]
    public void Test008()
    {
        // Arrange
        Type preferencesType = typeof(PreferenceFeatureContext)
            .GetProperty(nameof(PreferenceFeatureContext.Preferences))!
            .PropertyType;
        Type commandsType = typeof(PreferenceFeatureContext)
            .GetProperty(nameof(PreferenceFeatureContext.Commands))!
            .PropertyType;

        // Act & Assert
        preferencesType.Should().Be(typeof(Lazy<IPreferencesService>));
        commandsType.Should().Be(typeof(Lazy<ICommandRegistry>));
    }

    [Fact(DisplayName = "9.首选项窗口与保存会话只持有 Lazy 服务访问器")]
    public void Test009()
    {
        // Arrange
        ParameterInfo windowParameter = typeof(PreferenceWindow)
            .GetConstructors(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
            .Should().ContainSingle().Subject.GetParameters()[0];
        ParameterInfo sessionParameter = typeof(PreferenceEditSession)
            .GetConstructors(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
            .Should().ContainSingle().Subject.GetParameters()[0];

        // Act & Assert
        windowParameter.ParameterType.Should().Be(typeof(Lazy<IPreferencesService>));
        sessionParameter.ParameterType.Should().Be(typeof(Lazy<IPreferencesService>));
    }

    [Fact(DisplayName = "10.OnStop 在 UI 线程关闭已打开的首选项窗口")]
    public async Task Test010()
    {
        await RunOnHeadlessUiAsync(() =>
        {
            // Arrange
            (PreferenceFeature feature, MenuRegistry _, FakePreferencesService _, FakeCommandRegistry commands) =
                CreateStartedWithPreferences();
            PreferenceWindow window = OpenWindow(feature, commands);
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

    [Fact(DisplayName = "11.非 UI 线程触发 OnStop 也切回 UI 线程关闭首选项窗口")]
    public async Task Test011()
    {
        await RunOnHeadlessUiAsync(() =>
        {
            // Arrange
            (PreferenceFeature feature, MenuRegistry _, FakePreferencesService _, FakeCommandRegistry commands) =
                CreateStartedWithPreferences();
            PreferenceWindow window = OpenWindow(feature, commands);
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

    [Fact(DisplayName = "12.OnDispose 不触碰 UI，已打开的首选项窗口保持打开")]
    public async Task Test012()
    {
        await RunOnHeadlessUiAsync(() =>
        {
            // Arrange
            (PreferenceFeature feature, MenuRegistry menus, FakePreferencesService _, FakeCommandRegistry commands) =
                CreateStartedWithPreferences();
            PreferenceWindow window = OpenWindow(feature, commands);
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
            menus.Menus.Should().BeEmpty("OnDispose 必须撤销菜单注册");

            window.Close();
            Dispatcher.UIThread.RunJobs();
        });
    }

    [Fact(DisplayName = "13.启动注册 lyre.tools.preferences 命令，描述符含 User 面、标题键与 Ctrl+, 默认快捷键")]
    public async Task Test013()
    {
        // Arrange & Act
        (PreferenceFeature _, MenuRegistry _, FakeCommandRegistry commands) = await CreateStartedAsync();
        CommandDescriptor descriptor = commands.ActiveCommands.Should().ContainSingle().Subject;

        // Assert
        descriptor.CommandId.Should().Be(PreferencesCommandId);
        descriptor.Surfaces.Should().Be(CommandSurface.User);
        descriptor.TitleKey.Should().Be(PreferenceStringKeys.MenuPreferences);
        descriptor.DisplayName.Should().Be("Preferences");
        descriptor.DefaultShortcut.Should().Be(new KeyCombination(KeyCode.Comma, ModifierKeys.Control));
        descriptor.Keywords.Should().Equal("工具", "首选项", "设置", "tools", "preferences", "settings");
    }

    [Fact(DisplayName = "14.经命令注册表执行 lyre.tools.preferences 打开首选项窗口且连续执行只保留一个窗口")]
    public async Task Test014()
    {
        await RunOnHeadlessUiAsync(() =>
        {
            // Arrange
            (PreferenceFeature feature, MenuRegistry _, FakePreferencesService _, FakeCommandRegistry commands) =
                CreateStartedWithPreferences();

            // Act
            CommandResult first = commands.ExecuteAsync(PreferencesCommandId).GetAwaiter().GetResult();
            PreferenceWindow firstWindow = GetWindow(feature);
            CommandResult second = commands.ExecuteAsync(PreferencesCommandId).GetAwaiter().GetResult();

            // Assert
            first.IsSuccess.Should().BeTrue();
            second.IsSuccess.Should().BeTrue();
            commands.ExecuteCalls.Should().HaveCount(2);
            GetWindow(feature).Should().BeSameAs(firstWindow);
            firstWindow.IsVisible.Should().BeTrue();

            feature.StopServiceAsync().GetAwaiter().GetResult();
            Dispatcher.UIThread.RunJobs();
            feature.Dispose();
        });
    }

    [Fact(DisplayName = "15.命令注册失败时不留下菜单，文案源残留")]
    public async Task Test015()
    {
        // Arrange
        var localization = new LocalizationService();
        var menus = new MenuRegistry();
        var service = new FakePreferencesService();
        var commands = new FakeCommandRegistry
        {
            RegisterException = new InvalidOperationException("命令注册失败。"),
        };
        var feature = new PreferenceFeature(demoEnabled: false);
        await ((ISupportUsingIoC)feature).InjectAsync(new Lazy<IIoCManager>(new FakeIoC(localization, menus)));
        await ((ISupportUsingModule)feature).InjectAsync(
            new Lazy<IModulesManager>(() => new FakeModulesManager(service, commands)));

        // Act
        Func<Task> start = () => feature.StartServiceAsync();
        var failure = await start.Should().ThrowAsync<InvalidOperationException>();

        // Assert
        failure.Which.Message.Should().Contain("命令注册失败");
        menus.Menus.Should().BeEmpty();
        menus.GetItems("tools").Should().BeEmpty();
        commands.RegisterCalls.Should().ContainSingle().Which.CommandId.Should().Be(PreferencesCommandId);
        commands.ActiveCommands.Should().BeEmpty();
        localization.Get(PreferenceStringKeys.MenuPreferences).Should().Be("首选项", "文案源没有移除接口，启动失败后的残留属于既有缺口");
    }
}
