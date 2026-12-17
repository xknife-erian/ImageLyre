using System.Collections.Immutable;
using System.Globalization;
using Cangming.PicoPlugins;
using Cangming.PicoPlugins.Core;
using Cangming.PicoPlugins.Core.Modules;
using ImageLyre.Contracts;
using ImageLyre.Contracts.Commands;
using ImageLyre.Contracts.Habits;
using ImageLyre.Contracts.Keyboard;
using ImageLyre.Feature.CommandPalette.Internal;
using ImageLyre.Shell.Contracts.Keybinding;

namespace UnitTest.ImageLyre.Feature.CommandPalette;

/// <summary>命令面板测试用的命令注册表桩：记录注册与执行、支持可用性切换并公开变更流。</summary>
internal sealed class FakeCommandRegistry : ICommandRegistry
{
    private readonly Lock _gate = new();
    private readonly List<CommandDescriptor> _registerCalls = [];
    private readonly List<CommandDescriptor> _active = [];
    private readonly List<CommandExecuteCall> _executeCalls = [];
    private readonly HashSet<string> _disabled = new(StringComparer.Ordinal);
    private int _registerCallCount;

    /// <summary>命令变更流；测试用 <see cref="TestObservable{T}.ObserverCount"/> 断言退订。</summary>
    public TestObservable<CommandRegistryChange> Changes { get; } = new();

    /// <summary>第几次注册调用抛出 <see cref="RegisterException"/>；<see langword="null"/> 表示不失败，计数从 1 开始。</summary>
    public int? FailRegisterOnCall { get; set; }

    /// <summary>注册失败时抛出的异常。</summary>
    public Exception RegisterException { get; set; } = new InvalidOperationException("命令注册失败。");

    /// <summary>执行命令前调用的观察回调，便于断言执行前的窗口状态。</summary>
    public Action<string>? BeforeExecute { get; set; }

    /// <summary>显式指定的执行体；为 <see langword="null"/> 时委托给已注册描述符。</summary>
    public Func<string, object?, CancellationToken, Task<CommandResult>>? ExecuteHandler { get; set; }

    /// <summary>每次注册尝试收到的描述符，按调用顺序。</summary>
    public IReadOnlyList<CommandDescriptor> RegisterCalls
    {
        get
        {
            lock (_gate)
                return _registerCalls.ToArray();
        }
    }

    /// <summary>当前仍处于注册状态的描述符。</summary>
    public IReadOnlyList<CommandDescriptor> ActiveCommands
    {
        get
        {
            lock (_gate)
                return _active.ToArray();
        }
    }

    /// <summary>每次 <see cref="ExecuteAsync"/> 收到的调用，按调用顺序。</summary>
    public IReadOnlyList<CommandExecuteCall> ExecuteCalls
    {
        get
        {
            lock (_gate)
                return _executeCalls.ToArray();
        }
    }

    /// <summary>把指定命令标记为当前不可执行。</summary>
    /// <param name="commandId">命令 Id。</param>
    public void Disable(string commandId)
    {
        lock (_gate)
            _disabled.Add(commandId);
    }

    /// <summary>把指定命令标记为当前可执行。</summary>
    /// <param name="commandId">命令 Id。</param>
    public void Enable(string commandId)
    {
        lock (_gate)
            _disabled.Remove(commandId);
    }

    /// <summary>发布一次可用性变化，驱动窗口重查快照。</summary>
    public void RaiseAvailabilityChanged() =>
        Changes.Publish(new CommandRegistryChange(CommandChangeKind.AvailabilityChanged, null));

    /// <inheritdoc />
    public IDisposable RegisterCommand(CommandDescriptor descriptor)
    {
        ArgumentNullException.ThrowIfNull(descriptor);

        int call;
        lock (_gate)
        {
            call = ++_registerCallCount;
            _registerCalls.Add(descriptor);

            if (FailRegisterOnCall == call)
                throw RegisterException;

            if (_active.Any(command => command.CommandId == descriptor.CommandId))
                throw new InvalidOperationException($"命令 {descriptor.CommandId} 已注册。");

            _active.Add(descriptor);
        }

        Changes.Publish(new CommandRegistryChange(CommandChangeKind.Registered, descriptor.CommandId));
        return new Registration(this, descriptor);
    }

