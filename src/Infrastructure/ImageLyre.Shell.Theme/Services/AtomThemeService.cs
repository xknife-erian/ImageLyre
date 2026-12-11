using System.Diagnostics;
using ImageLyre.Shell.Contracts.Theming;
using ImageLyre.Shell.Theme.Preferences;

namespace ImageLyre.Shell.Theme.Services;

/// <summary>主题服务：串行提交意图、最后一次意图获胜，并在提交后持久化主题偏好。</summary>
/// <remarks>
/// <para>
/// 服务本身不引用 AtomUI 或 Avalonia：真实主题应用经 <see cref="IThemeApplyPort"/> 注入，T05b 提供适配器；
/// 测试用 Fake 端口验证并发与失败语义。偏好只写主题专用的 <see cref="IThemePreferenceStore"/>。
/// </para>
/// <para>
/// 同一时刻只允许一个端口调用。后到意图替换挂起意图；被替换的调用方得到最新意图的结果，而不是自己旧意图的结果。
/// 取消只影响尚未开始的意图；已交给端口的提交不因取消回滚。端口返回 <c>NoOp</c> 但意图与 <see cref="Current"/>
/// 不同时，视觉虽未变仍要更新选择、持久化并触发事件，返回结果仍是 <c>NoOp</c>；意图也相同才是真 NoOp。
/// </para>
/// </remarks>
public sealed class AtomThemeService : IThemeService
{
    private readonly object _sync = new();
    private readonly IThemePreferenceStore _store;
    private readonly IThemeApplyPort _port;
    private readonly IReadOnlyList<ThemeOption> _themes;
    private readonly Action<Action> _dispatch;
    private readonly List<Waiter> _waiters = [];

    private Waiter? _pending;
    private bool _workerActive;
    private ThemeChoice _current;

    /// <summary>创建主题服务。</summary>
    /// <param name="store">主题专用偏好存储；失败不应抛出。</param>
    /// <param name="port">真实主题应用端口；T05b 的适配器实现。</param>
    /// <param name="themes">主题目录的只读快照，用于校验目标 Id。</param>
    /// <param name="initial">初始选择，由 T05b 从偏好存储读出后传入。</param>
    /// <param name="dispatch">事件派发器；默认同步执行，T05b 传 <c>Dispatcher.UIThread.Post</c>。</param>
    /// <exception cref="ArgumentNullException">任一必需引用参数为 <see langword="null"/>。</exception>
    public AtomThemeService(
        IThemePreferenceStore store,
        IThemeApplyPort port,
        IReadOnlyList<ThemeOption> themes,
        ThemeChoice initial,
        Action<Action>? dispatch = null)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(port);
        ArgumentNullException.ThrowIfNull(themes);

