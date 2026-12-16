using Cangming.PicoPlugins;
using Cangming.PicoPlugins.Core;
using Cangming.PicoPlugins.Core.Modules;
using FluentAssertions;
using ImageLyre.Contracts.ActionConditions;
using ImageLyre.Contracts.Commands;
using ImageLyre.Module.ActionConditions;
using ImageLyre.Module.Commands.Internal;
using Xunit;

namespace ImageLyre.Module.Commands.Tests;

/// <summary>守住插件声明、依赖与启动顺序、上下文延迟求值、生命周期、停止退订与形态边界。</summary>
public sealed class CommandsModuleTests
{
    [Fact(DisplayName = "1.插件声明为 lyre.module.commands 与「命令注册表」")]
    public void Test001()
    {
        // Arrange & Act
        var attribute = (PluginAttribute?)Attribute.GetCustomAttribute(
            typeof(CommandsModule),
            typeof(PluginAttribute));

        // Assert
        attribute.Should().NotBeNull();
        attribute!.Id.Should().Be("lyre.module.commands");
        attribute.Name.Should().Be("命令注册表");
    }

    [Fact(DisplayName = "2.模块是 BasePicoModule<ICommandRegistry>，Require 动作条件并声明在其之后启动")]
    public void Test002()
    {
        // Arrange
        var module = new CommandsModule();

        // Act
        IReadOnlyList<ModuleDependency> dependencies = module.GetDeclaredDependencies();
        IReadOnlyList<Type> order = module.GetDeclaredStartupOrder();

        // Assert
        module.Should().BeAssignableTo<BasePicoModule<ICommandRegistry>>();
        dependencies.Should().ContainSingle()
            .Which.Should().Be(new ModuleDependency(typeof(IActionConditionStateService), true));
        order.Should().Equal(typeof(IActionConditionStateService));
        module.Dispose();
    }

    [Fact(DisplayName = "3.上下文以 Lazy 暴露动作条件服务，默认停止预算 5 秒，负预算与空上下文构造失败")]
    public void Test003()
    {
        // Arrange
        var context = new CommandsModuleContext();

        // Act
        Type propertyType = typeof(CommandsModuleContext)
            .GetProperty(nameof(CommandsModuleContext.Conditions))!
            .PropertyType;
        Action negativeBudget = () => _ = new CommandsModuleContext(TimeSpan.FromMilliseconds(-1));
        Action nullContext = () => _ = new CommandsModule(null!);

        // Assert
        propertyType.Should().Be(typeof(Lazy<IActionConditionStateService>));
        context.StopBudget.Should().Be(TimeSpan.FromSeconds(5));
        negativeBudget.Should().Throw<ArgumentOutOfRangeException>().WithParameterName("stopBudget");
        nullContext.Should().Throw<ArgumentNullException>().WithParameterName("context");
    }

    [Fact(DisplayName = "4.构造与 InjectAsync 不求值模块管理器，也不提前创建注册表")]
    public async Task Test004()
    {
        // Arrange
        var context = new CommandsModuleContext();
        var module = new CommandsModule(context);
        int evaluations = 0;
        var manager = new Lazy<IModulesManager>(() =>
        {
            evaluations++;
            throw new InvalidOperationException("注入阶段不得求值");
        });

        // Act
        await module.InjectAsync(manager);

        // Assert
        evaluations.Should().Be(0);
        context.Service.Should().BeNull();
        module.Dispose();
    }

    [Fact(DisplayName = "5.启动时创建单实例注册表并订阅动作条件流，OnStopAsync 退订且重复停止幂等")]
    public async Task Test005()
    {
        // Arrange
        var context = new CommandsModuleContext();
        var module = new CommandsModule(context);
        var conditions = new FakeConditionService();
        await module.InjectAsync(new Lazy<IModulesManager>(
            () => new SingleModuleManager<IActionConditionStateService>(conditions)));

        // Act
        bool started = await module.StartServiceAsync();
        DefaultCommandRegistry? service = context.Service;
        ICommandRegistry first = module.Build().Value;
        ICommandRegistry second = module.Build().Value;
        int subscribed = conditions.Stream.SubscriptionCount;
        bool stopped = await module.StopServiceAsync();
        bool stoppedAgain = await module.StopServiceAsync();

        // Assert
        started.Should().BeTrue();
        service.Should().NotBeNull();
        first.Should().BeSameAs(service);
        second.Should().BeSameAs(service);
        subscribed.Should().Be(1);
        stopped.Should().BeTrue();
        stoppedAgain.Should().BeTrue();
        conditions.Stream.DisposeCount.Should().Be(1);
        conditions.Stream.SubscriptionCount.Should().Be(0);
        module.Dispose();
    }

