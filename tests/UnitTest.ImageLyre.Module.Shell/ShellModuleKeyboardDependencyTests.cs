using System.Collections.Immutable;
using Cangming.PicoPlugins;
using Cangming.PicoPlugins.Core;
using Cangming.PicoPlugins.Core.Modules;
using Cangming.PicoPlugins.Exceptions;
using FluentAssertions;
using ImageLyre.Contracts;
using ImageLyre.Contracts.Commands;
using ImageLyre.Contracts.Habits;
using ImageLyre.Localization;
using ImageLyre.Shell.Contracts.Keybinding;
using ImageLyre.Shell.Contracts.Menus;
using ImageLyre.Shell.Menus;
using Xunit;

namespace ImageLyre.Module.Shell.Tests;

/// <summary>守住壳对快捷键分发器的可选依赖声明、运行时取用入口与构造/启动阶段不求值约定。</summary>
public sealed class ShellModuleKeyboardDependencyTests
{
    [Fact(DisplayName = "1.壳必需依赖命令注册表，并可选依赖习惯、快捷键分发与键表服务")]
    public void Test001()
    {
        // Arrange
        var module = new ShellModule();

        // Act
        IReadOnlyList<ModuleDependency> dependencies = module.GetDeclaredDependencies();
        IReadOnlyList<Type> order = module.GetDeclaredStartupOrder();

        // Assert
        dependencies.Should().Equal(
            new ModuleDependency(typeof(ICommandRegistry), true),
            new ModuleDependency(typeof(IHabitService), false),
            new ModuleDependency(typeof(IKeyboardShortcutDispatcher), false),
            new ModuleDependency(typeof(IKeybindingService), false));
        order.Should().Equal(
            typeof(ICommandRegistry),
            typeof(IKeyboardShortcutDispatcher),
            typeof(IKeybindingService));
        module.Dispose();
    }

    [Fact(DisplayName = "2.上下文未注入时读取 ShortcutDispatcher 抛出未就绪异常，不静默降级为 null")]
    public void Test002()
    {
        // Arrange
        var context = new ShellModuleContext();

        // Act
        Action read = () => _ = context.ShortcutDispatcher;

        // Assert
        read.Should().Throw<PluginIsNotLoadedYetException>()
            .WithMessage("*ShellModuleContext*尚未完成注入*");
    }

    [Fact(DisplayName = "3.启动只读取必需命令注册表，不查询可选键表、分发器与习惯提供者")]
    public async Task Test003()
    {
        // Arrange
        var localization = new LocalizationService();
        var menus = new MenuRegistry();
        var modules = new ShellTestModulesManager(commands: new FakeCommandRegistry());
        var module = new ShellModule();
        modules.ContractLookups.Should().BeEmpty();
        await module.InjectAsync(new Lazy<IModulesManager>(() => modules));
        await module.InjectAsync(new Lazy<IIoCManager>(() => new TestIoC(localization, menus)));
        modules.ContractLookups.Should().BeEmpty();

        // Act
        bool started = await module.StartServiceAsync();
        IReadOnlyList<Type> lookupsAfterStart = modules.ContractLookups;
        bool stopped = await module.StopServiceAsync();

        // Assert
        started.Should().BeTrue();
        stopped.Should().BeTrue();
        lookupsAfterStart.Should().Equal(typeof(ICommandRegistry));
        module.Dispose();
    }

    [Fact(DisplayName = "4.上下文未注入时读取 Commands 与 Keybindings 抛出未就绪异常")]
    public void Test004()
    {
        // Arrange
        var context = new ShellModuleContext();

        // Act
        Action readCommands = () => _ = context.Commands;
        Action readKeybindings = () => _ = context.Keybindings;

        // Assert
        readCommands.Should().Throw<PluginIsNotLoadedYetException>()
            .WithMessage("*ShellModuleContext*尚未完成注入*");
        readKeybindings.Should().Throw<PluginIsNotLoadedYetException>()
            .WithMessage("*ShellModuleContext*尚未完成注入*");
    }

    private sealed class TestIoC(ILocalizationService localization, IMenuRegistry menus) : IIoCManager
    {
        public object? Resolve(Type serviceType) =>
            serviceType == typeof(ILocalizationService) ? localization
            : serviceType == typeof(IMenuRegistry) ? menus
            : null;

        public TService? Resolve<TService>() where TService : notnull => (TService?)Resolve(typeof(TService));

        public TService? ResolveKeyed<TService>(object serviceKey) where TService : notnull => default;
    }

}
