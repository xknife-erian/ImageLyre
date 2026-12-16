using System.Collections.Immutable;
using System.Threading.Channels;
using Cangming.PicoPlugins;
using Cangming.PicoPlugins.Core;
using Cangming.PicoPlugins.Core.Modules;
using ImageLyre.Contracts.Commands;
using ImageLyre.Contracts.Keyboard;
using ImageLyre.Module.Keybindings.Internal;
using ImageLyre.Shell.Contracts.Keybinding;
using Microsoft.Extensions.Logging;

namespace ImageLyre.Module.Keybindings.Tests;

/// <summary>记录格式化后的日志消息，供测试断言固定诊断码与关键文本。</summary>
internal sealed class RecordingLogger : ILogger
{
    private readonly object _gate = new();
    private readonly List<string> _messages = [];

    /// <summary>截至读取时已经记录的日志消息快照。</summary>
    public IReadOnlyList<string> Messages
    {
        get
        {
            lock (_gate)
            {
                return _messages.ToArray();
            }
        }
    }

    /// <inheritdoc />
    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

    /// <inheritdoc />
    public bool IsEnabled(LogLevel logLevel) => true;

    /// <inheritdoc />
    public void Log<TState>(
        LogLevel logLevel,
        EventId eventId,
        TState state,
        Exception? exception,
        Func<TState, Exception?, string> formatter)
    {
        string message = formatter(state, exception);
        lock (_gate)
        {
            _messages.Add(message);
        }
    }
}

/// <summary>收集键表事件并按到达顺序等待下一次事件。</summary>
internal sealed class KeybindingEventRecorder : IObserver<KeybindingChange>
{
    private static readonly TimeSpan s_timeout = TimeSpan.FromSeconds(10);
    private readonly object _gate = new();
    private readonly List<KeybindingChange> _received = [];
    private readonly Channel<KeybindingChange> _channel = Channel.CreateUnbounded<KeybindingChange>();
    private int _errors;

    /// <summary>流调用 <see cref="OnError"/> 的次数。</summary>
    public int ErrorCount => Volatile.Read(ref _errors);

    /// <summary>截至读取时收到的事件快照。</summary>
    public IReadOnlyList<KeybindingChange> Received
    {
        get
        {
            lock (_gate)
            {
                return _received.ToArray();
            }
        }
    }

    /// <inheritdoc />
    public void OnNext(KeybindingChange value)
    {
        lock (_gate)
        {
            _received.Add(value);
        }

        _channel.Writer.TryWrite(value);
    }

    /// <inheritdoc />
    public void OnError(Exception error) => Interlocked.Increment(ref _errors);

    /// <inheritdoc />
    public void OnCompleted()
    {
    }

    /// <summary>等待下一条事件；超时仅作挂起兜底，不用于时序断言。</summary>
    public async Task<KeybindingChange> NextAsync()
        => await _channel.Reader.ReadAsync().AsTask().WaitAsync(s_timeout);

    /// <summary>按到达顺序等待指定条数的事件。</summary>
    public async Task<IReadOnlyList<KeybindingChange>> NextEventsAsync(int count)
    {
        var events = new List<KeybindingChange>(count);
        for (int i = 0; i < count; i++)
        {
            events.Add(await NextAsync());
        }

        return events;
    }
}

/// <summary>把事件处理委托给测试回调的观察者。</summary>
internal sealed class KeybindingDelegateObserver(Action<KeybindingChange> onNext) : IObserver<KeybindingChange>
{
    private int _calls;
    private int _errors;

    /// <summary><see cref="OnNext"/> 被调用的次数。</summary>
    public int CallCount => Volatile.Read(ref _calls);

    /// <summary>流调用 <see cref="OnError"/> 的次数。</summary>
    public int ErrorCount => Volatile.Read(ref _errors);

    /// <inheritdoc />
    public void OnNext(KeybindingChange value)
    {
        Interlocked.Increment(ref _calls);
        onNext(value);
    }

    /// <inheritdoc />
    public void OnError(Exception error) => Interlocked.Increment(ref _errors);

    /// <inheritdoc />
    public void OnCompleted()
    {
    }
}

