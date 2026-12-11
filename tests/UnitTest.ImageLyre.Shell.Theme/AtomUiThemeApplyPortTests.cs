using AtomUI.Theme;
using AtomUI.Theme.Schema;
using FluentAssertions;
using ImageLyre.Shell.Contracts.Theming;
using ImageLyre.Shell.Theme.Services;
using LyreThemePreference = ImageLyre.Shell.Contracts.Theming.ThemePreference;
using Xunit;

namespace UnitTest.ImageLyre.Shell.Theme;

/// <summary>AtomUI 端口的主题选择拼装与状态映射；不启动 Avalonia。</summary>
public sealed class AtomUiThemeApplyPortTests
{
    [Fact(DisplayName = "1.固定主题 + 亮色拼成 WithTheme/WithAppearance 并映射 Committed")]
    public async Task Test001()
    {
        var manager = new FakeThemeManager { Status = ThemeTransitionStatus.Committed };
        var port = new AtomUiThemeApplyPort(() => manager);

        ThemeChangeOutcome outcome = await port.ApplyAsync(
            new ThemeChoice("LyreLab", LyreThemePreference.Light), CancellationToken.None);

        outcome.Should().Be(ThemeChangeOutcome.Committed);
        manager.LastSelection.Should().NotBeNull();
        manager.LastSelection!.ThemeId.Should().Be("LyreLab");
        manager.LastSelection.Appearance.Should().Be(ThemeAppearance.Light);
        manager.LastSelection.FollowSystem.Should().BeFalse();
    }

    [Fact(DisplayName = "2.System 拼成 FollowSystemAppearance")]
    public async Task Test002()
    {
        var manager = new FakeThemeManager { Status = ThemeTransitionStatus.Committed };
        var port = new AtomUiThemeApplyPort(() => manager);

        await port.ApplyAsync(new ThemeChoice("LyreLab", LyreThemePreference.System), CancellationToken.None);

        manager.LastSelection.Should().NotBeNull();
        manager.LastSelection!.ThemeId.Should().Be("LyreLab");
        manager.LastSelection.FollowSystem.Should().BeTrue();
        manager.LastSelection.Appearance.Should().BeNull();
    }

    [Fact(DisplayName = "3.空主题 Id 表示语言默认，不调用 WithTheme")]
    public async Task Test003()
    {
        var manager = new FakeThemeManager { Status = ThemeTransitionStatus.Committed };
        var port = new AtomUiThemeApplyPort(() => manager);

        await port.ApplyAsync(new ThemeChoice(null, LyreThemePreference.Dark), CancellationToken.None);

        manager.LastSelection.Should().NotBeNull();
        manager.LastSelection!.ThemeId.Should().BeNull();
        manager.LastSelection.Appearance.Should().Be(ThemeAppearance.Dark);
    }

    [Theory(DisplayName = "4.AtomUI 状态映射：Committed/NoOp 保持，Superseded/Failed 归 Failed")]
    [InlineData(ThemeTransitionStatus.Committed, ThemeChangeOutcome.Committed)]
    [InlineData(ThemeTransitionStatus.NoOp, ThemeChangeOutcome.NoOp)]
    [InlineData(ThemeTransitionStatus.Superseded, ThemeChangeOutcome.Failed)]
    [InlineData(ThemeTransitionStatus.Failed, ThemeChangeOutcome.Failed)]
    public async Task Test004(ThemeTransitionStatus status, ThemeChangeOutcome expected)
    {
        var manager = new FakeThemeManager { Status = status };
        var port = new AtomUiThemeApplyPort(() => manager);

        ThemeChangeOutcome outcome = await port.ApplyAsync(
            new ThemeChoice("LyreLab", LyreThemePreference.Dark), CancellationToken.None);

        outcome.Should().Be(expected);
    }

    [Fact(DisplayName = "5.主题管理器为空时返回 Failed")]
    public async Task Test005()
    {
        var port = new AtomUiThemeApplyPort(() => null);

        ThemeChangeOutcome outcome = await port.ApplyAsync(
            new ThemeChoice("LyreLab", LyreThemePreference.Dark), CancellationToken.None);

        outcome.Should().Be(ThemeChangeOutcome.Failed);
    }

    [Fact(DisplayName = "6.主题管理器抛异常时返回 Failed 而不穿透")]
    public async Task Test006()
    {
        var manager = new FakeThemeManager
        {
            Status = ThemeTransitionStatus.Committed,
            ThrowOnApply = true,
        };
        var port = new AtomUiThemeApplyPort(() => manager);

        ThemeChangeOutcome outcome = await port.ApplyAsync(
            new ThemeChoice("LyreLab", LyreThemePreference.Dark), CancellationToken.None);

        outcome.Should().Be(ThemeChangeOutcome.Failed);
    }

    private sealed class FakeThemeManager : IThemeManager
    {
        public ThemeTransitionStatus Status { get; set; } = ThemeTransitionStatus.Committed;

        public bool ThrowOnApply { get; set; }

        public ThemeSelection? LastSelection { get; private set; }

        public IReadOnlyList<DesignLanguageInfo> Languages => [];

        public IReadOnlyList<ThemeInfo> Themes => [];

        public IReadOnlyList<ThemeDiagnostic> ThemeCatalogDiagnostics => [];

        public ThemeState? CurrentTheme => null;

        public ThemeSelection? CurrentSelection => null;

        public SemanticPartRegistry SemanticParts => throw new NotSupportedException();

        public event EventHandler<ThemeChangedEventArgs>? ThemeChanged
        {
            add { }
            remove { }
        }

        public event EventHandler<ThemeChangeFailedEventArgs>? ThemeChangeFailed
        {
            add { }
            remove { }
        }

        public event EventHandler<ThemeCatalogChangedEventArgs>? ThemeCatalogChanged
        {
            add { }
            remove { }
        }

        public Task<ThemeTransitionResult> ApplyAsync(ThemeSelection selection, CancellationToken cancellationToken)
        {
            LastSelection = selection;
            if (ThrowOnApply)
                throw new InvalidOperationException("apply failed");

            return Task.FromResult(new ThemeTransitionResult(
                1,
                Status,
                null,
                Array.Empty<ThemeDiagnostic>(),
                Array.Empty<ThemeDiagnostic>(),
                null));
        }

        public Task<ThemeTransitionResult> ApplyThemeAsync(ThemeRequest request, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<ThemeCatalogReloadResult> ReloadThemesAsync(CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }
}
