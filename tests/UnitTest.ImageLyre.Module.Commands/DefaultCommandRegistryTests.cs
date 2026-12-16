using FluentAssertions;
using ImageLyre.Contracts.Commands;
using Xunit;

namespace ImageLyre.Module.Commands.Tests;

/// <summary>守住注册校验与诊断码、句柄代际、注销幂等、查询与消费面过滤、CanExecute 与执行参数规则。</summary>
public sealed class DefaultCommandRegistryTests
{
    #region 注册与句柄

    [Fact(DisplayName = "1.合法命令注册后可经 GetCommand 取回同一描述符引用并出现在默认 User 查询")]
    public void Test001()
    {
        // Arrange
        using var harness = new RegistryHarness();
        CommandDescriptor descriptor = TestCommands.Create();

        // Act
        IDisposable handle = harness.Registry.RegisterCommand(descriptor);

        // Assert
        harness.Registry.GetCommand("lyre.test.alpha").Should().BeSameAs(descriptor);
        harness.Registry.GetAllCommands().Should().Equal(descriptor);
        handle.Dispose();
    }

    [Fact(DisplayName = "2.描述符为 null 时抛 ArgumentNullException，参数名为 descriptor 且不留下注册")]
    public void Test002()
    {
        // Arrange
        using var harness = new RegistryHarness();

        // Act
        Action act = () => harness.Registry.RegisterCommand(null!);

        // Assert
        act.Should().Throw<ArgumentNullException>().WithParameterName("descriptor");
        harness.Registry.GetAllCommands(CommandSurface.All).Should().BeEmpty();
    }

    [Fact(DisplayName = "3.CommandId 为空白时抛 ArgumentException 并记 LYRE-CMD-002")]
    public void Test003()
    {
        // Arrange
        using var harness = new RegistryHarness();
        CommandDescriptor descriptor = TestCommands.Create(commandId: " ");

        // Act
        Action act = () => harness.Registry.RegisterCommand(descriptor);

        // Assert
        act.Should().Throw<ArgumentException>().WithParameterName("descriptor")
            .WithMessage("*CommandId*");
        harness.Logger.Messages.Should().Contain(message => message.Contains("LYRE-CMD-002"));
        harness.Registry.GetAllCommands(CommandSurface.All).Should().BeEmpty();
    }

    [Fact(DisplayName = "4.DisplayName 为空白时抛 ArgumentException 并记 LYRE-CMD-002")]
    public void Test004()
    {
        // Arrange
        using var harness = new RegistryHarness();
        CommandDescriptor descriptor = TestCommands.Create(displayName: "   ");

        // Act
        Action act = () => harness.Registry.RegisterCommand(descriptor);

        // Assert
        act.Should().Throw<ArgumentException>().WithParameterName("descriptor")
            .WithMessage("*DisplayName*");
        harness.Logger.Messages.Should().Contain(message => message.Contains("LYRE-CMD-002"));
    }

    [Theory(DisplayName = "5.Surfaces 为 None 或含未定义位时拒绝注册并记 LYRE-CMD-002")]
    [InlineData(CommandSurface.None)]
    [InlineData((CommandSurface)4)]
    [InlineData((CommandSurface)8)]
    public void Test005(CommandSurface surfaces)
    {
        // Arrange
        using var harness = new RegistryHarness();
        CommandDescriptor descriptor = TestCommands.Create(surfaces: surfaces);

        // Act
        Action act = () => harness.Registry.RegisterCommand(descriptor);

        // Assert
        act.Should().Throw<ArgumentException>().WithParameterName("descriptor")
            .WithMessage("*Surfaces*");
        harness.Logger.Messages.Should().Contain(message => message.Contains("LYRE-CMD-002"));
        harness.Registry.GetAllCommands(CommandSurface.All).Should().BeEmpty();
    }

    [Fact(DisplayName = "6.含 User 面但 TitleKey 缺失或空白时拒绝注册并记 LYRE-CMD-002")]
    public void Test006()
    {
        // Arrange
        using var harness = new RegistryHarness();
        CommandDescriptor missing = TestCommands.Create(titleKey: null);
        CommandDescriptor blank = TestCommands.Create(commandId: "lyre.test.beta", titleKey: " ");

        // Act
        Action missingAct = () => harness.Registry.RegisterCommand(missing);
        Action blankAct = () => harness.Registry.RegisterCommand(blank);

        // Assert
        missingAct.Should().Throw<ArgumentException>().WithParameterName("descriptor")
            .WithMessage("*TitleKey*");
        blankAct.Should().Throw<ArgumentException>().WithParameterName("descriptor")
            .WithMessage("*TitleKey*");
        harness.Logger.Messages.Should().Contain(message => message.Contains("LYRE-CMD-002"));
        harness.Registry.GetAllCommands(CommandSurface.All).Should().BeEmpty();
    }

