using AtomUI;
using AtomUI.DesignLanguages.AntDesign;
using AtomUI.Theme;
using Avalonia;
using ImageLyre.Shell.Contracts.Theming;
using LyreThemePreference = ImageLyre.Shell.Contracts.Theming.ThemePreference;

namespace ImageLyre.Shell.Theme.Services;

/// <summary>把主题意图提交给 AtomUI 的真实端口；只在调用时取主题管理器。</summary>
/// <remarks>
/// <para>
/// AtomUI 的主题管理器在应用初始化完成后才可用，因此构造函数不缓存它；每次 <see cref="ApplyAsync"/> 都通过
/// <see cref="Application.Current"/> 重新读取。管理器为空、状态为 <c>Superseded</c>/<c>Failed</c> 或调用抛异常时，
/// 端口一律返回 <see cref="ThemeChangeOutcome.Failed"/>，不把 AtomUI 的异常穿过服务边界。
/// </para>
/// <para>
/// 选择拼装：Id 非空用 <c>WithTheme</c>，空 Id 用 <c>WithoutTheme</c> 表示语言默认；明暗意愿为
/// <c>System</c> 时用 <c>FollowSystemAppearance</c>，其余用 <c>WithAppearance</c>。
/// </para>
/// </remarks>
public sealed class AtomUiThemeApplyPort : IThemeApplyPort
{
    private readonly Func<IThemeManager?> _managerProvider;

    /// <summary>创建绑定当前 Avalonia 应用的端口。</summary>
    public AtomUiThemeApplyPort()
        : this(() => Application.Current?.GetThemeManager())
    {
    }

    /// <summary>创建使用自定义管理器提供者的端口，供不需要 Avalonia 启动的映射测试使用。</summary>
    /// <param name="managerProvider">返回当前主题管理器或 <see langword="null"/> 的委托。</param>
    /// <exception cref="ArgumentNullException"><paramref name="managerProvider"/> 为 <see langword="null"/>。</exception>
    public AtomUiThemeApplyPort(Func<IThemeManager?> managerProvider)
    {
        ArgumentNullException.ThrowIfNull(managerProvider);
        _managerProvider = managerProvider;
    }

    /// <inheritdoc />
    public async Task<ThemeChangeOutcome> ApplyAsync(ThemeChoice choice, CancellationToken cancellationToken)
    {
        try
        {
            IThemeManager? manager = _managerProvider();
            if (manager is null)
                return ThemeChangeOutcome.Failed;

            ThemeSelection selection = CreateSelection(choice);
            ThemeTransitionResult result = await manager.ApplyAsync(selection, cancellationToken).ConfigureAwait(false);
            return result.Status switch
            {
                ThemeTransitionStatus.Committed => ThemeChangeOutcome.Committed,
                ThemeTransitionStatus.NoOp => ThemeChangeOutcome.NoOp,
                _ => ThemeChangeOutcome.Failed,
            };
        }
        catch (Exception)
        {
            // 端口不把 AtomUI 的异常穿过服务边界；T05b 的服务只看到 Failed。
            return ThemeChangeOutcome.Failed;
        }
    }

    private static ThemeSelection CreateSelection(ThemeChoice choice)
    {
        ThemeSelection selection = string.IsNullOrWhiteSpace(choice.ThemeId)
            ? ThemeSelection.Of<AntDesignLanguage>().WithoutTheme()
            : ThemeSelection.Of<AntDesignLanguage>().WithTheme(choice.ThemeId);

        return choice.Preference switch
        {
            LyreThemePreference.Light => selection.WithAppearance(ThemeAppearance.Light),
            LyreThemePreference.Dark => selection.WithAppearance(ThemeAppearance.Dark),
            _ => selection.FollowSystemAppearance(),
        };
    }
}
