using System.Globalization;
using AtomUI;
using AtomUI.DesignLanguages.AntDesign;
using AtomUI.Generated.ImageLyreShellTheme;
using AtomUI.Theme;
using ImageLyre.Shell.Theme.Preferences;
using LyreThemePreference = ImageLyre.Shell.Contracts.Theming.ThemePreference;

namespace ImageLyre.Shell.Theme;

/// <summary>Lyre Lab 主题的目录入口：给出主题身份、首帧选择，并把编译主题包与提交时间戳接到 AtomUI 启动链上。</summary>
/// <remarks>
/// <para>
/// 主题身份只有一个来源：本类的 <see cref="ThemeId"/> 必须与 <c>Themes/Lyre.theme.xml</c> 的 <c>Id</c> 一致，
/// 构建期由 AtomUI 生成器把两者绑定成同一个编译主题包；调用方不再拼字符串，也不从文件名推断 Id。
/// </para>
/// <para>
/// 首帧入口只有一个：<c>WithInitialTheme</c> 必须在 <c>StartWithClassicDesktopLifetime</c> 之前调用，
/// 由主题管理器在首个可见帧前同步解析明暗，因此本类只构造 <see cref="ThemeSelection"/>，不调用任何切换 API。
/// </para>
/// <para>
/// 本类不持有状态、不读写偏好、不订阅主题事件；这些都属于 T04/T05 的服务与存储，目录层只提供首帧所需的选择与注册。
/// </para>
/// </remarks>
public static class LyreThemeCatalog
{
    /// <summary>主题在 AtomUI 主题目录内的稳定身份，必须与 <c>Lyre.theme.xml</c> 的 <c>Id</c> 相同。</summary>
    public const string ThemeId = "LyreLab";

    /// <summary>面向用户显示的主题名称，用于设置界面与诊断；必须与 <c>Lyre.theme.xml</c> 的 <c>Name</c> 相同。</summary>
    public const string DisplayName = "Lyre Lab";

    /// <summary>启动日志中主题提交时间戳的固定字段名，T05 的 <c>first.frame</c> 与 B 判据按它消费。</summary>
    public const string CommitLogField = "theme.commit";

    #region 首帧选择

    /// <summary>把持久化的主题偏好拼成首帧选择；缺失或损坏由存储层回落默认。</summary>
    /// <param name="state">从 <c>preferences.toml</c> 读出的主题与明暗意愿。</param>
    /// <returns>用于 <c>WithInitialTheme</c> 的 <see cref="ThemeSelection"/>。</returns>
    /// <exception cref="ArgumentNullException"><paramref name="state"/> 为 <see langword="null"/>。</exception>
    /// <remarks>
    /// <para>
    /// 主题 Id 非空时用 <c>WithTheme</c> 选中具名主题；空 Id 用 <c>WithoutTheme</c> 表示语言默认。
    /// <c>System</c> 必须走 <c>FollowSystemAppearance()</c>，由主题管理器在首帧前解析系统明暗并保留后续跟随能力；
    /// 自行读一次系统配色再拼 <c>WithAppearance</c> 会在系统变化后失去跟随，属于设计禁止的替代实现。
    /// </para>
    /// <para>
    /// 选择在 <c>UseAtomUI</c> 回调里、<c>StartWithClassicDesktopLifetime</c> 之前构造并提交，
    /// 因此不存在“先显示默认主题再补切”的中间帧。
    /// </para>
    /// </remarks>
    public static ThemeSelection CreateSelection(ThemePreferenceState state)
    {
        ArgumentNullException.ThrowIfNull(state);

        ThemeSelection selection = string.IsNullOrWhiteSpace(state.ThemeId)
            ? ThemeSelection.Of<AntDesignLanguage>().WithoutTheme()
            : ThemeSelection.Of<AntDesignLanguage>().WithTheme(state.ThemeId);

        return state.Appearance switch
        {
            LyreThemePreference.Light => selection.WithAppearance(ThemeAppearance.Light),
            LyreThemePreference.Dark => selection.WithAppearance(ThemeAppearance.Dark),
            _ => selection.FollowSystemAppearance(),
        };
    }

    #endregion

    #region 注册与提交日志

    /// <summary>把编译进本程序集的 Lyre Lab 主题包注册到 AtomUI 的构建器。</summary>
    /// <param name="builder"><c>UseAtomUI</c> 回调传入的构建器。</param>
    /// <exception cref="ArgumentNullException"><paramref name="builder"/> 为 <see langword="null"/>。</exception>
    /// <remarks>
    /// 生成的 <c>ThemePackageRegistration</c> 只提交轻量描述，Token 值在首次求值时写出；
    /// 注册必须早于 <c>WithInitialTheme</c> 的目录解析，否则主题 Id 不在目录里，启动期解析会失败。
    /// 重复注册同一包会抛 AtomUI 的 <c>ThemeResourceRegisterException</c>，因此调用方只调用一次。
    /// </remarks>
    public static void Register(IAtomUIBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        ThemePackageRegistration.Register(builder.Theme);
    }

    /// <summary>在主题提交阶段向启动日志写一条 <see cref="CommitLogField"/> 时间戳。</summary>
    /// <param name="builder"><c>UseAtomUI</c> 回调传入的构建器。</param>
    /// <exception cref="ArgumentNullException"><paramref name="builder"/> 为 <see langword="null"/>。</exception>
    /// <remarks>
    /// <para>
    /// AtomUI 在根主题快照发布之后、首个可见帧之前执行初始化器，因此这条时间戳就是主题提交时刻，
    /// 与 T05 的首个 <c>first.frame</c> 配对可判断“提交是否发生在首帧之前”，不需要另建日志设施。
    /// </para>
    /// <para>
    /// 日志写 stderr，与 <c>Program</c> 现有的启动分段输出同一出口；stderr 被关闭或重定向到无效句柄时不抛异常，
    /// 因为诊断输出失败不得改变启动结果。本方法只读 <see cref="IThemeManager.CurrentTheme"/>，不调用任何切换 API。
    /// </para>
    /// </remarks>
    public static void LogCommitOnStartup(IAtomUIBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.AddInitializer(WriteCommitLog);
    }

    private static void WriteCommitLog(IThemeManager themeManager)
    {
        ThemeState? state = themeManager.CurrentTheme;
        string themeId = state?.ThemeId ?? "unknown";
        string appearance = state?.Appearance.ToString() ?? "Unknown";
        string timestamp = DateTimeOffset.UtcNow.ToString(
            "yyyy-MM-dd'T'HH:mm:ss.fffffff'Z'", CultureInfo.InvariantCulture);
        string line = string.Create(
            CultureInfo.InvariantCulture,
            $"{CommitLogField}={timestamp} theme={themeId} appearance={appearance} source=initial");

        try
        {
            Console.Error.WriteLine(line);
        }
        catch (IOException)
        {
            // 没有可用的 stderr，诊断输出落空不影响主题提交。
        }
        catch (ObjectDisposedException)
        {
            // 输出流已关闭，同上。
        }
    }

    #endregion
}
