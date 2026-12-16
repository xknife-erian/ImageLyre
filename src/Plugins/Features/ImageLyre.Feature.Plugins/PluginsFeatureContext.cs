using Cangming.PicoPlugins.Core;
using Cangming.PicoPlugins.Core.Features;
using ImageLyre.Contracts;
using ImageLyre.Contracts.Commands;
using ImageLyre.Contracts.Diagnostics;
using ImageLyre.Contracts.Governance;
using ImageLyre.Contracts.Platform;
using ImageLyre.Shell.Contracts.Menus;

namespace ImageLyre.Feature.Plugins;

/// <summary>插件治理面板的上下文：解析治理、文案、菜单、命令注册表与两项运行读数契约。</summary>
internal sealed class PluginsFeatureContext : BaseFeatureContext
{
    private Lazy<IIoCManager>? _ioc;

    /// <summary>接收宿主容器访问器的延迟引用。</summary>
    public void SetIoC(Lazy<IIoCManager> ioc)
    {
        ArgumentNullException.ThrowIfNull(ioc);
        _ioc = ioc;
    }

    /// <summary>宿主注册的只读治理实例。</summary>
    public IPluginGovernance Governance => _ioc?.Value.Resolve<IPluginGovernance>()
        ?? throw new InvalidOperationException(
            "宿主未注册 IPluginGovernance：插件面板无法取得治理快照。");

    /// <summary>宿主注册的本地化服务。</summary>
    public ILocalizationService Localization => _ioc?.Value.Resolve<ILocalizationService>()
        ?? throw new InvalidOperationException(
            "宿主未注册 ILocalizationService：插件面板无法取得文案。");

    /// <summary>宿主注册的菜单注册表。</summary>
    public IMenuRegistry Menus => _ioc?.Value.Resolve<IMenuRegistry>()
        ?? throw new InvalidOperationException(
            "宿主未注册 IMenuRegistry：插件面板无法注册插件菜单。");

    /// <summary>命令注册表模块提供的实例，延迟求值。</summary>
    /// <exception cref="Cangming.PicoPlugins.Exceptions.PluginDontFoundException">提供者缺席。</exception>
    public Lazy<ICommandRegistry> Commands => Use<ICommandRegistry>();

    /// <summary>平台能力；提供者缺席时为 <see langword="null"/>，只影响运行页 OS 行。</summary>
    /// <remarks>返回 <see cref="Lazy{T}"/>，属性本身不求值；面板在显式刷新时读取 <c>.Value</c>。</remarks>
    public Lazy<IPlatformCapabilities>? Platform => UseOptional<IPlatformCapabilities>();

    /// <summary>性能监控；提供者缺席时为 <see langword="null"/>，运行页五项读数显示不可用。</summary>
    /// <remarks>返回 <see cref="Lazy{T}"/>，属性本身不求值；面板在显式刷新时读取 <c>.Value</c>。</remarks>
    public Lazy<IPerformanceMonitor>? Performance => UseOptional<IPerformanceMonitor>();
}
