using System.Collections.Immutable;
using Cangming.PicoPlugins;
using Cangming.PicoPlugins.Core;
using Cangming.PicoPlugins.Core.Modules;
using ImageLyre.Contracts.Commands;
using ImageLyre.Contracts.Keyboard;
using ImageLyre.Module.KeybindingDispatch.Internal;
using ImageLyre.Shell.Contracts.Keybinding;

namespace ImageLyre.Module.KeybindingDispatch.Tests;

/// <summary>常用测试按键组合。</summary>
internal static class TestKeys
{
    /// <summary>字母 A。</summary>
    public static KeyCombination A => new(KeyCode.A);

    /// <summary>字母 B。</summary>
    public static KeyCombination B => new(KeyCode.B);

    /// <summary>字母 K。</summary>
    public static KeyCombination K => new(KeyCode.K);

    /// <summary>F1。</summary>
    public static KeyCombination F1 => new(KeyCode.F1);

    /// <summary>F5。</summary>
    public static KeyCombination F5 => new(KeyCode.F5);

    /// <summary>Enter。</summary>
    public static KeyCombination Enter => new(KeyCode.Enter);

    /// <summary>Space。</summary>
    public static KeyCombination Space => new(KeyCode.Space);

    /// <summary>Backspace。</summary>
    public static KeyCombination Backspace => new(KeyCode.Backspace);

    /// <summary>Delete。</summary>
    public static KeyCombination Delete => new(KeyCode.Delete);

    /// <summary>方向上。</summary>
    public static KeyCombination Up => new(KeyCode.Up);

    /// <summary>Home。</summary>
    public static KeyCombination Home => new(KeyCode.Home);

    /// <summary>PageDown。</summary>
    public static KeyCombination PageDown => new(KeyCode.PageDown);

    /// <summary>Tab。</summary>
    public static KeyCombination Tab => new(KeyCode.Tab);

    /// <summary>Esc。</summary>
    public static KeyCombination Escape => new(KeyCode.Escape);

    /// <summary>Shift+A。</summary>
    public static KeyCombination ShiftA => new(KeyCode.A, ModifierKeys.Shift);

    /// <summary>Ctrl+K。</summary>
    public static KeyCombination CtrlK => new(KeyCode.K, ModifierKeys.Control);

    /// <summary>Ctrl+S。</summary>
    public static KeyCombination CtrlS => new(KeyCode.S, ModifierKeys.Control);

    /// <summary>Alt+A。</summary>
    public static KeyCombination AltA => new(KeyCode.A, ModifierKeys.Alt);

    /// <summary>Win+A。</summary>
    public static KeyCombination WinA => new(KeyCode.A, ModifierKeys.Windows);

    /// <summary>Ctrl+Shift+S。</summary>
    public static KeyCombination CtrlShiftS =>
        new(KeyCode.S, ModifierKeys.Control | ModifierKeys.Shift);

    /// <summary>主键盘数字 1。</summary>
    public static KeyCombination Digit1 => new(KeyCode.D1);

    /// <summary>逗号。</summary>
    public static KeyCombination Comma => new(KeyCode.Comma);

    /// <summary>小键盘数字 5。</summary>
    public static KeyCombination NumPad5 => new(KeyCode.NumPad5);
}

/// <summary>一次键表查找调用记录。</summary>
internal readonly record struct FindCall(KeyCombination Shortcut, KeybindingScope FocusScope);

/// <summary>手写键表契约替身：按契约实现范围查找与冲突快照，并记录查找与变更调用。</summary>
internal sealed class FakeKeybindingService : IKeybindingService
{
    private readonly object _gate = new();
    private readonly List<KeybindingEntry> _entries = [];
    private readonly List<KeybindingConflict> _conflicts = [];
    private readonly List<FindCall> _findCalls = [];
    private readonly List<(string CommandId, KeyCombination Shortcut)> _mutations = [];
    private readonly NeverObservable<KeybindingChange> _changes = new();

    /// <summary><see cref="FindEffectiveByShortcut"/> 抛出该异常；用于验证解析不抛异常。</summary>
    public Exception? FindException { get; set; }

    /// <summary><see cref="GetConflicts"/> 抛出该异常；用于验证解析不抛异常。</summary>
    public Exception? ConflictsException { get; set; }

