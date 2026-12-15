using System.Globalization;
using System.Reflection;
using Cangming.PicoPlugins;
using Cangming.PicoPlugins.Core;
using Cangming.PicoPlugins.Core.Modules;
using Cangming.PicoPlugins.Core.Support;
using FluentAssertions;
using ImageLyre.Contracts;
using ImageLyre.Contracts.Preferences;
using ImageLyre.Feature.Preference;
using ImageLyre.Localization;
using ImageLyre.Shell.Contracts.Menus;
using ImageLyre.Shell.Menus;
using Xunit;

namespace UnitTest.ImageLyre.Feature.Preference;

/// <summary>首选项 Feature 的插件声明、菜单注册、依赖声明与中英文案口径。</summary>
public sealed class PreferenceFeatureTests
{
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
}
