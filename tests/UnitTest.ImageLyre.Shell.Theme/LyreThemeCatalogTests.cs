using AtomUI.Theme;
using FluentAssertions;
using ImageLyre.Shell.Theme;
using ImageLyre.Shell.Theme.Preferences;
using LyreThemePreference = ImageLyre.Shell.Contracts.Theming.ThemePreference;
using Xunit;

namespace UnitTest.ImageLyre.Shell.Theme;

/// <summary>主题目录把持久化偏好拼成 AtomUI 首帧选择的口径。</summary>
public sealed class LyreThemeCatalogTests
{
    [Fact(DisplayName = "1.LyreLab + Dark 拼成具名主题的固定暗色")]
    public void Test001()
    {
        ThemeSelection selection = LyreThemeCatalog.CreateSelection(
            new ThemePreferenceState("LyreLab", LyreThemePreference.Dark));

        selection.ThemeId.Should().Be("LyreLab");
        selection.Appearance.Should().Be(ThemeAppearance.Dark);
        selection.FollowSystem.Should().BeFalse();
    }

    [Fact(DisplayName = "2.System 拼成 FollowSystemAppearance")]
    public void Test002()
    {
        ThemeSelection selection = LyreThemeCatalog.CreateSelection(
            new ThemePreferenceState("LyreLab", LyreThemePreference.System));

        selection.ThemeId.Should().Be("LyreLab");
        selection.Appearance.Should().BeNull();
        selection.FollowSystem.Should().BeTrue();
    }

    [Fact(DisplayName = "3.空主题 Id 表示语言默认")]
    public void Test003()
    {
        ThemeSelection selection = LyreThemeCatalog.CreateSelection(
            new ThemePreferenceState(string.Empty, LyreThemePreference.Light));

        selection.ThemeId.Should().BeNull();
        selection.Appearance.Should().Be(ThemeAppearance.Light);
    }
}
