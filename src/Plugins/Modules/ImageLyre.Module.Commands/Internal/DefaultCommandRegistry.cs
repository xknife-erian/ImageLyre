using System.Collections.Concurrent;
using Cangming.Logs;
using ImageLyre.Contracts.ActionConditions;
using ImageLyre.Contracts.Commands;
using Microsoft.Extensions.Logging;

namespace ImageLyre.Module.Commands.Internal;

/// <summary>命令注册表的默认实现：命令字典、可用性 diff、事件流与停止协议。</summary>
internal sealed class DefaultCommandRegistry : ICommandRegistry, IDisposable
{
    private readonly object _gate = new();
    private readonly Dictionary<string, Entry> _entries = new(StringComparer.Ordinal);
    private readonly Dictionary<string, AvailabilityState> _availability = new(StringComparer.Ordinal);
    private readonly List<Intent> _intents = [];
    private readonly HashSet<string> _pendingConditionKeys = new(StringComparer.Ordinal);
    private readonly List<Subscription> _subscriptions = [];
    private readonly ConcurrentDictionary<string, byte> _reportedMissingKeys = new(StringComparer.Ordinal);
    private readonly TaskCompletionSource<bool> _drainerExited = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource<bool> _resourcesReleased = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly Lazy<IActionConditionStateService> _conditions;
    private readonly ILogger _logger;
    private readonly Thread _drainer;
    private readonly CommandObservable _observable;
    private HashSet<string> _lastDispatched = new(StringComparer.Ordinal);
    private ConditionSubscription? _conditionSubscription;
    private bool _conditionIntentQueued;
    private bool _resyncPending;
    private bool _stopped;
    private bool _drainerHasExited;
    private bool _resourcesAreReleased;
    private int _activeCallbacks;

    /// <summary>创建一个命令注册表。</summary>
    /// <param name="conditions">动作条件服务，延迟求值。</param>
    /// <param name="logger">日志记录器；为 <see langword="null"/> 时使用 <c>LogHub</c> 门面。</param>
    internal DefaultCommandRegistry(
        Lazy<IActionConditionStateService> conditions,
        ILogger? logger = null)
    {
        ArgumentNullException.ThrowIfNull(conditions);
        _conditions = conditions;
        _logger = logger ?? LogHub.For(typeof(DefaultCommandRegistry));
        _observable = new CommandObservable(this);
        _drainer = new Thread(DrainerLoop)
        {
            IsBackground = true,
            Name = "ImageLyre.Commands",
        };
        _drainer.Start();
    }

    /// <summary>创建一个使用给定动作条件服务的命令注册表。</summary>
    /// <param name="conditions">动作条件服务。</param>
    /// <param name="logger">日志记录器；为 <see langword="null"/> 时使用 <c>LogHub</c> 门面。</param>
    internal DefaultCommandRegistry(
        IActionConditionStateService conditions,
        ILogger? logger = null)
        : this(new Lazy<IActionConditionStateService>(conditions), logger)
    {
    }

    /// <inheritdoc />
    public IObservable<CommandRegistryChange> AvailableCommandsChanged => _observable;

    /// <summary>资源完成释放时完成的任务；供模块与测试确认延迟释放的终点。</summary>
    internal Task WhenResourcesReleased => _resourcesReleased.Task;

    /// <summary>开始订阅动作条件流；重复调用幂等。</summary>
    internal void Start()
    {
        lock (_gate)
        {
            if (_stopped || _conditionSubscription is not null)
            {
                return;
            }
        }

        IActionConditionStateService conditions = _conditions.Value;
        var subscription = new ConditionSubscription(conditions.ActionConditionChanged, OnConditionChanged);
        bool shouldDispose;

        lock (_gate)
        {
            shouldDispose = _stopped || _conditionSubscription is not null;
            if (!shouldDispose)
            {
                _conditionSubscription = subscription;
            }
        }

        if (shouldDispose)
        {
            subscription.Stop();
        }
    }