    [Fact(DisplayName = "7.仅 Automation 面的命令不要求 TitleKey")]
    public void Test007()
    {
        // Arrange
        using var harness = new RegistryHarness();
        CommandDescriptor descriptor = TestCommands.Create(surfaces: CommandSurface.Automation, titleKey: null);

        // Act
        IDisposable handle = harness.Registry.RegisterCommand(descriptor);

        // Assert
        harness.Registry.GetCommand(descriptor.CommandId).Should().BeSameAs(descriptor);
        handle.Dispose();
    }

    [Fact(DisplayName = "8.含 User 面时填写 Category/Description 却缺少对应 Key 拒绝注册并记 LYRE-CMD-002")]
    public void Test008()
    {
        // Arrange
        using var harness = new RegistryHarness();
        CommandDescriptor category = TestCommands.Create(category: "分类");
        CommandDescriptor description = TestCommands.Create(commandId: "lyre.test.beta", description: "描述");

        // Act
        Action categoryAct = () => harness.Registry.RegisterCommand(category);
        Action descriptionAct = () => harness.Registry.RegisterCommand(description);

        // Assert
        categoryAct.Should().Throw<ArgumentException>().WithParameterName("descriptor")
            .WithMessage("*Category*");
        descriptionAct.Should().Throw<ArgumentException>().WithParameterName("descriptor")
            .WithMessage("*Description*");
        harness.Logger.Messages.Should().Contain(message => message.Contains("LYRE-CMD-002"));
        harness.Registry.GetAllCommands(CommandSurface.All).Should().BeEmpty();
    }

    [Fact(DisplayName = "9.含 User 面时填写 Category/Description 且带对应 Key 注册成功并保存元数据")]
    public void Test009()
    {
        // Arrange
        using var harness = new RegistryHarness();
        CommandDescriptor descriptor = TestCommands.Create(
            category: "分类",
            categoryKey: "lyre.test.category",
            description: "描述",
            descriptionKey: "lyre.test.description");

        // Act
        IDisposable handle = harness.Registry.RegisterCommand(descriptor);

        // Assert
        CommandDescriptor? stored = harness.Registry.GetCommand(descriptor.CommandId);
        stored.Should().BeSameAs(descriptor);
        stored!.Category.Should().Be("分类");
        stored.CategoryKey.Should().Be("lyre.test.category");
        stored.Description.Should().Be("描述");
        stored.DescriptionKey.Should().Be("lyre.test.description");
        handle.Dispose();
    }

    [Fact(DisplayName = "10.ExecuteAsync 为 null 时拒绝注册并记 LYRE-CMD-002")]
    public void Test010()
    {
        // Arrange
        using var harness = new RegistryHarness();
        CommandDescriptor descriptor = TestCommands.Create() with { ExecuteAsync = null! };

        // Act
        Action act = () => harness.Registry.RegisterCommand(descriptor);

        // Assert
        act.Should().Throw<ArgumentException>().WithParameterName("descriptor")
            .WithMessage("*ExecuteAsync*");
        harness.Logger.Messages.Should().Contain(message => message.Contains("LYRE-CMD-002"));
        harness.Registry.GetAllCommands(CommandSurface.All).Should().BeEmpty();
    }

    [Fact(DisplayName = "11.When 编译失败时拒绝注册、记 LYRE-CMD-003 且不留半注册状态")]
    public void Test011()
    {
        // Arrange
        using var harness = new RegistryHarness();
        CommandDescriptor descriptor = TestCommands.Create(when: "plugin.flag &&");

        // Act
        Action act = () => harness.Registry.RegisterCommand(descriptor);

        // Assert
        act.Should().Throw<ArgumentException>().WithParameterName("descriptor")
            .WithMessage("*When*");
        harness.Logger.Messages.Should().Contain(message => message.Contains("LYRE-CMD-003"));
        harness.Registry.GetCommand(descriptor.CommandId).Should().BeNull();
        harness.Registry.GetAllCommands(CommandSurface.All).Should().BeEmpty();
    }

