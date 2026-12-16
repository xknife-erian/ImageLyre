using System.Threading.Channels;
using System.Collections.Immutable;
using Cangming.PicoPlugins;
using Cangming.PicoPlugins.Core;
using Cangming.PicoPlugins.Core.Modules;
using ImageLyre.Contracts.ActionConditions;
using ImageLyre.Contracts.Commands;
using ImageLyre.Module.ActionConditions;
using ImageLyre.Module.Commands.Internal;
using Microsoft.Extensions.Logging;

namespace ImageLyre.Module.Commands.Tests;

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

/// <summary>收集命令注册表事件并按到达顺序等待下一次事件。</summary>
internal sealed class CommandEventRecorder : IObserver<CommandRegistryChange>
{
    private static readonly TimeSpan s_timeout = TimeSpan.FromSeconds(10);
    private readonly object _gate = new();
    private readonly List<CommandRegistryChange> _received = [];
    private readonly Channel<CommandRegistryChange> _channel = Channel.CreateUnbounded<CommandRegistryChange>();
    private int _errors;

    /// <summary>流调用 <see cref="OnError"/> 的次数。</summary>
    public int ErrorCount => Volatile.Read(ref _errors);

    /// <summary>截至读取时收到的事件快照。</summary>
    public IReadOnlyList<CommandRegistryChange> Received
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
    public void OnNext(CommandRegistryChange value)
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
    public async Task<CommandRegistryChange> NextAsync()
        => await _channel.Reader.ReadAsync().AsTask().WaitAsync(s_timeout);

    /// <summary>按到达顺序等待指定条数的事件。</summary>
    public async Task<IReadOnlyList<CommandRegistryChange>> NextEventsAsync(int count)
    {
        var events = new List<CommandRegistryChange>(count);
        for (int i = 0; i < count; i++)
        {
            events.Add(await NextAsync());
        }

        return events;
    }
}

/// <summary>把事件处理委托给测试回调的观察者。</summary>
internal sealed class CommandDelegateObserver(Action<CommandRegistryChange> onNext) : IObserver<CommandRegistryChange>
{
    private int _calls;
    private int _errors;

    /// <summary><see cref="OnNext"/> 被调用的次数。</summary>
    public int CallCount => Volatile.Read(ref _calls);

    /// <summary>流调用 <see cref="OnError"/> 的次数。</summary>
    public int ErrorCount => Volatile.Read(ref _errors);

    /// <inheritdoc />
    public void OnNext(CommandRegistryChange value)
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

/// <summary>命令描述符的测试工厂；默认值构成一条合法可用的 User 面命令。</summary>
internal static class TestCommands
{
    /// <summary>构造一条测试命令描述符。</summary>
    public static CommandDescriptor Create(
        string commandId = "lyre.test.alpha",
        string displayName = "测试命令",
        string? titleKey = "lyre.test.title",
        CommandSurface surfaces = CommandSurface.User,
        string? category = null,
        string? categoryKey = null,
        string? description = null,
        string? descriptionKey = null,
        string? when = null,
        Func<object?, CancellationToken, Task<CommandResult>>? executeAsync = null,
        Func<object?, bool>? canExecute = null)
        => new()
        {
            CommandId = commandId,
            DisplayName = displayName,
            TitleKey = titleKey,
            Surfaces = surfaces,
            Category = category,
            CategoryKey = categoryKey,
            Description = description,
            DescriptionKey = descriptionKey,
            When = when,
            ExecuteAsync = executeAsync ?? ((_, _) => Task.FromResult(CommandResult.Success())),
            CanExecutePredicate = canExecute,
        };
}

/// <summary>注册表测试夹具：真实动作条件服务、记录型日志与默认注册表。</summary>
internal sealed class RegistryHarness : IDisposable
{
    /// <summary>创建夹具并实例化真实动作条件服务与注册表。</summary>
    public RegistryHarness()
    {
        ConditionsModule = new ActionConditionsModule();
        Conditions = ConditionsModule.Build().Value;
        Logger = new RecordingLogger();
        Registry = new DefaultCommandRegistry(Conditions, Logger);
    }

    /// <summary>真实动作条件服务所在模块。</summary>
    public ActionConditionsModule ConditionsModule { get; }

    /// <summary>真实动作条件服务。</summary>
    public IActionConditionStateService Conditions { get; }

    /// <summary>记录注册表日志的日志器。</summary>
    public RecordingLogger Logger { get; }

    /// <summary>被测注册表。</summary>
    public DefaultCommandRegistry Registry { get; }

