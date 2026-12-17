namespace ImageLyre.Shell.Contracts.PluginCenter;

/// <summary>插件中心内容提供者：由插件中心 Feature 实现并注册到宿主，负责打开自己的插件中心窗口。</summary>
/// <remarks>
/// <para>
/// 提供者只负责窗口内容与生命周期，不拥有“扩展→插件…”入口或宿主级 <c>lyre.plugins.center</c> 命令；入口由 Shell 注册并转交
/// <see cref="IPluginCenterHost.OpenAsync"/>。契约不引用 Avalonia 窗口类型，窗口拥有、模态与单实例由实现方负责。
/// </para>
/// <para>
/// 线程与异常：方法可在任意线程调用，UI 窗口操作由实现方自行切回界面线程；实现方必须在窗口已经显示后自行捕获并关闭异常窗口，
/// 不得再向宿主抛出，否则宿主会按“尚未显示”处理并打开兜底窗口，可能形成叠加窗口。窗口显示前的失败可以抛出，由宿主转走兜底。
/// 取消令牌只取消打开等待，不得破坏已显示的窗口状态。
/// </para>
/// </remarks>
public interface IPluginCenterContentProvider
{
    /// <summary>打开提供者的插件中心窗口；宿主等待其完成或抛出。</summary>
    /// <param name="cancellationToken">取消令牌，用于取消打开等待。</param>
    /// <returns>窗口打开请求完成的任务；是否等待模态窗口关闭由实现方决定。</returns>
    Task OpenAsync(CancellationToken cancellationToken);
}