    [Fact(DisplayName = "12.重复 CommandId 抛 InvalidOperationException、记 LYRE-CMD-001 且保留原注册")]
    public void Test012()
    {
        // Arrange
        using var harness = new RegistryHarness();
        CommandDescriptor first = TestCommands.Create();
        CommandDescriptor duplicate = TestCommands.Create(displayName: "重复命令");
        IDisposable handle = harness.Registry.RegisterCommand(first);

        // Act
        Action act = () => harness.Registry.RegisterCommand(duplicate);

        // Assert
        act.Should().Throw<InvalidOperationException>().WithMessage("*lyre.test.alpha*");
        harness.Logger.Messages.Should().Contain(message => message.Contains("LYRE-CMD-001"));
        harness.Registry.GetCommand("lyre.test.alpha").Should().BeSameAs(first);
        handle.Dispose();
    }

    [Fact(DisplayName = "13.句柄 Dispose 移除注册，重复释放与重复注销均幂等")]
    public void Test013()
    {
        // Arrange
        using var harness = new RegistryHarness();
        IDisposable handle = harness.Registry.RegisterCommand(TestCommands.Create());

        // Act
        handle.Dispose();
        Action secondDispose = () => handle.Dispose();
        Action unregister = () => harness.Registry.UnregisterCommand("lyre.test.alpha");

        // Assert
        secondDispose.Should().NotThrow();
        unregister.Should().NotThrow();
        harness.Registry.GetCommand("lyre.test.alpha").Should().BeNull();
        harness.Registry.GetAllCommands(CommandSurface.All).Should().BeEmpty();
    }

    [Fact(DisplayName = "14.旧句柄迟到释放不删除同一 Id 的新注册，新句柄释放才移除")]
    public void Test014()
    {
        // Arrange
        using var harness = new RegistryHarness();
        CommandDescriptor old = TestCommands.Create(displayName: "旧命令");
        CommandDescriptor current = TestCommands.Create(displayName: "新命令");
        IDisposable oldHandle = harness.Registry.RegisterCommand(old);
        harness.Registry.UnregisterCommand(old.CommandId);
        IDisposable currentHandle = harness.Registry.RegisterCommand(current);

        // Act
        oldHandle.Dispose();

        // Assert
        harness.Registry.GetCommand(old.CommandId).Should().BeSameAs(current);
        currentHandle.Dispose();
        harness.Registry.GetCommand(old.CommandId).Should().BeNull();
    }

    [Fact(DisplayName = "15.句柄释放后同一 Id 再注册，旧句柄重复释放仍不误删新注册")]
    public void Test015()
    {
        // Arrange
        using var harness = new RegistryHarness();
        CommandDescriptor first = TestCommands.Create(displayName: "第一次");
        CommandDescriptor second = TestCommands.Create(displayName: "第二次");
        IDisposable firstHandle = harness.Registry.RegisterCommand(first);
        firstHandle.Dispose();
        IDisposable secondHandle = harness.Registry.RegisterCommand(second);

        // Act
        firstHandle.Dispose();

        // Assert
        harness.Registry.GetCommand(first.CommandId).Should().BeSameAs(second);
        secondHandle.Dispose();
        harness.Registry.GetCommand(first.CommandId).Should().BeNull();
    }

    [Fact(DisplayName = "16.UnregisterCommand 对 null 抛 ArgumentNullException、对空白抛 ArgumentException，参数名均为 commandId")]
    public void Test016()
    {
        // Arrange
        using var harness = new RegistryHarness();

        // Act
        Action nullAct = () => harness.Registry.UnregisterCommand(null!);
        Action blankAct = () => harness.Registry.UnregisterCommand(" ");

        // Assert
        nullAct.Should().Throw<ArgumentNullException>().WithParameterName("commandId");
        blankAct.Should().Throw<ArgumentException>().WithParameterName("commandId");
    }

    #endregion

    #region 查询与可用性

