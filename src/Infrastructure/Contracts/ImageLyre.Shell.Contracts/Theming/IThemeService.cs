namespace ImageLyre.Shell.Contracts.Theming;

/// <summary>主题与明暗的运行时服务契约：枚举目录、提交选择并发布变化。</summary>
/// <remarks>
/// <para>
/// 实现由桌面宿主创建并注册为单例；本接口不持有窗口或控件引用，跟随系统的外观解析全部交给主题管理器。
/// 契约层只定义语义，不引用 Avalonia 与 AtomUI。
/// </para>
/// <para>
/// 线程：允许从任意线程调用，实现内部切回 UI 线程提交；<see cref="Changed"/> 在 UI 线程派发。
/// 并发：同一时刻最多一个在途事务，后到的调用替换挂起意图；被替换的调用方得到最新意图的结果。
/// 取消：已开始的提交不因取消回滚，取消只影响尚未开始的那一次。
/// </para>
/// <para>
/// 失败语义：视觉未变才返回 <see cref="ThemeChangeOutcome.Failed"/>，且不抛异常；主题 Id 不存在同样返回
/// <see cref="ThemeChangeOutcome.Failed"/>，不静默替换。视觉已变而持久化失败返回
/// <see cref="ThemeChangeOutcome.Committed"/> 并记诊断，因为回滚视觉会把「已切换」误报成「未切换」。
/// </para>
/// <para>
/// 边界：本服务只管主题与明暗；面板段距密度归布局层、界面缩放归视觉层、语言归本地化子系统，
/// 都不并入 <see cref="ThemeChoice"/>。
/// </para>
/// </remarks>
public interface IThemeService
{
    /// <summary>当前已提交的主题与明暗。</summary>
    ThemeChoice Current { get; }

    /// <summary>主题目录的只读投影；不维护第二份清单，语言默认条目也在其中。</summary>
    IReadOnlyList<ThemeOption> Themes { get; }

    /// <summary>是否有一次切换正在提交；调用方据此避免重复入口。</summary>
    bool IsApplying { get; }

    /// <summary>主题提交完成且持久化尝试之后触发，只在用户意图变化时派发。</summary>
    /// <remarks>订阅者异常不影响提交，实现逐个隔离；系统明暗变化由主题管理器解析，不经过本事件。</remarks>
    event EventHandler<ThemeChoice>? Changed;

    /// <summary>提交一次主题切换意图。</summary>
    /// <param name="choice">目标主题与明暗意愿。</param>
    /// <param name="cancellationToken">取消令牌；已开始的提交不因取消回滚。</param>
    /// <returns>提交结果；失败时视觉保持不变。</returns>
    /// <remarks>实现应串行化调用并消化被替代的意图，不把 <c>Superseded</c> 一类中间态暴露给调用方。</remarks>
    Task<ThemeChangeOutcome> ApplyAsync(ThemeChoice choice, CancellationToken cancellationToken);
}