    /// <summary>停止服务并在给定截止时间内等待 drainer、active 回调与条件订阅处理器结束。</summary>
    /// <param name="deadlineToken">共享的停止截止令牌；令牌取消视为等待超时。</param>
    /// <returns>截止时间内完成等待时为 <see langword="true"/>；超时或令牌已取消时为 <see langword="false"/>。</returns>
    internal async Task<bool> StopAsync(CancellationToken deadlineToken)
    {
        ConditionSubscription? subscription;
        Task drainerExit;

        lock (_gate)
        {
            _stopped = true;
            _intents.Clear();
            _pendingConditionKeys.Clear();
            _conditionIntentQueued = false;
            _resyncPending = false;
            subscription = _conditionSubscription;
            _conditionSubscription = null;
            Monitor.PulseAll(_gate);
            drainerExit = _drainerExited.Task;
        }

        subscription?.Stop();
        Task subscriptionIdle = subscription?.WhenIdle ?? Task.CompletedTask;

        if (drainerExit.IsCompleted && subscriptionIdle.IsCompleted)
        {
            return true;
        }

        try
        {
            await Task.WhenAll(drainerExit, subscriptionIdle).WaitAsync(deadlineToken).ConfigureAwait(false);
            return true;
        }
        catch (OperationCanceledException) when (deadlineToken.IsCancellationRequested)
        {
            _logger.LogError(
                "LYRE-STOP-001 命令注册表停止等待超时，资源将在回调与订阅处理器结束后延迟释放。");
            return false;
        }
    }

    /// <summary>接收一条动作条件变化并合并到待派发条件意图。</summary>
    /// <param name="change">动作条件变化。</param>
    internal void OnConditionChanged(ActionConditionChanged change)
    {
        lock (_gate)
        {
            if (_stopped)
            {
                return;
            }

            if (change.Kind == ActionConditionChangeKind.Resync)
            {
                _resyncPending = true;
            }
            else
            {
                _pendingConditionKeys.Add(change.Key);
            }

            if (!_conditionIntentQueued)
            {
                _conditionIntentQueued = true;
                _intents.Add(new Intent(IntentKind.Condition, null));
                Monitor.PulseAll(_gate);
            }
        }
    }

    /// <inheritdoc />
    public IDisposable RegisterCommand(CommandDescriptor descriptor)
    {
        lock (_gate)
        {
            if (_stopped)
            {
                return NoopDisposable.Instance;
            }
        }

        if (descriptor is null)
        {
            _logger.LogWarning("LYRE-CMD-002 命令描述符为 null。");
            throw new ArgumentNullException(nameof(descriptor));
        }

        ValidateDescriptor(descriptor, out IActionConditionExpression? compiled);

        var entry = new Entry(
            descriptor,
            compiled,
            compiled is null
                ? new HashSet<string>(StringComparer.Ordinal)
                : new HashSet<string>(compiled.ReferencedKeys, StringComparer.Ordinal));
        bool duplicate;

        lock (_gate)
        {
            if (_stopped)
            {
                return NoopDisposable.Instance;
            }

            duplicate = _entries.ContainsKey(descriptor.CommandId);
            if (!duplicate)
            {
                _entries.Add(descriptor.CommandId, entry);
                _intents.Add(new Intent(IntentKind.Register, descriptor.CommandId));
                Monitor.PulseAll(_gate);
            }
        }

        if (duplicate)
        {
            _logger.LogWarning(
                "LYRE-CMD-001 命令 Id 重复，拒绝注册：{CommandId}。",
                descriptor.CommandId);
            throw new InvalidOperationException($"命令 Id 已经注册：{descriptor.CommandId}");
        }

        return new RegistrationHandle(this, entry);
    }

