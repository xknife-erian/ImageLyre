using System.Globalization;
using Avalonia.Threading;
using Cangming.Logs;
using Cangming.PicoPlugins;
using Cangming.PicoPlugins.Core;
using Cangming.PicoPlugins.Core.Features;
using Cangming.PicoPlugins.Core.Modules;
using Cangming.PicoPlugins.Core.Support;
using ImageLyre.Contracts;
using ImageLyre.Contracts.Diagnostics;
using ImageLyre.Shell.Contracts.PluginCenter;
using Microsoft.Extensions.Logging;

namespace ImageLyre.Feature.Plugins;

/// <summary>插件中心核心 Feature：注册内容提供者并打开只读的插件/诊断模态窗口。</summary>
/// <remarks>
/// <para>
/// 入口“扩展→插件…”与宿主命令由 Shell 拥有，本 Feature 只实现 <see cref="IPluginCenterContentProvider"/> 并在
/// <see cref="OnStartAsync"/> 通过可选、延迟的 <see cref="IPluginCenterHost"/> 注册；CLI/无界面宿主没有 host 时仍启动但不注册 provider。
/// </para>
/// <para>
/// 本 Feature 不调用插件管理/安装服务、不拥有菜单或命令；治理、保护策略、操作可用性、自检、槽位与性能监控分别按宿主契约或可选模块依赖消费，
/// 缺失时窗口显示不可用而不反噬启动。停止与释放释放提供者注册；窗口关闭与取消在 UI 线程完成。
/// </para>
/// </remarks>
[Plugin(id: "lyre.feature.plugins", name: "插件中心")]
public sealed class PluginsFeature : BasePicoFeatures, ILocalizationSource, ISupportUsingIoC, IPluginCenterContentProvider
{
    private static readonly ILogger s_logger = LogHub.For(typeof(PluginsFeature));

    private readonly PluginsFeatureContext _context;
    private readonly Func<Avalonia.Controls.Window?>? _ownerProvider;
    private IPluginCenterHost? _host;
    private IDisposable? _providerRegistration;
    private PluginCenterWindow? _window;
    private bool _stopped;
    private bool _disposed;

    /// <summary>当前窗口实例；供同工程测试验证单实例、关闭与停止语义。</summary>
    internal PluginCenterWindow? Window => _window;

    /// <summary>创建插件中心 Feature。</summary>
    public PluginsFeature() : this(null)
    {
    }

    /// <summary>创建插件中心 Feature，并允许测试注入拥有者窗口来源。</summary>
    /// <param name="ownerProvider">拥有者窗口来源；为 <see langword="null"/> 时读取桌面生命周期的主窗口。</param>
    internal PluginsFeature(Func<Avalonia.Controls.Window?>? ownerProvider)
    {
        _ownerProvider = ownerProvider;
        _context = new PluginsFeatureContext();
        UseContext(_context);
    }

    /// <summary>性能监控为可选消费；缺失时概览页线程/CPU 显示不可用，不影响 Feature 启动。</summary>
    /// <param name="modules">依赖声明构建器。</param>
    protected override void DeclareDependencies(IModuleDeclarationBuilder modules)
    {
        modules.Optional<IPerformanceMonitor>();
        modules.After<IPerformanceMonitor>();
    }

    /// <summary>保存宿主 IoC 的延迟引用。</summary>
    /// <param name="iocLazy">宿主容器访问器的延迟引用。</param>
    /// <returns>当前 Feature，供注入链继续。</returns>
    public Task<IPicoPlugin> InjectAsync(Lazy<IIoCManager> iocLazy)
    {
        ArgumentNullException.ThrowIfNull(iocLazy);
        _context.SetIoC(iocLazy);
        return Task.FromResult<IPicoPlugin>(this);
    }

    /// <inheritdoc />
    public bool TryGet(string key, CultureInfo culture, out string value) =>
        PluginsStringSource.TryGet(key, culture, out value);

