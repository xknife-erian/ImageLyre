using ImageLyre.Shell.Contracts.Theming;

namespace ImageLyre.Shell.Theme.Services;

/// <summary>把一次主题意图交给真实主题管理器的内部端口；AtomUI 适配器由 T05b 实现。</summary>
/// <remarks>
/// <para>
/// 端口只负责应用视觉，不读写偏好、不更新 <see cref="IThemeService.Current"/>、不派发 <see cref="IThemeService.Changed"/>；
/// 这些语义由 <see cref="AtomThemeService"/> 统一持有。实现必须线程安全，且同一时刻只会收到一次调用。
/// </para>
/// <para>
/// 已开始的提交不应因调用方取消而回滚：服务在调用端口时传入 <see cref="CancellationToken.None"/>，
/// 取消只在意图尚未开始时生效。
/// </para>
/// </remarks>
public interface IThemeApplyPort
{
    /// <summary>应用一次主题意图。</summary>
    /// <param name="choice">已通过目录校验的目标主题与明暗。</param>
    /// <param name="cancellationToken">端口取消令牌；服务当前传 <see cref="CancellationToken.None"/>。</param>
    /// <returns>提交、无变化或失败；端口抛异常时由服务折算为失败。</returns>
    Task<ThemeChangeOutcome> ApplyAsync(ThemeChoice choice, CancellationToken cancellationToken);
}