    /// <inheritdoc />
    public void Dispose()
    {
        Registry.Dispose();
        ConditionsModule.Dispose();
    }
}

/// <summary>可确定性触发与记录订阅释放的动作条件流测试替身。</summary>
internal sealed class ManualConditionStream : IObservable<ActionConditionChanged>
{
    private readonly object _gate = new();
    private readonly List<IObserver<ActionConditionChanged>> _observers = [];
    private int _disposeCount;

    /// <summary>当前有效订阅数。</summary>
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

    /// <summary>底层订阅被释放的累计次数。</summary>
    public int DisposeCount => Volatile.Read(ref _disposeCount);

    /// <inheritdoc />
    public IDisposable Subscribe(IObserver<ActionConditionChanged> observer)
    {
        ArgumentNullException.ThrowIfNull(observer);
        lock (_gate)
        {
            _observers.Add(observer);
        }

        return new Handle(this, observer);
    }

    /// <summary>向当前订阅者按序推送一条条件事件。</summary>
    public void Emit(ActionConditionChanged change)
    {
        IObserver<ActionConditionChanged>[] targets;
        lock (_gate)
        {
            targets = _observers.ToArray();
        }

        foreach (IObserver<ActionConditionChanged> target in targets)
        {
            target.OnNext(change);
        }
    }

    private void Remove(IObserver<ActionConditionChanged> observer)
    {
        lock (_gate)
        {
            _observers.Remove(observer);
        }

        Interlocked.Increment(ref _disposeCount);
    }

    private sealed class Handle(ManualConditionStream owner, IObserver<ActionConditionChanged> observer) : IDisposable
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

/// <summary>动作条件服务测试替身：提供可控变更流，其余成员在未使用路径上明确失败。</summary>
internal sealed class FakeConditionService : IActionConditionStateService
{
    /// <summary>本替身暴露的可控变更流。</summary>
    public ManualConditionStream Stream { get; } = new();

    /// <inheritdoc />
    public IObservable<ActionConditionChanged> ActionConditionChanged => Stream;

    /// <inheritdoc />
    public void SetActionCondition(string key, bool value) => throw new NotSupportedException();

    /// <inheritdoc />
    public bool GetActionCondition(string key) => throw new NotSupportedException();

    /// <inheritdoc />
    public bool TryGetActionCondition(string key, out bool value) => throw new NotSupportedException();

    /// <inheritdoc />
    public void RemoveActionCondition(string key) => throw new NotSupportedException();

    /// <inheritdoc />
    public bool TryCompileCondition(
        string expression,
        out IActionConditionExpression? compiled,
        out string? error)
    {
        compiled = null;
        error = "fake";
        return false;
    }

    /// <inheritdoc />
    public bool EvaluateCondition(string expression) => throw new NotSupportedException();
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

/// <summary>测试用命令 owner：持有注册句柄、执行在飞命令并以共享截止时间停止。</summary>
internal sealed class TestCommandOwner(DefaultCommandRegistry registry, RecordingLogger logger)
{
    private readonly TaskCompletionSource<bool> _resourceReleased = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private IDisposable? _handle;
    private Task<CommandResult>? _inFlight;

    /// <summary>owner 资源在已开始命令完成后释放的终点。</summary>
    public Task WhenResourceReleased => _resourceReleased.Task;

    /// <summary>注册命令并保存句柄。</summary>
    public void Register(CommandDescriptor descriptor) => _handle = registry.RegisterCommand(descriptor);

    /// <summary>执行命令并跟踪在飞任务，命令完成后释放 owner 资源。</summary>
    public Task<CommandResult> ExecuteAsync(string commandId, CancellationToken cancellationToken)
    {
        Task<CommandResult> task = registry.ExecuteAsync(commandId, null, cancellationToken);
        _inFlight = task;
        _ = task.ContinueWith(
            _ => _resourceReleased.TrySetResult(true),
            CancellationToken.None,
            TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default);
        return task;
    }

    /// <summary>以共享截止时间停止 owner：释放句柄、停止注册表并等待在飞命令。</summary>
    public async Task<bool> StopAsync(CancellationToken deadlineToken)
    {
        _handle?.Dispose();
        bool registryStopped = await registry.StopAsync(deadlineToken).ConfigureAwait(false);

        if (_inFlight is null)
        {
            return registryStopped;
        }

        try
        {
            await _inFlight.WaitAsync(deadlineToken).ConfigureAwait(false);
            return registryStopped;
        }
        catch (OperationCanceledException) when (deadlineToken.IsCancellationRequested)
        {
            logger.LogError("LYRE-STOP-001 测试命令 owner 等待在飞命令超时，资源将在命令完成后释放。");
            return false;
        }
    }
}
