using FluentAssertions;
using ImageLyre.Contracts.Commands;
using ImageLyre.Shell.Attachments;
using Xunit;

namespace ImageLyre.Module.Shell.Tests;

/// <summary>守住工具栏命令桥的上下文约束、可用性查询、执行回调、事件过滤与释放语义。</summary>
public sealed class CommandRegistryICommandTests
{
    [Fact(DisplayName = "1.构造校验命令注册表、CommandId 与同步上下文")]
    public void Test001()
    {
        // Arrange
        var commands = new FakeCommandRegistry();
        var context = new ManualSynchronizationContext();
        SynchronizationContext? previous = SynchronizationContext.Current;

        try
        {
            SynchronizationContext.SetSynchronizationContext(null);

            // Act & Assert
            Action nullRegistry = () => _ = new CommandRegistryICommand(
                null!, "lyre.test", synchronizationContext: context);
            Action blankId = () => _ = new CommandRegistryICommand(
                commands, " ", synchronizationContext: context);
            Action missingContext = () => _ = new CommandRegistryICommand(commands, "lyre.test");

            nullRegistry.Should().Throw<ArgumentNullException>().WithParameterName("commands");
            blankId.Should().Throw<ArgumentException>().WithParameterName("commandId");
            missingContext.Should().Throw<InvalidOperationException>()
                .WithMessage("*SynchronizationContext*");
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(previous);
        }
    }

    [Fact(DisplayName = "2.未显式传入上下文时捕获当前同步上下文")]
    public void Test002()
    {
        // Arrange
        var commands = new FakeCommandRegistry();
        var context = new ManualSynchronizationContext();
        SynchronizationContext? previous = SynchronizationContext.Current;

        try
        {
            SynchronizationContext.SetSynchronizationContext(context);
            using var adapter = new CommandRegistryICommand(commands, "lyre.test");

            // Act
            commands.RaiseChange(new CommandRegistryChange(CommandChangeKind.Registered, "lyre.test"));
            context.RunAll();

            // Assert
            context.PostCount.Should().Be(1);
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(previous);
        }
    }

    [Fact(DisplayName = "3.显式上下文优先于当前同步上下文")]
    public void Test003()
    {
        // Arrange
        var commands = new FakeCommandRegistry();
        var current = new ManualSynchronizationContext();
        var explicitContext = new ManualSynchronizationContext();
        SynchronizationContext? previous = SynchronizationContext.Current;

        try
        {
            SynchronizationContext.SetSynchronizationContext(current);
            using var adapter = new CommandRegistryICommand(
                commands,
                "lyre.test",
                synchronizationContext: explicitContext);

            // Act
            commands.RaiseChange(new CommandRegistryChange(CommandChangeKind.AvailabilityChanged, null));

            // Assert
            current.PostCount.Should().Be(0);
            explicitContext.PostCount.Should().Be(1);
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(previous);
        }
    }

    [Fact(DisplayName = "4.CanExecute 实时以 null 参数查询注册表并隔离异常")]
    public void Test004()
    {
        // Arrange
        var commands = new FakeCommandRegistry { CanExecuteHandler = (_, _) => true };
        using var adapter = new CommandRegistryICommand(
            commands,
            "lyre.test",
            synchronizationContext: new ManualSynchronizationContext());

        // Act
        bool first = adapter.CanExecute("ignored");
        commands.CanExecuteHandler = (_, _) => false;
        bool second = adapter.CanExecute("ignored");
        commands.CanExecuteHandler = (_, _) => throw new InvalidOperationException("boom");
        bool third = adapter.CanExecute("ignored");

        // Assert
        first.Should().BeTrue();
        second.Should().BeFalse();
        third.Should().BeFalse();
        commands.CanExecuteCalls.Should().Equal(
            ("lyre.test", (object?)null),
            ("lyre.test", (object?)null),
            ("lyre.test", (object?)null));
    }

