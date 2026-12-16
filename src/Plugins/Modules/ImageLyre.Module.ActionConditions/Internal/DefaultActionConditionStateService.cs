using Cangming.Logs;
using ImageLyre.Contracts.ActionConditions;
using Microsoft.Extensions.Logging;

namespace ImageLyre.Module.ActionConditions.Internal;

/// <summary>动作条件服务的默认实现：保存布尔状态、维护有界待派发队列并由单一 drainer 分发变更。</summary>
/// <remarks>
/// <para>
/// 状态字典、待派发表、已分发快照与停止标记都由同一把门锁保护；写操作只在锁内更新状态、版本与队列，
/// 观察者调用与日志写入都在锁外完成。drainer 每次取批时在锁内计算相对已分发快照的差量并更新快照，
/// 因此同一批事件按最后一次写入的版本顺序发出，分发期间的新写入留到下一批比较。
/// </para>
/// <para>
/// 队列溢出时丢弃待派发表并保存当前快照作为 <c>Resync</c> 的基线，之后的写入继续按版本入队；
/// 连续溢出推进同一份 <c>Resync</c> 基线与目标版本，已开始分发的 <c>Resync</c> 不阻止新溢出排队为下一次 <c>Resync</c>。
/// 停止时在同一把锁内置 <c>stopped</c> 并丢弃未派发队列，等 drainer 与当前回调结束后释放订阅表资源；
/// 截止时间先到时记录 <c>LYRE-STOP-001</c> 并把释放推迟到回调归零。
/// </para>
/// </remarks>
internal sealed class DefaultActionConditionStateService : IActionConditionStateService, IDisposable
{
    /// <summary>默认待派发键上限：1024 个 key。</summary>
    internal const int DefaultQueueCapacity = 1024;

    private readonly object _gate = new();
    private readonly Dictionary<string, bool> _values = new(StringComparer.Ordinal);
    private readonly Dictionary<string, bool> _lastDispatched = new(StringComparer.Ordinal);
    private readonly Dictionary<string, PendingWrite> _pending = new(StringComparer.Ordinal);
    private readonly List<Subscription> _subscriptions = [];
    private readonly TaskCompletionSource<bool> _drainerExited = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource<bool> _resourcesReleased = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly ILogger _logger;
    private readonly int _queueCapacity;
    private readonly Thread _drainer;
    private readonly ActionConditionObservable _observable;
    private long _version;
    private bool _resyncPending;
    private Dictionary<string, bool>? _resyncSnapshot;
    private bool _stopped;
    private bool _drainerHasExited;
    private bool _resourcesAreReleased;
    private int _activeCallbacks;

    /// <summary>创建一个使用指定队列容量与日志记录器的动作条件服务并启动 drainer。</summary>
    /// <param name="queueCapacity">待派发键上限，必须大于零。</param>
    /// <param name="logger">日志记录器；为 <see langword="null"/> 时使用 <see cref="LogHub"/> 的门面。</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="queueCapacity"/> 不大于零。</exception>
    internal DefaultActionConditionStateService(
        int queueCapacity = DefaultQueueCapacity,
        ILogger? logger = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(queueCapacity);
        _queueCapacity = queueCapacity;
        _logger = logger ?? LogHub.For(typeof(DefaultActionConditionStateService));
        _observable = new ActionConditionObservable(this);
        _drainer = new Thread(DrainerLoop)
        {
            IsBackground = true,
            Name = "ImageLyre.ActionConditions",
        };
        _drainer.Start();
    }

    /// <summary>资源完成释放时完成的任务；供模块与测试确认延迟释放的终点。</summary>
    internal Task WhenResourcesReleased => _resourcesReleased.Task;

    /// <inheritdoc />
    public void SetActionCondition(string key, bool value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        bool overflowed = false;
        long overflowVersion = 0;

        lock (_gate)
        {
            if (_stopped)
            {
                return;
            }

            if (_values.TryGetValue(key, out bool existing))
            {
                if (existing == value)
                {
                    return;
                }

                _values[key] = value;
            }
            else
            {
                _values[key] = value;
            }

            overflowed = EnqueueLocked(key, ActionConditionChangeKind.Set, out overflowVersion);
        }

        if (overflowed)
        {
            LogOverflow(overflowVersion);
        }
    }