        _store = store;
        _port = port;
        _themes = Array.AsReadOnly([.. themes]);
        _dispatch = dispatch ?? (action => action());
        _current = Normalize(initial);
    }

    /// <inheritdoc />
    public ThemeChoice Current
    {
        get
        {
            lock (_sync)
                return _current;
        }
    }

    /// <inheritdoc />
    public IReadOnlyList<ThemeOption> Themes => _themes;

    /// <inheritdoc />
    public bool IsApplying
    {
        get
        {
            lock (_sync)
                return _workerActive;
        }
    }

    /// <inheritdoc />
    public event EventHandler<ThemeChoice>? Changed;

    /// <inheritdoc />
    public Task<ThemeChangeOutcome> ApplyAsync(ThemeChoice choice, CancellationToken cancellationToken)
    {
        ThemeChoice normalized = Normalize(choice);
        if (normalized.ThemeId is not null && !HasTheme(normalized.ThemeId))
            return Task.FromResult(ThemeChangeOutcome.Failed);

        if (cancellationToken.IsCancellationRequested)
            return Task.FromCanceled<ThemeChangeOutcome>(cancellationToken);

        var waiter = new Waiter(normalized, cancellationToken);
        lock (_sync)
        {
            if (!_workerActive && IsSame(normalized, _current))
                return Task.FromResult(ThemeChangeOutcome.NoOp);

            _waiters.Add(waiter);
            _pending = waiter;
            if (cancellationToken.CanBeCanceled)
                waiter.Registration = cancellationToken.Register(() => CancelWaiter(waiter));

            if (!_workerActive)
            {
                _workerActive = true;
                _ = ProcessAsync();
            }
        }

        return waiter.Completion.Task;
    }

    private bool HasTheme(string themeId) =>
        _themes.Any(theme => string.Equals(theme.Id, themeId, StringComparison.Ordinal));

    private void CancelWaiter(Waiter waiter)
    {
        lock (_sync)
        {
            if (waiter.Started || waiter.Completion.Task.IsCompleted)
                return;

            waiter.Completion.TrySetCanceled(waiter.Token);
            if (ReferenceEquals(_pending, waiter))
                _pending = null;
        }
    }

    /// <summary>单工作线程：一次只调一个端口；有更新的挂起意图时丢弃旧结果并继续处理最新意图。</summary>
    private async Task ProcessAsync()
    {
        try
        {
            while (true)
            {
                Waiter next;
                Waiter[] noOpBatch = [];
                lock (_sync)
                {
                    if (_pending is null)
                    {
                        _workerActive = false;
                        return;
                    }

                    next = _pending;
                    _pending = null;
                    if (IsSame(next.Choice, _current))
                    {
                        noOpBatch = [.. _waiters];
                        _waiters.Clear();
                        _workerActive = false;
                    }
                    else
                    {
                        next.Started = true;
                    }
                }

                if (noOpBatch.Length > 0)
                {
                    Complete(noOpBatch, ThemeChangeOutcome.NoOp);
                    return;
                }

                ThemeChangeOutcome outcome;
                try
                {
                    outcome = await _port.ApplyAsync(next.Choice, CancellationToken.None).ConfigureAwait(false);
                }
                catch (Exception ex)
                {
                    Trace.TraceWarning("主题应用端口失败：{0}：{1}", ex.GetType().Name, ex.Message);
                    outcome = ThemeChangeOutcome.Failed;
                }

                Waiter[] batch;
                bool persist;
                lock (_sync)
                {
                    if (_pending is not null)
                        continue;

                    // 视觉未变但意图变化（例如亮色下切「跟随系统」）也要落偏好与事件；
                    // 只有端口 NoOp 且意图与 Current 相同才是真 NoOp。
                    bool committed = outcome == ThemeChangeOutcome.Committed;
                    bool noOpIntentChanged = outcome == ThemeChangeOutcome.NoOp
                        && !IsSame(next.Choice, _current);
                    persist = committed || noOpIntentChanged;
                    if (persist)
                        _current = next.Choice;

                    batch = [.. _waiters];
                    _waiters.Clear();
                }

                if (persist)
                {
                    Persist(next.Choice);
                    DispatchChanged(next.Choice);
                }

                Complete(batch, outcome);

                lock (_sync)
                {
                    if (_pending is null)
                    {
                        _workerActive = false;
                        return;
                    }
                }
            }
        }
        catch (Exception ex)
        {
            Trace.TraceError("主题服务工作循环异常：{0}：{1}", ex.GetType().Name, ex.Message);
            Waiter[] batch;
            lock (_sync)
            {
                _workerActive = false;
                _pending = null;
                batch = [.. _waiters];
                _waiters.Clear();
            }

            Complete(batch, ThemeChangeOutcome.Failed);
        }
    }

    private void Persist(ThemeChoice choice)
    {
        try
        {
            string themeId = choice.ThemeId ?? _current.ThemeId ?? LyreThemeCatalog.ThemeId;
            if (!_store.Save(new ThemePreferenceState(themeId, choice.Preference)))
                Trace.TraceWarning("主题偏好写入失败，视觉切换保持提交状态。");
        }
        catch (Exception ex)
        {
            Trace.TraceWarning("主题偏好写入异常，视觉切换保持提交状态：{0}：{1}", ex.GetType().Name, ex.Message);
        }
    }

    private void DispatchChanged(ThemeChoice choice)
    {
        try
        {
            _dispatch(() => RaiseChanged(choice));
        }
        catch (Exception ex)
        {
            Trace.TraceWarning("主题 Changed 派发失败：{0}：{1}", ex.GetType().Name, ex.Message);
        }
    }

    private void RaiseChanged(ThemeChoice choice)
    {
        EventHandler<ThemeChoice>? handlers = Changed;
        if (handlers is null)
            return;

        foreach (Delegate handler in handlers.GetInvocationList())
        {
            try
            {
                ((EventHandler<ThemeChoice>)handler)(this, choice);
            }
            catch (Exception ex)
            {
                Trace.TraceWarning("主题 Changed 订阅者异常：{0}：{1}", ex.GetType().Name, ex.Message);
            }
        }
    }

    private static void Complete(IEnumerable<Waiter> batch, ThemeChangeOutcome outcome)
    {
        foreach (Waiter waiter in batch)
        {
            waiter.Registration.Dispose();
            waiter.Completion.TrySetResult(outcome);
        }
    }

    private static ThemeChoice Normalize(ThemeChoice choice) =>
        new(string.IsNullOrWhiteSpace(choice.ThemeId) ? null : choice.ThemeId, choice.Preference);

    private static bool IsSame(ThemeChoice left, ThemeChoice right) =>
        string.Equals(Normalize(left).ThemeId, Normalize(right).ThemeId, StringComparison.Ordinal)
        && left.Preference == right.Preference;

    /// <summary>一个调用意图；完成源与取消注册在等待者完成时释放。</summary>
    private sealed class Waiter(ThemeChoice choice, CancellationToken token)
    {
        public ThemeChoice Choice { get; } = choice;

        public CancellationToken Token { get; } = token;

        public TaskCompletionSource<ThemeChangeOutcome> Completion { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        public CancellationTokenRegistration Registration { get; set; }

        public bool Started { get; set; }
    }
}