    [Fact(DisplayName = "5.Execute 调用注册表并只在 UI 上下文回调成功结果")]
    public void Test005()
    {
        // Arrange
        var result = CommandResult.Success("value");
        var commands = new FakeCommandRegistry
        {
            ExecuteHandler = (_, _, _) => Task.FromResult(result),
        };
        var context = new ManualSynchronizationContext();
        List<CommandResult> completed = [];
        List<Exception> errors = [];
        using var adapter = new CommandRegistryICommand(
            commands,
            "lyre.test",
            onError: errors.Add,
            onCompleted: completed.Add,
            synchronizationContext: context);

        // Act
        adapter.Execute("ignored");
        bool calledBeforeContext = completed.Count > 0;
        context.RunAll();

        // Assert
        calledBeforeContext.Should().BeFalse();
        completed.Should().Equal(result);
        errors.Should().BeEmpty();
        commands.ExecuteCalls.Should().Equal(("lyre.test", (object?)null, CancellationToken.None));
        context.PostCount.Should().Be(1);
    }

    [Fact(DisplayName = "6.Execute 把失败结果交给 onCompleted，不调用 onError")]
    public void Test006()
    {
        // Arrange
        var result = CommandResult.Failed("失败");
        var commands = new FakeCommandRegistry
        {
            ExecuteHandler = (_, _, _) => Task.FromResult(result),
        };
        var context = new ManualSynchronizationContext();
        List<CommandResult> completed = [];
        List<Exception> errors = [];
        using var adapter = new CommandRegistryICommand(
            commands,
            "lyre.test",
            onError: errors.Add,
            onCompleted: completed.Add,
            synchronizationContext: context);

        // Act
        adapter.Execute(null);
        context.RunAll();

        // Assert
        completed.Should().Equal(result);
        errors.Should().BeEmpty();
    }

    [Fact(DisplayName = "7.Execute 捕获异常交给 onError，不抛到调用方")]
    public void Test007()
    {
        // Arrange
        var exception = new InvalidOperationException("boom");
        var commands = new FakeCommandRegistry { ExecuteException = exception };
        var context = new ManualSynchronizationContext();
        List<CommandResult> completed = [];
        List<Exception> errors = [];
        using var adapter = new CommandRegistryICommand(
            commands,
            "lyre.test",
            onError: errors.Add,
            onCompleted: completed.Add,
            synchronizationContext: context);

        // Act
        Action execute = () => adapter.Execute(null);
        execute.Should().NotThrow();
        context.RunAll();

        // Assert
        errors.Should().ContainSingle().Which.Should().BeSameAs(exception);
        completed.Should().BeEmpty();
    }

    [Fact(DisplayName = "8.Execute 不等待未完成任务，完成后经上下文回调")]
    public async Task Test008()
    {
        // Arrange
        var gate = new TaskCompletionSource<CommandResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        var commands = new FakeCommandRegistry { ExecuteHandler = (_, _, _) => gate.Task };
        var context = new ManualSynchronizationContext();
        List<CommandResult> completed = [];
        using var adapter = new CommandRegistryICommand(
            commands,
            "lyre.test",
            onCompleted: completed.Add,
            synchronizationContext: context);

        // Act
        adapter.Execute(null);
        int callsImmediately = commands.ExecuteCalls.Count;
        bool calledBeforeCompletion = completed.Count > 0;
        gate.SetResult(CommandResult.Success());
        await context.WaitForPostAsync().WaitAsync(
            TimeSpan.FromSeconds(5),
            TestContext.Current.CancellationToken);
        context.RunAll();

        // Assert
        callsImmediately.Should().Be(1);
        calledBeforeCompletion.Should().BeFalse();
        completed.Should().Equal(CommandResult.Success());
    }

    [Theory(DisplayName = "9.只有自身命令的注册/注销与批量可用性变化触发 CanExecuteChanged")]
    [InlineData(CommandChangeKind.Registered, "lyre.test", true)]
    [InlineData(CommandChangeKind.Unregistered, "lyre.test", true)]
    [InlineData(CommandChangeKind.Registered, "lyre.other", false)]
    [InlineData(CommandChangeKind.Unregistered, "lyre.other", false)]
    [InlineData(CommandChangeKind.AvailabilityChanged, null, true)]
    public void Test009(CommandChangeKind kind, string? commandId, bool expected)
    {
        // Arrange
        var commands = new FakeCommandRegistry();
        var context = new ManualSynchronizationContext();
        using var adapter = new CommandRegistryICommand(
            commands,
            "lyre.test",
            synchronizationContext: context);
        int raised = 0;
        adapter.CanExecuteChanged += (_, _) => raised++;

        // Act
        commands.RaiseChange(new CommandRegistryChange(kind, commandId));
        context.RunAll();

        // Assert
        (raised == 1).Should().Be(expected);
    }

