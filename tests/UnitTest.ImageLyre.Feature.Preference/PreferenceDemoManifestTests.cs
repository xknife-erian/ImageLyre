using Cangming.PicoPlugins.Core;
using Cangming.PicoPlugins.Core.Modules;
using Cangming.PicoPlugins.Core.Support;
using FluentAssertions;
using ImageLyre.Contracts.Preferences;
using ImageLyre.Feature.Preference;
using ImageLyre.Localization;
using ImageLyre.Shell.Menus;
using Xunit;

namespace UnitTest.ImageLyre.Feature.Preference;

/// <summary>守验收示例清单的开关口径与它覆盖的编辑器种类。</summary>
public sealed class PreferenceDemoManifestTests
{
    [Theory(DisplayName = "1.只有环境变量值恰好为 1 才启用示例清单")]
    [InlineData("1", true)]
    [InlineData("0", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    [InlineData("true", false)]
    [InlineData(" 1", false)]
    public void Test001(string? rawValue, bool expected)
    {
        // Act
        bool enabled = PreferenceDemoOptions.IsEnabled(rawValue);

        // Assert
        enabled.Should().Be(expected);
    }

    [Fact(DisplayName = "2.示例开关关闭时清单为空字典")]
    public void Test002()
    {
        // Arrange
        var feature = new PreferenceFeature(demoEnabled: false);

        // Act
        var records = feature.GetDefaultPreferenceRecords();

        // Assert
        records.Should().BeEmpty();
    }

    [Fact(DisplayName = "3.示例开关打开时清单覆盖六种编辑器、Speed 只读项与子分组")]
    public void Test003()
    {
        // Arrange
        var feature = new PreferenceFeature(demoEnabled: true);

        // Act
        var records = feature.GetDefaultPreferenceRecords();

        // Assert
        records.Keys.Should().BeEquivalentTo(
        [
            "[示例.demoSwitch]",
            "[示例.demoCount]",
            "[示例.demoText]",
            "[示例.demoFolder]",
            "[示例.demoFile]",
            "[示例.demoChoice]",
            "[示例.demoSpeed]",
            "[示例.子分组.nestedSwitch]",
        ]);

        records["[示例.demoSwitch]"].PreferencePalette.Should().BeOfType<BoolPreferencePaletteParams>();
        records["[示例.demoCount]"].PreferencePalette.Should().BeOfType<NumericPreferencePaletteParams>();
        records["[示例.demoText]"].PreferencePalette.Should().BeOfType<StringControlPreferencePaletteParams>();
        records["[示例.demoFolder]"].PreferencePalette.Should().BeOfType<PathPreferencePaletteParams>();
        records["[示例.demoFile]"].PreferencePalette.Should().BeOfType<FilePathPreferencePaletteParams>();
        records["[示例.demoChoice]"].PreferencePalette.Should().BeOfType<CandidatePreferencePaletteParams>();
        records["[示例.demoSpeed]"].PreferencePalette.Should().BeOfType<SpeedPreferencePaletteParams>();
        records["[示例.子分组.nestedSwitch]"].PreferencePalette.Should().BeOfType<BoolPreferencePaletteParams>();
        records["[示例.子分组.nestedSwitch]"].PreferenceKey.GroupNames.Should().Equal("示例", "子分组");
    }

    [Fact(DisplayName = "4.示例记录默认值固定且候选项加载器能返回候选项")]
    public void Test004()
    {
        // Arrange
        var feature = new PreferenceFeature(demoEnabled: true);
        var records = feature.GetDefaultPreferenceRecords();

        // Act
        object countDefault = records["[示例.demoCount]"].DefaultValue;
        object choiceDefault = records["[示例.demoChoice]"].DefaultValue;
        var candidate = (CandidatePreferencePaletteParams)records["[示例.demoChoice]"].PreferencePalette!;
        var choices = candidate.CandidatesLoader().ToList();

        // Assert
        countDefault.Should().Be(4);
        choiceDefault.Should().Be("beta");
        choices.Should().HaveCount(2);
        candidate.DisplayMemberPath.Should().Be("Label");
        candidate.SelectionType.Should().Be(SelectionType.SelectedValue);
        candidate.SelectedValuePath.Should().Be("Value");
    }

    [Fact(DisplayName = "5.注入后启动并停止可逆，不因示例开关改变菜单")]
    public async Task Test005()
    {
        // Arrange
        var localization = new LocalizationService();
        var menus = new MenuRegistry();
        var service = new FakePreferencesService();
        var commands = new FakeCommandRegistry();
        var feature = new PreferenceFeature(demoEnabled: true);
        await ((ISupportUsingIoC)feature).InjectAsync(new Lazy<IIoCManager>(new FakeIoC(localization, menus)));
        await ((ISupportUsingModule)feature).InjectAsync(
            new Lazy<IModulesManager>(() => new FakeModulesManager(service, commands)));

        // Act
        await feature.StartServiceAsync();
        bool started = menus.GetItems("tools").Count == 1;
        await feature.StopServiceAsync();

        // Assert
        started.Should().BeTrue();
        menus.GetItems("tools").Should().BeEmpty();
        commands.ActiveCommands.Should().BeEmpty();
    }
}