    /// <inheritdoc />
    public void UnregisterCommand(string commandId)
    {
        bool removed;
        lock (_gate)
            removed = _active.RemoveAll(command => command.CommandId == commandId) > 0;

        if (removed)
            Changes.Publish(new CommandRegistryChange(CommandChangeKind.Unregistered, commandId));
    }

    /// <inheritdoc />
    public CommandDescriptor? GetCommand(string commandId)
    {
        lock (_gate)
            return _active.FirstOrDefault(command => command.CommandId == commandId);
    }

    /// <inheritdoc />
    public IReadOnlyList<CommandDescriptor> GetAllCommands(CommandSurface surface = CommandSurface.User)
    {
        lock (_gate)
            return _active.Where(command => (command.Surfaces & surface) != 0).ToArray();
    }

    /// <inheritdoc />
    public IReadOnlyList<CommandDescriptor> GetAvailableCommands(CommandSurface surface = CommandSurface.User)
    {
        lock (_gate)
            return _active
                .Where(command => (command.Surfaces & surface) != 0 && !_disabled.Contains(command.CommandId))
                .OrderBy(command => command.CommandId, StringComparer.Ordinal)
                .ToArray();
    }

    /// <inheritdoc />
    public bool CanExecute(string commandId, object? parameter = null)
    {
        lock (_gate)
            return _active.Any(command => command.CommandId == commandId) && !_disabled.Contains(commandId);
    }

    /// <inheritdoc />
    public Task<CommandResult> ExecuteAsync(
        string commandId,
        object? parameter = null,
        CancellationToken cancellationToken = default)
    {
        CommandDescriptor? descriptor;
        lock (_gate)
        {
            _executeCalls.Add(new CommandExecuteCall(commandId, parameter));
            descriptor = _active.FirstOrDefault(command => command.CommandId == commandId);
        }

        if (descriptor is null)
            throw new ArgumentException($"命令 {commandId} 未注册。", nameof(commandId));

        if (!CanExecute(commandId, parameter))
            throw new InvalidOperationException($"命令 {commandId} 当前不可执行。");

        BeforeExecute?.Invoke(commandId);

        return ExecuteHandler is { } handler
            ? handler(commandId, parameter, cancellationToken)
            : descriptor.ExecuteAsync(parameter, cancellationToken);
    }

    /// <inheritdoc />
    public IObservable<CommandRegistryChange> AvailableCommandsChanged => Changes;

    private void Remove(CommandDescriptor descriptor)
    {
        bool removed;
        lock (_gate)
            removed = _active.Remove(descriptor);

        if (removed)
            Changes.Publish(new CommandRegistryChange(CommandChangeKind.Unregistered, descriptor.CommandId));
    }

    private sealed class Registration(FakeCommandRegistry owner, CommandDescriptor descriptor) : IDisposable
    {
        private int _disposed;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) == 0)
                owner.Remove(descriptor);
        }
    }
}

/// <summary>一次经由命令注册表的执行调用记录。</summary>
/// <param name="CommandId">命令 Id。</param>
/// <param name="Parameter">执行参数。</param>
internal sealed record CommandExecuteCall(string CommandId, object? Parameter);

/// <summary>命令面板测试用的键表桩：只提供按命令查找与变更流。</summary>
internal sealed class FakeKeybindingService : IKeybindingService
{
    private readonly Dictionary<string, KeybindingEntry> _entries = new(StringComparer.Ordinal);

    /// <summary>键表变更流；测试用 <see cref="TestObservable{T}.ObserverCount"/> 断言退订。</summary>
    public TestObservable<KeybindingChange> Changes { get; } = new();

    /// <summary>设置一条命令的绑定条目。</summary>
    /// <param name="entry">绑定条目。</param>
    public void Set(KeybindingEntry entry) => _entries[entry.CommandId] = entry;

    /// <summary>发布一次键表变化，驱动窗口重查手势。</summary>
    /// <param name="change">变化事件。</param>
    public void Raise(KeybindingChange change) => Changes.Publish(change);

