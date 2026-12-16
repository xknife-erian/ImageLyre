using ImageLyre.Contracts.Commands;
using Microsoft.Extensions.Logging;

namespace ImageLyre.Module.Shell.Internal;

/// <summary>执行菜单点击对应的命令并隔离命令注册表的异常，不向界面事件链抛出。</summary>
internal static class ShellMenuCommandInvoker
{
    /// <summary>执行一个菜单命令并把异常或非成功结果记录为 <c>LYRE-MENU-004</c>。</summary>
    /// <param name="commands">命令注册表。</param>
    /// <param name="commandId">命令 Id。</param>
    /// <param name="logger">日志器。</param>
    /// <returns>执行完成的任务；异常已被捕获。</returns>
    public static async Task ExecuteAsync(ICommandRegistry commands, string commandId, ILogger logger)
    {
        ArgumentNullException.ThrowIfNull(commands);
        ArgumentNullException.ThrowIfNull(logger);

        try
        {
            CommandResult result = await commands
                .ExecuteAsync(commandId, null, CancellationToken.None)
                .ConfigureAwait(false);

            if (!result.IsSuccess)
            {
                logger.LogWarning(
                    "LYRE-MENU-004 菜单命令 {CommandId} 执行未成功：IsCanceled={IsCanceled}，IsTimedOut={IsTimedOut}。",
                    commandId,
                    result.IsCanceled,
                    result.IsTimedOut);
            }
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "LYRE-MENU-004 菜单命令 {CommandId} 执行失败。", commandId);
        }
    }
}