    [Fact(DisplayName = "17.GetAllCommands 按 Surface 交集过滤，All 返回全部，快照不随注册更新且不求值谓词")]
    public async Task Test017()
    {
        // Arrange
        using var harness = new RegistryHarness();
        var recorder = new CommandEventRecorder();
        using IDisposable subscription = harness.Registry.AvailableCommandsChanged.Subscribe(recorder);
        int predicateCalls = 0;
        CommandDescriptor userOnly = TestCommands.Create(
            commandId: "lyre.test.user",
            canExecute: _ =>
            {
                Interlocked.Increment(ref predicateCalls);
                return true;
            });
        CommandDescriptor automationOnly = TestCommands.Create(
            commandId: "lyre.test.auto",
            surfaces: CommandSurface.Automation,
            titleKey: null);
        CommandDescriptor both = TestCommands.Create(commandId: "lyre.test.all", surfaces: CommandSurface.All);
        IDisposable userHandle = harness.Registry.RegisterCommand(userOnly);
        await recorder.NextEventsAsync(2);
        IDisposable autoHandle = harness.Registry.RegisterCommand(automationOnly);
        await recorder.NextEventsAsync(2);
        IDisposable allHandle = harness.Registry.RegisterCommand(both);
        await recorder.NextEventsAsync(2);
        predicateCalls = 0;

        // Act
        IReadOnlyList<CommandDescriptor> user = harness.Registry.GetAllCommands();
        IReadOnlyList<CommandDescriptor> automation = harness.Registry.GetAllCommands(CommandSurface.Automation);
        IReadOnlyList<CommandDescriptor> all = harness.Registry.GetAllCommands(CommandSurface.All);
        IReadOnlyList<CommandDescriptor> none = harness.Registry.GetAllCommands(CommandSurface.None);
        CommandDescriptor extra = TestCommands.Create(commandId: "lyre.test.extra");
        IDisposable extraHandle = harness.Registry.RegisterCommand(extra);

        // Assert
        user.Should().BeEquivalentTo(new[] { userOnly, both });
        automation.Should().BeEquivalentTo(new[] { automationOnly, both });
        all.Should().BeEquivalentTo(new[] { userOnly, automationOnly, both });
        none.Should().BeEmpty();
        user.Should().NotContain(extra);
        predicateCalls.Should().Be(0);

        userHandle.Dispose();
        autoHandle.Dispose();
        allHandle.Dispose();
        extraHandle.Dispose();
    }

    [Fact(DisplayName = "18.GetAvailableCommands 默认 User、以 null 调谓词、过滤不可用并按 CommandId 升序")]
    public void Test018()
    {
        // Arrange
        using var harness = new RegistryHarness();
        object? seenParameter = new object();
        CommandDescriptor availableUser = TestCommands.Create(
            commandId: "lyre.test.b",
            canExecute: parameter =>
            {
                seenParameter = parameter;
                return true;
            });
        CommandDescriptor availableAll = TestCommands.Create(
            commandId: "lyre.test.a",
            surfaces: CommandSurface.All);
        CommandDescriptor predicateFalse = TestCommands.Create(
            commandId: "lyre.test.c",
            canExecute: _ => false);
        CommandDescriptor whenFalse = TestCommands.Create(
            commandId: "lyre.test.d",
            when: "plugin.disabled");
        CommandDescriptor automationOnly = TestCommands.Create(
            commandId: "lyre.test.e",
            surfaces: CommandSurface.Automation,
            titleKey: null);
        IDisposable[] handles =
        [
            harness.Registry.RegisterCommand(availableUser),
            harness.Registry.RegisterCommand(availableAll),
            harness.Registry.RegisterCommand(predicateFalse),
            harness.Registry.RegisterCommand(whenFalse),
            harness.Registry.RegisterCommand(automationOnly),
        ];

        // Act
        IReadOnlyList<CommandDescriptor> user = harness.Registry.GetAvailableCommands();
        IReadOnlyList<CommandDescriptor> automation = harness.Registry.GetAvailableCommands(CommandSurface.Automation);
        IReadOnlyList<CommandDescriptor> all = harness.Registry.GetAvailableCommands(CommandSurface.All);

        // Assert
        user.Should().Equal(availableAll, availableUser);
        seenParameter.Should().BeNull();
        automation.Should().Equal(availableAll, automationOnly);
        all.Should().Equal(availableAll, availableUser, automationOnly);

        foreach (IDisposable handle in handles)
        {
            handle.Dispose();
        }
    }