    /// <inheritdoc />
    public void UnregisterCommand(string commandId)
    {
        lock (_gate)
        {
            if (_stopped)
            {
                return;
            }
        }

        if (commandId is null)
        {
            throw new ArgumentNullException(nameof(commandId));
        }

        if (string.IsNullOrWhiteSpace(commandId))
        {
            throw new ArgumentException("命令 Id 不可为空白。", nameof(commandId));
        }

        lock (_gate)
        {
            if (_stopped)
            {
                return;
            }

            if (_entries.Remove(commandId))
            {
                _intents.Add(new Intent(IntentKind.Unregister, commandId));
                Monitor.PulseAll(_gate);
            }
        }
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
            return _entries.TryGetValue(commandId, out Entry? entry) ? entry.Descriptor : null;
        }
    }

    /// <inheritdoc />
    public IReadOnlyList<CommandDescriptor> GetAllCommands(CommandSurface surface = CommandSurface.User)
    {
        lock (_gate)
        {
            return _entries.Values
                .Where(entry => (entry.Descriptor.Surfaces & surface) != 0)
                .OrderBy(entry => entry.Descriptor.CommandId, StringComparer.Ordinal)
                .Select(entry => entry.Descriptor)
                .ToArray();
        }
    }

    /// <inheritdoc />
    public IReadOnlyList<CommandDescriptor> GetAvailableCommands(CommandSurface surface = CommandSurface.User)
    {
        List<(string CommandId, CommandDescriptor Descriptor)> candidates;

        lock (_gate)
        {
            candidates = _entries.Values
                .Where(entry => (entry.Descriptor.Surfaces & surface) != 0)
                .Select(entry => (entry.Descriptor.CommandId, entry.Descriptor))
                .ToList();
        }

        var available = new List<CommandDescriptor>(candidates.Count);

        foreach ((string commandId, CommandDescriptor descriptor) in candidates)
        {
            if (CanExecute(commandId, null))
            {
                available.Add(descriptor);
            }
        }

        return available.OrderBy(descriptor => descriptor.CommandId, StringComparer.Ordinal).ToArray();
    }

    /// <inheritdoc />
    public bool CanExecute(string commandId, object? parameter = null)
    {
        if (string.IsNullOrWhiteSpace(commandId))
        {
            return false;
        }

        Entry? entry;

        lock (_gate)
        {
            if (!_entries.TryGetValue(commandId, out entry))
            {
                return false;
            }
        }

        return Evaluate(entry, parameter);
    }

    /// <inheritdoc />
    public Task<CommandResult> ExecuteAsync(
        string commandId,
        object? parameter = null,
        CancellationToken cancellationToken = default)
    {
        Entry entry;

        lock (_gate)
        {
            if (_stopped)
            {
                throw new InvalidOperationException("命令注册表已停止，不能执行新命令。");
            }

            if (string.IsNullOrWhiteSpace(commandId) || !_entries.TryGetValue(commandId, out Entry? found))
            {
                throw new ArgumentException($"命令不存在：{commandId}", nameof(commandId));
            }

            entry = found;
        }

        cancellationToken.ThrowIfCancellationRequested();

        if (!Evaluate(entry, parameter))
        {
            throw new InvalidOperationException($"命令当前不可执行：{commandId}");
        }

        if (!CanExecute(commandId, parameter))
        {
            throw new InvalidOperationException($"命令当前不可执行：{commandId}");
        }

        return ExecuteCoreAsync(entry, parameter, cancellationToken);
    }

    /// <inheritdoc />
    public void Dispose()
    {
        ConditionSubscription? subscription;

        lock (_gate)
        {
            _stopped = true;
            _intents.Clear();
            _pendingConditionKeys.Clear();
            _conditionIntentQueued = false;
            _resyncPending = false;
            subscription = _conditionSubscription;
            _conditionSubscription = null;
            Monitor.PulseAll(_gate);

            if (_drainerHasExited && _activeCallbacks == 0)
            {
                ReleaseResourcesLocked();
            }
        }

        subscription?.Stop();
    }

    private void ValidateDescriptor(CommandDescriptor descriptor, out IActionConditionExpression? compiled)
    {
        compiled = null;

        if (string.IsNullOrWhiteSpace(descriptor.CommandId))
        {
            LogInvalidField("CommandId", descriptor.CommandId);
            throw new ArgumentException("命令描述符的 CommandId 不可为空白。", nameof(descriptor));
        }

        if (string.IsNullOrWhiteSpace(descriptor.DisplayName))
        {
            LogInvalidField("DisplayName", descriptor.CommandId);
            throw new ArgumentException("命令描述符的 DisplayName 不可为空白。", nameof(descriptor));
        }

        if (descriptor.Surfaces is not (CommandSurface.User or CommandSurface.Automation or CommandSurface.All))
        {
            LogInvalidField("Surfaces", descriptor.CommandId);
            throw new ArgumentException("命令描述符的 Surfaces 非法。", nameof(descriptor));
        }

        if ((descriptor.Surfaces & CommandSurface.User) != 0)
        {
            if (string.IsNullOrWhiteSpace(descriptor.TitleKey))
            {
                LogInvalidField("TitleKey", descriptor.CommandId);
                throw new ArgumentException("含 User 消费面的命令描述符必须提供 TitleKey。", nameof(descriptor));
            }

            if (!string.IsNullOrWhiteSpace(descriptor.Category) && string.IsNullOrWhiteSpace(descriptor.CategoryKey))
            {
                LogInvalidField("Category", descriptor.CommandId);
                throw new ArgumentException("填写 Category 时必须同时提供 CategoryKey。", nameof(descriptor));
            }

            if (!string.IsNullOrWhiteSpace(descriptor.Description) && string.IsNullOrWhiteSpace(descriptor.DescriptionKey))
            {
                LogInvalidField("Description", descriptor.CommandId);
                throw new ArgumentException("填写 Description 时必须同时提供 DescriptionKey。", nameof(descriptor));
            }
        }

        if (descriptor.ExecuteAsync is null)
        {
            LogInvalidField("ExecuteAsync", descriptor.CommandId);
            throw new ArgumentException("命令描述符必须提供 ExecuteAsync。", nameof(descriptor));
        }

        if (descriptor.When is not null)
        {
            if (!_conditions.Value.TryCompileCondition(descriptor.When, out compiled, out string? error)
                || compiled is null)
            {
                _logger.LogWarning(
                    "LYRE-CMD-003 命令 {CommandId} 的 When 编译失败：{Error} 表达式：{When}",
                    descriptor.CommandId,
                    error ?? "unknown",
                    descriptor.When);
                throw new ArgumentException($"命令描述符的 When 无法编译：{error}", nameof(descriptor));
            }
        }
    }

    private void LogInvalidField(string field, string? commandId)
    {
        _logger.LogWarning(
            "LYRE-CMD-002 命令描述符字段非法：{Field}（CommandId={CommandId}）。",
            field,
            string.IsNullOrWhiteSpace(commandId) ? "<空白>" : commandId);
    }

    private bool Evaluate(Entry entry, object? parameter)
    {
        ReportMissingKeys(entry);
        bool when;

        try
        {
            when = entry.Expression is null || entry.Expression.Evaluate();
        }
        catch (Exception exception)
        {
            _logger.LogError(
                exception,
                "命令 {CommandId} 的 When 求值抛出异常，按不可执行处理。",
                entry.Descriptor.CommandId);
            return false;
        }

        if (!when)
        {
            return false;
        }

        Func<object?, bool>? predicate = entry.Descriptor.CanExecutePredicate;

        if (predicate is null)
        {
            return true;
        }

        try
        {
            return predicate(parameter);
        }
        catch (Exception exception)
        {
            _logger.LogError(
                exception,
                "命令 {CommandId} 的可用性谓词抛出异常，按不可执行处理。",
                entry.Descriptor.CommandId);
            return false;
        }
    }

    private void ReportMissingKeys(Entry entry)
    {
        if (entry.ReferencedKeys.Count == 0)
        {
            return;
        }

        IActionConditionStateService conditions;

        try
        {
            conditions = _conditions.Value;
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "无法取得动作条件服务，跳过缺失条件键诊断。");
            return;
        }

        foreach (string key in entry.ReferencedKeys)
        {
            bool present;

            try
            {
                present = conditions.TryGetActionCondition(key, out _);
            }
            catch (Exception exception)
            {
                _logger.LogError(exception, "读取条件键 {Key} 失败，跳过缺失条件键诊断。", key);
                continue;
            }

            if (present)
            {
                continue;
            }

            string dedupKey = entry.Descriptor.CommandId + "\u0000" + key;
            if (_reportedMissingKeys.TryAdd(dedupKey, 0))
            {
                _logger.LogWarning(
                    "LYRE-CMD-004 命令 {CommandId} 引用的条件键 {Key} 缺失，按 false 参与求值。",
                    entry.Descriptor.CommandId,
                    key);
            }
        }
    }

    private void DrainerLoop()
    {
        try
        {
            while (true)
            {
                Intent intent;
                string[] conditionKeys;
                bool resync;

                lock (_gate)
                {
                    while (!_stopped && _intents.Count == 0)
                    {
                        Monitor.Wait(_gate);
                    }

                    if (_stopped)
                    {
                        return;
                    }

                    intent = _intents[0];
                    _intents.RemoveAt(0);

                    if (intent.Kind == IntentKind.Condition)
                    {
                        conditionKeys = _pendingConditionKeys.ToArray();
                        _pendingConditionKeys.Clear();
                        resync = _resyncPending;
                        _resyncPending = false;
                        _conditionIntentQueued = false;
                    }
                    else
                    {
                        conditionKeys = [];
                        resync = false;
                    }
                }

                bool completed = intent.Kind == IntentKind.Condition
                    ? ProcessCondition(conditionKeys, resync)
                    : ProcessRegistration(intent);

                if (!completed)
                {
                    return;
                }
            }
        }
        finally
        {
            lock (_gate)
            {
                _drainerHasExited = true;

                if (_stopped && _activeCallbacks == 0)
                {
                    ReleaseResourcesLocked();
                }
            }

            _drainerExited.TrySetResult(true);
        }
    }

    private bool ProcessRegistration(Intent intent)
    {
        CommandRegistryChange change = intent.Kind == IntentKind.Register
            ? new CommandRegistryChange(CommandChangeKind.Registered, intent.CommandId)
            : new CommandRegistryChange(CommandChangeKind.Unregistered, intent.CommandId);

        if (!Dispatch(change))
        {
            return false;
        }

        return SyncAvailability();
    }

    private bool ProcessCondition(string[] keys, bool resync)
    {
        ReevaluateAffected(keys, resync);
        return SyncAvailability();
    }

    private void ReevaluateAffected(string[] keys, bool resync)
    {
        List<Entry> targets;

        lock (_gate)
        {
            if (_stopped)
            {
                return;
            }

            targets = _entries.Values
                .Where(entry => resync
                    || (entry.ReferencedKeys.Count > 0 && keys.Any(entry.ReferencedKeys.Contains)))
                .ToList();
        }

        foreach (Entry entry in targets)
        {
            bool available = Evaluate(entry, null);

            lock (_gate)
            {
                if (_entries.TryGetValue(entry.Descriptor.CommandId, out Entry? current)
                    && ReferenceEquals(current, entry))
                {
                    _availability[entry.Descriptor.CommandId] = new AvailabilityState(entry, available);
                }
            }
        }
    }

    private bool SyncAvailability()
    {
        while (true)
        {
            List<Entry> missing;

            lock (_gate)
            {
                if (_stopped)
                {
                    return false;
                }

                missing = _entries.Values
                    .Where(entry => !_availability.TryGetValue(entry.Descriptor.CommandId, out AvailabilityState state)
                        || !ReferenceEquals(state.Entry, entry))
                    .ToList();
            }

            if (missing.Count == 0)
            {
                break;
            }

            foreach (Entry entry in missing)
            {
                bool available = Evaluate(entry, null);

                lock (_gate)
                {
                    if (_entries.TryGetValue(entry.Descriptor.CommandId, out Entry? current)
                        && ReferenceEquals(current, entry))
                    {
                        _availability[entry.Descriptor.CommandId] = new AvailabilityState(entry, available);
                    }
                }
            }
        }

        bool changed;

        lock (_gate)
        {
            if (_stopped)
            {
                return false;
            }

            foreach (string commandId in _availability.Keys.ToArray())
            {
                if (!_entries.TryGetValue(commandId, out Entry? current)
                    || !ReferenceEquals(_availability[commandId].Entry, current))
                {
                    _availability.Remove(commandId);
                }
            }

            var currentSet = new HashSet<string>(StringComparer.Ordinal);
            foreach (KeyValuePair<string, AvailabilityState> pair in _availability)
            {
                if (pair.Value.Available)
                {
                    currentSet.Add(pair.Key);
                }
            }

            changed = !_lastDispatched.SetEquals(currentSet);
            if (changed)
            {
                _lastDispatched = currentSet;
            }
        }

        return !changed || Dispatch(new CommandRegistryChange(CommandChangeKind.AvailabilityChanged, null));
    }

    private bool Dispatch(CommandRegistryChange change)
    {
        List<IObserver<CommandRegistryChange>> targets;

        lock (_gate)
        {
            if (_stopped)
            {
                return false;
            }

            _activeCallbacks++;
            targets = new List<IObserver<CommandRegistryChange>>(_subscriptions.Count);

            foreach (Subscription subscription in _subscriptions)
            {
                targets.Add(subscription.Observer);
            }
        }

        try
        {
            foreach (IObserver<CommandRegistryChange> target in targets)
            {
                try
                {
                    target.OnNext(change);
                }
                catch (Exception exception)
                {
                    _logger.LogError(exception, "命令观察者抛出异常，已隔离。");
                }
            }
        }
        finally
        {
            lock (_gate)
            {
                _activeCallbacks--;
            }
        }

        return true;
    }

    private IDisposable SubscribeCore(IObserver<CommandRegistryChange> observer)
    {
        lock (_gate)
        {
            if (_stopped)
            {
                return NoopDisposable.Instance;
            }

            var subscription = new Subscription(this, observer);
            _subscriptions.Add(subscription);
            return subscription;
        }
    }

    private void RemoveSubscription(Subscription subscription)
    {
        lock (_gate)
        {
            _subscriptions.Remove(subscription);
        }
    }

    private void ReleaseResourcesLocked()
    {
        if (_resourcesAreReleased)
        {
            return;
        }

        _resourcesAreReleased = true;
        _subscriptions.Clear();
        _resourcesReleased.TrySetResult(true);
    }

    private void ReleaseHandle(Entry entry)
    {
        lock (_gate)
        {
            if (_stopped)
            {
                return;
            }

            if (_entries.TryGetValue(entry.Descriptor.CommandId, out Entry? current)
                && ReferenceEquals(current, entry))
            {
                _entries.Remove(entry.Descriptor.CommandId);
                _intents.Add(new Intent(IntentKind.Unregister, entry.Descriptor.CommandId));
                Monitor.PulseAll(_gate);
            }
        }
    }

    private async Task<CommandResult> ExecuteCoreAsync(
        Entry entry,
        object? parameter,
        CancellationToken cancellationToken)
    {
        try
        {
            Task<CommandResult> execution = entry.Descriptor.ExecuteAsync(parameter, cancellationToken);
            return await execution.ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            _logger.LogError(
                exception,
                "命令 {CommandId} 执行体抛出异常，已包装为失败结果。",
                entry.Descriptor.CommandId);
            return CommandResult.Failed("命令执行失败。");
        }
    }

    private enum IntentKind
    {
        Register,
        Unregister,
        Condition,
    }

    private readonly record struct Intent(IntentKind Kind, string? CommandId);

    private readonly record struct AvailabilityState(Entry Entry, bool Available);

    private sealed class Entry(
        CommandDescriptor descriptor,
        IActionConditionExpression? expression,
        HashSet<string> referencedKeys)
    {
        public CommandDescriptor Descriptor { get; } = descriptor;

        public IActionConditionExpression? Expression { get; } = expression;

        public HashSet<string> ReferencedKeys { get; } = referencedKeys;
    }

    private sealed class RegistrationHandle(DefaultCommandRegistry owner, Entry entry) : IDisposable
    {
        public void Dispose() => owner.ReleaseHandle(entry);
    }

    private sealed class Subscription(DefaultCommandRegistry owner, IObserver<CommandRegistryChange> observer)
        : IDisposable
    {
        public IObserver<CommandRegistryChange> Observer { get; } = observer;

        public void Dispose() => owner.RemoveSubscription(this);
    }

    private sealed class CommandObservable(DefaultCommandRegistry owner) : IObservable<CommandRegistryChange>
    {
        public IDisposable Subscribe(IObserver<CommandRegistryChange> observer)
        {
            ArgumentNullException.ThrowIfNull(observer);
            return owner.SubscribeCore(observer);
        }
    }

    private sealed class NoopDisposable : IDisposable
    {
        public static NoopDisposable Instance { get; } = new();

        public void Dispose()
        {
        }
    }
}
