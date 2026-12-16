namespace ImageLyre.Module.Shell.Internal;

/// <summary>合并菜单刷新请求并把重建延后到打开中的顶层菜单关闭之后。</summary>
internal sealed class ShellMenuRefreshScheduler
{
    private readonly Lock _gate = new();
    private readonly Action _refresh;
    private readonly Action<Action> _post;
    private readonly Func<bool> _isMenuOpen;
    private bool _pending;
    private bool _postScheduled;
    private bool _stopped;

    /// <summary>创建刷新调度器。</summary>
    /// <param name="refresh">在 UI 线程执行的菜单刷新动作。</param>
    /// <param name="post">把动作投递到 UI 线程的委托。</param>
    /// <param name="isMenuOpen">在 UI 线程判断是否有顶层菜单处于打开状态。</param>
    public ShellMenuRefreshScheduler(Action refresh, Action<Action> post, Func<bool> isMenuOpen)
    {
        ArgumentNullException.ThrowIfNull(refresh);
        ArgumentNullException.ThrowIfNull(post);
        ArgumentNullException.ThrowIfNull(isMenuOpen);

        _refresh = refresh;
        _post = post;
        _isMenuOpen = isMenuOpen;
    }

    /// <summary>是否存在尚未完成的刷新请求。</summary>
    public bool HasPending
    {
        get
        {
            lock (_gate)
            {
                return _pending;
            }
        }
    }

    /// <summary>请求一次菜单刷新；连续请求合并为一次 UI 投递。</summary>
    public void Request()
    {
        bool schedule = false;

        lock (_gate)
        {
            if (_stopped)
                return;

            _pending = true;
            if (!_postScheduled)
            {
                _postScheduled = true;
                schedule = true;
            }
        }

        if (schedule)
            _post(Process);
    }

    /// <summary>在菜单关闭后恢复此前被延后的刷新请求。</summary>
    public void ResumeIfPending()
    {
        bool schedule = false;

        lock (_gate)
        {
            if (_stopped || !_pending || _postScheduled)
                return;

            _postScheduled = true;
            schedule = true;
        }

        if (schedule)
            _post(Process);
    }

    /// <summary>处理一次已投递的刷新请求。</summary>
    public void Process()
    {
        lock (_gate)
        {
            _postScheduled = false;
            if (_stopped || !_pending)
                return;
        }

        if (_isMenuOpen())
            return;

        lock (_gate)
        {
            if (_stopped || !_pending)
                return;

            _pending = false;
        }

        _refresh();
    }

    /// <summary>停止调度器并丢弃尚未处理的刷新请求。</summary>
    public void Stop()
    {
        lock (_gate)
        {
            _stopped = true;
            _pending = false;
            _postScheduled = false;
        }
    }
}
