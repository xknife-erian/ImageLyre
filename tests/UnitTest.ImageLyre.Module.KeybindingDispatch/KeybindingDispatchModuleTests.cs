using Cangming.PicoPlugins;
using Cangming.PicoPlugins.Core;
using Cangming.PicoPlugins.Core.Modules;
using FluentAssertions;
using ImageLyre.Contracts.Commands;
using ImageLyre.Contracts.Keyboard;
using ImageLyre.Shell.Contracts.Keybinding;
using Xunit;

namespace ImageLyre.Module.KeybindingDispatch.Tests;

/// <summary>守住插件声明、依赖与启动顺序、上下文 Lazy 依赖、生命周期、启动回滚与形态边界。</summary>
public sealed class KeybindingDispatchModuleTests
{
    [Fact(DisplayName = "1.插件声明为 lyre.module.keybindingdispatch 与「快捷键分发」")]
    public void Test001()
    {
        // Arrange & Act
        var attribute = (PluginAttribute?)Attribute.GetCustomAttribute(
            typeof(KeybindingDispatchModule),
            typeof(PluginAttribute));

        // Assert
        attribute.Should().NotBeNull();
        attribute!.Id.Should().Be("lyre.module.keybindingdispatch");
        attribute.Name.Should().Be("快捷键分发");
    }

    [Fact(DisplayName = "2.模块是 BasePicoModule<IKeyboardShortcutDispatcher>，Require 键表与命令注册表并在其后启动")]
    public void Test002()
    {
        // Arrange
        var module = new KeybindingDispatchModule();

        // Act
        IReadOnlyList<ModuleDependency> dependencies = module.GetDeclaredDependencies();
        IReadOnlyList<Type> order = module.GetDeclaredStartupOrder();

        // Assert
        module.Should().BeAssignableTo<BasePicoModule<IKeyboardShortcutDispatcher>>();
        dependencies.Should().Equal(
            new ModuleDependency(typeof(IKeybindingService), true),
            new ModuleDependency(typeof(ICommandRegistry), true));
        order.Should().Equal(typeof(IKeybindingService), typeof(ICommandRegistry));
        module.Dispose();
    }

    [Fact(DisplayName = "3.构造与 InjectAsync 不求值模块管理器，也不创建分发器或读取 Lazy 依赖")]
    public async Task Test003()
    {
        // Arrange
        using var harness = new DispatchModuleHarness();
        int evaluations = 0;
        var manager = new Lazy<IModulesManager>(() =>
        {
            evaluations++;
            return new DualModuleManager(harness.Keybindings, harness.Commands);
        });

        // Act
        await harness.InjectAsync(manager);

        // Assert
        evaluations.Should().Be(0);
        harness.Context.Service.Should().BeNull();
        harness.Context.Keybindings.IsValueCreated.Should().BeFalse();
        harness.Context.Commands.IsValueCreated.Should().BeFalse();
    }

    [Fact(DisplayName = "4.Build 解析两个 Lazy 依赖并返回单一分发器实例，解析结果来自注入的契约替身")]
    public async Task Test004()
    {
        // Arrange
        using var harness = new DispatchModuleHarness();
        await harness.InjectDependenciesAsync();
        harness.Keybindings.AddEffective("lyre.test.alpha", TestKeys.F1);
        harness.Commands.CanExecuteHandler = (_, _) => true;

        // Act
        IKeyboardShortcutDispatcher first = harness.Service;
        IKeyboardShortcutDispatcher second = harness.Service;
        KeybindingResolution resolution = first.Resolve(
            TestKeys.F1,
            new KeybindingInputContext(true, KeybindingScope.Global, false));

        // Assert
        first.Should().BeSameAs(second);
        harness.Context.Keybindings.IsValueCreated.Should().BeTrue();
        harness.Context.Commands.IsValueCreated.Should().BeTrue();
        resolution.Should().Be(new KeybindingResolution(
            true,
            KeybindingResolutionStatus.Ready,
            "lyre.test.alpha",
            KeybindingScope.Global,
            null));
        harness.Commands.CanExecuteCalls.Should().Equal(("lyre.test.alpha", (object?)null));
    }