    /// <summary>注册本地化文案源，并在宿主提供插件中心入口时注册内容提供者；无 host 时保持 CLIs 兼容。</summary>
    /// <returns>恒为 <see langword="true"/>。</returns>
    protected override Task<bool> OnStartAsync()
    {
        ILocalizationService localization = _context.Localization;
        localization.AddSource(this);
        _host = _context.PluginCenterHost;
        if (_host is not null)
        {
            _providerRegistration = _host.RegisterContentProvider(this);
            s_logger.LogInformation("插件中心内容提供者已注册。");
        }
        else
        {
            s_logger.LogInformation("插件中心宿主入口缺席，内容提供者未注册（无界面宿主模式）。");
        }

        return Task.FromResult(true);
    }

    /// <summary>停止时撤销内容提供者并关闭已打开的窗口；重复调用幂等。</summary>
    /// <returns>恒为 <see langword="true"/>。</returns>
    protected override async Task<bool> OnStopAsync()
    {
        if (_stopped)
            return true;

        _stopped = true;
        UnregisterProvider();
        await CloseWindowAsync().ConfigureAwait(true);
        return true;
    }

    /// <summary>释放时只撤销内容提供者，不触碰窗口或 UI 线程。</summary>
    protected override void OnDispose()
    {
        _disposed = true;
        UnregisterProvider();
    }

    /// <summary>打开插件中心窗口；已有窗口时激活现有实例。</summary>
    /// <param name="cancellationToken">取消令牌，用于取消打开等待。</param>
    /// <returns>打开完成的任务。</returns>
    /// <remarks>窗口显示前失败允许向上抛出，由宿主转走兜底；窗口显示后的异常由本方法关闭窗口并记录，不再向宿主抛出。</remarks>
    public async Task OpenAsync(CancellationToken cancellationToken)
    {
        if (_stopped || _disposed)
            return;

        if (!Dispatcher.UIThread.CheckAccess())
        {
            Func<Task> opener = () => OpenOnUiThreadAsync(cancellationToken);
            await Dispatcher.UIThread.InvokeAsync(opener);
            return;
        }

        await OpenOnUiThreadAsync(cancellationToken).ConfigureAwait(true);
    }

    private async Task OpenOnUiThreadAsync(CancellationToken cancellationToken)
    {
        if (_stopped || _disposed)
            return;

        cancellationToken.ThrowIfCancellationRequested();
        if (_window is { } existing)
        {
            existing.Activate();
            return;
        }

        PluginCenterWindow window = CreateWindow();
        _window = window;
        window.Closed += (_, _) =>
        {
            if (ReferenceEquals(_window, window))
                _window = null;
        };
        try
        {
            await window.ShowAsync(cancellationToken).ConfigureAwait(true);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            await CloseWindowAsync().ConfigureAwait(true);
        }
        catch (Exception ex) when (window.IsVisible)
        {
            s_logger.LogError(ex, "插件中心窗口显示后抛出异常，关闭窗口并收敛。");
            await CloseWindowAsync().ConfigureAwait(true);
        }
        catch
        {
            _window = null;
            throw;
        }
    }

    private PluginCenterWindow CreateWindow() =>
        new(
            _context.Localization,
            _context.Governance,
            _context.ProtectionPolicy,
            _context.OperationAvailability,
            _context.SelfCheck,
            _context.SlotDiagnostics,
            _context.Performance,
            _ownerProvider);

    private async Task CloseWindowAsync()
    {
        PluginCenterWindow? window = _window;
        _window = null;
        if (window is null)
            return;

        if (Dispatcher.UIThread.CheckAccess())
            window.Close();
        else
            await Dispatcher.UIThread.InvokeAsync(window.Close);
    }

    private void UnregisterProvider()
    {
        _providerRegistration?.Dispose();
        _providerRegistration = null;
        _host = null;
    }
}
