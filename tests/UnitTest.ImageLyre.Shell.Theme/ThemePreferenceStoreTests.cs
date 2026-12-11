using FluentAssertions;
using ImageLyre.Shell.Contracts.Theming;
using ImageLyre.Shell.Theme.Preferences;
using Xunit;

namespace UnitTest.ImageLyre.Shell.Theme;

/// <summary>主题偏好 TOML 的读取、版本、损坏留档与原子写口径。</summary>
public sealed class ThemePreferenceStoreTests : IDisposable
{
    private readonly string _rootDirectory;
    private readonly TomlThemePreferenceStore _store;

    public ThemePreferenceStoreTests()
    {
        _rootDirectory = Path.Combine(
            Path.GetTempPath(),
            "ImageLyre.Tests",
            "theme-preference-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_rootDirectory);
        _store = new TomlThemePreferenceStore(_rootDirectory);
    }

    private string FilePath => Path.Combine(_rootDirectory, "preferences.toml");

    public void Dispose()
    {
        if (Directory.Exists(_rootDirectory))
            Directory.Delete(_rootDirectory, recursive: true);
    }

    [Fact(DisplayName = "1.文件缺失返回默认 LyreLab + System")]
    public void Test001()
    {
        ThemePreferenceState state = _store.Load();

        state.Should().Be(new ThemePreferenceState("LyreLab", ThemePreference.System));
        Directory.EnumerateFiles(_rootDirectory, "*.corrupt-*").Should().BeEmpty();
    }

    [Fact(DisplayName = "2.合法 TOML 往返保留主题 Id 与 dark 明暗")]
    public void Test002()
    {
        var expected = new ThemePreferenceState("LyreLab", ThemePreference.Dark);

        _store.Save(expected).Should().BeTrue();
        _store.Load().Should().Be(expected);
        File.ReadAllText(FilePath).Should().Contain("version = 1")
            .And.Contain("[theme]")
            .And.Contain("appearance = \"dark\"");
    }

    [Fact(DisplayName = "3.appearance 大小写不敏感")]
    public void Test003()
    {
        File.WriteAllText(FilePath, """
            version = 1

            [theme]
            id = "LyreLab"
            appearance = "DaRk"
            """);

        _store.Load().Appearance.Should().Be(ThemePreference.Dark);
    }

    [Fact(DisplayName = "4.未知 appearance 回落 System")]
    public void Test004()
    {
        File.WriteAllText(FilePath, """
            version = 1

            [theme]
            id = "LyreLab"
            appearance = "sepia"
            """);

        _store.Load().Should().Be(new ThemePreferenceState("LyreLab", ThemePreference.System));
        File.Exists(FilePath).Should().BeTrue("未知明暗只回落，不按损坏文件留档");
    }

    [Fact(DisplayName = "5.损坏 TOML 改名 .corrupt-* 留档并返回默认")]
    public void Test005()
    {
        File.WriteAllText(FilePath, "version = 1\n[theme\nid = \"LyreLab\"\n");

        ThemePreferenceState state = _store.Load();

        state.Should().Be(ThemePreferenceState.Default);
        File.Exists(FilePath).Should().BeFalse();
        Directory.EnumerateFiles(_rootDirectory)
            .Should().ContainSingle(path => Path.GetFileName(path).StartsWith("preferences.toml.corrupt-", StringComparison.Ordinal));
    }

    [Fact(DisplayName = "6.version != 1 改名 .corrupt-* 留档并返回默认")]
    public void Test006()
    {
        File.WriteAllText(FilePath, """
            version = 2

            [theme]
            id = "LyreLab"
            appearance = "dark"
            """);

        ThemePreferenceState state = _store.Load();

        state.Should().Be(ThemePreferenceState.Default);
        File.Exists(FilePath).Should().BeFalse();
        Directory.EnumerateFiles(_rootDirectory)
            .Should().ContainSingle(path => Path.GetFileName(path).StartsWith("preferences.toml.corrupt-", StringComparison.Ordinal));
    }

    [Fact(DisplayName = "7.保存用临时文件原子替换且不留 .tmp")]
    public void Test007()
    {
        _store.Save(new ThemePreferenceState("LyreLab", ThemePreference.Light)).Should().BeTrue();
        _store.Save(new ThemePreferenceState("LyreLab", ThemePreference.Dark)).Should().BeTrue();

        _store.Load().Should().Be(new ThemePreferenceState("LyreLab", ThemePreference.Dark));
        Directory.EnumerateFiles(_rootDirectory)
            .Should().ContainSingle()
            .Which.Should().Be(FilePath);
        Directory.EnumerateFiles(_rootDirectory)
            .Should().NotContain(path => path.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase));
    }

    [Fact(DisplayName = "8.目标被同名目录占用时保存失败并清理临时文件")]
    public void Test008()
    {
        Directory.CreateDirectory(FilePath);

        bool saved = _store.Save(new ThemePreferenceState("LyreLab", ThemePreference.Dark));

        saved.Should().BeFalse();
        Directory.EnumerateFiles(_rootDirectory)
            .Should().NotContain(path => path.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase));
    }

    [Fact(DisplayName = "9.根目录被同名文件占用时保存返回失败而不抛")]
    public void Test009()
    {
        string rootFile = Path.Combine(_rootDirectory, "root-is-file");
        File.WriteAllText(rootFile, "not a directory");
        var store = new TomlThemePreferenceStore(rootFile);

        Action act = () => store.Save(new ThemePreferenceState("LyreLab", ThemePreference.Dark));

        act.Should().NotThrow();
        store.Save(new ThemePreferenceState("LyreLab", ThemePreference.Dark)).Should().BeFalse();
    }

    [Fact(DisplayName = "10.默认路径落在 %APPDATA%/ImageLyre/preferences.toml")]
    public void Test010()
    {
        string expected = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "ImageLyre",
            "preferences.toml");

        TomlThemePreferenceStore.CreateDefault().FilePath.Should().Be(expected);
    }
}
