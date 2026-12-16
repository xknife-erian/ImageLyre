using ImageLyre.Contracts.ActionConditions;

namespace ImageLyre.Module.Commands.Internal;

/// <summary>动作条件流订阅的原子门：停止与已进入处理器之间用同一锁互斥，归零后释放处理器引用。</summary>
internal sealed class ConditionSubscription : IObserver<ActionConditionChanged>, IDisposable
{
    private readonly object _gate = new();
    private readonly TaskCompletionSource<bool> _idle = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private Action<ActionConditionChanged>? _handler;
    private IDisposable? _underlying;
    private bool _stopped;
    private int _inFlight;

    /// <summary>订阅一个动作条件流。</summary>
    /// <param name="stream">动作条件变更流。</param>
    /// <param name="handler">每条变更的处理器；停止且 in-flight 归零后释放。</param>
    internal ConditionSubscription(
        IObservable<ActionConditionChanged> stream,
        Action<ActionConditionChanged> handler)
    {
        ArgumentNullException.ThrowIfNull(stream);
        ArgumentNullException.ThrowIfNull(handler);
        _handler = handler;
        IDisposable underlying = stream.Subscribe(this);
        bool shouldDispose;

        lock (_gate)
        {
            shouldDispose = _stopped;
            if (!shouldDispose)
            {
                _underlying = underlying;
            }
        }

        if (shouldDispose)
        {
            underlying.Dispose();
        }
    }

    /// <summary>停止且已进入处理器全部返回后完成的任务。</summary>
    internal Task WhenIdle => _idle.Task;

    /// <summary>停止接收新处理器、退订底层流并释放处理器引用；幂等。</summary>
    internal void Stop()
    {
        IDisposable? underlying;

        lock (_gate)
        {
            if (_stopped)
            {
                return;
            }

            _stopped = true;
            underlying = _underlying;
            _underlying = null;

            if (_inFlight == 0)
            {
                ReleaseHandlerLocked();
            }
        }

        underlying?.Dispose();
    }

    /// <inheritdoc />
    public void OnNext(ActionConditionChanged value)
    {
        Action<ActionConditionChanged>? handler;

        lock (_gate)
        {
            if (_stopped)
            {
                return;
            }

            _inFlight++;
            handler = _handler;
        }

        try
        {
            handler?.Invoke(value);
        }
        finally
        {
            lock (_gate)
            {
                _inFlight--;

                if (_stopped && _inFlight == 0)
                {
                    ReleaseHandlerLocked();
                }
            }
        }
    }

    /// <inheritdoc />
    public void OnError(Exception error)
    {
    }

    /// <inheritdoc />
    public void OnCompleted()
    {
    }

    /// <inheritdoc />
    public void Dispose() => Stop();

    private void ReleaseHandlerLocked()
    {
        _handler = null;
        _idle.TrySetResult(true);
    }
}