    [Fact(DisplayName = "5.启动创建分发器，停止后解析 NotHandled、执行不开始且重复停止幂等")]
    public async Task Test005()
    {
        // Arrange
        using var harness = new DispatchModuleHarness();
        await harness.InjectDependenciesAsync();
        harness.Keybindings.AddEffective("lyre.test.alpha", TestKeys.F1);
        harness.Commands.CanExecuteHandler = (_, _) => true;
        IKeyboardShortcutDispatcher service = harness.Service;
        bool started = await harness.Module.StartServiceAsync();
        IKeyboardShortcutDispatcher afterStart = harness.Module.Build().Value;
        var ready = new KeybindingResolution(
            true,
            KeybindingResolutionStatus.Ready,
            "lyre.test.alpha",
            KeybindingScope.Global,
            null);

        // Act
        bool stopped = await harness.Module.StopServiceAsync();
        bool stoppedAgain = await harness.Module.StopServiceAsync();
        KeybindingResolution resolution = service.Resolve(
            TestKeys.F1,
            new KeybindingInputContext(true, KeybindingScope.Global, false));
        KeybindingDispatchResult result = await service.ExecuteAsync(
            ready,
            TestContext.Current.CancellationToken);

        // Assert
        started.Should().BeTrue();
        afterStart.Should().BeSameAs(service);
        stopped.Should().BeTrue();
        stoppedAgain.Should().BeTrue();
        resolution.Should().Be(new KeybindingResolution(
            false,
            KeybindingResolutionStatus.NotHandled,
            null,
            null,
            null));
        result.Should().Be(new KeybindingDispatchResult(
            KeybindingDispatchStatus.CommandUnavailable,
            "lyre.test.alpha",
            null));
        harness.Commands.CanExecuteCalls.Should().BeEmpty();
        harness.Commands.ExecuteCalls.Should().BeEmpty();
    }

    [Fact(DisplayName = "6.服务未创建时停止与释放不创建服务且不抛异常")]
    public async Task Test006()
    {
        // Arrange
        using var harness = new DispatchModuleHarness();

        // Act
        bool stopped = await harness.Module.StopServiceAsync();
        Action dispose = () => harness.Module.Dispose();

        // Assert
        stopped.Should().BeTrue();
        dispose.Should().NotThrow();
        harness.Context.Service.Should().BeNull();
    }

    [Fact(DisplayName = "7.启动失败时清空服务缓存并回滚，不留下半启动状态")]
    public async Task Test007()
    {
        // Arrange
        using var harness = new DispatchModuleHarness();
        await harness.InjectAsync(new Lazy<IModulesManager>(() => new ThrowingModuleManager()));

        // Act
        Func<Task> start = async () => await harness.Module.StartServiceAsync();

        // Assert
        await start.Should().ThrowAsync<InvalidOperationException>().WithMessage("*IKeybindingService*");
        harness.Context.Service.Should().BeNull();
    }

    [Fact(DisplayName = "8.OnDispose 兜底停止分发器，释放后 Resolve 返回 NotHandled")]
    public async Task Test008()
    {
        // Arrange
        var harness = new DispatchModuleHarness();
        await harness.InjectDependenciesAsync();
        harness.Keybindings.AddEffective("lyre.test.alpha", TestKeys.F1);
        IKeyboardShortcutDispatcher service = harness.Service;

        // Act
        harness.Module.Dispose();
        KeybindingResolution resolution = service.Resolve(
            TestKeys.F1,
            new KeybindingInputContext(true, KeybindingScope.Global, false));

        // Assert
        resolution.Should().Be(new KeybindingResolution(
            false,
            KeybindingResolutionStatus.NotHandled,
            null,
            null,
            null));
        harness.Module.Dispose();
    }

    [Fact(DisplayName = "9.模块不实现 IoC/Plugin 通道，程序集不引用 Avalonia、AtomUI、System.Reactive 或其他模块实现")]
    public void Test009()
    {
        // Arrange
        string[] interfaceNames = typeof(KeybindingDispatchModule)
            .GetInterfaces()
            .Select(type => type.Name)
            .ToArray();
        string[] references = typeof(KeybindingDispatchModule)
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
        references.Should().NotContain(name => name.StartsWith("ImageLyre.Module.", StringComparison.Ordinal));
        references.Where(name => name.StartsWith("Cangming.", StringComparison.Ordinal))
            .Should().Equal("Cangming.PicoPlugins");
    }
}