    /// <summary>添加一条生效绑定。</summary>
    public void AddEffective(string commandId, KeyCombination shortcut, KeybindingScope scope = KeybindingScope.Global)
    {
        lock (_gate)
        {
            _entries.Add(new KeybindingEntry
            {
                CommandId = commandId,
                Shortcut = shortcut,
                Scope = scope,
                Origin = KeybindingOrigin.Default,
                Status = KeybindingStatus.Effective,
            });
        }
    }

    /// <summary>添加一条默认冲突记录。</summary>
    public void AddConflict(KeyCombination shortcut, KeybindingScope scope, params string[] commandIds)
    {
        lock (_gate)
        {
            _conflicts.Add(new KeybindingConflict(shortcut, scope, commandIds));
        }
    }

    /// <summary>截至读取时的查找调用快照。</summary>
    public IReadOnlyList<FindCall> FindCalls
    {
        get
        {
            lock (_gate)
            {
                return _findCalls.ToArray();
            }
        }
    }

    /// <summary>截至读取时的冲突快照。</summary>
    public IReadOnlyList<KeybindingConflict> Conflicts
    {
        get
        {
            lock (_gate)
            {
                return _conflicts.ToArray();
            }
        }
    }

    /// <summary>截至读取时的全部变更接口调用记录。</summary>
    public IReadOnlyList<(string CommandId, KeyCombination Shortcut)> Mutations
    {
        get
        {
            lock (_gate)
            {
                return _mutations.ToArray();
            }
        }
    }

    /// <inheritdoc />
    public IReadOnlyList<KeybindingEntry> GetAll()
    {
        lock (_gate)
        {
            return _entries.ToArray();
        }
    }

    /// <inheritdoc />
    public KeybindingEntry? FindByCommand(string commandId)
    {
        lock (_gate)
        {
            return _entries.FirstOrDefault(entry => entry.CommandId == commandId);
        }
    }

    /// <inheritdoc />
    public KeybindingEntry? FindEffectiveByShortcut(
        KeyCombination shortcut,
        KeybindingScope focusScope = KeybindingScope.Global)
    {
        lock (_gate)
        {
            _findCalls.Add(new FindCall(shortcut, focusScope));
        }

        if (FindException is not null)
        {
            throw FindException;
        }

        lock (_gate)
        {
            if (HasConflict(shortcut, focusScope))
            {
                return null;
            }

            KeybindingEntry? own = FindEffective(shortcut, focusScope);
            if (own is not null)
            {
                return own;
            }

            if (focusScope is KeybindingScope.Canvas or KeybindingScope.Panel or KeybindingScope.TextInput)
            {
                return HasConflict(shortcut, KeybindingScope.Global)
                    ? null
                    : FindEffective(shortcut, KeybindingScope.Global);
            }

            return null;
        }
    }

    /// <inheritdoc />
    public IReadOnlyList<KeybindingConflict> GetConflicts()
    {
        if (ConflictsException is not null)
        {
            throw ConflictsException;
        }

        lock (_gate)
        {
            return _conflicts.ToArray();
        }
    }

    /// <inheritdoc />
    public KeybindingStoreStatus StoreStatus => new(KeybindingStoreState.Writable, null, null);

    /// <inheritdoc />
    public IReadOnlyList<KeybindingPreset> GetPresets()
        => [new KeybindingPreset("lyre.default", "lyre.keybinding.preset.default", true)];

    /// <inheritdoc />
    public string CurrentPresetId => "lyre.default";

    /// <inheritdoc />
    public IObservable<KeybindingChange> KeybindingsChanged => _changes;

    /// <inheritdoc />
    public void SwitchPreset(string presetId) => RecordMutation(string.Empty, default);

    /// <inheritdoc />
    public void SetUserKeybinding(string commandId, KeyCombination shortcut)
        => RecordMutation(commandId, shortcut);

    /// <inheritdoc />
    public void UnbindUserKeybinding(string commandId) => RecordMutation(commandId, default);

    /// <inheritdoc />
    public void ResetUserKeybinding(string commandId) => RecordMutation(commandId, default);

    /// <inheritdoc />
    public KeybindingReplacement ReplaceUserKeybinding(string commandId, KeyCombination shortcut)
    {
        RecordMutation(commandId, shortcut);
        return new KeybindingReplacement(commandId, shortcut, []);
    }

    /// <inheritdoc />
    public void ResetAllUserKeybindings() => RecordMutation(string.Empty, default);