/// <summary>测试临时目录；释放时递归删除，不触碰真实用户目录。</summary>
internal sealed class TempDirectory : IDisposable
{
    /// <summary>创建一个唯一命名的临时目录。</summary>
    public TempDirectory()
    {
        Path = System.IO.Path.Combine(
            System.IO.Path.GetTempPath(),
            "ImageLyre.Tests",
            "keybindings-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path);
    }

    /// <summary>临时目录完整路径。</summary>
    public string Path { get; }

    /// <inheritdoc />
    public void Dispose()
    {
        try
        {
            if (Directory.Exists(Path))
            {
                Directory.Delete(Path, recursive: true);
            }
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}

/// <summary>常用测试按键组合。</summary>
internal static class TestKeys
{
    /// <summary>F1。</summary>
    public static KeyCombination F1 => new(KeyCode.F1);

    /// <summary>F2。</summary>
    public static KeyCombination F2 => new(KeyCode.F2);

    /// <summary>F3。</summary>
    public static KeyCombination F3 => new(KeyCode.F3);

    /// <summary>F5。</summary>
    public static KeyCombination F5 => new(KeyCode.F5);

    /// <summary>Ctrl+A。</summary>
    public static KeyCombination CtrlA => new(KeyCode.A, ModifierKeys.Control);

    /// <summary>Ctrl+B。</summary>
    public static KeyCombination CtrlB => new(KeyCode.B, ModifierKeys.Control);

    /// <summary>Ctrl+C。</summary>
    public static KeyCombination CtrlC => new(KeyCode.C, ModifierKeys.Control);

    /// <summary>Ctrl+D。</summary>
    public static KeyCombination CtrlD => new(KeyCode.D, ModifierKeys.Control);

    /// <summary>Ctrl+Shift+S。</summary>
    public static KeyCombination CtrlShiftS => new(KeyCode.S, ModifierKeys.Control | ModifierKeys.Shift);
}

/// <summary>命令描述符的测试工厂；默认值构成一条合法的 User 面命令。</summary>
internal static class TestCommands
{
    /// <summary>构造一条测试命令描述符。</summary>
    public static CommandDescriptor Create(
        string commandId = "lyre.test.alpha",
        KeyCombination? defaultShortcut = null,
        KeybindingScope scope = KeybindingScope.Global,
        CommandSurface surfaces = CommandSurface.User,
        Func<object?, bool>? canExecute = null)
        => new()
        {
            CommandId = commandId,
            DisplayName = commandId,
            TitleKey = "lyre.test.title",
            Surfaces = surfaces,
            DefaultShortcut = defaultShortcut,
            DefaultShortcutScope = scope,
            ExecuteAsync = (_, _) => Task.FromResult(CommandResult.Success()),
            CanExecutePredicate = canExecute,
        };
}

/// <summary>手写命令注册表测试替身：同步分发事件，并提供可控的注册、注销与可用性事件。</summary>
internal sealed class FakeCommandRegistry : ICommandRegistry
{
    private readonly object _gate = new();
    private readonly Dictionary<string, Entry> _commands = new(StringComparer.Ordinal);
    private readonly CommandChangeStream _changes = new();

    /// <summary>当前命令订阅数。</summary>
    public int SubscriptionCount => _changes.SubscriptionCount;

    /// <summary>新的命令变更订阅建立后触发的回调，供订阅竞态测试使用。</summary>
    public Action? OnSubscribed
    {
        get => _changes.OnSubscribed;
        set => _changes.OnSubscribed = value;
    }

    /// <inheritdoc />
    public IObservable<CommandRegistryChange> AvailableCommandsChanged => _changes;

    /// <inheritdoc />
    public IDisposable RegisterCommand(CommandDescriptor descriptor)
    {
        ArgumentNullException.ThrowIfNull(descriptor);
        ArgumentException.ThrowIfNullOrWhiteSpace(descriptor.CommandId);
        var entry = new Entry(descriptor);
        lock (_gate)
        {
            if (_commands.ContainsKey(descriptor.CommandId))
            {
                throw new InvalidOperationException($"命令已经注册：{descriptor.CommandId}");
            }

            _commands.Add(descriptor.CommandId, entry);
        }

        _changes.Emit(new CommandRegistryChange(CommandChangeKind.Registered, descriptor.CommandId));
        _changes.Emit(new CommandRegistryChange(CommandChangeKind.AvailabilityChanged, null));
        return new Handle(this, entry);
    }

    /// <inheritdoc />
    public void UnregisterCommand(string commandId)
    {
        ArgumentNullException.ThrowIfNull(commandId);
        ArgumentException.ThrowIfNullOrWhiteSpace(commandId);
        Entry? removed;
        lock (_gate)
        {
            if (_commands.TryGetValue(commandId, out Entry? entry))
            {
                _commands.Remove(commandId);
                removed = entry;
            }
            else
            {
                removed = null;
            }
        }

        if (removed is null)
        {
            return;
        }

        _changes.Emit(new CommandRegistryChange(CommandChangeKind.Unregistered, commandId));
        _changes.Emit(new CommandRegistryChange(CommandChangeKind.AvailabilityChanged, null));
    }

    /// <inheritdoc />
    public CommandDescriptor? GetCommand(string commandId)
    {
        if (string.IsNullOrWhiteSpace(commandId))
        {
            return null;
        }

        lock (_gate)
        {
            return _commands.TryGetValue(commandId, out Entry? entry) ? entry.Descriptor : null;
        }
    }

    /// <inheritdoc />
    public IReadOnlyList<CommandDescriptor> GetAllCommands(CommandSurface surface = CommandSurface.User)
    {
        lock (_gate)
        {
            return _commands.Values
                .Select(entry => entry.Descriptor)
                .Where(descriptor => (descriptor.Surfaces & surface) != 0)
                .OrderBy(descriptor => descriptor.CommandId, StringComparer.Ordinal)
                .ToArray();
        }
    }

    /// <inheritdoc />
    public IReadOnlyList<CommandDescriptor> GetAvailableCommands(CommandSurface surface = CommandSurface.User)
        => GetAllCommands(surface).Where(descriptor => CanExecute(descriptor.CommandId)).ToArray();

    /// <inheritdoc />
    public bool CanExecute(string commandId, object? parameter = null)
    {
        if (string.IsNullOrWhiteSpace(commandId))
        {
            return false;
        }

        CommandDescriptor? descriptor = GetCommand(commandId);
        return descriptor is not null && (descriptor.CanExecutePredicate?.Invoke(parameter) ?? true);
    }

    /// <inheritdoc />
    public async Task<CommandResult> ExecuteAsync(
        string commandId,
        object? parameter = null,
        CancellationToken cancellationToken = default)
    {
        CommandDescriptor? descriptor = GetCommand(commandId);
        if (descriptor is null || !CanExecute(commandId, parameter))
        {
            throw new InvalidOperationException($"命令不可执行：{commandId}");
        }

        return await descriptor.ExecuteAsync(parameter, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>只发出一次可用性变化事件，供测试关键表忽略该事件。</summary>
    public void RaiseAvailabilityChanged()
        => _changes.Emit(new CommandRegistryChange(CommandChangeKind.AvailabilityChanged, null));

    private void Remove(Entry entry)
    {
        bool removed;
        lock (_gate)
        {
            if (_commands.TryGetValue(entry.Descriptor.CommandId, out Entry? current) && ReferenceEquals(current, entry))
            {
                _commands.Remove(entry.Descriptor.CommandId);
                removed = true;
            }
            else
            {
                removed = false;
            }
        }

        if (!removed)
        {
            return;
        }

        _changes.Emit(new CommandRegistryChange(CommandChangeKind.Unregistered, entry.Descriptor.CommandId));
        _changes.Emit(new CommandRegistryChange(CommandChangeKind.AvailabilityChanged, null));
    }

    private sealed class Entry(CommandDescriptor descriptor)
    {
        public CommandDescriptor Descriptor { get; } = descriptor;
    }

    private sealed class Handle(FakeCommandRegistry owner, Entry entry) : IDisposable
    {
        private int _disposed;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) == 0)
            {
                owner.Remove(entry);
            }
        }
    }

    private sealed class CommandChangeStream : IObservable<CommandRegistryChange>
    {
        private readonly object _gate = new();
        private readonly List<IObserver<CommandRegistryChange>> _observers = [];

        public Action? OnSubscribed { get; set; }

        public int SubscriptionCount
        {
            get
            {
                lock (_gate)
                {
                    return _observers.Count;
                }
            }
        }

        public IDisposable Subscribe(IObserver<CommandRegistryChange> observer)
        {
            ArgumentNullException.ThrowIfNull(observer);
            lock (_gate)
            {
                _observers.Add(observer);
            }

            OnSubscribed?.Invoke();
            return new Subscription(this, observer);
        }

        public void Emit(CommandRegistryChange change)
        {
            IObserver<CommandRegistryChange>[] targets;
            lock (_gate)
            {
                targets = _observers.ToArray();
            }

            foreach (IObserver<CommandRegistryChange> target in targets)
            {
                target.OnNext(change);
            }
        }

        private void Remove(IObserver<CommandRegistryChange> observer)
        {
            lock (_gate)
            {
                _observers.Remove(observer);
            }
        }

        private sealed class Subscription(CommandChangeStream owner, IObserver<CommandRegistryChange> observer) : IDisposable
        {
            private int _disposed;

            public void Dispose()
            {
                if (Interlocked.Exchange(ref _disposed, 1) == 0)
                {
                    owner.Remove(observer);
                }
            }
        }
    }
}

/// <summary>测试用存储包装器：可记录读写次数、在保存前插入同步点或注入写失败。</summary>
internal sealed class TestKeybindingStore(IKeybindingStore inner) : IKeybindingStore
{
    private int _loadCalls;
    private int _saveCalls;

    /// <summary>装载调用次数。</summary>
    public int LoadCalls => Volatile.Read(ref _loadCalls);

    /// <summary>保存调用次数。</summary>
    public int SaveCalls => Volatile.Read(ref _saveCalls);

    /// <summary>装载前回调。</summary>
    public Action? OnLoad { get; set; }

    /// <summary>保存前回调；可在此阻塞或观察时点。</summary>
    public Action? OnSave { get; set; }

    /// <summary>非 <see langword="null"/> 时保存直接抛出该异常。</summary>
    public Exception? SaveException { get; set; }

    /// <inheritdoc />
    public KeybindingStoreLoadResult Load()
    {
        Interlocked.Increment(ref _loadCalls);
        OnLoad?.Invoke();
        return inner.Load();
    }

    /// <inheritdoc />
    public void Save(KeybindingStoreSnapshot snapshot)
    {
        Interlocked.Increment(ref _saveCalls);
        OnSave?.Invoke();
        if (SaveException is not null)
        {
            throw SaveException;
        }

        inner.Save(snapshot);
    }
}

/// <summary>只提供一个模块契约测试替身的模块管理器。</summary>
internal sealed class SingleModuleManager<T>(T instance) : IModulesManager
    where T : class
{
    /// <inheritdoc />
    public IImmutableList<(PluginInfo Info, IPicoPlugin Plugin)> Modules
        => ImmutableList<(PluginInfo Info, IPicoPlugin Plugin)>.Empty;

    /// <inheritdoc />
    public bool IsAllModulesStarted => true;

    /// <inheritdoc />
    public IModuleBuilder<TContract> FindModuleBuilder<TContract>() where TContract : class
    {
        if (typeof(TContract) == typeof(T))
        {
            return (IModuleBuilder<TContract>)(object)new Builder(instance);
        }

        throw new InvalidOperationException($"模块契约未提供：{typeof(TContract).Name}");
    }

    private sealed class Builder(T value) : IModuleBuilder<T>
    {
        public Lazy<T> Build(params object[] args) => new(() => value);
    }
}

/// <summary>任何契约查找都失败的模块管理器，供启动失败回滚测试使用。</summary>
internal sealed class ThrowingModuleManager : IModulesManager
{
    /// <inheritdoc />
    public IImmutableList<(PluginInfo Info, IPicoPlugin Plugin)> Modules
        => ImmutableList<(PluginInfo Info, IPicoPlugin Plugin)>.Empty;

    /// <inheritdoc />
    public bool IsAllModulesStarted => true;

    /// <inheritdoc />
    public IModuleBuilder<TContract> FindModuleBuilder<TContract>() where TContract : class
        => throw new InvalidOperationException($"模块契约未提供：{typeof(TContract).Name}");
}

/// <summary>键表模块测试夹具：临时目录、假命令注册表、记录型日志与可注入存储/预设。</summary>
internal sealed class KeybindingHarness : IDisposable
{
    private readonly bool _ownsDirectory;

    /// <summary>创建夹具；种子回调在模块启动前注册基础命令。</summary>
    public KeybindingHarness(
        Action<FakeCommandRegistry>? seed = null,
        IKeybindingStore? store = null,
        Func<string, KeybindingPresetCatalog, ILogger, IKeybindingStore>? storeFactory = null,
        KeybindingPresetCatalog? presets = null,
        TimeSpan? stopBudget = null,
        string? configDirectory = null,
        string fileName = "shortcuts.toml")
    {
        if (string.IsNullOrWhiteSpace(configDirectory))
        {
            DirectoryPath = System.IO.Path.Combine(
                System.IO.Path.GetTempPath(),
                "ImageLyre.Tests",
                "keybindings-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(DirectoryPath);
            _ownsDirectory = true;
        }
        else
        {
            DirectoryPath = configDirectory;
            Directory.CreateDirectory(DirectoryPath);
            _ownsDirectory = false;
        }

        FileName = fileName;
        Registry = new FakeCommandRegistry();
        seed?.Invoke(Registry);
        KeybindingPresetCatalog effectivePresets = presets ?? new KeybindingPresetCatalog();
        IKeybindingStore? effectiveStore = store
            ?? storeFactory?.Invoke(FilePath, effectivePresets, Logger);
        Context = new KeybindingsModuleContext(
            DirectoryPath,
            fileName,
            stopBudget ?? KeybindingsModuleContext.DefaultStopBudget)
        {
            Logger = Logger,
            PresetCatalog = effectivePresets,
            Store = effectiveStore,
        };
        Module = new KeybindingsModule(Context);
    }

    /// <summary>假命令注册表。</summary>
    public FakeCommandRegistry Registry { get; }

    /// <summary>记录型日志。</summary>
    public RecordingLogger Logger { get; } = new();

    /// <summary>键表模块上下文。</summary>
    public KeybindingsModuleContext Context { get; }

    /// <summary>被测键表模块。</summary>
    public KeybindingsModule Module { get; }

    /// <summary>快捷键文件完整路径。</summary>
    public string FilePath => System.IO.Path.Combine(DirectoryPath, FileName);

    /// <summary>快捷键文件名。</summary>
    public string FileName { get; }

    /// <summary>测试目录。</summary>
    public string DirectoryPath { get; }

    /// <summary>已创建并启动的键表服务。</summary>
    public IKeybindingService Service => Module.Build().Value;

    /// <summary>注入默认单契约管理器并启动键表服务。</summary>
    public async Task StartAsync()
    {
        await InjectAsync(new Lazy<IModulesManager>(() => new SingleModuleManager<ICommandRegistry>(Registry)))
            .ConfigureAwait(false);
        if (!await Module.StartServiceAsync().ConfigureAwait(false))
        {
            throw new InvalidOperationException("键表模块启动失败。");
        }
    }

    /// <summary>注入模块管理器。</summary>
    public Task<IPicoPlugin> InjectAsync(Lazy<IModulesManager> manager) => Module.InjectAsync(manager);

    /// <summary>停止键表模块。</summary>
    public Task<bool> StopAsync() => Module.StopServiceAsync();

    /// <inheritdoc />
    public void Dispose()
    {
        Module.Dispose();
        if (!_ownsDirectory)
        {
            return;
        }

        try
        {
            if (Directory.Exists(DirectoryPath))
            {
                Directory.Delete(DirectoryPath, recursive: true);
            }
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}
