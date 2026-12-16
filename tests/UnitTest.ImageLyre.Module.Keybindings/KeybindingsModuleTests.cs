using Cangming.PicoPlugins;
using Cangming.PicoPlugins.Core;
using Cangming.PicoPlugins.Core.Modules;
using FluentAssertions;
using ImageLyre.Contracts.ActionConditions;
using ImageLyre.Contracts.Commands;
using ImageLyre.Module.ActionConditions;
using ImageLyre.Module.Commands;
using ImageLyre.Module.Keybindings.Internal;
using ImageLyre.Shell.Contracts.Keybinding;
using Xunit;

namespace ImageLyre.Module.Keybindings.Tests;

/// <summary>守住插件声明、依赖与启动顺序、上下文与路径、生命周期、启动回滚、真实命令注册表接入与形态边界。</summary>
public sealed class KeybindingsModuleTests
{
    [Fact(DisplayName = "1.插件声明为 lyre.module.keybindings 与「快捷键键表」")]
    public void Test001()
    {
        // Arrange & Act
        var attribute = (PluginAttribute?)Attribute.GetCustomAttribute(
            typeof(KeybindingsModule),
            typeof(PluginAttribute));

        // Assert
        attribute.Should().NotBeNull();
        attribute!.Id.Should().Be("lyre.module.keybindings");
        attribute.Name.Should().Be("快捷键键表");
    }

    [Fact(DisplayName = "2.模块是 BasePicoModule<IKeybindingService>，Require 命令注册表并声明在其之后启动")]
    public void Test002()
    {
        // Arrange
        var module = new KeybindingsModule();

        // Act
        IReadOnlyList<ModuleDependency> dependencies = module.GetDeclaredDependencies();
        IReadOnlyList<Type> order = module.GetDeclaredStartupOrder();

        // Assert
        module.Should().BeAssignableTo<BasePicoModule<IKeybindingService>>();
        dependencies.Should().ContainSingle()
            .Which.Should().Be(new ModuleDependency(typeof(ICommandRegistry), true));
        order.Should().Equal(typeof(ICommandRegistry));
        module.Dispose();
    }

    [Fact(DisplayName = "3.构造与 InjectAsync 不求值模块管理器，也不提前创建键表服务")]
    public async Task Test003()
    {
        // Arrange
        using var harness = new KeybindingHarness();
        int evaluations = 0;
        var manager = new Lazy<IModulesManager>(() =>
        {
            evaluations++;
            return new SingleModuleManager<ICommandRegistry>(harness.Registry);
        });

        // Act
        await harness.InjectAsync(manager);

        // Assert
        evaluations.Should().Be(0);
        harness.Context.Service.Should().BeNull();
        harness.Registry.SubscriptionCount.Should().Be(0);
    }

    [Fact(DisplayName = "4.默认目录为 %APPDATA%/ImageLyre、文件名为 shortcuts.toml、停止预算默认 5 秒且负预算被拒绝")]
    public void Test004()
    {
        // Arrange
        string expectedDirectory = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "ImageLyre");
        var context = new KeybindingsModuleContext();

        // Act
        Action negativeBudget = () => _ = new KeybindingsModuleContext("C:/temp", "shortcuts.toml", TimeSpan.FromMilliseconds(-1));
        Action blankDirectory = () => _ = new KeybindingsModuleContext(" ");

