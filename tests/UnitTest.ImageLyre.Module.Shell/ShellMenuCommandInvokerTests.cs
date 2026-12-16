using FluentAssertions;
using ImageLyre.Contracts.Commands;
using ImageLyre.Module.Shell.Internal;
using Microsoft.Extensions.Logging;
using Xunit;

namespace ImageLyre.Module.Shell.Tests;

/// <summary>守住菜单点击经命令注册表执行、取消令牌与 LYRE-MENU-004 异常及失败结果记录。</summary>
public sealed class ShellMenuCommandInvokerTests
{
    [Fact(DisplayName = "1.点击执行传入命令 Id、null 参数与默认取消令牌，成功时不记错误")]
    public async Task Test001()
    {
        // Arrange
        var commands = new FakeCommandRegistry
        {
            ExecuteHandler = (_, _, _) => Task.FromResult(CommandResult.Success()),
        };
        var logger = new RecordingLogger();

        // Act
        await ShellMenuCommandInvoker.ExecuteAsync(commands, "lyre.help.about", logger);

        // Assert
        commands.ExecuteCalls.Should().Equal(("lyre.help.about", (object?)null, CancellationToken.None));
        logger.Entries.Should().BeEmpty();
    }

    [Fact(DisplayName = "2.命令执行返回失败结果时记录 LYRE-MENU-004 且不抛出")]
    public async Task Test002()
    {
        // Arrange
        var commands = new FakeCommandRegistry
        {
            ExecuteHandler = (_, _, _) => Task.FromResult(CommandResult.Failed("失败")),
        };
        var logger = new RecordingLogger();

        // Act
        Func<Task> act = () => ShellMenuCommandInvoker.ExecuteAsync(commands, "lyre.test.fail", logger);

        // Assert
        await act.Should().NotThrowAsync();
        logger.Entries.Should().Contain(entry =>
            entry.Level == LogLevel.Warning
            && entry.Message.Contains("LYRE-MENU-004", StringComparison.Ordinal)
            && entry.Message.Contains("lyre.test.fail", StringComparison.Ordinal));
    }

    [Fact(DisplayName = "3.命令注册表抛出异常时捕获并记录 LYRE-MENU-004")]
    public async Task Test003()
    {
        // Arrange
        var exception = new InvalidOperationException("命令注册表已停止。");
        var commands = new FakeCommandRegistry { ExecuteException = exception };
        var logger = new RecordingLogger();

        // Act
        Func<Task> act = () => ShellMenuCommandInvoker.ExecuteAsync(commands, "lyre.test.fail", logger);

        // Assert
        await act.Should().NotThrowAsync();
        logger.Entries.Should().Contain(entry =>
            entry.Level == LogLevel.Error
            && entry.Message.Contains("LYRE-MENU-004", StringComparison.Ordinal)
            && ReferenceEquals(entry.Exception, exception));
    }
}