    private void RecordMutation(string commandId, KeyCombination shortcut)
    {
        lock (_gate)
        {
            _mutations.Add((commandId, shortcut));
        }
    }

    private bool HasConflict(KeyCombination shortcut, KeybindingScope scope)
        => _conflicts.Any(conflict => conflict.Shortcut == shortcut && conflict.Scope == scope);

    private KeybindingEntry? FindEffective(KeyCombination shortcut, KeybindingScope scope)
        => _entries.FirstOrDefault(entry =>
            entry.Status == KeybindingStatus.Effective
            && entry.Shortcut == shortcut
            && entry.Scope == scope);
}

/// <summary>一次命令注册表调用记录。</summary>
internal readonly record struct ExecuteCall(
    string CommandId,
    object? Parameter,
    CancellationToken CancellationToken);

/// <summary>手写命令注册表契约替身：记录可用性查询与执行调用，并按测试配置返回、阻塞或抛异常。</summary>
internal sealed class FakeCommandRegistry : ICommandRegistry
{
    private readonly object _gate = new();
    private readonly List<(string CommandId, object? Parameter)> _canExecuteCalls = [];
    private readonly List<ExecuteCall> _executeCalls = [];
    private readonly NeverObservable<CommandRegistryChange> _changes = new();

    /// <summary>可用性查询实现；未设置时返回 <see langword="true"/>。</summary>
    public Func<string, object?, bool>? CanExecuteHandler { get; set; }

    /// <summary><see cref="CanExecute"/> 抛出该异常；用于验证解析不抛异常。</summary>
    public Exception? CanExecuteException { get; set; }

    /// <summary>执行实现；未设置时返回成功的空结果。</summary>
    public Func<string, object?, CancellationToken, Task<CommandResult>>? ExecuteHandler { get; set; }

    /// <summary>截至读取时的可用性查询参数快照。</summary>
    public IReadOnlyList<(string CommandId, object? Parameter)> CanExecuteCalls
    {
        get
        {
            lock (_gate)
            {
                return _canExecuteCalls.ToArray();
            }
        }
    }

    /// <summary>截至读取时的执行调用快照。</summary>
    public IReadOnlyList<ExecuteCall> ExecuteCalls
    {
        get
        {
            lock (_gate)
            {
                return _executeCalls.ToArray();
            }
        }
    }

    /// <inheritdoc />
    public IDisposable RegisterCommand(CommandDescriptor descriptor)
        => throw new NotSupportedException("分发器不应注册命令。");

    /// <inheritdoc />
    public void UnregisterCommand(string commandId)
        => throw new NotSupportedException("分发器不应注销命令。");

    /// <inheritdoc />
    public CommandDescriptor? GetCommand(string commandId) => null;

    /// <inheritdoc />
    public IReadOnlyList<CommandDescriptor> GetAllCommands(CommandSurface surface = CommandSurface.User)
        => [];

    /// <inheritdoc />
    public IReadOnlyList<CommandDescriptor> GetAvailableCommands(CommandSurface surface = CommandSurface.User)
        => [];

    /// <inheritdoc />
    public bool CanExecute(string commandId, object? parameter = null)
    {
        lock (_gate)
        {
            _canExecuteCalls.Add((commandId, parameter));
        }

        if (CanExecuteException is not null)
        {
            throw CanExecuteException;
        }

        return CanExecuteHandler?.Invoke(commandId, parameter) ?? true;
    }

    /// <inheritdoc />
    public Task<CommandResult> ExecuteAsync(
        string commandId,
        object? parameter = null,
        CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            _executeCalls.Add(new ExecuteCall(commandId, parameter, cancellationToken));
        }

        return ExecuteHandler?.Invoke(commandId, parameter, cancellationToken)
            ?? Task.FromResult(CommandResult.Success());
    }

    /// <inheritdoc />
    public IObservable<CommandRegistryChange> AvailableCommandsChanged => _changes;
}

/// <summary>不提供任何事件的可观察对象，供契约替身填充事件成员。</summary>
internal sealed class NeverObservable<T> : IObservable<T>
{
    /// <inheritdoc />
    public IDisposable Subscribe(IObserver<T> observer)
    {
        ArgumentNullException.ThrowIfNull(observer);
        return EmptyDisposable.Instance;
    }

    private sealed class EmptyDisposable : IDisposable
    {
        public static readonly EmptyDisposable Instance = new();

