using System.Collections.Immutable;
using Cangming.PicoPlugins;
using Cangming.PicoPlugins.Core;
using Cangming.PicoPlugins.Core.Modules;
using ImageLyre.Contracts.Diagnostics;
using ImageLyre.Contracts.Governance;
using ImageLyre.Shell.Contracts.PluginCenter;

namespace UnitTest.ImageLyre.Feature.Plugins;

/// <summary>只解析本测试注册的宿主服务；未知可选服务返回 <see langword="null"/>。</summary>
internal sealed class FakeIoC : IIoCManager
{
    private readonly Dictionary<Type, object?> _services = [];

    internal FakeIoC Add<T>(T? service) where T : class
    {
        _services[typeof(T)] = service;
        return this;
    }

    public object? Resolve(Type serviceType) =>
        _services.TryGetValue(serviceType, out object? service) ? service : null;

    public T Resolve<T>() where T : notnull =>
        _services.TryGetValue(typeof(T), out object? service) && service is T typed
            ? typed
            : throw new InvalidOperationException($"测试容器未注册 {typeof(T).Name}。");

    public T? ResolveKeyed<T>(object serviceKey) where T : notnull => default;
}

/// <summary>治理桩：快照可替换，支持手工触发 Changed。</summary>
internal sealed class FakeGovernance : IPluginGovernance
{
    private EventHandler? _changed;

    public PluginSnapshot Snapshot { get; set; } = new(
        DateTimeOffset.UtcNow,
        [],
        [],
        [],
        new RestrictedModeStatus(false, [], null));

    public int ChangedSubscriberCount { get; private set; }

    public event EventHandler? Changed
    {
        add
        {
            _changed += value;
            ChangedSubscriberCount++;
        }
        remove
        {
            _changed -= value;
            ChangedSubscriberCount--;
        }
    }

    public void Refresh() => RaiseChanged();

    internal void RaiseChanged() => _changed?.Invoke(this, EventArgs.Empty);
}

/// <summary>保护策略桩：用显式集合提供 protected 与 critical 查询。</summary>
internal sealed class FakeProtectionPolicy : IPluginProtectionPolicy
{
    private readonly HashSet<string> _protected = new(StringComparer.Ordinal);
    private readonly HashSet<string> _critical = new(StringComparer.Ordinal);

    internal FakeProtectionPolicy(params string[] protectedPlugins)
    {
        foreach (string id in protectedPlugins)
            _protected.Add(id);
    }

    internal FakeProtectionPolicy WithCritical(params string[] criticalPlugins)
    {
        foreach (string id in criticalPlugins)
            _critical.Add(id);
        return this;
    }

    public string PolicyVersion => "test";

    public IReadOnlyList<string> ProtectedPlugins => [.. _protected];

    public IReadOnlyList<string> CriticalPlugins => [.. _critical];

    public bool IsProtected(string pluginId) => !string.IsNullOrWhiteSpace(pluginId) && _protected.Contains(pluginId);

    public bool IsCritical(string pluginId) => !string.IsNullOrWhiteSpace(pluginId) && _critical.Contains(pluginId);
}

/// <summary>R0 操作可用性桩：全部不可用并带统一原因。</summary>
internal sealed class FakeOperationAvailability : IPluginOperationAvailability
{
    internal string Reason { get; set; } = "当前版本只读。";

    public IReadOnlyList<PluginOperationAvailability> GetOperations(string pluginId) =>
    [
        .. Enum.GetValues<PluginOperation>()
            .Select(operation => new PluginOperationAvailability(operation, false, Reason, false)),
    ];
}

/// <summary>自检桩：返回固定快照与日志尾并记录调用。</summary>
internal sealed class FakeSelfCheck : ISelfCheckDiagnostics
{
    public SelfCheckSnapshot Snapshot { get; set; } = new()
    {
        CapturedAt = new DateTimeOffset(2026, 12, 17, 0, 0, 0, TimeSpan.Zero),
        LaunchId = "launch-test",
        AppVersion = "1.0.0",
        BuildConfig = "Debug",
        BuildHash = "abc123",
        OsDescription = "Test OS",
        RuntimeVersion = ".NET test",
        ProcessId = 42,
        ProcessStartTime = new DateTimeOffset(2026, 12, 16, 23, 0, 0, TimeSpan.Zero),
        WorkingSetBytes = 128L * 1024 * 1024,
        ThreadCount = 7,
        LogDirectory = "C:\\logs",
        RecentLogFile = "C:\\logs\\test.csv",
    };

