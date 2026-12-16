using ImageLyre.Contracts.Keyboard;

namespace ImageLyre.Module.Shell.Internal;

/// <summary>把逻辑快捷键组合格式化为菜单右侧显示的手势文本。</summary>
internal static class ShellGestureFormatter
{
    /// <summary>格式化组合键；当前使用通用的 <c>Ctrl/Alt/Shift/Win</c> 与键名文本。</summary>
    /// <param name="shortcut">逻辑快捷键组合。</param>
    /// <returns>可显示的快捷键文本。</returns>
    public static string Format(KeyCombination shortcut) => shortcut.ToString();
}
