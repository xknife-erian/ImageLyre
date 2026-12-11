using System.Globalization;
using System.Text;
using ImageLyre.Shell.Contracts.Theming;
using Tomlyn;
using Tomlyn.Model;

namespace ImageLyre.Shell.Theme.Preferences;

/// <summary>把主题偏好读写为单个 <c>preferences.toml</c>，写入采用同目录临时文件替换。</summary>
/// <remarks>
/// <para>
/// 文件形状固定为 <c>version = 1</c> 与 <c>[theme]</c> 的 <c>id</c>/<c>appearance</c>；本类不定义通用设置模型，
/// 也不读环境变量。默认目录是 <c>%APPDATA%/ImageLyre</c>，构造函数接收根目录以便测试注入临时目录。
/// </para>
/// <para>
/// 读取失败只回落默认：损坏、版本不符或结构缺字段的文件改名为 <c>preferences.toml.corrupt-*</c> 留档，
/// 不阻塞启动；未知 <c>appearance</c> 只回落 <see cref="ThemePreference.System"/>，不改名。
/// 写入先写同目录临时文件再 <c>File.Move(..., overwrite: true)</c>，失败清理临时文件并返回 false。
/// </para>
/// </remarks>
public sealed class TomlThemePreferenceStore : IThemePreferenceStore
{
    /// <summary>偏好文件名；目录由构造函数注入。</summary>
    public const string FileName = "preferences.toml";

    private const int SupportedVersion = 1;

    private readonly string _rootDirectory;
    private readonly string _filePath;

    /// <summary>在指定根目录下读写 <c>preferences.toml</c>。</summary>
    /// <param name="rootDirectory">根目录；测试传临时目录，生产用 <see cref="CreateDefault"/>。</param>
    /// <exception cref="ArgumentException"><paramref name="rootDirectory"/> 为空。</exception>
    public TomlThemePreferenceStore(string rootDirectory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(rootDirectory);
        _rootDirectory = Path.GetFullPath(rootDirectory);
        _filePath = Path.Combine(_rootDirectory, FileName);
    }

    /// <summary>偏好文件的完整路径，供诊断与测试断言。</summary>
    public string FilePath => _filePath;

    /// <summary>创建使用 <c>%APPDATA%/ImageLyre/preferences.toml</c> 的默认实例。</summary>
    /// <returns>绑定到应用数据目录的存储。</returns>
    /// <remarks>用 <see cref="Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData)"/>，不读环境变量。</remarks>
    public static TomlThemePreferenceStore CreateDefault() =>
        new(Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "ImageLyre"));

    /// <inheritdoc />
    public ThemePreferenceState Load()
    {
        if (!File.Exists(_filePath))
            return ThemePreferenceState.Default;

        try
        {
            string text = File.ReadAllText(_filePath);
            TomlTable? model = TomlSerializer.Deserialize<TomlTable>(text);
            if (model is null)
                return ArchiveAndDefault();

            if (!model.TryGetValue("version", out object? versionValue)
                || versionValue is not long version
                || version != SupportedVersion)
                return ArchiveAndDefault();

            if (!model.TryGetValue("theme", out object? themeValue) || themeValue is not TomlTable theme)
                return ArchiveAndDefault();

            if (!theme.TryGetValue("id", out object? idValue)
                || idValue is not string themeId
                || string.IsNullOrWhiteSpace(themeId))
                return ArchiveAndDefault();

            if (!theme.TryGetValue("appearance", out object? appearanceValue)
                || appearanceValue is not string appearanceText
                || string.IsNullOrWhiteSpace(appearanceText))
                return ArchiveAndDefault();

            return new ThemePreferenceState(themeId, ParseAppearance(appearanceText));
        }
        catch (Exception ex) when (IsReadFailure(ex))
        {
            return ArchiveAndDefault();
        }
    }

    /// <inheritdoc />
    public bool Save(ThemePreferenceState state)
    {
        ArgumentNullException.ThrowIfNull(state);

        string? temporaryPath = null;
        try
        {
            Directory.CreateDirectory(_rootDirectory);
            temporaryPath = Path.Combine(_rootDirectory, $".{FileName}.{Guid.NewGuid():N}.tmp");
            var document = new TomlTable
            {
                ["version"] = (long)SupportedVersion,
                ["theme"] = new TomlTable
                {
                    ["id"] = state.ThemeId,
                    ["appearance"] = FormatAppearance(state.Appearance),
                },
            };

            string text = TomlSerializer.Serialize(document);
            File.WriteAllText(temporaryPath, text, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            File.Move(temporaryPath, _filePath, overwrite: true);
            return true;
        }
        catch (Exception ex) when (IsWriteFailure(ex))
        {
            TryDelete(temporaryPath);
            return false;
        }
    }

    private static bool IsReadFailure(Exception exception) =>
        exception is TomlException
            or IOException
            or UnauthorizedAccessException
            or NotSupportedException
            or InvalidOperationException
            or FormatException
            or OverflowException;

    private static bool IsWriteFailure(Exception exception) =>
        exception is IOException
            or UnauthorizedAccessException
            or NotSupportedException
            or ArgumentException
            or InvalidOperationException;

    private static ThemePreference ParseAppearance(string value) => value.Trim().ToLowerInvariant() switch
    {
        "light" => ThemePreference.Light,
        "dark" => ThemePreference.Dark,
        "system" => ThemePreference.System,
        _ => ThemePreference.System,
    };

    private static string FormatAppearance(ThemePreference appearance) => appearance switch
    {
        ThemePreference.Light => "light",
        ThemePreference.Dark => "dark",
        _ => "system",
    };

    private ThemePreferenceState ArchiveAndDefault()
    {
        try
        {
            string archivePath = _filePath
                + ".corrupt-"
                + DateTime.UtcNow.ToString("yyyyMMdd'T'HHmmssfff", CultureInfo.InvariantCulture);

            if (File.Exists(archivePath))
                archivePath += "-" + Guid.NewGuid().ToString("N");

            File.Move(_filePath, archivePath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            // 留档失败不改变回落结果；原文件保留，下一次启动还会尝试。
        }

        return ThemePreferenceState.Default;
    }

    private static void TryDelete(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
            return;

        try
        {
            if (File.Exists(path))
                File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // 临时文件清理失败不改变保存结果；下次保存会生成新的临时文件名。
        }
    }
}
