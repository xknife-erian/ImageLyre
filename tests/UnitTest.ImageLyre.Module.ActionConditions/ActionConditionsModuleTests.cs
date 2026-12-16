using Cangming.PicoPlugins;
using Cangming.PicoPlugins.Core.Modules;
using FluentAssertions;
using ImageLyre.Contracts.ActionConditions;
using ImageLyre.Module.ActionConditions.Internal;
using Xunit;

namespace ImageLyre.Module.ActionConditions.Tests;

/// <summary>守住插件声明、上下文默认与校验、单实例服务、启动停止生命周期及依赖形态边界。</summary>
public sealed class ActionConditionsModuleTests
{
    [Fact(DisplayName = "1.插件声明为 lyre.module.actionconditions 与「动作条件服务」")]
    public void Test001()
    {
        // Arrange & Act
        var attribute = (PluginAttribute?)Attribute.GetCustomAttribute(
            typeof(ActionConditionsModule),
            typeof(PluginAttribute));

        // Assert
        attribute.Should().NotBeNull();
        attribute!.Id.Should().Be("lyre.module.actionconditions");
        attribute.Name.Should().Be("动作条件服务");
    }

    [Fact(DisplayName = "2.模块是 BasePicoModule<IActionConditionStateService> 且不声明模块依赖与启动顺序")]
    public void Test002()
    {
        // Arrange
        var module = new ActionConditionsModule();

        // Act
        IReadOnlyList<ModuleDependency> dependencies = module.GetDeclaredDependencies();
        IReadOnlyList<Type> order = module.GetDeclaredStartupOrder();

        // Assert
        module.Should().BeAssignableTo<BasePicoModule<IActionConditionStateService>>();
        dependencies.Should().BeEmpty();
        order.Should().BeEmpty();

        module.Dispose();
    }

    [Fact(DisplayName = "3.上下文默认队列容量为 1024、停止预算为 5 秒，非法容量与负预算构造失败")]
    public void Test003()
    {
        // Act
        var context = new ActionConditionsModuleContext();
        Action zeroCapacity = () => _ = new ActionConditionsModuleContext(0, TimeSpan.FromSeconds(1));
        Action negativeCapacity = () => _ = new ActionConditionsModuleContext(-1, TimeSpan.FromSeconds(1));
        Action negativeBudget = () => _ = new ActionConditionsModuleContext(1024, TimeSpan.FromMilliseconds(-1));

        // Assert
        context.QueueCapacity.Should().Be(1024);
        context.StopBudget.Should().Be(TimeSpan.FromSeconds(5));
        zeroCapacity.Should().Throw<ArgumentOutOfRangeException>().WithParameterName("queueCapacity");
        negativeCapacity.Should().Throw<ArgumentOutOfRangeException>().WithParameterName("queueCapacity");
        negativeBudget.Should().Throw<ArgumentOutOfRangeException>().WithParameterName("stopBudget");
    }

    [Fact(DisplayName = "4.内部构造传入空上下文抛 ArgumentNullException")]
    public void Test004()
    {
        // Act
        Action act = () => _ = new ActionConditionsModule(null!);

        // Assert
        act.Should().Throw<ArgumentNullException>().WithParameterName("context");
    }

    [Fact(DisplayName = "5.模块构造与启动不创建服务，Build().Value 首次求用创建并在重复取用时返回同一实例")]
    public async Task Test005()
    {
        // Arrange
        var context = new ActionConditionsModuleContext();
        var module = new ActionConditionsModule(context);

        // Act
        bool started = await module.StartServiceAsync();
        DefaultActionConditionStateService first = (DefaultActionConditionStateService)module.Build().Value;
        IActionConditionStateService second = module.Build().Value;

        // Assert
        started.Should().BeTrue();
        context.Service.Should().BeSameAs(first);
        second.Should().BeSameAs(first);

        module.Dispose();
    }

    [Fact(DisplayName = "6.启动前上下文没有服务；未创建服务时停止与释放均为空操作")]
    public async Task Test006()
    {
        // Arrange
        var context = new ActionConditionsModuleContext();
        var module = new ActionConditionsModule(context);
        context.Service.Should().BeNull();

        // Act
        bool firstStop = await module.StopServiceAsync();
        bool secondStop = await module.StopServiceAsync();
        module.Dispose();

        // Assert
        firstStop.Should().BeTrue();
        secondStop.Should().BeTrue();
        context.Service.Should().BeNull();
    }

