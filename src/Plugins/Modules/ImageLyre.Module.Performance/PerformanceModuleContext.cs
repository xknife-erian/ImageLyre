using Cangming.PicoPlugins.Core.Features;
using Cangming.PicoPlugins.Core.Modules;
using ImageLyre.Contracts.Platform;

namespace ImageLyre.Module.Performance;

/// <summary>性能监控插件的上下文：按声明暴露平台能力，求值推迟到服务实际采样时。</summary>
/// <remarks>
/// <see cref="Capabilities"/> 返回 <see cref="Lazy{T}"/>，与 <c>DeclareDependencies</c> 里的
/// <c>Require&lt;IPlatformCapabilities&gt;()</c> 成对出现；构造函数与注入阶段都不读取它，求值点留在
/// <c>PerformanceMonitor</c> 采样时的 <c>.Value</c>。
/// </remarks>
internal sealed class PerformanceModuleContext : BaseModuleContext
{
    /// <summary>上一次启动已就绪的平台能力，延迟求值。</summary>
    /// <remarks>属性本身不求值；性能监控服务只通过 <see cref="Func{TResult}"/> 在采样时读取 <c>.Value</c>。</remarks>
    public Lazy<IPlatformCapabilities> Capabilities => Use<IPlatformCapabilities>();
}