    /// <inheritdoc />
    public IReadOnlyList<KeybindingEntry> GetAll() => _entries.Values.ToArray();

    /// <inheritdoc />
    public KeybindingEntry? FindByCommand(string commandId) =>
        !string.IsNullOrWhiteSpace(commandId) && _entries.TryGetValue(commandId, out KeybindingEntry? entry)
            ? entry
            : null;

    /// <inheritdoc />
    public KeybindingEntry? FindEffectiveByShortcut(
        KeyCombination shortcut,
        KeybindingScope focusScope = KeybindingScope.Global)
    {
        throw new NotSupportedException();
    }

    /// <inheritdoc />
    public IReadOnlyList<KeybindingConflict> GetConflicts() => [];

    /// <inheritdoc />
    public KeybindingStoreStatus StoreStatus { get; } =
        new(KeybindingStoreState.Writable, null, null);

    /// <inheritdoc />
    public IReadOnlyList<KeybindingPreset> GetPresets() => [];

    /// <inheritdoc />
    public string CurrentPresetId => "lyre.default";

    /// <inheritdoc />
    public void SwitchPreset(string presetId) => throw new NotSupportedException();

    /// <inheritdoc />
    public void SetUserKeybinding(string commandId, KeyCombination shortcut) =>
        throw new NotSupportedException();

    /// <inheritdoc />
    public void UnbindUserKeybinding(string commandId) => throw new NotSupportedException();

    /// <inheritdoc />
    public void ResetUserKeybinding(string commandId) => throw new NotSupportedException();

    /// <inheritdoc />
    public KeybindingReplacement ReplaceUserKeybinding(
        string commandId,
        KeyCombination shortcut) =>
        throw new NotSupportedException();

    /// <inheritdoc />
    public void ResetAllUserKeybindings() => throw new NotSupportedException();

    /// <inheritdoc />
    public IObservable<KeybindingChange> KeybindingsChanged => Changes;
}

/// <summary>命令面板测试用的习惯服务桩：记录调用与线程、可注入读取/写入/刷盘失败。</summary>
internal sealed class FakeHabitService : IHabitService
{
    private readonly Lock _gate = new();
    private readonly Dictionary<string, object> _values = new(StringComparer.Ordinal);
    private readonly List<string> _calls = [];
    private readonly List<int> _threadIds = [];

    /// <summary>为 <see langword="true"/> 时读取抛出异常。</summary>
    public bool FailRead { get; set; }

    /// <summary>为 <see langword="true"/> 时写入抛出异常。</summary>
    public bool FailWrite { get; set; }

    /// <summary>为 <see langword="true"/> 时刷盘抛出异常。</summary>
    public bool FailFlush { get; set; }

    /// <summary>按调用顺序记录的调用标签，例如 <c>get:[commandpalette.recent]</c>。</summary>
    public IReadOnlyList<string> Calls
    {
        get
        {
            lock (_gate)
                return _calls.ToArray();
        }
    }

    /// <summary>与 <see cref="Calls"/> 一一对应的线程 Id。</summary>
    public IReadOnlyList<int> ThreadIds
    {
        get
        {
            lock (_gate)
                return _threadIds.ToArray();
        }
    }

    /// <summary>当前存储的键值快照。</summary>
    public IReadOnlyDictionary<string, object> Values
    {
        get
        {
            lock (_gate)
                return new Dictionary<string, object>(_values, StringComparer.Ordinal);
        }
    }

    /// <inheritdoc />
    public T GetValue<T>(HabitKey key, T defaultValue)
    {
        ArgumentNullException.ThrowIfNull(key);
        Track($"get:{key}");

        if (FailRead)
            throw new InvalidOperationException("读取习惯失败。");

        lock (_gate)
            return _values.TryGetValue(key.ToString(), out object? value) && value is T typed
                ? typed
                : defaultValue;
    }

    /// <inheritdoc />
    public bool TryGetValue<T>(HabitKey key, out T value)
    {
        ArgumentNullException.ThrowIfNull(key);
        Track($"tryget:{key}");

        if (FailRead)
            throw new InvalidOperationException("读取习惯失败。");

        lock (_gate)
        {
            if (_values.TryGetValue(key.ToString(), out object? stored) && stored is T typed)
            {
                value = typed;
                return true;
            }
        }

        value = default!;
        return false;
    }

