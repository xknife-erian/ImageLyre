using ImageLyre.Contracts;
using ImageLyre.Contracts.Commands;
using ImageLyre.Shell.Contracts.Keybinding;
using ImageLyre.Shell.Contracts.Menus;
using Microsoft.Extensions.Logging;

namespace ImageLyre.Module.Shell.Internal;

/// <summary>一个可渲染的菜单项模型：标题、手势与启用状态已按命令目录与键表解析。</summary>
/// <param name="CommandId">菜单项的动作命令 Id。</param>
/// <param name="Title">已解析的显示标题。</param>
/// <param name="Gesture">已解析的手势文本；无有效手势时为 <see langword="null"/>。</param>
/// <param name="IsEnabled">是否可点击。</param>
internal sealed record ShellMenuItemModel(string CommandId, string Title, string? Gesture, bool IsEnabled);

/// <summary>一个可渲染的顶层菜单模型；过滤后没有可见项的顶层菜单不会出现。</summary>
/// <param name="MenuId">顶层菜单 Id。</param>
/// <param name="Title">已解析的菜单标题。</param>
/// <param name="IsEnabled">顶层菜单是否可用。</param>
/// <param name="Items">过滤后的可见菜单项。</param>
internal sealed record ShellMenuModel(
    string MenuId,
    string Title,
    bool IsEnabled,
    IReadOnlyList<ShellMenuItemModel> Items);

/// <summary>把菜单注册表快照投影为可渲染模型，并隔离命令缺失、非 User 面与标题解析失败。</summary>
internal static class ShellMenuProjector
{
    /// <summary>读取菜单注册表快照并构造过滤后的菜单模型。</summary>
    /// <param name="menus">菜单注册表。</param>
    /// <param name="commands">命令注册表。</param>
    /// <param name="keybindings">可选键表服务。</param>
    /// <param name="localization">本地化服务。</param>
    /// <param name="logger">诊断日志器。</param>
    /// <returns>可渲染的顶层菜单模型列表。</returns>
    public static IReadOnlyList<ShellMenuModel> Project(
        IMenuRegistry menus,
        ICommandRegistry commands,
        IKeybindingService? keybindings,
        ILocalizationService localization,
        ILogger logger)
    {
        ArgumentNullException.ThrowIfNull(menus);
        ArgumentNullException.ThrowIfNull(commands);
        ArgumentNullException.ThrowIfNull(localization);
        ArgumentNullException.ThrowIfNull(logger);

        List<ShellMenuModel> result = [];

        foreach (MenuDefinition menu in menus.Menus)
        {
            if (!TryResolveMenuTitle(localization, menu, out string menuTitle))
            {
                logger.LogWarning(
                    "LYRE-MENU-003 顶层菜单 {MenuId} 的标题键 {TitleKey} 无法解析，已隐藏。",
                    menu.Id,
                    menu.TitleKey);
                continue;
            }

            List<ShellMenuItemModel> items = [];
            foreach (MenuItemDefinition item in menus.GetItems(menu.Id))
            {
                CommandDescriptor? command = commands.GetCommand(item.CommandId);
                if (command is null)
                {
                    logger.LogWarning(
                        "LYRE-MENU-001 菜单项 {MenuId}/{ItemId} 引用的命令 {CommandId} 未注册，已隐藏。",
                        menu.Id,
                        item.Id,
                        item.CommandId);
                    continue;
                }

                if ((command.Surfaces & CommandSurface.User) == 0)
                {
                    logger.LogWarning(
                        "LYRE-MENU-002 菜单项 {MenuId}/{ItemId} 引用的命令 {CommandId} 不含 User 消费面，已隐藏。",
                        menu.Id,
                        item.Id,
                        item.CommandId);
                    continue;
                }

                if (!TryResolveItemTitle(localization, item, command, out string title))
                {
                    logger.LogWarning(
                        "LYRE-MENU-003 菜单项 {MenuId}/{ItemId} 的标题键 {TitleKey} 与命令标题均无法解析，已隐藏。",
                        menu.Id,
                        item.Id,
                        item.TitleKey);
                    continue;
                }

                bool enabled = item.IsEnabled && commands.CanExecute(item.CommandId);
                items.Add(new ShellMenuItemModel(
                    item.CommandId,
                    title,
                    ResolveGesture(keybindings, item.CommandId),
                    enabled));
            }

            if (items.Count == 0)
            {
                logger.LogWarning("顶层菜单 {MenuId} 过滤后没有可见菜单项，已隐藏。", menu.Id);
                continue;
            }

            result.Add(new ShellMenuModel(menu.Id, menuTitle, menu.IsEnabled, items));
        }

        return result;
    }

    private static bool TryResolveMenuTitle(
        ILocalizationService localization,
        MenuDefinition menu,
        out string title)
    {
        if (localization.TryGet(menu.TitleKey, out string text) && !string.IsNullOrWhiteSpace(text))
        {
            title = text;
            return true;
        }

        title = string.Empty;
        return false;
    }

    private static bool TryResolveItemTitle(
        ILocalizationService localization,
        MenuItemDefinition item,
        CommandDescriptor command,
        out string title)
    {
        if (localization.TryGet(item.TitleKey, out string text) && !string.IsNullOrWhiteSpace(text))
        {
            title = text;
            return true;
        }

        if (CommandDisplayText.TryResolveTitle(localization, command, out text)
            && !string.IsNullOrWhiteSpace(text))
        {
            title = text;
            return true;
        }

        title = string.Empty;
        return false;
    }

    private static string? ResolveGesture(IKeybindingService? keybindings, string commandId)
    {
        if (keybindings is null)
            return null;

        KeybindingEntry? entry = keybindings.FindByCommand(commandId);
        if (entry is null
            || entry.Status != KeybindingStatus.Effective
            || entry.Shortcut is not { } shortcut)
        {
            return null;
        }

        return ShellGestureFormatter.Format(shortcut);
    }
}
