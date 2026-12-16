using System.Collections.Immutable;
using System.Globalization;
using Cangming.PicoPlugins;
using Cangming.PicoPlugins.Core;
using Cangming.PicoPlugins.Core.Features;
using Cangming.PicoPlugins.Core.Modules;
using ImageLyre.Contracts;
using ImageLyre.Contracts.Commands;
using ImageLyre.Contracts.Habits;
using ImageLyre.Contracts.Keyboard;
using ImageLyre.Shell.Contracts.Keybinding;
using Microsoft.Extensions.Logging;

namespace ImageLyre.Module.Shell.Tests;

/// <summary>记录订阅与事件的可观察对象，供命令与键表事件刷新测试手动触发。</summary>
internal sealed class FakeObservable<T> : IObservable<T>
{
    private readonly Lock _gate = new();
    private readonly List<IObserver<T>> _observers = [];

    /// <summary>当前订阅者数量。</summary>
    public int ObserverCount
    {
        get
        {
            lock (_gate)
            {
                return _observers.Count;
            }
        }
    }

    /// <inheritdoc />
    public IDisposable Subscribe(IObserver<T> observer)
    {
        ArgumentNullException.ThrowIfNull(observer);

        lock (_gate)
        {
            _observers.Add(observer);
        }

        return new Subscription(this, observer);
    }

    /// <summary>向当前订阅者逐个派发事件。</summary>
    /// <param name="value">事件载荷。</param>
    public void Raise(T value)
    {
        IObserver<T>[] observers;

        lock (_gate)
        {
            observers = [.. _observers];
        }

        foreach (IObserver<T> observer in observers)
            observer.OnNext(value);
    }

    private sealed class Subscription(FakeObservable<T> owner, IObserver<T> observer) : IDisposable
    {
        private bool _disposed;

        public void Dispose()
        {
            if (_disposed)
                return;

            _disposed = true;
            lock (owner._gate)
            {
                owner._observers.Remove(observer);
            }
        }
    }
}

/// <summary>手写命令注册表替身：保存命令描述符、记录可用性与执行调用，并允许测试手动派发变更事件。</summary>
internal sealed class FakeCommandRegistry : ICommandRegistry
{
    private readonly Lock _gate = new();
    private readonly Dictionary<string, CommandDescriptor> _commands = new(StringComparer.Ordinal);
    private readonly FakeObservable<CommandRegistryChange> _changes = new();
    private readonly List<(string CommandId, object? Parameter)> _canExecuteCalls = [];
    private readonly List<(string CommandId, object? Parameter, CancellationToken CancellationToken)> _executeCalls = [];
    private readonly List<string> _getCommandCalls = [];
    private bool _stopped;

    /// <summary>可用性查询实现；未设置时按描述符谓词与存在性求值。</summary>
    public Func<string, object?, bool>? CanExecuteHandler { get; set; }

    /// <summary>执行实现；未设置时调用已注册描述符的执行体。</summary>
    public Func<string, object?, CancellationToken, Task<CommandResult>>? ExecuteHandler { get; set; }

    /// <summary>设置后 <see cref="ExecuteAsync"/> 抛出该异常。</summary>
    public Exception? ExecuteException { get; set; }

    /// <summary>命令注册表的停止标记；停止后查询返回最后快照，执行新调用抛异常。</summary>
    public bool IsStopped
    {
        get
        {
            lock (_gate)
            {
                return _stopped;
            }
        }
    }

    /// <summary>截至读取时的可用性查询参数快照。</summary>
    public IReadOnlyList<(string CommandId, object? Parameter)> CanExecuteCalls
    {
        get
        {
            lock (_gate)
            {
                return [.. _canExecuteCalls];
            }
        }
    }

    /// <summary>截至读取时的执行调用快照。</summary>
    public IReadOnlyList<(string CommandId, object? Parameter, CancellationToken CancellationToken)> ExecuteCalls
    {
        get
        {
            lock (_gate)
            {
                return [.. _executeCalls];
            }
        }
    }

    /// <summary>截至读取时的 GetCommand 调用参数快照。</summary>
    public IReadOnlyList<string> GetCommandCalls
    {
        get
        {
            lock (_gate)
            {
                return [.. _getCommandCalls];
            }
        }
    }

    /// <summary>命令变更流的当前订阅者数量。</summary>
    public int ObserverCount => _changes.ObserverCount;

    /// <summary>停止替身并模拟供应商先停。</summary>
    public void Stop()
    {
        lock (_gate)
        {
            _stopped = true;
        }
    }