    /// <inheritdoc />
    public void RecordValue<T>(HabitKey key, T value)
    {
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(value);
        Track($"set:{key}");

        if (FailWrite)
            throw new InvalidOperationException("写入习惯失败。");

        lock (_gate)
            _values[key.ToString()] = value is string[] array ? array.ToArray() : value;
    }

    /// <inheritdoc />
    public void Flush()
    {
        Track("flush");

        if (FailFlush)
            throw new InvalidOperationException("刷盘失败。");
    }

    /// <inheritdoc />
    public void Reset()
    {
        Track("reset");
        lock (_gate)
            _values.Clear();
    }

    private void Track(string call)
    {
        lock (_gate)
        {
            _calls.Add(call);
            _threadIds.Add(Environment.CurrentManagedThreadId);
        }
    }
}

/// <summary>用于断言退订与线程语义的可观察流桩。</summary>
/// <typeparam name="T">事件载荷类型。</typeparam>
internal sealed class TestObservable<T> : IObservable<T>
{
    private readonly Lock _gate = new();
    private readonly List<IObserver<T>> _observers = [];

    /// <summary>当前订阅者数量。</summary>
    public int ObserverCount
    {
        get
        {
            lock (_gate)
                return _observers.Count;
        }
    }

    /// <inheritdoc />
    public IDisposable Subscribe(IObserver<T> observer)
    {
        ArgumentNullException.ThrowIfNull(observer);
        lock (_gate)
            _observers.Add(observer);

        return new Subscription(this, observer);
    }

    /// <summary>向当前订阅者同步分发一个事件。</summary>
    /// <param name="value">事件载荷。</param>
    public void Publish(T value)
    {
        IObserver<T>[] snapshot;
        lock (_gate)
            snapshot = _observers.ToArray();

        foreach (IObserver<T> observer in snapshot)
            observer.OnNext(value);
    }

    private void Remove(IObserver<T> observer)
    {
        lock (_gate)
            _observers.Remove(observer);
    }

    private sealed class Subscription(TestObservable<T> owner, IObserver<T> observer) : IDisposable
    {
        private int _disposed;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) == 0)
                owner.Remove(observer);
        }
    }
}

/// <summary>实现 IME 组合状态接缝的可变测试桩。</summary>
internal sealed class FakeImeState : ICommandPaletteImeState
{
    /// <summary>组合状态是否可判定；为 <see langword="false"/> 时模拟无法取得客户端。</summary>
    public bool IsKnown { get; set; } = true;

    /// <summary>是否处于 preedit 组合态。</summary>
    public bool IsComposing { get; set; }

    /// <inheritdoc />
    public bool TryGetCompositionState(out bool isComposing)
    {
        isComposing = IsKnown && IsComposing;
        return IsKnown;
    }
}

/// <summary>只解析本地化服务的容器桩，其余解析一律失败。</summary>
internal sealed class FakeIoC(ILocalizationService localization) : IIoCManager
{
    /// <inheritdoc />
    public object? Resolve(Type serviceType) =>
        serviceType == typeof(ILocalizationService)
            ? localization
            : throw new InvalidOperationException($"测试容器未注册 {serviceType.Name}。");

    /// <inheritdoc />
    public T Resolve<T>() where T : notnull => (T)Resolve(typeof(T))!;

    /// <inheritdoc />
    public T? ResolveKeyed<T>(object serviceKey) where T : notnull => default;
}