    [Fact(DisplayName = "6.零预算停止时阻塞观察者让 OnStopAsync 返回，资源保持到回调结束后释放")]
    public async Task Test006()
    {
        // Arrange
        var context = new CommandsModuleContext(TimeSpan.Zero);
        var module = new CommandsModule(context);
        var conditions = new FakeConditionService();
        await module.InjectAsync(new Lazy<IModulesManager>(
            () => new SingleModuleManager<IActionConditionStateService>(conditions)));
        await module.StartServiceAsync();
        var registry = (DefaultCommandRegistry)module.Build().Value;
        var gateEntered = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var gateRelease = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var blocker = new CommandDelegateObserver(
            _ =>
            {
                gateEntered.TrySetResult(true);
                gateRelease.Task.GetAwaiter().GetResult();
            });
        using IDisposable subscription = registry.AvailableCommandsChanged.Subscribe(blocker);
        IDisposable handle = registry.RegisterCommand(TestCommands.Create());
        await gateEntered.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        // Act
        bool stopped = await module.StopServiceAsync();
        bool releasedWhileBlocked = registry.WhenResourcesReleased.IsCompleted;
        gateRelease.TrySetResult(true);
        await registry.WhenResourcesReleased
            .WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        // Assert
        stopped.Should().BeTrue();
        releasedWhileBlocked.Should().BeFalse();
        registry.WhenResourcesReleased.IsCompleted.Should().BeTrue();
        handle.Dispose();
        module.Dispose();
    }

    [Fact(DisplayName = "7.服务未创建时停止与释放均为空操作")]
    public async Task Test007()
    {
        // Arrange
        var context = new CommandsModuleContext();
        var module = new CommandsModule(context);

        // Act
        bool firstStop = await module.StopServiceAsync();
        bool secondStop = await module.StopServiceAsync();
        Action dispose = () => module.Dispose();

        // Assert
        firstStop.Should().BeTrue();
        secondStop.Should().BeTrue();
        dispose.Should().NotThrow();
        context.Service.Should().BeNull();
    }

    [Fact(DisplayName = "8.真实动作条件服务下启动订阅驱动命令可用性事件")]
    public async Task Test008()
    {
        // Arrange
        using var conditionsModule = new ActionConditionsModule();
        IActionConditionStateService conditions = conditionsModule.Build().Value;
        var context = new CommandsModuleContext();
        var module = new CommandsModule(context);
        await module.InjectAsync(new Lazy<IModulesManager>(
            () => new SingleModuleManager<IActionConditionStateService>(conditions)));
        await module.StartServiceAsync();
        ICommandRegistry registry = module.Build().Value;
        var recorder = new CommandEventRecorder();
        using IDisposable subscription = registry.AvailableCommandsChanged.Subscribe(recorder);
        IDisposable handle = registry.RegisterCommand(
            TestCommands.Create(commandId: "lyre.test.when", when: "plugin.ready"));
        CommandRegistryChange registered = await recorder.NextAsync();

        // Act
        conditions.SetActionCondition("plugin.ready", true);
        CommandRegistryChange availability = await recorder.NextAsync();
        bool stopped = await module.StopServiceAsync();

        // Assert
        registered.Should().Be(new CommandRegistryChange(CommandChangeKind.Registered, "lyre.test.when"));
        availability.Should().Be(new CommandRegistryChange(CommandChangeKind.AvailabilityChanged, null));
        stopped.Should().BeTrue();
        handle.Dispose();
        module.Dispose();
    }

    [Fact(DisplayName = "9.模块不实现 IoC/Plugin 通道，程序集不引用 Avalonia、AtomUI、System.Reactive 或动作条件实现工程")]
    public void Test009()
    {
        // Arrange
        string[] interfaceNames = typeof(CommandsModule)
            .GetInterfaces()
            .Select(type => type.Name)
            .ToArray();
        string[] references = typeof(CommandsModule)
            .Assembly
            .GetReferencedAssemblies()
            .Select(name => name.Name ?? string.Empty)
            .ToArray();

        // Act & Assert
        interfaceNames.Should().NotContain("ISupportUsingIoC");
        interfaceNames.Should().NotContain("ISupportUsingPlugin");
        references.Should().NotContain(name => name.Contains("Avalonia", StringComparison.Ordinal));
        references.Should().NotContain(name => name.Contains("AtomUI", StringComparison.Ordinal));
        references.Should().NotContain(name => name.Contains("System.Reactive", StringComparison.Ordinal));
        references.Should().NotContain(name => name.Contains("ImageLyre.Module.ActionConditions", StringComparison.Ordinal));
    }
}