    /// <inheritdoc />
    public bool GetActionCondition(string key)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);

        lock (_gate)
        {
            return _values.TryGetValue(key, out bool value) && value;
        }
    }

    /// <inheritdoc />
    public bool TryGetActionCondition(string key, out bool value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);

        lock (_gate)
        {
            if (_values.TryGetValue(key, out value))
            {
                return true;
            }

            value = false;
            return false;
        }
    }

    /// <inheritdoc />
    public void RemoveActionCondition(string key)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        bool overflowed = false;
        long overflowVersion = 0;

        lock (_gate)
        {
            if (_stopped || !_values.Remove(key))
            {
                return;
            }

            overflowed = EnqueueLocked(key, ActionConditionChangeKind.Removed, out overflowVersion);
        }

        if (overflowed)
        {
            LogOverflow(overflowVersion);
        }
    }

    /// <inheritdoc />
    public IObservable<ActionConditionChanged> ActionConditionChanged => _observable;

    /// <inheritdoc />
    public bool TryCompileCondition(
        string expression,
        out IActionConditionExpression? compiled,
        out string? error)
    {
        lock (_gate)
        {
            if (_stopped)
            {
                compiled = null;
                error = "service stopped";
                return false;
            }
        }

        if (!ConditionExpressionParser.TryParse(expression, out ParsedCondition? parsed, out string? parseError))
        {
            LogCompileError(parseError!, expression);
            compiled = null;
            error = parseError;
            return false;
        }

        compiled = new CompiledConditionExpression(this, parsed!);
        error = null;
        return true;
    }

    /// <inheritdoc />
    public bool EvaluateCondition(string expression)
    {
        lock (_gate)
        {
            if (_stopped)
            {
                return false;
            }
        }

        if (!ConditionExpressionParser.TryParse(expression, out ParsedCondition? parsed, out string? parseError))
        {
            LogCompileError(parseError!, expression);
            return false;
        }

        return new CompiledConditionExpression(this, parsed!).Evaluate();
    }

    /// <inheritdoc />
    public void Dispose()
    {
        lock (_gate)
        {
            _stopped = true;
            _pending.Clear();
            _resyncPending = false;
            _resyncSnapshot = null;
            Monitor.PulseAll(_gate);

            if (_drainerHasExited && _activeCallbacks == 0)
            {
                ReleaseResourcesLocked();
            }
        }
    }

    /// <summary>停止服务并在给定截止时间内等待 drainer 与当前回调结束。</summary>
    /// <param name="deadlineToken">共享的停止截止令牌；令牌取消视为等待超时。</param>
    /// <returns>截止时间内完成等待时为 <see langword="true"/>；超时或令牌已取消时为 <see langword="false"/>。</returns>
    /// <remarks>
    /// 本方法先在同一把锁内置 <c>stopped</c> 并丢弃未派发队列，再等待 drainer 退出；超时只记录
    /// <c>LYRE-STOP-001</c> 并返回，资源仍由 drainer 在回调全部结束后释放。重复调用安全且幂等。
    /// </remarks>
    internal async Task<bool> StopAsync(CancellationToken deadlineToken)
    {
        Task drainerExit;

        lock (_gate)
        {
            _stopped = true;
            _pending.Clear();
            _resyncPending = false;
            _resyncSnapshot = null;
            Monitor.PulseAll(_gate);
            drainerExit = _drainerExited.Task;
        }

        if (drainerExit.IsCompleted)
        {
            return true;
        }

        try
        {
            await drainerExit.WaitAsync(deadlineToken).ConfigureAwait(false);
            return true;
        }
        catch (OperationCanceledException) when (deadlineToken.IsCancellationRequested)
        {
            _logger.LogError(
                "LYRE-STOP-001 动作条件服务停止等待超时，资源将在正在执行的回调结束后延迟释放。");
            return false;
        }
    }

    /// <summary>在锁内读取一组引用键的快照值；缺失键按 false。</summary>
    /// <param name="keys">要读取的引用键数组。</param>
    /// <returns>与 <paramref name="keys"/> 下标对应的布尔快照。</returns>
    internal bool[] SnapshotValues(string[] keys)
    {
        var values = new bool[keys.Length];

        lock (_gate)
        {
            for (int i = 0; i < keys.Length; i++)
            {
                values[i] = _values.TryGetValue(keys[i], out bool value) && value;
            }
        }

        return values;
    }

    private bool EnqueueLocked(string key, ActionConditionChangeKind kind, out long version)
    {
        _version++;
        version = _version;

        if (_pending.ContainsKey(key))
        {
            _pending[key] = new PendingWrite(key, kind, version);
            Monitor.PulseAll(_gate);
            return false;
        }

        if (_pending.Count >= _queueCapacity)
        {
            _pending.Clear();
            _resyncPending = true;
            _resyncSnapshot = new Dictionary<string, bool>(_values, StringComparer.Ordinal);
            Monitor.PulseAll(_gate);
            return true;
        }

        _pending.Add(key, new PendingWrite(key, kind, version));
        Monitor.PulseAll(_gate);
        return false;
    }

    private IDisposable SubscribeCore(IObserver<ActionConditionChanged> observer)
    {
        lock (_gate)
        {
            if (_stopped)
            {
                return EmptyDisposable.Instance;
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

    private void DrainerLoop()
    {
        try
        {
            while (true)
            {
                List<ActionConditionChanged> batch;

                lock (_gate)
                {
                    while (!_stopped && !_resyncPending && _pending.Count == 0)
                    {
                        Monitor.Wait(_gate);
                    }

                    if (_stopped)
                    {
                        return;
                    }

                    batch = BuildBatchLocked();
                }

                foreach (ActionConditionChanged change in batch)
                {
                    if (!Dispatch(change))
                    {
                        return;
                    }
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

    private List<ActionConditionChanged> BuildBatchLocked()
    {
        if (_resyncPending)
        {
            Dictionary<string, bool> snapshot =
                _resyncSnapshot ?? new Dictionary<string, bool>(StringComparer.Ordinal);
            _resyncSnapshot = null;
            _resyncPending = false;
            _lastDispatched.Clear();

            foreach (KeyValuePair<string, bool> pair in snapshot)
            {
                _lastDispatched[pair.Key] = pair.Value;
            }

            return
            [
                new ActionConditionChanged(string.Empty, false, ActionConditionChangeKind.Resync),
            ];
        }

        PendingWrite[] entries = _pending.Values.OrderBy(entry => entry.Version).ToArray();
        _pending.Clear();
        var events = new List<ActionConditionChanged>(entries.Length);

        foreach (PendingWrite entry in entries)
        {
            bool present = _values.TryGetValue(entry.Key, out bool value);
            bool lastPresent = _lastDispatched.TryGetValue(entry.Key, out bool lastValue);

            if (present == lastPresent && (!present || value == lastValue))
            {
                continue;
            }

            bool eventValue = entry.Kind == ActionConditionChangeKind.Set && value;
            events.Add(new ActionConditionChanged(entry.Key, eventValue, entry.Kind));

            if (present)
            {
                _lastDispatched[entry.Key] = value;
            }
            else
            {
                _lastDispatched.Remove(entry.Key);
            }
        }

        return events;
    }

    private bool Dispatch(ActionConditionChanged change)
    {
        List<IObserver<ActionConditionChanged>> targets;

        lock (_gate)
        {
            if (_stopped)
            {
                return false;
            }

            _activeCallbacks++;
            targets = new List<IObserver<ActionConditionChanged>>(_subscriptions.Count);

            foreach (Subscription subscription in _subscriptions)
            {
                targets.Add(subscription.Observer);
            }
        }

        try
        {
            foreach (IObserver<ActionConditionChanged> target in targets)
            {
                try
                {
                    target.OnNext(change);
                }
                catch (Exception exception)
                {
                    _logger.LogError(exception, "动作条件观察者抛出异常，已隔离。");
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

    private void LogOverflow(long version)
    {
        _logger.LogWarning(
            "LYRE-COND-002 条件队列溢出（容量 {Capacity}，版本 {Version}），待派发键已合并为 Resync。",
            _queueCapacity,
            version);
    }

    private void LogCompileError(string error, string? expression)
    {
        _logger.LogWarning(
            "LYRE-COND-001 条件表达式编译失败：{Error} 表达式：{Expression}",
            error,
            expression ?? "<null>");
    }

    private readonly record struct PendingWrite(string Key, ActionConditionChangeKind Kind, long Version);

    private sealed class Subscription(DefaultActionConditionStateService owner, IObserver<ActionConditionChanged> observer)
        : IDisposable
    {
        public IObserver<ActionConditionChanged> Observer { get; } = observer;

        public void Dispose() => owner.RemoveSubscription(this);
    }

    private sealed class EmptyDisposable : IDisposable
    {
        public static EmptyDisposable Instance { get; } = new();

        public void Dispose()
        {
        }
    }

    private sealed class ActionConditionObservable(DefaultActionConditionStateService owner)
        : IObservable<ActionConditionChanged>
    {
        public IDisposable Subscribe(IObserver<ActionConditionChanged> observer)
        {
            ArgumentNullException.ThrowIfNull(observer);
            return owner.SubscribeCore(observer);
        }
    }
}
