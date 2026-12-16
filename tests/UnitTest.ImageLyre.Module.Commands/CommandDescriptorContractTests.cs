using FluentAssertions;
using ImageLyre.Contracts.Commands;
using ImageLyre.Contracts.Keyboard;
using Xunit;

namespace ImageLyre.Module.Commands.Tests;

/// <summary>守住 CommandDescriptor 的 DefaultShortcutScope 契约：缺省为 Global，且可在对象初始化器中显式声明各键位范围。</summary>
public sealed class CommandDescriptorContractTests
{
    #region 默认范围与显式赋值

    [Fact(DisplayName = "1.未指定 DefaultShortcutScope 时描述符默认声明 Global 范围")]
    public void Test001()
    {
        // Arrange & Act
        CommandDescriptor descriptor = CreateDescriptor();

        // Assert
        descriptor.DefaultShortcutScope.Should().Be(KeybindingScope.Global);
    }

    [Theory(DisplayName = "2.DefaultShortcutScope 可在初始化器中显式赋为 Global 以外的任意键位范围")]
    [InlineData(KeybindingScope.Canvas)]
    [InlineData(KeybindingScope.Panel)]
    [InlineData(KeybindingScope.TextInput)]
    [InlineData(KeybindingScope.Modal)]
    [InlineData(KeybindingScope.CommandPalette)]
    public void Test002(KeybindingScope scope)
    {
        // Arrange & Act
        CommandDescriptor descriptor = CreateDescriptor() with { DefaultShortcutScope = scope };

        // Assert
        descriptor.DefaultShortcutScope.Should().Be(scope);
    }

    #endregion

    private static CommandDescriptor CreateDescriptor()
        => new()
        {
            CommandId = "lyre.test.descriptor",
            DisplayName = "描述符契约测试",
            TitleKey = "lyre.test.descriptor.title",
            ExecuteAsync = (_, _) => Task.FromResult(CommandResult.Success()),
        };
}