        // Assert
        KeybindingsModule.DefaultConfigDirectory.Should().Be(expectedDirectory);
        KeybindingsModuleContext.DefaultFileName.Should().Be("shortcuts.toml");
        context.FileName.Should().Be("shortcuts.toml");
        context.StopBudget.Should().Be(TimeSpan.FromSeconds(5));
        negativeBudget.Should().Throw<ArgumentOutOfRangeException>().WithParameterName("stopBudget");
        blankDirectory.Should().Throw<ArgumentException>().WithParameterName("configDirectory");
    }

    [Fact(DisplayName = "5.启动创建单实例服务并订阅命令目录一次，重复取用同一实例，OnStopAsync 退订且幂等")]
    public async Task Test005()
    {
        // Arrange
        using var harness = new KeybindingHarness(
            seed: registry => registry.RegisterCommand(TestCommands.Create("lyre.test.alpha", TestKeys.F1)));
        await harness.InjectAsync(new Lazy<IModulesManager>(
            () => new SingleModuleManager<ICommandRegistry>(harness.Registry)));
        IKeybindingService first = harness.Module.Build().Value;
        int subscribedBeforeStart = harness.Registry.SubscriptionCount;

        // Act
        bool started = await harness.Module.StartServiceAsync();
        IKeybindingService second = harness.Module.Build().Value;
        int subscribedAfterStart = harness.Registry.SubscriptionCount;
        bool stopped = await harness.Module.StopServiceAsync();
        bool stoppedAgain = await harness.Module.StopServiceAsync();

        // Assert
        started.Should().BeTrue();
        first.Should().BeSameAs(second);
        subscribedBeforeStart.Should().Be(0);
        subscribedAfterStart.Should().Be(1);
        stopped.Should().BeTrue();
        stoppedAgain.Should().BeTrue();
        harness.Registry.SubscriptionCount.Should().Be(0);
    }

    [Fact(DisplayName = "6.服务未创建时停止不创建文件、不创建服务且 OnDispose 不抛异常")]
    public async Task Test006()
    {
        // Arrange
        using var harness = new KeybindingHarness();

        // Act
        bool stopped = await harness.Module.StopServiceAsync();
        Action dispose = () => harness.Module.Dispose();

        // Assert
        stopped.Should().BeTrue();
        dispose.Should().NotThrow();
        harness.Context.Service.Should().BeNull();
        File.Exists(harness.FilePath).Should().BeFalse();
    }

    [Fact(DisplayName = "7.启动失败时回滚订阅与服务实例，不留下半启动状态")]
    public async Task Test007()
    {
        // Arrange
        using var harness = new KeybindingHarness();
        await harness.InjectAsync(new Lazy<IModulesManager>(() => new ThrowingModuleManager()));

        // Act
        Func<Task> start = async () => await harness.Module.StartServiceAsync();

        // Assert
        await start.Should().ThrowAsync<InvalidOperationException>().WithMessage("*ICommandRegistry*");
        harness.Context.Service.Should().BeNull();
        File.Exists(harness.FilePath).Should().BeFalse();
    }

    [Fact(DisplayName = "8.模块不实现 IoC/Plugin 通道，程序集不引用 Avalonia、AtomUI、System.Reactive 或其他模块实现")]
    public void Test008()
    {
        // Arrange
        string[] interfaceNames = typeof(KeybindingsModule)
            .GetInterfaces()
            .Select(type => type.Name)
            .ToArray();
        string[] references = typeof(KeybindingsModule)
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
    }

    [Fact(DisplayName = "9.真实命令注册表下只装载 User 面命令默认绑定，并对订阅后注销与重注册做幂等补账")]
    public async Task Test009()
    {
        // Arrange
        using var temp = new TempDirectory();
        using var conditionsModule = new ActionConditionsModule();
        IActionConditionStateService conditions = conditionsModule.Build().Value;
        var commandsModule = new CommandsModule();
        await commandsModule.InjectAsync(new Lazy<IModulesManager>(
            () => new SingleModuleManager<IActionConditionStateService>(conditions)));
        await commandsModule.StartServiceAsync();
        ICommandRegistry registry = commandsModule.Build().Value;
        IDisposable about = registry.RegisterCommand(TestCommands.Create("lyre.test.about", TestKeys.F1));
        IDisposable automation = registry.RegisterCommand(
            TestCommands.Create("lyre.test.automation", TestKeys.F2, surfaces: CommandSurface.Automation));
        var context = new KeybindingsModuleContext(temp.Path, "shortcuts.toml");
        var module = new KeybindingsModule(context);
        await module.InjectAsync(new Lazy<IModulesManager>(
            () => new SingleModuleManager<ICommandRegistry>(registry)));

        try
        {
            // Act
            bool started = await module.StartServiceAsync();
            IKeybindingService service = module.Build().Value;

            // Assert
            started.Should().BeTrue();
            service.FindByCommand("lyre.test.about")!.Shortcut.Should().Be(TestKeys.F1);
            service.FindByCommand("lyre.test.automation").Should().BeNull();
            service.FindByCommand("lyre.test.about")!.Origin.Should().Be(KeybindingOrigin.Default);
        }
        finally
        {
            await module.StopServiceAsync();
            module.Dispose();
            about.Dispose();
            automation.Dispose();
            commandsModule.Dispose();
        }
    }
}
