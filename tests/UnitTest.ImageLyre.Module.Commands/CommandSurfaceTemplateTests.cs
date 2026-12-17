using FluentAssertions;
using ImageLyre.Contracts.Commands;
using ImageLyre.Contracts.Keyboard;
using Xunit;

namespace ImageLyre.Module.Commands.Tests;

/// <summary>守住 User/Automation/All 三态模板命令的注册、消费面投影与默认 User 来源边界。</summary>
public sealed class CommandSurfaceTemplateTests
{
    private const string UserCommandId = "lyre.template.user";
    private const string AutomationCommandId = "lyre.template.automation";
    private const string AllCommandId = "lyre.template.all";

    #region 三态示例与注册

    [Fact(DisplayName = "1.三条三态模板描述符均可注册，User 与 Automation 互斥而 All 同时包含两者")]
    public void Test001()
    {
        // Arrange
        using var harness = new RegistryHarness();
        CommandDescriptor user = CreateUserCommand();
        CommandDescriptor automation = CreateAutomationCommand();
        CommandDescriptor all = CreateAllCommand();

        // Act
        using IDisposable userHandle = harness.Registry.RegisterCommand(user);
        using IDisposable automationHandle = harness.Registry.RegisterCommand(automation);
        using IDisposable allHandle = harness.Registry.RegisterCommand(all);

        // Assert
        user.Surfaces.Should().Be(CommandSurface.User);
        automation.Surfaces.Should().Be(CommandSurface.Automation);
        all.Surfaces.Should().Be(CommandSurface.User | CommandSurface.Automation);
        all.Surfaces.Should().Be(CommandSurface.All);
        user.TitleKey.Should().Be("lyre.template.user.title");
        automation.TitleKey.Should().BeNull("Automation-only 命令不要求 User 标题键");
        all.TitleKey.Should().Be("lyre.template.all.title");
        harness.Registry.GetCommand(UserCommandId).Should().BeSameAs(user);
        harness.Registry.GetCommand(AutomationCommandId).Should().BeSameAs(automation);
        harness.Registry.GetCommand(AllCommandId).Should().BeSameAs(all);
    }

    #endregion

    #region 消费面投影

    [Fact(DisplayName = "2.GetAllCommands(User) 只返回 User 与 All，Automation-only 不进入菜单默认来源")]
    public void Test002()
    {
        // Arrange
        using var harness = new RegistryHarness();
        CommandDescriptor user = CreateUserCommand();
        CommandDescriptor automation = CreateAutomationCommand();
        CommandDescriptor all = CreateAllCommand();
        using IDisposable userHandle = harness.Registry.RegisterCommand(user);
        using IDisposable automationHandle = harness.Registry.RegisterCommand(automation);
        using IDisposable allHandle = harness.Registry.RegisterCommand(all);

        // Act
        IReadOnlyList<CommandDescriptor> commands = harness.Registry.GetAllCommands(CommandSurface.User);

        // Assert
        commands.Should().Equal(all, user);
        commands.Should().NotContain(automation);
        commands.Select(command => command.CommandId).Should().Equal(AllCommandId, UserCommandId);
    }

    [Fact(DisplayName = "3.GetAllCommands(Automation) 返回 Automation 与 All，不包含 User-only")]
    public void Test003()
    {
        // Arrange
        using var harness = new RegistryHarness();
        CommandDescriptor user = CreateUserCommand();
        CommandDescriptor automation = CreateAutomationCommand();
        CommandDescriptor all = CreateAllCommand();
        using IDisposable userHandle = harness.Registry.RegisterCommand(user);
        using IDisposable automationHandle = harness.Registry.RegisterCommand(automation);
        using IDisposable allHandle = harness.Registry.RegisterCommand(all);

        // Act
        IReadOnlyList<CommandDescriptor> commands = harness.Registry.GetAllCommands(CommandSurface.Automation);

        // Assert
        commands.Should().Equal(all, automation);
        commands.Should().NotContain(user);
        commands.Select(command => command.CommandId).Should().Equal(AllCommandId, AutomationCommandId);
    }

