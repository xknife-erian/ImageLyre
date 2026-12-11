using FluentAssertions;
using ImageLyre.Contracts.Preferences;
using Xunit;

namespace ImageLyre.Module.PreferenceService.Tests;

/// <summary>守住清单基类按反射收集记录、重复键抛异常与两个「参数不生效」的既有口径。</summary>
public sealed class BaseModulePreferenceTests
{
    [Fact(DisplayName = "101.反射收集全部记录并以键的展平文本索引")]
    public void Test101()
    {
        // Arrange
        var manifest = new ServiceTestManifest();

        // Act
        var records = manifest.GetDefaultPreferenceRecords();

        // Assert
        records.Keys.Should().BeEquivalentTo(
        [
            "[Test.count]",
            "[Test.flag]",
            "[Test.title]",
            "[Test.orientation]",
            "[Test.options]",
            "[Test.boolValue]",
            "[Test.plainValue]",
            "[Test.noPalette]",
        ]);
        records["[Test.count]"].DefaultValue.Should().Be(7);
        records["[Test.title]"].DefaultValue.Should().Be("默认标题");
        records["[Test.count]"].PreferenceKey.Key.Should().Be("count");
        records["[Test.count]"].PreferenceKey.GroupNames.Should().Equal("Test");
    }

    [Fact(DisplayName = "102.两个属性声明同一个键时抛 InvalidOperationException 且消息带键名")]
    public void Test102()
    {
        // Arrange
        var manifest = new DuplicateKeyManifest();

        // Act
        Action act = () => manifest.GetDefaultPreferenceRecords();

        // Assert：上游只记错误日志并保留先注册的那条，本仓改为抛异常，理由见契约注释
        act.Should().Throw<InvalidOperationException>().WithMessage("*[Test.count]*");
    }

    [Fact(DisplayName = "103.已知问题：CreateRecord 的 forceResetToDefaultValue 参数不生效")]
    public void Test103()
    {
        // Arrange
        var manifest = new ForceResetManifest();

        // Act
        var record = manifest.Forced;

        // Assert：待修——构造时显式传了 true，记录上的标记仍是 false
        record.ForceResetToDefaultValue.Should().BeFalse();
    }

    [Fact(DisplayName = "104.选项板参数可选：显式给出时保留类型，省略时记录里的选项板为空")]
    public void Test104()
    {
        // Arrange
        var manifest = new ServiceTestManifest();

        // Act
        var boolRecord = manifest.BoolValue;
        var plainRecord = manifest.PlainValue;
        var noPaletteRecord = manifest.NoPalette;

        // Assert
        boolRecord.PreferencePalette.Should().BeOfType<BoolPreferencePaletteParams>()
            .Which.IsPaletteOriented.Should().BeTrue();
        boolRecord.PreferencePalette!.PaletteTitle.Should().Be("布尔开关");
        plainRecord.PreferencePalette.Should().BeOfType<DefaultPreferencePaletteParams>()
            .Which.IsPaletteOriented.Should().BeFalse();
        noPaletteRecord.PreferencePalette.Should().BeNull();
    }
}
