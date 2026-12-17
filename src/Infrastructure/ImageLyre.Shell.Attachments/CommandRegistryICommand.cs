using System.Windows.Input;
using ImageLyre.Contracts.Commands;

namespace ImageLyre.Shell.Attachments;

/// <summary>把命令注册表中的一条命令适配为工具栏可绑定的 <see cref="ICommand"/>。</summary>
/// <remarks>
/// <para>
/// 适配器不实现业务动作，只按 <c>CommandId</c> 查询 <see cref="ICommandRegistry"/> 的可用性并异步执行命令；工具栏按钮与菜单因此共享同一命令身份。
/// 构造时必须取得 UI <see cref="SynchronizationContext"/>，可用性变更事件与执行回调都在该上下文派发，避免后台线程直接触发界面事件。
/// </para>
/// <para>
/// 生命周期由创建它的 Feature 负责：<see cref="Dispose"/> 后停止命令变更订阅，已排队的通知被丢弃，<see cref="CanExecute"/> 返回 false，
/// 后续 <see cref="Execute"/> 直接返回；重复释放幂等。Dispose 不取消已经开始的命令执行，但不再投递其结果或异常回调。
/// </para>
/// </remarks>
public sealed class CommandRegistryICommand : ICommand, IDisposable
{
    private readonly ICommandRegistry _commands;
    private readonly string _commandId;
    private readonly Action<Exception>? _onError;
    private readonly Action<CommandResult>? _onCompleted;
    private readonly SynchronizationContext _context;
    private readonly IDisposable _subscription;
    private int _disposed;

    /// <summary>创建绑定到指定命令 Id 的工具栏命令适配器。</summary>
    /// <param name="commands">命令注册表。</param>
    /// <param name="commandId">命令 Id。</param>
    /// <param name="onError">命令执行异常回调。</param>
    /// <param name="onCompleted">命令执行结果回调。</param>
    /// <param name="synchronizationContext">调用方显式提供的 UI 同步上下文；为空时使用当前上下文。</param>
    public CommandRegistryICommand(
        ICommandRegistry commands,
        string commandId,
        Action<Exception>? onError = null,
        Action<CommandResult>? onCompleted = null,
        SynchronizationContext? synchronizationContext = null)
    {
        ArgumentNullException.ThrowIfNull(commands);

        if (string.IsNullOrWhiteSpace(commandId))
            throw new ArgumentException("命令 Id 不能为空白。", nameof(commandId));

        SynchronizationContext context = synchronizationContext ?? SynchronizationContext.Current
            ?? throw new InvalidOperationException(
                "CommandRegistryICommand 需要 UI SynchronizationContext；请在 UI 线程构造或显式传入上下文。");

        _commands = commands;
        _commandId = commandId;
        _onError = onError;
        _onCompleted = onCompleted;
        _context = context;
        _subscription = commands.AvailableCommandsChanged.Subscribe(new ChangeObserver(this));
    }

    /// <inheritdoc />
    public event EventHandler? CanExecuteChanged;

    /// <inheritdoc />
    public bool CanExecute(object? parameter)
    {
        if (Volatile.Read(ref _disposed) != 0)
            return false;

        try
        {
            return _commands.CanExecute(_commandId, null);
        }
        catch
        {
            return false;
        }
    }

    /// <inheritdoc />
    public void Execute(object? parameter)
    {
        if (Volatile.Read(ref _disposed) != 0)
            return;

        _ = ExecuteCoreAsync();
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
            return;

        _subscription.Dispose();
    }

    private async Task ExecuteCoreAsync()
    {
        try
        {
            CommandResult result = await _commands
                .ExecuteAsync(_commandId, null, CancellationToken.None)
                .ConfigureAwait(false);
            PostCallback(() => _onCompleted?.Invoke(result));
        }
        catch (Exception ex)
        {
            PostCallback(() => _onError?.Invoke(ex));
        }
    }

    private void PostCallback(Action callback)
    {
        if (Volatile.Read(ref _disposed) != 0)
            return;

        _context.Post(
            _ =>
            {
                if (Volatile.Read(ref _disposed) != 0)
                    return;

                callback();
            },
            null);
    }

    private void OnCommandChanged(CommandRegistryChange change)
    {
        if (Volatile.Read(ref _disposed) != 0)
            return;

        bool relevant = change.Kind == CommandChangeKind.AvailabilityChanged
            || ((change.Kind == CommandChangeKind.Registered || change.Kind == CommandChangeKind.Unregistered)
                && string.Equals(change.CommandId, _commandId, StringComparison.Ordinal));
        if (!relevant)
            return;

        _context.Post(
            static state => ((CommandRegistryICommand)state!).RaiseCanExecuteChanged(),
            this);
    }

    private void RaiseCanExecuteChanged()
    {
        if (Volatile.Read(ref _disposed) != 0)
            return;

        CanExecuteChanged?.Invoke(this, EventArgs.Empty);
    }

    private sealed class ChangeObserver(CommandRegistryICommand owner) : IObserver<CommandRegistryChange>
    {
        public void OnNext(CommandRegistryChange value) => owner.OnCommandChanged(value);

        public void OnError(Exception error)
        {
        }

        public void OnCompleted()
        {
        }
    }
}