    /// <summary>向订阅者派发一条命令变更事件。</summary>
    /// <param name="change">事件载荷。</param>
    public void RaiseChange(CommandRegistryChange change) => _changes.Raise(change);

    /// <summary>不触发事件地预置命令描述符。</summary>
    /// <param name="descriptor">命令描述符。</param>
    public void Seed(CommandDescriptor descriptor)
    {
        lock (_gate)
        {
            _commands[descriptor.CommandId] = descriptor;
        }
    }

    /// <inheritdoc />
    public IDisposable RegisterCommand(CommandDescriptor descriptor)
    {
        ArgumentNullException.ThrowIfNull(descriptor);

        lock (_gate)
        {
            if (_stopped)
                return EmptyDisposable.Instance;

            if (_commands.ContainsKey(descriptor.CommandId))
                throw new InvalidOperationException($"命令 '{descriptor.CommandId}' 已注册，不能重复注册。");

            _commands[descriptor.CommandId] = descriptor;
        }

        _changes.Raise(new CommandRegistryChange(CommandChangeKind.Registered, descriptor.CommandId));
        return new Registration(this, descriptor);
    }

    /// <inheritdoc />
    public void UnregisterCommand(string commandId)
    {
        ArgumentNullException.ThrowIfNull(commandId);

        bool removed = false;
        lock (_gate)
        {
            if (_stopped)
                return;

            removed = _commands.Remove(commandId);
        }

        if (removed)
            _changes.Raise(new CommandRegistryChange(CommandChangeKind.Unregistered, commandId));
    }

    /// <inheritdoc />
    public CommandDescriptor? GetCommand(string commandId)
    {
        lock (_gate)
        {
            _getCommandCalls.Add(commandId);

            return !string.IsNullOrWhiteSpace(commandId) && _commands.TryGetValue(commandId, out CommandDescriptor? descriptor)
                ? descriptor
                : null;
        }
    }

    /// <inheritdoc />
    public IReadOnlyList<CommandDescriptor> GetAllCommands(CommandSurface surface = CommandSurface.User)
    {
        lock (_gate)
        {
            return _commands.Values
                .Where(descriptor => (descriptor.Surfaces & surface) != 0)
                .OrderBy(descriptor => descriptor.CommandId, StringComparer.Ordinal)
                .ToArray();
        }
    }

    /// <inheritdoc />
    public IReadOnlyList<CommandDescriptor> GetAvailableCommands(CommandSurface surface = CommandSurface.User) =>
        GetAllCommands(surface)
            .Where(descriptor => CanExecute(descriptor.CommandId))
            .ToArray();

    /// <inheritdoc />
    public bool CanExecute(string commandId, object? parameter = null)
    {
        lock (_gate)
        {
            _canExecuteCalls.Add((commandId, parameter));
        }

        if (CanExecuteHandler is not null)
            return CanExecuteHandler(commandId, parameter);

        CommandDescriptor? descriptor;
        lock (_gate)
        {
            _commands.TryGetValue(commandId, out descriptor);
        }

        if (descriptor is null)
            return false;

        try
        {
            return descriptor.CanExecutePredicate?.Invoke(parameter) ?? true;
        }
        catch
        {
            return false;
        }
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
            _executeCalls.Add((commandId, parameter, cancellationToken));

            if (_stopped)
                throw new InvalidOperationException("命令注册表已停止。");

            _commands.TryGetValue(commandId, out descriptor);
        }

        if (ExecuteException is not null)
            throw ExecuteException;

        if (ExecuteHandler is not null)
            return ExecuteHandler(commandId, parameter, cancellationToken);

        if (descriptor is null)
            throw new ArgumentException($"命令 '{commandId}' 未注册。", nameof(commandId));

        return descriptor.ExecuteAsync(parameter, cancellationToken);
    }

    /// <inheritdoc />
    public IObservable<CommandRegistryChange> AvailableCommandsChanged => _changes;

    private void RemoveIfCurrent(CommandDescriptor descriptor)
    {
        bool removed = false;
        lock (_gate)
        {
            if (_commands.TryGetValue(descriptor.CommandId, out CommandDescriptor? current)
                && ReferenceEquals(current, descriptor))
            {
                _commands.Remove(descriptor.CommandId);
                removed = true;
            }
        }

        if (removed)
            _changes.Raise(new CommandRegistryChange(CommandChangeKind.Unregistered, descriptor.CommandId));
    }

    private sealed class Registration(FakeCommandRegistry owner, CommandDescriptor descriptor) : IDisposable
    {
        private int _disposed;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) == 0)
                owner.RemoveIfCurrent(descriptor);
        }
    }

    private sealed class EmptyDisposable : IDisposable
    {
        public static readonly EmptyDisposable Instance = new();

        public void Dispose()
        {
        }
    }
}