    public LogTailResult Tail { get; set; } = new(
        true,
        "C:\\logs\\test.csv",
        0,
        [],
        false,
        null,
        null);

    public int CaptureCalls { get; private set; }

    public int LogTailCalls { get; private set; }

    public int LastMaxLines { get; private set; }

    public int LastMaxBytes { get; private set; }

    public Task<SelfCheckSnapshot> CaptureAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        CaptureCalls++;
        return Task.FromResult(Snapshot);
    }

    public Task<LogTailResult> ReadRecentLogAsync(int maxLines, int maxBytes, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        LogTailCalls++;
        LastMaxLines = maxLines;
        LastMaxBytes = maxBytes;
        return Task.FromResult(Tail);
    }
}

/// <summary>槽位诊断桩：快照可替换，支持手工触发 Changed。</summary>
internal sealed class FakeSlotDiagnostics : ISlotDiagnostics
{
    private EventHandler? _changed;

    public SlotTableSnapshot Snapshot { get; set; } = new(
        DateTimeOffset.UtcNow,
        [],
        null,
        null);

    public int CaptureCalls { get; private set; }

    public event EventHandler? Changed
    {
        add => _changed += value;
        remove => _changed -= value;
    }

    public Task<SlotTableSnapshot> CaptureAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        CaptureCalls++;
        return Task.FromResult(Snapshot);
    }

    internal void RaiseChanged() => _changed?.Invoke(this, EventArgs.Empty);
}

/// <summary>插件中心宿主桩：记录提供者注册与撤销。</summary>
internal sealed class FakePluginCenterHost : IPluginCenterHost
{
    private readonly Stack<Registration> _registrations = new();

    public int RegisterCalls { get; private set; }

    public int ActiveProviderCount => _registrations.Count;

    public IPluginCenterContentProvider? CurrentProvider => _registrations.Count == 0 ? null : _registrations.Peek().Provider;

    public IDisposable RegisterContentProvider(IPluginCenterContentProvider provider)
    {
        RegisterCalls++;
        var registration = new Registration(this, provider);
        _registrations.Push(registration);
        return registration;
    }

    public Task OpenAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    private void Remove(Registration registration)
    {
        var kept = new Stack<Registration>();
        while (_registrations.Count > 0)
        {
            Registration item = _registrations.Pop();
            if (!ReferenceEquals(item, registration))
                kept.Push(item);
        }
        while (kept.Count > 0)
            _registrations.Push(kept.Pop());
    }

    private sealed class Registration(FakePluginCenterHost owner, IPluginCenterContentProvider provider) : IDisposable
    {
        private bool _disposed;

        internal IPluginCenterContentProvider Provider { get; } = provider;

        public void Dispose()
        {
            if (_disposed)
                return;
            _disposed = true;
            owner.Remove(this);
        }
    }
}

/// <summary>可选性能模块管理器：仅提供性能监控构建器。</summary>
internal sealed class FakeModulesManager(IModuleBuilder<IPerformanceMonitor>? performance = null) : IModulesManager
{
    public IImmutableList<(PluginInfo Info, IPicoPlugin Plugin)> Modules { get; } =
        ImmutableList<(PluginInfo Info, IPicoPlugin Plugin)>.Empty;

    public bool IsAllModulesStarted => true;

    public IModuleBuilder<T>? FindModuleBuilder<T>() where T : class =>
        typeof(T) == typeof(IPerformanceMonitor)
            ? (IModuleBuilder<T>?)performance
            : null;
}

/// <summary>返回固定实例的模块构建器。</summary>
internal sealed class FixedModuleBuilder<T>(T value) : IModuleBuilder<T> where T : class
{
    public Lazy<T> Build(params object[] args) => new(() => value);
}

/// <summary>固定性能读数桩。</summary>
internal sealed class FakePerformanceMonitor(PerformanceSnapshot snapshot) : IPerformanceMonitor
{
    public PerformanceSnapshot GetPerformanceSnapshot() => snapshot;

    public IObservable<PerformanceSnapshot> SnapshotUpdated => new EmptyObservable<PerformanceSnapshot>();
}

/// <summary>永不发布元素的观察对象。</summary>
internal sealed class EmptyObservable<T> : IObservable<T>
{
    public IDisposable Subscribe(IObserver<T> observer) => new Subscription();

    private sealed class Subscription : IDisposable
    {
        public void Dispose()
        {
        }
    }
}