    [Fact(DisplayName = "4.GetAllCommands(All) 返回三条三态模板命令")]
    public void Test004()
    {
        // Arrange
        using var harness = new RegistryHarness();
        CommandDescriptor user = CreateUserCommand();
        CommandDescriptor automation = CreateAutomationCommand();
        CommandDescriptor all = CreateAllCommand();
        using IDisposable userHandle = harness.Registry.RegisterCommand(user);
        using IDisposable automationHandle = harness.Registry.RegisterCommand(automation);
        using IDisposable allHandle = harness.Registry.RegisterCommand(all);

        // Act
        IReadOnlyList<CommandDescriptor> commands = harness.Registry.GetAllCommands(CommandSurface.All);

        // Assert
        commands.Should().Equal(all, automation, user);
        commands.Select(command => command.CommandId).Should().Equal(AllCommandId, AutomationCommandId, UserCommandId);
    }

    [Fact(DisplayName = "5.默认 GetAllCommands 与 GetAvailableCommands 只取 User 面，Automation-only 不进入默认来源")]
    public void Test005()
    {
        // Arrange
        using var harness = new RegistryHarness();
        CommandDescriptor user = CreateUserCommand();
        CommandDescriptor automation = CreateAutomationCommand();
        CommandDescriptor all = CreateAllCommand();
        using IDisposable userHandle = harness.Registry.RegisterCommand(user);
        using IDisposable automationHandle = harness.Registry.RegisterCommand(automation);
        using IDisposable allHandle = harness.Registry.RegisterCommand(all);

        // Act
        IReadOnlyList<CommandDescriptor> defaultCommands = harness.Registry.GetAllCommands();
        IReadOnlyList<CommandDescriptor> defaultAvailable = harness.Registry.GetAvailableCommands();

        // Assert
        defaultCommands.Should().Equal(all, user);
        defaultCommands.Should().NotContain(automation);
        defaultAvailable.Should().Equal(all, user);
    }

    [Fact(DisplayName = "6.GetAvailableCommands 按 User/Automation/All 投影过滤三态命令")]
    public void Test006()
    {
        // Arrange
        using var harness = new RegistryHarness();
        CommandDescriptor user = CreateUserCommand();
        CommandDescriptor automation = CreateAutomationCommand();
        CommandDescriptor all = CreateAllCommand();
        using IDisposable userHandle = harness.Registry.RegisterCommand(user);
        using IDisposable automationHandle = harness.Registry.RegisterCommand(automation);
        using IDisposable allHandle = harness.Registry.RegisterCommand(all);

        // Act
        IReadOnlyList<CommandDescriptor> userAvailable = harness.Registry.GetAvailableCommands(CommandSurface.User);
        IReadOnlyList<CommandDescriptor> automationAvailable = harness.Registry.GetAvailableCommands(CommandSurface.Automation);
        IReadOnlyList<CommandDescriptor> allAvailable = harness.Registry.GetAvailableCommands(CommandSurface.All);

        // Assert
        userAvailable.Should().Equal(all, user);
        automationAvailable.Should().Equal(all, automation);
        allAvailable.Should().Equal(all, automation, user);
    }

    #endregion

    private static CommandDescriptor CreateUserCommand() => new()
    {
        CommandId = UserCommandId,
        DisplayName = "用户维护",
        TitleKey = "lyre.template.user.title",
        Surfaces = CommandSurface.User,
        Category = "模板",
        CategoryKey = "lyre.template.user.category",
        Description = "仅在用户界面可见的示例命令",
        DescriptionKey = "lyre.template.user.description",
        Keywords = ["模板", "用户", "template"],
        DefaultShortcut = new KeyCombination(KeyCode.F8),
        ExecuteAsync = (_, _) => Task.FromResult(CommandResult.Success()),
    };

    private static CommandDescriptor CreateAutomationCommand() => new()
    {
        CommandId = AutomationCommandId,
        DisplayName = "自动化维护",
        Surfaces = CommandSurface.Automation,
        Keywords = ["自动化", "维护", "automation"],
        ExecuteAsync = (_, _) => Task.FromResult(CommandResult.Success()),
    };

    private static CommandDescriptor CreateAllCommand() => new()
    {
        CommandId = AllCommandId,
        DisplayName = "用户与自动化共用维护",
        TitleKey = "lyre.template.all.title",
        Surfaces = CommandSurface.User | CommandSurface.Automation,
        Keywords = ["共用", "自动化", "all"],
        ExecuteAsync = (_, _) => Task.FromResult(CommandResult.Success()),
    };
}
