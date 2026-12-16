using System.Threading.Channels;
using ImageLyre.Contracts.ActionConditions;
using ImageLyre.Module.ActionConditions.Internal;
using Microsoft.Extensions.Logging;

namespace ImageLyre.Module.ActionConditions.Tests;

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

/// <summary>收集条件事件并按到达顺序等待下一次事件。</summary>
internal sealed class EventRecorder : IObserver<ActionConditionChanged>
{
    private static readonly TimeSpan s_timeout = TimeSpan.FromSeconds(10);
    private readonly object _gate = new();
    private readonly List<ActionConditionChanged> _received = [];
    private readonly Channel<ActionConditionChanged> _channel = Channel.CreateUnbounded<ActionConditionChanged>();
    private int _errors;

    /// <summary>流调用 <see cref="OnError"/> 的次数。</summary>
    public int ErrorCount => Volatile.Read(ref _errors);

    /// <summary>截至读取时收到的事件快照。</summary>
    public IReadOnlyList<ActionConditionChanged> Received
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
    public void OnNext(ActionConditionChanged value)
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
    public async Task<ActionConditionChanged> NextAsync()
        => await _channel.Reader.ReadAsync().AsTask().WaitAsync(s_timeout);

    /// <summary>按到达顺序等待指定条数的事件。</summary>
    public async Task<IReadOnlyList<ActionConditionChanged>> NextEventsAsync(int count)
    {
        var events = new List<ActionConditionChanged>(count);
        for (int i = 0; i < count; i++)
        {
            events.Add(await NextAsync());
        }

        return events;
    }
}

/// <summary>把事件处理委托给测试回调的观察者。</summary>
internal sealed class DelegateObserver(Action<ActionConditionChanged> onNext) : IObserver<ActionConditionChanged>
{
    private int _calls;
    private int _errors;

    /// <summary><see cref="OnNext"/> 被调用的次数。</summary>
    public int CallCount => Volatile.Read(ref _calls);

    /// <summary>流调用 <see cref="OnError"/> 的次数。</summary>
    public int ErrorCount => Volatile.Read(ref _errors);

    /// <inheritdoc />
    public void OnNext(ActionConditionChanged value)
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

/// <summary>测试服务的构造入口：隔离日志并可选覆盖队列容量。</summary>
internal static class TestService
{
    /// <summary>创建一个记录型日志与指定队列容量的服务。</summary>
    public static DefaultActionConditionStateService Create(out RecordingLogger logger, int queueCapacity)
    {
        logger = new RecordingLogger();
        return new DefaultActionConditionStateService(queueCapacity, logger);
    }

    /// <summary>创建一个使用默认队列容量的服务。</summary>
    public static DefaultActionConditionStateService Create(out RecordingLogger logger)
    {
        logger = new RecordingLogger();
        return new DefaultActionConditionStateService(logger: logger);
    }
}
