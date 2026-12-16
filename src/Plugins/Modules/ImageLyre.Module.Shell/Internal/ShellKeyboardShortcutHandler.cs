using Avalonia.Input;
using ImageLyre.Contracts.Keyboard;
using ImageLyre.Shell.Contracts.Keybinding;
using Microsoft.Extensions.Logging;

namespace ImageLyre.Module.Shell.Internal;

/// <summary>把一次已到达壳的按键转换为键表解析与异步执行，不持有任何具体快捷键。</summary>
internal sealed class ShellKeyboardShortcutHandler
{
    private readonly IKeyboardShortcutDispatcher _dispatcher;
    private readonly Func<bool> _isWindowActive;
    private readonly Func<IInputElement?> _getFocusedElement;
    private readonly Func<bool> _isImeComposing;
    private readonly ILogger _logger;

    /// <summary>创建一个快捷键处理器；输入上下文由三个读取委托在每次按键时生成。</summary>
    /// <param name="dispatcher">快捷键分发器，不得为 <see langword="null"/>。</param>
    /// <param name="isWindowActive">读取窗口是否处于活动状态，不得为 <see langword="null"/>。</param>
    /// <param name="getFocusedElement">读取当前焦点元素，不得为 <see langword="null"/>。</param>
    /// <param name="isImeComposing">读取输入法组合状态；为 <see langword="null"/> 时按未组合处理。</param>
    /// <param name="logger">记录解析与执行异常的日志器，不得为 <see langword="null"/>。</param>
    public ShellKeyboardShortcutHandler(
        IKeyboardShortcutDispatcher dispatcher,
        Func<bool> isWindowActive,
        Func<IInputElement?> getFocusedElement,
        Func<bool>? isImeComposing,
        ILogger logger)
    {
        ArgumentNullException.ThrowIfNull(dispatcher);
        ArgumentNullException.ThrowIfNull(isWindowActive);
        ArgumentNullException.ThrowIfNull(getFocusedElement);
        ArgumentNullException.ThrowIfNull(logger);

        _dispatcher = dispatcher;
        _isWindowActive = isWindowActive;
        _getFocusedElement = getFocusedElement;
        _isImeComposing = isImeComposing ?? (static () => false);
        _logger = logger;
    }

    /// <summary>处理器是否已停止；停止后不再解析新按键。</summary>
    public bool IsStopped { get; private set; }

    /// <summary>尝试把一次按键交给键表分发器；仅在解析为已处理时返回 <see langword="true"/>。</summary>
    /// <param name="key">Avalonia 主键。</param>
    /// <param name="modifiers">Avalonia 修饰键。</param>
    /// <param name="markHandled">解析为已处理后、启动异步执行前调用的回调，用于立即标记键盘事件已处理。</param>
    /// <returns>解析返回 <see cref="KeybindingResolution.Handled"/> 时为 <see langword="true"/>；未映射、未处理、异常或已停止时为 <see langword="false"/>。</returns>
    /// <remarks>
    /// 回调在 <see cref="IKeyboardShortcutDispatcher.ExecuteAsync"/> 启动前同步执行，使事件先被标记为已处理；
    /// 执行结果与失败只写日志，不抛给键盘事件。回调自身抛出异常时按原样向上传播，不在本方法内吞掉。
    /// </remarks>
    public bool TryHandle(Key key, KeyModifiers modifiers, Action? markHandled = null)
    {
        if (IsStopped)
            return false;

        if (!ShellKeybindingAdapter.TryCreateCombination(
                key, modifiers, OperatingSystem.IsMacOS(), out KeyCombination shortcut))
        {
            return false;
        }

        KeybindingResolution resolution;
        try
        {
            KeybindingInputContext context = ShellKeybindingAdapter.CreateContext(
                _isWindowActive(), _getFocusedElement(), _isImeComposing());
            resolution = _dispatcher.Resolve(shortcut, context);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "快捷键解析失败：{Key}（{Modifiers}）。", key, modifiers);
            return false;
        }

        if (!resolution.Handled)
            return false;

        markHandled?.Invoke();
        _ = ExecuteAsync(resolution);
        return true;
    }

    /// <summary>停止处理器；重复调用幂等，不等待已开始的命令执行。</summary>
    public void Stop() => IsStopped = true;

    private async Task ExecuteAsync(KeybindingResolution resolution)
    {
        try
        {
            KeybindingDispatchResult result = await _dispatcher
                .ExecuteAsync(resolution, CancellationToken.None)
                .ConfigureAwait(false);

            if (result.Status != KeybindingDispatchStatus.Executed)
            {
                _logger.LogWarning(
                    "快捷键命令未完成：{CommandId}（{Status}）。",
                    resolution.CommandId,
                    result.Status);
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "快捷键命令执行失败：{CommandId}。", resolution.CommandId);
        }
    }
}
