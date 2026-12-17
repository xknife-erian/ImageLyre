namespace ImageLyre.Shell.Contracts.PluginCenter;

/// <summary>宿主插件中心入口：维护内容提供者注册顺序，并在缺失或打开失败时打开同入口兜底诊断窗口。</summary>
/// <remarks>
/// <para>
/// 入口命令与菜单由 Shell 注册，宿主只提供本服务。最近注册的提供者优先；注册句柄释放后移除该提供者，后续打开落回前一个提供者或兜底。
/// 没有提供者、提供者在显示前抛出异常时，宿主打开同一入口的兜底诊断窗口；实现方负责单实例与模态拥有者。
/// </para>
/// <para>
/// 线程与生命周期：注册与释放可从任意线程调用，宿主内部串行化；<see cref="OpenAsync"/> 可在任意线程调用，宿主负责把窗口操作切回
/// UI 线程。宿主由 Desktop 组合根创建并随宿主释放；CLI/无界面宿主不注册本服务，调用方必须能处理服务缺席。取消令牌取消打开等待。
/// </para>
/// </remarks>
public interface IPluginCenterHost
{
    /// <summary>注册一个插件中心内容提供者；最近的注册优先。</summary>
    /// <param name="provider">内容提供者，不得为 <see langword="null"/>。</param>
    /// <returns>释放时移除本次注册的句柄；重复释放幂等。</returns>
    IDisposable RegisterContentProvider(IPluginCenterContentProvider provider);

    /// <summary>打开插件中心：优先使用最近的提供者，缺失或失败时走宿主兜底诊断窗口。</summary>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>打开请求完成的任务。</returns>
    Task OpenAsync(CancellationToken cancellationToken);
}
