using System.Globalization;
using System.Reflection;
using Avalonia.Threading;
using Cangming.PicoPlugins;
using Cangming.PicoPlugins.Core;
using Cangming.PicoPlugins.Core.Modules;
using Cangming.PicoPlugins.Core.Support;
using FluentAssertions;
using ImageLyre.Contracts;
using ImageLyre.Contracts.Preferences;
using ImageLyre.Feature.Preference;
using ImageLyre.Feature.Preference.Internal;
using ImageLyre.Localization;
using ImageLyre.Shell.Contracts.Menus;
using ImageLyre.Shell.Menus;
using ImageLyre.UI.Headless.Tests;
using Xunit;

namespace UnitTest.ImageLyre.Feature.Preference;

/// <summary>首选项 Feature 的插件声明、菜单注册、依赖声明与中英文案口径。</summary>
public sealed class PreferenceFeatureTests : HeadlessUiTestBase
{
    private static (PreferenceFeature Feature, MenuRegistry Menus, FakePreferencesService Service) CreateStartedWithPreferences()
    {
        var localization = new LocalizationService();
        var menus = new MenuRegistry();
        var service = new FakePreferencesService();
        var feature = new PreferenceFeature(demoEnabled: false);

        ((ISupportUsingIoC)feature).InjectAsync(new Lazy<IIoCManager>(new FakeIoC(localization, menus)))
            .GetAwaiter().GetResult();
        ((ISupportUsingModule)feature).InjectAsync(new Lazy<IModulesManager>(() => new FakeModulesManager(service)))
            .GetAwaiter().GetResult();
        feature.StartServiceAsync().GetAwaiter().GetResult().Should().BeTrue();

        return (feature, menus, service);
    }

    private static PreferenceWindow GetWindow(PreferenceFeature feature)
    {
        FieldInfo field = typeof(PreferenceFeature)
            .GetField("_window", BindingFlags.Instance | BindingFlags.NonPublic)!;

        return (PreferenceWindow)field.GetValue(feature)!;
    }

    private static PreferenceWindow OpenWindow(PreferenceFeature feature, MenuRegistry menus)
    {
        MenuItemDefinition item = menus.GetItems("tools").Single(entry => entry.Id == "preferences");
        item.Invoke!().GetAwaiter().GetResult();

        return GetWindow(feature);
    }

    private static async Task<(PreferenceFeature Feature, MenuRegistry Menus)> CreateStartedAsync()
    {
        var localization = new LocalizationService();
        var menus = new MenuRegistry();
        var ioc = new FakeIoC(localization, menus);
        var feature = new PreferenceFeature(demoEnabled: false);

        await ((ISupportUsingIoC)feature).InjectAsync(new Lazy<IIoCManager>(ioc));
        await feature.StartServiceAsync();

        return (feature, menus);
    }

    [Fact(DisplayName = "1.启动后注册 tools 菜单与 lyre.tools.preferences 菜单项")]
    public async Task Test001()
    {
        // Arrange & Act
        (PreferenceFeature _, MenuRegistry menus) = await CreateStartedAsync();

        // Assert
        menus.Menus.Should().ContainSingle()
            .Which.Should().Be(new MenuDefinition("tools", PreferenceStringKeys.MenuTools, 50));

        MenuItemDefinition item = menus.GetItems("tools").Should().ContainSingle().Subject;
        item.MenuId.Should().Be("tools");
        item.Id.Should().Be("preferences");
        item.TitleKey.Should().Be(PreferenceStringKeys.MenuPreferences);
        item.Order.Should().Be(0);
        item.Invoke.Should().NotBeNull();
        item.CommandId.Should().Be("lyre.tools.preferences");
        item.Gesture.Should().Be("Ctrl+,");
        item.IsEnabled.Should().BeTrue();
    }

    [Fact(DisplayName = "2.停止后工具菜单与首选项项一并撤销")]
    public async Task Test002()
    {
        // Arrange
        (PreferenceFeature feature, MenuRegistry menus) = await CreateStartedAsync();

        // Act
        await feature.StopServiceAsync();

        // Assert
        menus.Menus.Should().BeEmpty();
        menus.GetItems("tools").Should().BeEmpty();
    }

    [Fact(DisplayName = "3.每个首选项文案键在中英两套文案里都有非空且不同的值")]
    public async Task Test003()
    {
        // Arrange
        (PreferenceFeature feature, MenuRegistry _) = await CreateStartedAsync();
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
        (PreferenceFeature feature, MenuRegistry _) = await CreateStartedAsync();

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

    [Fact(DisplayName = "6.依赖声明要求必需的 IPreferencesService")]
    public void Test006()
    {
        // Arrange
        var feature = new PreferenceFeature(demoEnabled: false);

        // Act
        IReadOnlyList<ModuleDependency> dependencies = feature.GetDeclaredDependencies();

        // Assert
        dependencies.Should().Equal(new ModuleDependency(typeof(IPreferencesService), true));
    }

    [Fact(DisplayName = "7.OnStart 注册菜单失败时回滚已注册的工具菜单")]
    public async Task Test007()
    {
        // Arrange
        var localization = new LocalizationService();
        var menus = new MenuRegistry();
        menus.RegisterMenu(new MenuDefinition("blocker", "blocker.menu", 0));
        menus.RegisterItem(new MenuItemDefinition(
            "blocker", "blocker.preferences", "blocker.preferences", 0, CommandId: "lyre.tools.preferences"));
        var feature = new PreferenceFeature(demoEnabled: false);
        await ((ISupportUsingIoC)feature).InjectAsync(new Lazy<IIoCManager>(new FakeIoC(localization, menus)));

        // Act
        Func<Task> start = () => feature.StartServiceAsync();
        var failure = await start.Should().ThrowAsync<InvalidOperationException>();

        // Assert
        failure.Which.Message.Should().Contain("lyre.tools.preferences");
        menus.Menus.Select(menu => menu.Id).Should().Equal("blocker");
        menus.GetItems("tools").Should().BeEmpty();
    }

    [Fact(DisplayName = "8.PreferenceFeatureContext.Preferences 以 Lazy 暴露首选项服务")]
    public void Test008()
    {
        // Arrange
        Type propertyType = typeof(PreferenceFeatureContext)
            .GetProperty(nameof(PreferenceFeatureContext.Preferences))!
            .PropertyType;

        // Act & Assert
        propertyType.Should().Be(typeof(Lazy<IPreferencesService>));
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
            (PreferenceFeature feature, MenuRegistry menus, FakePreferencesService _) = CreateStartedWithPreferences();
            PreferenceWindow window = OpenWindow(feature, menus);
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
            (PreferenceFeature feature, MenuRegistry menus, FakePreferencesService _) = CreateStartedWithPreferences();
            PreferenceWindow window = OpenWindow(feature, menus);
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
            (PreferenceFeature feature, MenuRegistry menus, FakePreferencesService _) = CreateStartedWithPreferences();
            PreferenceWindow window = OpenWindow(feature, menus);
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

            window.Close();
            Dispatcher.UIThread.RunJobs();
        });
    }
}
