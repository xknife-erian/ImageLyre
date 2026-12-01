using System.Reflection;
using Cangming.PicoPlugins;
using Cangming.PicoPlugins.Core;
using Cangming.PicoPlugins.Core.Modules;
using ImageLyre.Contracts.Governance;

namespace ImageLyre.Governance;

/// <summary>把 cangming 插件状态映射为治理记录的状态名与来源名。</summary>
internal static class PluginMapping
{
    /// <summary>映射插件运行状态。</summary>
    /// <param name="state">插件状态。</param>
    /// <returns>冻结的三种展示状态之一，或其它状态的枚举名。</returns>
    internal static string ToStateName(PluginState state) => state switch
    {
        PluginState.Running => PluginStateName.Running,
        PluginState.Failed => PluginStateName.Failed,
        PluginState.Disabled => PluginStateName.Disabled,
        _ => state.ToString(),
    };

    /// <summary>映射插件来源。</summary>
    /// <param name="origin">插件来源。</param>
    /// <returns>来源枚举名。</returns>
    internal static string ToOriginName(PluginOrigin origin) => origin.ToString();
}

/// <summary>只读治理实现：把插件管理器映射为纯描述并生成快照。</summary>
/// <remarks>
/// 构造只保存引用并订阅 <c>PluginsChanged</c>，不读取插件清单；<see cref="Refresh"/> 显式生成快照并替换。
/// 宿主接线、失败采集与清单读取由 App/Bootstrap 在 T06 完成；本类不创建窗口、不注册服务。
/// </remarks>
public sealed class PluginGovernance : IPluginGovernance, IDisposable
{
    private readonly IPluginManager _manager;
    private readonly IGovernanceDiagnosticSink _diagnostics;
    private readonly ReleaseManifest? _manifest;
    private readonly GovernanceDiagnostic? _manifestDiagnostic;
    private readonly object _gate = new();
    private PluginSnapshot _snapshot = new(
        DateTimeOffset.UtcNow,
        [],
        [],
        [],
        new RestrictedModeStatus(false, [], null));
    private bool _disposed;

    /// <summary>创建治理实例。</summary>
    /// <param name="manager">插件管理器，不可为 <see langword="null"/>。</param>
    /// <param name="diagnostics">失败诊断 sink，不可为 <see langword="null"/>。</param>
    /// <param name="manifest">发行清单；为空表示没有清单。</param>
    /// <param name="manifestDiagnostic">清单读取失败诊断。</param>
    public PluginGovernance(
        IPluginManager manager,
        IGovernanceDiagnosticSink diagnostics,
        ReleaseManifest? manifest = null,
        GovernanceDiagnostic? manifestDiagnostic = null)
    {
        ArgumentNullException.ThrowIfNull(manager);
        ArgumentNullException.ThrowIfNull(diagnostics);

        _manager = manager;
        _diagnostics = diagnostics;
        _manifest = manifest;
        _manifestDiagnostic = manifestDiagnostic;
        _manager.PluginsChanged += OnPluginsChanged;
    }

    /// <summary>当前快照；读取可在任意线程调用。</summary>
    public PluginSnapshot Snapshot
    {
        get
        {
            lock (_gate)
                return _snapshot;
        }
    }

    /// <summary>快照替换后触发；订阅方应在 UI 线程重读快照。</summary>
    public event EventHandler? Changed;

    /// <summary>重新生成快照并触发一次变更。</summary>
    public void Refresh()
    {
        if (_disposed)
            return;

        IReadOnlyList<PluginDescriptor> descriptors = _manager.Plugins
            .Select(CreateDescriptor)
            .ToArray();
        PluginSnapshot snapshot = new PluginGovernanceBuilder().Build(
            descriptors,
            _manifest,
            _manifestDiagnostic,
            _diagnostics.Snapshot());

        lock (_gate)
            _snapshot = snapshot;

        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>退订管理器变更事件。</summary>
    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        _manager.PluginsChanged -= OnPluginsChanged;
    }

    private void OnPluginsChanged(object? sender, EventArgs e) => Refresh();

    private PluginDescriptor CreateDescriptor(IPicoPlugin plugin)
    {
        PluginInfo info = ResolvePluginInfo(plugin);
        Type pluginType = info.PluginType ?? plugin.GetType();
        string assembly = string.IsNullOrWhiteSpace(info.Assembly)
                              ? pluginType.Assembly.GetName().Name ?? string.Empty
                              : info.Assembly;
        IReadOnlyList<PluginDependencyDescriptor> dependencies = plugin is IPluginDependencyProvider dependencyProvider
            ? SafeDependencies(dependencyProvider)
            : [];
        IReadOnlyList<Type> order = plugin is IPluginStartupOrderProvider orderProvider
            ? SafeOrder(orderProvider)
            : [];

        return new PluginDescriptor(
            info.Id,
            info.Name,
            info.Version.ToString(),
            PluginMapping.ToStateName(plugin.State),
            info.IsModule,
            PluginMapping.ToOriginName(info.Origin),
            assembly,
            pluginType,
            dependencies,
            order,
            FailureReason: null);
    }

    /// <summary>优先读取构造失败占位条目保留的扫描期 <c>Info</c>，再回退管理器。</summary>
    /// <remarks>
    /// cangming 的 <c>BrokenPlugin</c> 把扫描期 <c>[Plugin]</c> 元数据保存在公开的 <c>Info</c> 属性里；
    /// 按占位类型重查会丢掉真实 Id 与名称，因此这里做反射兜底。
    /// </remarks>
    private PluginInfo ResolvePluginInfo(IPicoPlugin plugin)
    {
        PropertyInfo? infoProperty = plugin.GetType().GetProperty(
            "Info",
            BindingFlags.Instance | BindingFlags.Public);
        if (infoProperty?.GetValue(plugin) is PluginInfo info)
            return info;

        return _manager.GetPluginInfo(plugin.GetType());
    }

    private static IReadOnlyList<PluginDependencyDescriptor> SafeDependencies(IPluginDependencyProvider provider)
    {
        try
        {
            return [.. provider.GetDeclaredDependencies()
                .Select(dependency => new PluginDependencyDescriptor(dependency.Contract, dependency.Required))];
        }
        catch
        {
            return [];
        }
    }

    private static IReadOnlyList<Type> SafeOrder(IPluginStartupOrderProvider provider)
    {
        try
        {
            return [.. provider.GetDeclaredStartupOrder()];
        }
        catch
        {
            return [];
        }
    }
}