    [Fact(DisplayName = "19.CanExecute 对空、空白、未注册与谓词抛异常均返回 false，谓词收到传入参数")]
    public void Test019()
    {
        // Arrange
        using var harness = new RegistryHarness();
        object parameter = new();
        object? seen = null;
        CommandDescriptor throwing = TestCommands.Create(
            commandId: "lyre.test.throws",
            canExecute: _ => throw new InvalidOperationException("boom"));
        CommandDescriptor echo = TestCommands.Create(
            commandId: "lyre.test.echo",
            canExecute: value =>
            {
                if (value is not null)
                {
                    seen = value;
                }

                return true;
            });
        IDisposable throwingHandle = harness.Registry.RegisterCommand(throwing);
        IDisposable echoHandle = harness.Registry.RegisterCommand(echo);

        // Act
        bool nullResult = harness.Registry.CanExecute(null!);
        bool blankResult = harness.Registry.CanExecute(" ");
        bool missingResult = harness.Registry.CanExecute("lyre.test.absent");
        bool throwsResult = harness.Registry.CanExecute("lyre.test.throws");
        bool echoResult = harness.Registry.CanExecute("lyre.test.echo", parameter);

        // Assert
        nullResult.Should().BeFalse();
        blankResult.Should().BeFalse();
        missingResult.Should().BeFalse();
        throwsResult.Should().BeFalse();
        echoResult.Should().BeTrue();
        seen.Should().BeSameAs(parameter);

        throwingHandle.Dispose();
        echoHandle.Dispose();
    }

    [Fact(DisplayName = "20.CanExecute 按 When 表达式对真实条件快照求值")]
    public void Test020()
    {
        // Arrange
        using var harness = new RegistryHarness();
        IDisposable handle = harness.Registry.RegisterCommand(
            TestCommands.Create(commandId: "lyre.test.when", when: "plugin.ready"));
        harness.Conditions.SetActionCondition("plugin.ready", true);

        // Act
        bool available = harness.Registry.CanExecute("lyre.test.when");

        // Assert
        available.Should().BeTrue();
        harness.Conditions.SetActionCondition("plugin.ready", false);
        harness.Registry.CanExecute("lyre.test.when").Should().BeFalse();
        handle.Dispose();
    }

    [Fact(DisplayName = "21.CanExecute 求值谓词时不持内部锁：谓词阻塞时其他查询仍可完成")]
    public async Task Test021()
    {
        // Arrange
        using var harness = new RegistryHarness();
        var entered = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        IDisposable blockingHandle = harness.Registry.RegisterCommand(
            TestCommands.Create(
                commandId: "lyre.test.blocking",
                canExecute: _ =>
                {
                    entered.TrySetResult(true);
                    release.Task.GetAwaiter().GetResult();
                    return true;
                }));
        IDisposable otherHandle = harness.Registry.RegisterCommand(
            TestCommands.Create(commandId: "lyre.test.other"));
        Task<bool> blockedQuery = Task.Run(() => harness.Registry.CanExecute("lyre.test.blocking"));
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        // Act
        bool otherResult = harness.Registry.CanExecute("lyre.test.other");
        release.TrySetResult(true);
        bool blockedResult = await blockedQuery.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        // Assert
        otherResult.Should().BeTrue();
        blockedResult.Should().BeTrue();
        blockingHandle.Dispose();
        otherHandle.Dispose();
    }

    [Fact(DisplayName = "22.GetCommand 对 null、空白与未注册返回 null 且不触发谓词")]
    public async Task Test022()
    {
        // Arrange
        using var harness = new RegistryHarness();
        var recorder = new CommandEventRecorder();
        using IDisposable subscription = harness.Registry.AvailableCommandsChanged.Subscribe(recorder);
        int predicateCalls = 0;
        IDisposable handle = harness.Registry.RegisterCommand(
            TestCommands.Create(
                canExecute: _ =>
                {
                    Interlocked.Increment(ref predicateCalls);
                    return true;
                }));
        await recorder.NextEventsAsync(2);
        predicateCalls = 0;

        // Act
        CommandDescriptor? nullResult = harness.Registry.GetCommand(null!);
        CommandDescriptor? blankResult = harness.Registry.GetCommand(" ");
        CommandDescriptor? missingResult = harness.Registry.GetCommand("lyre.test.absent");
        CommandDescriptor? foundResult = harness.Registry.GetCommand("lyre.test.alpha");

        // Assert
        nullResult.Should().BeNull();
        blankResult.Should().BeNull();
        missingResult.Should().BeNull();
        foundResult.Should().NotBeNull();
        predicateCalls.Should().Be(0);
        handle.Dispose();
    }

    #endregion
}