    [Fact(DisplayName = "7.OnStopAsync 停止服务：停止后写入无效、查询固定最后快照、编译返回 service stopped")]
    public async Task Test007()
    {
        // Arrange
        var context = new ActionConditionsModuleContext();
        var module = new ActionConditionsModule(context);
        await module.StartServiceAsync();
        DefaultActionConditionStateService service =
            (DefaultActionConditionStateService)module.Build().Value;
        var recorder = new EventRecorder();
        using IDisposable subscription = service.ActionConditionChanged.Subscribe(recorder);
        service.SetActionCondition("editor.a", true);
        ActionConditionChanged received = await recorder.NextAsync();

        // Act
        bool stopped = await module.StopServiceAsync();
        service.SetActionCondition("editor.a", false);
        bool compiled = service.TryCompileCondition("editor.a", out _, out string? error);

        // Assert
        stopped.Should().BeTrue();
        received.Should().Be(new ActionConditionChanged("editor.a", true, ActionConditionChangeKind.Set));
        service.GetActionCondition("editor.a").Should().BeTrue();
        compiled.Should().BeFalse();
        error.Should().Be("service stopped");

        module.Dispose();
    }

    [Fact(DisplayName = "8.停止预算为零且回调阻塞时 OnStop 返回且资源保持到回调结束后释放")]
    public async Task Test008()
    {
        // Arrange
        var context = new ActionConditionsModuleContext(1024, TimeSpan.Zero);
        var module = new ActionConditionsModule(context);
        await module.StartServiceAsync();
        DefaultActionConditionStateService service =
            (DefaultActionConditionStateService)module.Build().Value;
        var gateEntered = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var gateRelease = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var blockingObserver = new DelegateObserver(
            _ =>
            {
                gateEntered.TrySetResult(true);
                gateRelease.Task.GetAwaiter().GetResult();
            });
        using IDisposable subscription = service.ActionConditionChanged.Subscribe(blockingObserver);
        service.SetActionCondition("editor.a", true);
        await gateEntered.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        // Act
        bool stopped = await module.StopServiceAsync();
        bool releasedWhileBlocked = service.WhenResourcesReleased.IsCompleted;
        service.SetActionCondition("editor.b", true);
        gateRelease.TrySetResult(true);
        await service.WhenResourcesReleased.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        // Assert
        stopped.Should().BeTrue();
        releasedWhileBlocked.Should().BeFalse();
        service.GetActionCondition("editor.b").Should().BeFalse();
        service.WhenResourcesReleased.IsCompleted.Should().BeTrue();

        module.Dispose();
    }

    [Fact(DisplayName = "9.OnDispose 非阻塞停止已创建服务，资源在阻塞回调结束后释放")]
    public async Task Test009()
    {
        // Arrange
        var context = new ActionConditionsModuleContext();
        var module = new ActionConditionsModule(context);
        await module.StartServiceAsync();
        DefaultActionConditionStateService service =
            (DefaultActionConditionStateService)module.Build().Value;
        var gateEntered = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var gateRelease = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var blockingObserver = new DelegateObserver(
            _ =>
            {
                gateEntered.TrySetResult(true);
                gateRelease.Task.GetAwaiter().GetResult();
            });
        service.ActionConditionChanged.Subscribe(blockingObserver);
        service.SetActionCondition("editor.a", true);
        await gateEntered.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        // Act
        module.Dispose();
        bool releasedWhileBlocked = service.WhenResourcesReleased.IsCompleted;
        service.SetActionCondition("editor.b", true);
        gateRelease.TrySetResult(true);
        await service.WhenResourcesReleased.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        // Assert
        releasedWhileBlocked.Should().BeFalse();
        service.GetActionCondition("editor.b").Should().BeFalse();
        service.WhenResourcesReleased.IsCompleted.Should().BeTrue();
    }

    [Fact(DisplayName = "10.模块不实现 IoC/Plugin 宿主通道，程序集不引用 Avalonia、AtomUI 或 System.Reactive")]
    public void Test010()
    {
        // Arrange
        string[] interfaceNames = typeof(ActionConditionsModule)
            .GetInterfaces()
            .Select(type => type.Name)
            .ToArray();
        string[] references = typeof(ActionConditionsModule)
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
    }
}
