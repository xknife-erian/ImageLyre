using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Threading;
using ImageLyre.Contracts;
using ImageLyre.Contracts.Diagnostics;
using ImageLyre.Contracts.Governance;
using ImageLyre.Shell.Contracts.PluginCenter;

namespace ImageLyre.UI.Desktop.PluginCenter;

/// <summary>桌面宿主插件中心入口：维护提供者注册顺序，缺失或显示前异常时打开宿主兜底窗口。</summary>
/// <remarks>
/// <para>
/// 注册顺序是后进先出：最近注册的提供者优先，释放注册句柄后回退到前一个提供者或宿主兜底。提供者缺失或打开时抛出异常，
/// 宿主打开同一入口的兜底诊断窗口；提供者打开后自身负责关闭异常窗口，不得把已显示窗口的异常抛回宿主。
/// </para>
/// <para>
/// 线程与生命周期：提供者注册表由内部锁串行化；打开窗口切回 Avalonia UI 线程，兜底窗口单实例。宿主随容器释放时撤销全部注册并关闭兜底窗口。
/// </para>
/// </remarks>
public sealed class PluginCenterHost : IPluginCenterHost, IDisposable
{
    private readonly Lock _gate = new();
    private readonly List<Registration> _providers = [];
    private readonly Func<CancellationToken, Task> _fallbackOpener;
    private Window? _fallbackWindow;
    private bool _disposed;

    /// <summary>创建宿主入口，使用治理、保护与自检服务构造最小兜底诊断窗口。</summary>
    /// <param name="governance">宿主只读治理快照。</param>
    /// <param name="policy">宿主保护策略。</param>
    /// <param name="selfCheck">宿主自检诊断；缺失时兜底窗口显示不可用。</param>
    /// <param name="localization">本地化服务；当前最小兜底窗口保留产品文案。</param>
    /// <exception cref="ArgumentNullException">任一必需参数为 <see langword="null"/>。</exception>
    public PluginCenterHost(
        IPluginGovernance governance,
        IPluginProtectionPolicy policy,
        ISelfCheckDiagnostics? selfCheck,
        ILocalizationService localization)
    {
        ArgumentNullException.ThrowIfNull(governance);
        ArgumentNullException.ThrowIfNull(policy);
        ArgumentNullException.ThrowIfNull(localization);

        _fallbackOpener = cancellationToken => OpenFallbackWindowAsync(
            governance,
            policy,
            selfCheck,
            localization,
            reason: null,
            cancellationToken);
    }

    /// <summary>测试用入口：以给定兜底动作代替真实窗口。</summary>
    /// <param name="fallbackOpener">兜底打开动作。</param>
    /// <exception cref="ArgumentNullException"><paramref name="fallbackOpener"/> 为 <see langword="null"/>。</exception>
    internal PluginCenterHost(Func<CancellationToken, Task> fallbackOpener)
    {
        ArgumentNullException.ThrowIfNull(fallbackOpener);
        _fallbackOpener = fallbackOpener;
    }

    /// <inheritdoc />
    public IDisposable RegisterContentProvider(IPluginCenterContentProvider provider)
    {
        ArgumentNullException.ThrowIfNull(provider);

        lock (_gate)
        {
            if (_disposed)
                throw new ObjectDisposedException(nameof(PluginCenterHost));

            var registration = new Registration(this, provider);
            _providers.Add(registration);
            return registration;
        }
    }

    /// <inheritdoc />
    public async Task OpenAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        IPluginCenterContentProvider? provider;
        lock (_gate)
        {
            if (_disposed)
                throw new ObjectDisposedException(nameof(PluginCenterHost));

            provider = _providers.Count == 0 ? null : _providers[^1].Provider;
        }

        if (provider is not null)
        {
            try
            {
                await provider.OpenAsync(cancellationToken).ConfigureAwait(false);
                return;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch
            {
                // 逃出提供者的异常一律视为窗口尚未显示，转入同入口宿主兜底。
            }
        }

        await _fallbackOpener(cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public void Dispose()
    {
        Window? fallback;
        lock (_gate)
        {
            if (_disposed)
                return;

            _disposed = true;
            _providers.Clear();
            fallback = _fallbackWindow;
            _fallbackWindow = null;
        }

        if (fallback is not null)
        {
            if (Dispatcher.UIThread.CheckAccess())
                fallback.Close();
            else
                Dispatcher.UIThread.Post(fallback.Close);
        }
    }

    private void Remove(Registration registration)
    {
        lock (_gate)
            _providers.Remove(registration);
    }

    private async Task OpenFallbackWindowAsync(
        IPluginGovernance governance,
        IPluginProtectionPolicy policy,
        ISelfCheckDiagnostics? selfCheck,
        ILocalizationService localization,
        string? reason,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (!Dispatcher.UIThread.CheckAccess())
        {
            await Dispatcher.UIThread.InvokeAsync(
                () => OpenFallbackWindowAsync(governance, policy, selfCheck, localization, reason, cancellationToken))
                .ConfigureAwait(false);
            return;
        }

        Window? owner = (Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)
            ?.MainWindow;
        if (owner is not null && !owner.IsVisible)
            owner = null;

        if (_fallbackWindow is { IsVisible: true } existing)
        {
            existing.Activate();
            return;
        }

        var window = new PluginCenterFallbackWindow(governance, policy, selfCheck, localization, reason);
        _fallbackWindow = window;
        window.Closed += (_, _) =>
        {
            lock (_gate)
            {
                if (ReferenceEquals(_fallbackWindow, window))
                    _fallbackWindow = null;
            }
        };

        await window.InitializeAsync(cancellationToken);
        if (owner is null)
        {
            window.Show();
            return;
        }

        await window.ShowDialog(owner);
    }

    private sealed class Registration : IDisposable
    {
        private readonly PluginCenterHost _owner;
        private int _disposed;

        internal Registration(PluginCenterHost owner, IPluginCenterContentProvider provider)
        {
            _owner = owner;
            Provider = provider;
        }

        internal IPluginCenterContentProvider Provider { get; }

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) != 0)
                return;

            _owner.Remove(this);
        }
    }
}