/// <summary>手写键表替身：按命令 Id 返回预设条目并允许测试手动派发键表事件。</summary>
internal sealed class FakeKeybindingService : IKeybindingService
{
    private readonly Lock _gate = new();
    private readonly List<KeybindingEntry> _entries = [];
    private readonly FakeObservable<KeybindingChange> _changes = new();
    private readonly List<string> _findByCommandCalls = [];
    private bool _stopped;

    /// <summary>键表变化流的当前订阅者数量。</summary>
    public int ObserverCount => _changes.ObserverCount;

    /// <summary>截至读取时的 FindByCommand 调用参数快照。</summary>
    public IReadOnlyList<string> FindByCommandCalls
    {
        get
        {
            lock (_gate)
            {
                return [.. _findByCommandCalls];
            }
        }
    }

    /// <summary>设置或替换一条命令的绑定条目。</summary>
    /// <param name="commandId">命令 Id。</param>
    /// <param name="shortcut">组合键；无绑定时为 <see langword="null"/>。</param>
    /// <param name="status">条目状态。</param>
    /// <param name="scope">键位范围。</param>
    public void SetEntry(
        string commandId,
        KeyCombination? shortcut,
        KeybindingStatus status,
        KeybindingScope scope = KeybindingScope.Global)
    {
        lock (_gate)
        {
            _entries.RemoveAll(entry => entry.CommandId == commandId);
            _entries.Add(new KeybindingEntry
            {
                CommandId = commandId,
                Shortcut = shortcut,
                Scope = scope,
                Origin = KeybindingOrigin.Default,
                Status = status,
            });
        }
    }

    /// <summary>模拟键表供应商先停。</summary>
    public void Stop()
    {
        lock (_gate)
        {
            _stopped = true;
        }
    }

    /// <summary>向订阅者派发一条键表变更事件；停止后不再派发。</summary>
    /// <param name="change">事件载荷。</param>
    public void RaiseChanged(KeybindingChange change)
    {
        lock (_gate)
        {
            if (_stopped)
                return;
        }

        _changes.Raise(change);
    }

    /// <inheritdoc />
    public IReadOnlyList<KeybindingEntry> GetAll()
    {
        lock (_gate)
        {
            return [.. _entries];
        }
    }

    /// <inheritdoc />
    public KeybindingEntry? FindByCommand(string commandId)
    {
        lock (_gate)
        {
            _findByCommandCalls.Add(commandId);
            return _entries.FirstOrDefault(entry => entry.CommandId == commandId);
        }
    }

    /// <inheritdoc />
    public KeybindingEntry? FindEffectiveByShortcut(
        KeyCombination shortcut,
        KeybindingScope focusScope = KeybindingScope.Global) => null;

    /// <inheritdoc />
    public IReadOnlyList<KeybindingConflict> GetConflicts() => [];

    /// <inheritdoc />
    public KeybindingStoreStatus StoreStatus => new(KeybindingStoreState.Writable, null, null);

    /// <inheritdoc />
    public IReadOnlyList<KeybindingPreset> GetPresets() => [];

    /// <inheritdoc />
    public string CurrentPresetId => "lyre.default";

    /// <inheritdoc />
    public IObservable<KeybindingChange> KeybindingsChanged => _changes;

    /// <inheritdoc />
    public void SwitchPreset(string presetId)
    {
    }

    /// <inheritdoc />
    public void SetUserKeybinding(string commandId, KeyCombination shortcut)
    {
    }

    /// <inheritdoc />
    public void UnbindUserKeybinding(string commandId)
    {
    }

    /// <inheritdoc />
    public void ResetUserKeybinding(string commandId)
    {
    }

    /// <inheritdoc />
    public KeybindingReplacement ReplaceUserKeybinding(string commandId, KeyCombination shortcut) =>
        new(commandId, shortcut, []);

    /// <inheritdoc />
    public void ResetAllUserKeybindings()
    {
    }
}

/// <summary>捕获日志级别与格式化文本的记录型日志器。</summary>
internal sealed class RecordingLogger : ILogger
{
    private readonly Lock _gate = new();
    private readonly List<(LogLevel Level, string Message, Exception? Exception)> _entries = [];

