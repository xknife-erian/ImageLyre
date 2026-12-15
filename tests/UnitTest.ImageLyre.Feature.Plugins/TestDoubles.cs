using System.Collections.Immutable;
using System.Reactive.Linq;
using Cangming.PicoPlugins;
using Cangming.PicoPlugins.Core;
using Cangming.PicoPlugins.Core.Features;
using Cangming.PicoPlugins.Core.Modules;
using ImageLyre.Contracts;
using ImageLyre.Contracts.Diagnostics;
using ImageLyre.Contracts.Governance;
using ImageLyre.Contracts.Platform;
using ImageLyre.Shell.Contracts.Menus;

namespace UnitTest.ImageLyre.Feature.Plugins;

/// <summary>只解析本地化、菜单与治理三项的容器桩。</summary>
internal sealed class FakeIoC(
    ILocalizationService localization,
    IMenuRegistry menus,
    IPluginGovernance governance) : IIoCManager
{
    /// <inheritdoc />
    public object? Resolve(Type serviceType) =>
        serviceType == typeof(ILocalizationService) ? localization
        : serviceType == typeof(IMenuRegistry) ? menus
        : serviceType == typeof(IPluginGovernance) ? governance
        : throw new InvalidOperationException($"测试容器未注册 {serviceType.Name}。");

    /// <inheritdoc />
    public T Resolve<T>() where T : notnull => (T)Resolve(typeof(T))!;

    /// <inheritdoc />
    public T? ResolveKeyed<T>(object serviceKey) where T : notnull => default;
}

/// <summary>治理桩：记录刷新与订阅变化，供生命周期与回滚断言。</summary>
internal sealed class FakeGovernance : IPluginGovernance
{
    private EventHandler? _changed;

    /// <inheritdoc />
    public PluginSnapshot Snapshot { get; } = new(
        DateTimeOffset.UtcNow,
        [],
        [],
        [],
        new RestrictedModeStatus(false, [], null));

    /// <summary>当前订阅 <see cref="Changed"/> 的数量。</summary>
    public int ChangedSubscriberCount { get; private set; }

    /// <summary>调用 <see cref="Refresh"/> 的次数。</summary>
    public int RefreshCount { get; private set; }

    /// <inheritdoc />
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

    /// <inheritdoc />
    public void Refresh()
    {
        RefreshCount++;
        _changed?.Invoke(this, EventArgs.Empty);
    }
}

/// <summary>模块管理器桩：按契约返回计数构建器，没有提供者时返回 null。</summary>
internal sealed class TestModulesManager : IModulesManager
{
    /// <summary>平台能力构建器。</summary>
    public IModuleBuilder<IPlatformCapabilities>? PlatformBuilder { get; init; }

    /// <summary>性能监控构建器。</summary>
    public IModuleBuilder<IPerformanceMonitor>? PerformanceBuilder { get; init; }

    /// <inheritdoc />
    public IImmutableList<(PluginInfo Info, IPicoPlugin Plugin)> Modules { get; } =
        ImmutableList<(PluginInfo Info, IPicoPlugin Plugin)>.Empty;

    /// <inheritdoc />
    public bool IsAllModulesStarted => true;

    /// <inheritdoc />
    public IModuleBuilder<T>? FindModuleBuilder<T>() where T : class
    {
        if (typeof(T) == typeof(IPlatformCapabilities))
            return (IModuleBuilder<T>?)PlatformBuilder;
        if (typeof(T) == typeof(IPerformanceMonitor))
            return (IModuleBuilder<T>?)PerformanceBuilder;

        return null;
    }
}

/// <summary>返回计数 Lazy 的模块构建器，用于证明契约值没有被提前求值。</summary>
internal sealed class CountingModuleBuilder<T>(Func<T> factory) : IModuleBuilder<T> where T : class
{
    /// <summary><see cref="Build"/> 被调用的次数。</summary>
    public int BuildCount { get; private set; }

    /// <summary><see cref="Lazy{T}.Value"/> 被求值的次数。</summary>
    public int ValueAccessCount { get; private set; }

    /// <inheritdoc />
    public Lazy<T> Build(params object[] args)
    {
        BuildCount++;

        return new Lazy<T>(() =>
        {
            ValueAccessCount++;
            return factory();
        });
    }
}

/// <summary>记录附着调用而不创建真实槽位表。</summary>
internal sealed class FakeAttachmentRegistry : IAttachmentRegistry
{
    /// <summary>按附着顺序记录的槽位名与附着物。</summary>
    public List<(string SlotName, IFeatureAttachment Attachment)> Attachments { get; } = [];

    /// <summary>被贡献的槽位名。</summary>
    public List<string> ContributedSlots { get; } = [];

    /// <inheritdoc />
    public void ContributeSlot(string slotName, string? displayName = null) => ContributedSlots.Add(slotName);

    /// <inheritdoc />
    public void AttachToSlot(string slotName, IFeatureAttachment attachment) =>
        Attachments.Add((slotName, attachment));
}

/// <summary>平台能力桩：无运行期能力变化。</summary>
internal sealed class FakePlatformCapabilities : IPlatformCapabilities
{
    /// <inheritdoc />
    public OperatingSystemKind CurrentOS => OperatingSystemKind.Unknown;

    /// <inheritdoc />
    public bool Supports(PlatformCapability capability) => false;

    /// <inheritdoc />
    public IObservable<PlatformCapability> CapabilityChanged => Observable.Never<PlatformCapability>();
}

/// <summary>性能监控桩：返回固定时间戳的空读数。</summary>
internal sealed class FakePerformanceMonitor : IPerformanceMonitor
{
    /// <inheritdoc />
    public PerformanceSnapshot GetPerformanceSnapshot() =>
        new() { Timestamp = new DateTimeOffset(2026, 12, 15, 0, 0, 0, TimeSpan.Zero) };

    /// <inheritdoc />
    public IObservable<PerformanceSnapshot> SnapshotUpdated => Observable.Never<PerformanceSnapshot>();
}