        public void Dispose()
        {
        }
    }
}

/// <summary>分发器测试夹具：契约替身与直接构造的被测分发器。</summary>
internal sealed class DispatcherHarness
{
    /// <summary>键表契约替身。</summary>
    public FakeKeybindingService Keybindings { get; } = new();

    /// <summary>命令注册表契约替身。</summary>
    public FakeCommandRegistry Commands { get; } = new();

    /// <summary>被测分发器。</summary>
    public DefaultKeyboardShortcutDispatcher Dispatcher { get; }

    /// <summary>创建夹具。</summary>
    public DispatcherHarness()
    {
        Dispatcher = new DefaultKeyboardShortcutDispatcher(Keybindings, Commands);
    }

    /// <summary>按指定上下文调用同步解析。</summary>
    public KeybindingResolution Resolve(
        KeyCombination shortcut,
        KeybindingScope focusScope = KeybindingScope.Global,
        bool windowActive = true,
        bool isImeComposing = false)
        => Dispatcher.Resolve(shortcut, new KeybindingInputContext(windowActive, focusScope, isImeComposing));
}

/// <summary>只提供键表与命令注册表两个契约替身的模块管理器。</summary>
internal sealed class DualModuleManager : IModulesManager
{
    private readonly IKeybindingService _keybindings;
    private readonly ICommandRegistry _commands;

    /// <summary>创建只提供两个契约的管理器。</summary>
    public DualModuleManager(IKeybindingService keybindings, ICommandRegistry commands)
    {
        _keybindings = keybindings;
        _commands = commands;
    }

    /// <inheritdoc />
    public IImmutableList<(PluginInfo Info, IPicoPlugin Plugin)> Modules
        => ImmutableList<(PluginInfo Info, IPicoPlugin Plugin)>.Empty;

    /// <inheritdoc />
    public bool IsAllModulesStarted => true;

    /// <inheritdoc />
    public IModuleBuilder<TContract> FindModuleBuilder<TContract>() where TContract : class
    {
        if (typeof(TContract) == typeof(IKeybindingService))
        {
            return (IModuleBuilder<TContract>)(object)new Builder<IKeybindingService>(_keybindings);
        }

        if (typeof(TContract) == typeof(ICommandRegistry))
        {
            return (IModuleBuilder<TContract>)(object)new Builder<ICommandRegistry>(_commands);
        }

        throw new InvalidOperationException($"模块契约未提供：{typeof(TContract).Name}");
    }

    private sealed class Builder<T>(T value) : IModuleBuilder<T> where T : class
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

/// <summary>分发模块测试夹具：契约替身、上下文与模块。</summary>
internal sealed class DispatchModuleHarness : IDisposable
{
    /// <summary>键表契约替身。</summary>
    public FakeKeybindingService Keybindings { get; } = new();

    /// <summary>命令注册表契约替身。</summary>
    public FakeCommandRegistry Commands { get; } = new();

    /// <summary>模块上下文。</summary>
    public KeybindingDispatchModuleContext Context { get; } = new();

    /// <summary>被测分发模块。</summary>
    public KeybindingDispatchModule Module { get; }

    /// <summary>创建夹具。</summary>
    public DispatchModuleHarness()
    {
        Module = new KeybindingDispatchModule(Context);
    }

    /// <summary>已创建并启动的分发器。</summary>
    public IKeyboardShortcutDispatcher Service => Module.Build().Value;

    /// <summary>注入同时提供两个契约的模块管理器并启动分发模块。</summary>
    public async Task StartAsync()
    {
        await InjectDependenciesAsync().ConfigureAwait(false);
        if (!await Module.StartServiceAsync().ConfigureAwait(false))
        {
            throw new InvalidOperationException("分发模块启动失败。");
        }
    }

    /// <summary>注入同时提供两个契约的模块管理器。</summary>
    public Task<IPicoPlugin> InjectDependenciesAsync()
        => Module.InjectAsync(new Lazy<IModulesManager>(() => new DualModuleManager(Keybindings, Commands)));

    /// <summary>注入指定模块管理器。</summary>
    public Task<IPicoPlugin> InjectAsync(Lazy<IModulesManager> manager) => Module.InjectAsync(manager);

    /// <summary>停止分发模块。</summary>
    public Task<bool> StopAsync() => Module.StopServiceAsync();

    /// <inheritdoc />
    public void Dispose() => Module.Dispose();
}
