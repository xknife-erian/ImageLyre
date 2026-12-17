using Cangming.PicoPlugins.Core;
using Cangming.PicoPlugins.Core.Features;
using ImageLyre.Contracts;
using ImageLyre.Contracts.Diagnostics;
using ImageLyre.Contracts.Governance;
using ImageLyre.Shell.Contracts.PluginCenter;

namespace ImageLyre.Feature.Plugins;

/// <summary>插件中心 Feature 的宿主服务上下文：必需服务按契约解析，入口/自检/槽位按可选服务安全降级。</summary>
/// <remarks>
/// <para>
/// IoC 解析在读取属性时才发生；<see cref="IPluginCenterHost"/>、<see cref="ISelfCheckDiagnostics"/> 与
/// <see cref="ISlotDiagnostics"/> 是可选服务，CLI/无界面宿主缺失时返回 <see langword="null"/>，不反噬 Feature 启动。
/// 性能监控走模块可选依赖，缺席时概览页按“性能监控未提供”显示。
/// </para>
/// <para>
/// 上下文不外传给窗口；窗口只获得已解析的服务引用或窄委托，避免长期对象捕获可变上下文。
/// </para>
/// </remarks>
internal sealed class PluginsFeatureContext : BaseFeatureContext
{
    private Lazy<IIoCManager>? _ioc;

    /// <summary>保存宿主 IoC 访问器。</summary>
    internal void SetIoC(Lazy<IIoCManager> ioc)
    {
        ArgumentNullException.ThrowIfNull(ioc);
        _ioc = ioc;
    }

    /// <summary>宿主本地化服务；缺失时抛出，Feature 启动要求文案源可用。</summary>
    internal ILocalizationService Localization => _ioc?.Value.Resolve<ILocalizationService>()
        ?? throw new InvalidOperationException("宿主未注册 ILocalizationService：插件中心无法取得文案。");

    /// <summary>宿主只读治理快照；窗口打开时求值。</summary>
    internal IPluginGovernance Governance => ResolveRequired<IPluginGovernance>(
        "宿主未注册 IPluginGovernance：插件中心无法取得治理快照。");

    /// <summary>宿主 v2 保护策略；窗口打开时求值。</summary>
    internal IPluginProtectionPolicy ProtectionPolicy => ResolveRequired<IPluginProtectionPolicy>(
        "宿主未注册 IPluginProtectionPolicy：插件中心无法判定内置核心与关键插件。");

    /// <summary>宿主只读操作可用性；窗口打开时求值。</summary>
    internal IPluginOperationAvailability OperationAvailability => ResolveRequired<IPluginOperationAvailability>(
        "宿主未注册 IPluginOperationAvailability：插件中心无法展示管理操作原因。");

    /// <summary>可选插件中心宿主服务；无界面宿主缺失时为 <see langword="null"/>。</summary>
    internal IPluginCenterHost? PluginCenterHost => TryResolve<IPluginCenterHost>();

    /// <summary>可选宿主自检服务；缺失时概览与启动日志页显示不可用。</summary>
    internal ISelfCheckDiagnostics? SelfCheck => TryResolve<ISelfCheckDiagnostics>();

    /// <summary>可选槽位诊断服务；缺失时槽位页显示不可用。</summary>
    internal ISlotDiagnostics? SlotDiagnostics => TryResolve<ISlotDiagnostics>();

    /// <summary>可选性能监控；提供者缺席时返回 <see langword="null"/>，概览的线程/CPU 显示不可用。</summary>
    internal Lazy<IPerformanceMonitor>? Performance => UseOptional<IPerformanceMonitor>();

    private TService ResolveRequired<TService>(string failureMessage) where TService : class =>
        _ioc?.Value.Resolve(typeof(TService)) as TService ?? throw new InvalidOperationException(failureMessage);

    private TService? TryResolve<TService>() where TService : class
    {
        try
        {
            return _ioc?.Value.Resolve(typeof(TService)) as TService;
        }
        catch
        {
            return null;
        }
    }
}