    [Fact(DisplayName = "10.CanExecuteChanged 经 UI 上下文投递，Dispose 丢弃排队通知并退订")]
    public void Test010()
    {
        // Arrange
        var commands = new FakeCommandRegistry();
        var context = new ManualSynchronizationContext();
        var adapter = new CommandRegistryICommand(
            commands,
            "lyre.test",
            synchronizationContext: context);
        int raised = 0;
        adapter.CanExecuteChanged += (_, _) => raised++;
        commands.RaiseChange(new CommandRegistryChange(CommandChangeKind.AvailabilityChanged, null));

        // Act
        adapter.Dispose();
        context.RunAll();

        // Assert
        raised.Should().Be(0);
        commands.ObserverCount.Should().Be(0);
        context.PostCount.Should().Be(1);
    }

    [Fact(DisplayName = "11.Dispose 后 CanExecute 返回 false、Execute 空操作且重复释放幂等")]
    public void Test011()
    {
        // Arrange
        var commands = new FakeCommandRegistry { CanExecuteHandler = (_, _) => true };
        var context = new ManualSynchronizationContext();
        var adapter = new CommandRegistryICommand(
            commands,
            "lyre.test",
            synchronizationContext: context);
        adapter.Dispose();
        int canExecuteCalls = commands.CanExecuteCalls.Count;

        // Act
        bool canExecute = adapter.CanExecute(null);
        adapter.Execute(null);
        Action disposeAgain = () => adapter.Dispose();

        // Assert
        canExecute.Should().BeFalse();
        commands.CanExecuteCalls.Should().HaveCount(canExecuteCalls);
        commands.ExecuteCalls.Should().BeEmpty();
        disposeAgain.Should().NotThrow();
        commands.ObserverCount.Should().Be(0);
    }

    [Fact(DisplayName = "12.无回调时执行结果与异常都静默丢弃")]
    public void Test012()
    {
        // Arrange
        var commands = new FakeCommandRegistry { ExecuteException = new InvalidOperationException("boom") };
        using var adapter = new CommandRegistryICommand(
            commands,
            "lyre.test",
            synchronizationContext: new ManualSynchronizationContext());

        // Act
        Action execute = () => adapter.Execute(null);

        // Assert
        execute.Should().NotThrow();
    }

    [Fact(DisplayName = "13.命令任务故障时同样交给 onError，不向 UI 抛出")]
    public async Task Test013()
    {
        // Arrange
        var exception = new InvalidOperationException("faulted");
        var commands = new FakeCommandRegistry
        {
            ExecuteHandler = (_, _, _) => Task.FromException<CommandResult>(exception),
        };
        var context = new ManualSynchronizationContext();
        List<Exception> errors = [];
        using var adapter = new CommandRegistryICommand(
            commands,
            "lyre.test",
            onError: errors.Add,
            synchronizationContext: context);

        // Act
        adapter.Execute(null);
        await context.WaitForPostAsync().WaitAsync(
            TimeSpan.FromSeconds(5),
            TestContext.Current.CancellationToken);
        context.RunAll();

        // Assert
        errors.Should().ContainSingle().Which.Should().BeSameAs(exception);
    }

    private sealed class ManualSynchronizationContext : SynchronizationContext
    {
        private readonly Lock _gate = new();
        private readonly Queue<(SendOrPostCallback Callback, object? State)> _queue = [];
        private TaskCompletionSource _posted = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public int PostCount { get; private set; }

        public override void Post(SendOrPostCallback d, object? state)
        {
            lock (_gate)
            {
                _queue.Enqueue((d, state));
                PostCount++;
                _posted.TrySetResult();
            }
        }

        public Task WaitForPostAsync()
        {
            lock (_gate)
            {
                return _posted.Task;
            }
        }

        public void RunAll()
        {
            while (true)
            {
                (SendOrPostCallback Callback, object? State) entry;
                lock (_gate)
                {
                    if (_queue.Count == 0)
                    {
                        _posted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                        return;
                    }

                    entry = _queue.Dequeue();
                }

                entry.Callback(entry.State);
            }
        }
    }
}