    /// <summary>截至读取时的日志快照。</summary>
    public IReadOnlyList<(LogLevel Level, string Message, Exception? Exception)> Entries
    {
        get
        {
            lock (_gate)
            {
                return [.. _entries];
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
        lock (_gate)
        {
            _entries.Add((logLevel, formatter(state, exception), exception));
        }
    }
}

/// <summary>可按键写入中英文的本地化源，供菜单标题解析与回退测试使用。</summary>
internal sealed class TestLocalizationSource : ILocalizationSource
{
    private readonly Lock _gate = new();
    private readonly Dictionary<(string Culture, string Key), string> _texts = [];

    /// <summary>写入一条指定语言的文本。</summary>
    /// <param name="key">资源键。</param>
    /// <param name="culture">语言名。</param>
    /// <param name="text">文本。</param>
    public void Add(string key, string culture, string text)
    {
        lock (_gate)
        {
            _texts[(culture, key)] = text;
        }
    }

    /// <inheritdoc />
    public bool TryGet(string key, CultureInfo culture, out string value)
    {
        lock (_gate)
        {
            if (_texts.TryGetValue((culture.Name, key), out string? text))
            {
                value = text;
                return true;
            }
        }

        value = string.Empty;
        return false;
    }
}

/// <summary>按契约返回可选模块提供者的测试模块管理器，并记录被查询的契约类型。</summary>
internal sealed class ShellTestModulesManager : IModulesManager
{
    private readonly Lock _gate = new();
    private readonly List<Type> _contractLookups = [];
    private readonly ICommandRegistry? _commands;
    private readonly IKeyboardShortcutDispatcher? _dispatcher;
    private readonly IKeybindingService? _keybindings;
    private readonly IHabitService? _habits;

    /// <summary>创建可选提供者组合。</summary>
    /// <param name="commands">命令注册表提供者；为 <see langword="null"/> 时不提供。</param>
    /// <param name="dispatcher">快捷键分发器提供者；为 <see langword="null"/> 时不提供。</param>
    /// <param name="keybindings">键表服务提供者；为 <see langword="null"/> 时不提供。</param>
    /// <param name="habits">习惯服务提供者；为 <see langword="null"/> 时不提供。</param>
    public ShellTestModulesManager(
        ICommandRegistry? commands = null,
        IKeyboardShortcutDispatcher? dispatcher = null,
        IKeybindingService? keybindings = null,
        IHabitService? habits = null)
    {
        _commands = commands;
        _dispatcher = dispatcher;
        _keybindings = keybindings;
        _habits = habits;
    }

    /// <inheritdoc />
    public IImmutableList<(PluginInfo Info, IPicoPlugin Plugin)> Modules { get; } =
        ImmutableList<(PluginInfo Info, IPicoPlugin Plugin)>.Empty;

    /// <inheritdoc />
    public bool IsAllModulesStarted => true;

    /// <summary>截至读取时的契约查询类型快照。</summary>
    public IReadOnlyList<Type> ContractLookups
    {
        get
        {
            lock (_gate)
            {
                return [.. _contractLookups];
            }
        }
    }

    /// <inheritdoc />
    public IModuleBuilder<TContract>? FindModuleBuilder<TContract>() where TContract : class
    {
        lock (_gate)
        {
            _contractLookups.Add(typeof(TContract));
        }

        if (typeof(TContract) == typeof(ICommandRegistry) && _commands is not null)
            return (IModuleBuilder<TContract>)(object)new ConstantModuleBuilder<ICommandRegistry>(_commands);

        if (typeof(TContract) == typeof(IKeyboardShortcutDispatcher) && _dispatcher is not null)
            return (IModuleBuilder<TContract>)(object)new ConstantModuleBuilder<IKeyboardShortcutDispatcher>(_dispatcher);

        if (typeof(TContract) == typeof(IKeybindingService) && _keybindings is not null)
            return (IModuleBuilder<TContract>)(object)new ConstantModuleBuilder<IKeybindingService>(_keybindings);

        if (typeof(TContract) == typeof(IHabitService) && _habits is not null)
            return (IModuleBuilder<TContract>)(object)new ConstantModuleBuilder<IHabitService>(_habits);

        return null;
    }

    private sealed class ConstantModuleBuilder<TService>(TService service) : IModuleBuilder<TService>
        where TService : class
    {
        public Lazy<TService> Build(params object[] args) => new(() => service);
    }
}