/// <summary>提供命令注册表与可选键表、习惯服务的模块管理器桩，其余契约视为缺席。</summary>
internal sealed class FakeModulesManager(
    ICommandRegistry commands,
    IKeybindingService? keybindings = null,
    IHabitService? habits = null) : IModulesManager
{
    /// <inheritdoc />
    public IImmutableList<(PluginInfo Info, IPicoPlugin Plugin)> Modules { get; } =
        ImmutableList<(PluginInfo Info, IPicoPlugin Plugin)>.Empty;

    /// <inheritdoc />
    public bool IsAllModulesStarted => true;

    /// <inheritdoc />
    public IModuleBuilder<T>? FindModuleBuilder<T>() where T : class
    {
        if (typeof(T) == typeof(ICommandRegistry))
            return (IModuleBuilder<T>)(object)new ConstantModuleBuilder<ICommandRegistry>(commands);

        if (keybindings is not null && typeof(T) == typeof(IKeybindingService))
            return (IModuleBuilder<T>)(object)new ConstantModuleBuilder<IKeybindingService>(keybindings);

        if (habits is not null && typeof(T) == typeof(IHabitService))
            return (IModuleBuilder<T>)(object)new ConstantModuleBuilder<IHabitService>(habits);

        return null;
    }

    private sealed class ConstantModuleBuilder<TService>(TService service) : IModuleBuilder<TService>
        where TService : class
    {
        public Lazy<TService> Build(params object[] args) => new(() => service);
    }
}

/// <summary>带语言事件订阅计数与语言切换的本地化服务桩。</summary>
internal sealed class TestLocalizationService : ILocalizationService
{
    private readonly Lock _gate = new();
    private readonly List<ILocalizationSource> _sources = [];
    private readonly Dictionary<string, string> _zh = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _en = new(StringComparer.Ordinal);
    private EventHandler? _languageChanged;
    private string _current = "zh-CN";
    private int _languageChangedSubscribers;

    /// <summary>当前订阅语言变化的处理器数量。</summary>
    public int LanguageChangedSubscriberCount
    {
        get
        {
            lock (_gate)
                return _languageChangedSubscribers;
        }
    }

    /// <summary>登记一条中英文文案。</summary>
    /// <param name="key">资源键。</param>
    /// <param name="zh">中文文案。</param>
    /// <param name="en">英文文案。</param>
    public void SetText(string key, string zh, string en)
    {
        lock (_gate)
        {
            _zh[key] = zh;
            _en[key] = en;
        }
    }

    /// <inheritdoc />
    public CultureInfo Current
    {
        get
        {
            lock (_gate)
                return CultureInfo.GetCultureInfo(_current);
        }
    }

    /// <inheritdoc />
    public event EventHandler? LanguageChanged
    {
        add
        {
            lock (_gate)
            {
                _languageChanged += value;
                _languageChangedSubscribers++;
            }
        }
        remove
        {
            lock (_gate)
            {
                _languageChanged -= value;
                _languageChangedSubscribers--;
            }
        }
    }

    /// <inheritdoc />
    public string Get(string key) => TryGet(key, out string value) ? value : key;

    /// <inheritdoc />
    public bool TryGet(string key, out string value)
    {
        ArgumentNullException.ThrowIfNull(key);
        ILocalizationSource[] sources;
        string current;
        lock (_gate)
        {
            sources = _sources.ToArray();
            current = _current;
        }

        foreach (ILocalizationSource source in sources)
        {
            if (source.TryGet(key, CultureInfo.GetCultureInfo(current), out value)
                && !string.IsNullOrWhiteSpace(value))
                return true;
        }

        Dictionary<string, string> texts;
        lock (_gate)
            texts = current == "en-US" ? _en : _zh;

        return texts.TryGetValue(key, out value!) && !string.IsNullOrWhiteSpace(value);
    }

    /// <inheritdoc />
    public void AddSource(ILocalizationSource source)
    {
        ArgumentNullException.ThrowIfNull(source);
        lock (_gate)
        {
            if (!_sources.Any(existing => ReferenceEquals(existing, source)))
                _sources.Add(source);
        }
    }

    /// <inheritdoc />
    public Task SetLanguageAsync(string cultureName)
    {
        SwitchLanguage(cultureName);
        return Task.CompletedTask;
    }

    /// <summary>同步切换当前语言并触发一次语言变化事件。</summary>
    /// <param name="cultureName">目标语言名。</param>
    public void SwitchLanguage(string cultureName)
    {
        EventHandler? handler;
        lock (_gate)
        {
            if (_current == cultureName)
                return;

            _current = cultureName;
            handler = _languageChanged;
        }

        handler?.Invoke(this, EventArgs.Empty);
    }
}
