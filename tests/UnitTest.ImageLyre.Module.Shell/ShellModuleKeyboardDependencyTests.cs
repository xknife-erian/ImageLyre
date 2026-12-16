using System.Collections.Immutable;
using Cangming.PicoPlugins;
using Cangming.PicoPlugins.Core;
using Cangming.PicoPlugins.Core.Modules;
using Cangming.PicoPlugins.Exceptions;
using FluentAssertions;
using ImageLyre.Contracts;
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
    [Fact(DisplayName = "1.壳只可选依赖习惯服务与快捷键分发器，并在分发器之后启动")]
    public void Test001()
    {
        // Arrange
        var module = new ShellModule();

        // Act
        IReadOnlyList<ModuleDependency> dependencies = module.GetDeclaredDependencies();
        IReadOnlyList<Type> order = module.GetDeclaredStartupOrder();

        // Assert
        dependencies.Should().Equal(
            new ModuleDependency(typeof(IHabitService), false),
            new ModuleDependency(typeof(IKeyboardShortcutDispatcher), false));
        order.Should().Equal(typeof(IKeyboardShortcutDispatcher));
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

    [Fact(DisplayName = "3.构造、注入与启动停止壳模块时都不查询快捷键分发器提供者")]
    public async Task Test003()
    {
        // Arrange
        var localization = new LocalizationService();
        var menus = new MenuRegistry();
        var modules = new CountingModulesManager();
        var module = new ShellModule();
        await module.InjectAsync(new Lazy<IModulesManager>(() => modules));
        await module.InjectAsync(new Lazy<IIoCManager>(() => new TestIoC(localization, menus)));

        // Act
        bool started = await module.StartServiceAsync();
        bool stopped = await module.StopServiceAsync();

        // Assert
        started.Should().BeTrue();
        stopped.Should().BeTrue();
        modules.ContractLookups.Should().BeEmpty();
        module.Dispose();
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

    private sealed class CountingModulesManager : IModulesManager
    {
        public IImmutableList<(PluginInfo Info, IPicoPlugin Plugin)> Modules { get; } =
            ImmutableList<(PluginInfo Info, IPicoPlugin Plugin)>.Empty;

        public bool IsAllModulesStarted => true;

        public List<Type> ContractLookups { get; } = [];

        public IModuleBuilder<TContract>? FindModuleBuilder<TContract>() where TContract : class
        {
            ContractLookups.Add(typeof(TContract));
            return null;
        }
    }
}
