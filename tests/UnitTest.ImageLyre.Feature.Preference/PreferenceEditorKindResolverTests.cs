using FluentAssertions;
using ImageLyre.Contracts.Preferences;
using ImageLyre.Feature.Preference.Internal;
using Xunit;

namespace UnitTest.ImageLyre.Feature.Preference;

/// <summary>守住选项板参数到编辑器种类的固定映射与只读降级。</summary>
public sealed class PreferenceEditorKindResolverTests
{
    private static readonly PreferenceKey s_key = new("sample", "Test");

    /// <summary>每种选项板参数与它应映射到的编辑器种类名。</summary>
    public static TheoryData<PreferencePaletteParams?, string> Cases => new()
    {
        { new BoolPreferencePaletteParams(s_key, "布尔"), "Bool" },
        { new NumericPreferencePaletteParams(s_key, "数值", 2), "Numeric" },
        { new StringControlPreferencePaletteParams(s_key, "字符串"), "Text" },
        { new PathPreferencePaletteParams(s_key, "文件夹"), "Path" },
        { new FilePathPreferencePaletteParams(s_key, "文件", "*.toml"), "FilePath" },
        {
            new CandidatePreferencePaletteParams(
                s_key, "候选", () => new object[] { "甲" }, "Length", SelectionType.SelectedItem),
            "Candidate"
        },
        { new DefaultPreferencePaletteParams(s_key), "ReadOnly" },
        { new PreferencePaletteLayoutParams(s_key, "裸布局"), "ReadOnly" },
        { new SpeedPreferencePaletteParams(s_key, "速度"), "ReadOnly" },
        { new PasswordControlPreferencePaletteParams(s_key, "密码"), "ReadOnly" },
        { new CustomPreferencePaletteParams(s_key), "ReadOnly" },
        { (PreferencePaletteParams?)null, "ReadOnly" },
    };

    [Theory(DisplayName = "1.各选项板参数映射到固定编辑器种类，未支持与未知类型降级只读且不抛")]
    [MemberData(nameof(Cases))]
    public void Test001(PreferencePaletteParams? paletteParams, string expectedKind)
    {
        // Act
        PreferenceEditorKind kind = PreferenceEditorKindResolver.Resolve(paletteParams);

        // Assert
        kind.Should().Be(Enum.Parse<PreferenceEditorKind>(expectedKind));
    }

    /// <summary>测试自定义的、窗口不认识的选项板类型，必须降级只读。</summary>
    private sealed record CustomPreferencePaletteParams(PreferenceKey Key)
        : PreferencePaletteLayoutParams(Key, "自定义");
}
