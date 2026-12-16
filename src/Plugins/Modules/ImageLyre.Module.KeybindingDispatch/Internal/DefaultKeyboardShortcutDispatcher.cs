using ImageLyre.Contracts.Commands;
using ImageLyre.Contracts.Keyboard;
using ImageLyre.Shell.Contracts.Keybinding;

namespace ImageLyre.Module.KeybindingDispatch.Internal;

/// <summary>快捷键分发器的默认实现：同步解析按键，异步执行命中命令。</summary>
internal sealed class DefaultKeyboardShortcutDispatcher : IKeyboardShortcutDispatcher
{
    private const ModifierKeys CommandModifiers =
        ModifierKeys.Control | ModifierKeys.Alt | ModifierKeys.Windows;

    private readonly IKeybindingService _keybindings;
    private readonly ICommandRegistry _commands;
    private int _stopped;

    /// <summary>创建分发器。</summary>
    internal DefaultKeyboardShortcutDispatcher(IKeybindingService keybindings, ICommandRegistry commands)
    {
        ArgumentNullException.ThrowIfNull(keybindings);
        ArgumentNullException.ThrowIfNull(commands);
        _keybindings = keybindings;
        _commands = commands;
    }

    /// <inheritdoc />
    public KeybindingResolution Resolve(KeyCombination shortcut, KeybindingInputContext context)
    {
        if (Volatile.Read(ref _stopped) != 0)
        {
            return NotHandled();
        }

        try
        {
            return ResolveCore(shortcut, context);
        }
        catch (Exception)
        {
            return NotHandled();
        }
    }

    /// <summary>执行输入门、文本键抑制、范围查找、冲突与可用性判断。</summary>
    private KeybindingResolution ResolveCore(KeyCombination shortcut, KeybindingInputContext context)
    {
        if (!context.WindowActive)
        {
            return Result(KeybindingResolutionStatus.Suppressed);
        }

        bool suppressingText = context.FocusScope == KeybindingScope.TextInput || context.IsImeComposing;
        if (suppressingText && IsTextEditingKey(shortcut))
        {
            KeybindingEntry? explicitEntry = _keybindings.FindEffectiveByShortcut(
                shortcut,
                KeybindingScope.TextInput);
            if (explicitEntry is not null && explicitEntry.Scope == KeybindingScope.TextInput)
            {
                return ResolveEntry(explicitEntry);
            }

            KeybindingConflict? explicitConflict = FindConflict(shortcut, KeybindingScope.TextInput);
            return explicitConflict is not null
                ? Ambiguous(explicitConflict)
                : Result(KeybindingResolutionStatus.Suppressed);
        }

        KeybindingEntry? entry = _keybindings.FindEffectiveByShortcut(shortcut, context.FocusScope);
        if (entry is not null)
        {
            return ResolveEntry(entry);
        }

        KeybindingConflict? conflict = FindConflictForScope(shortcut, context.FocusScope);
        return conflict is not null
            ? Ambiguous(conflict)
            : Result(KeybindingResolutionStatus.NoBinding);
    }

    /// <summary>对命中的生效条目查询命令可用性，并映射为 Ready 或 CommandUnavailable。</summary>
    private KeybindingResolution ResolveEntry(KeybindingEntry entry)
    {
        string? commandId = entry.CommandId;
        if (string.IsNullOrWhiteSpace(commandId))
        {
            return Result(KeybindingResolutionStatus.NoBinding);
        }

        bool canExecute;
        try
        {
            canExecute = _commands.CanExecute(commandId, null);
        }
        catch (Exception)
        {
            canExecute = false;
        }

        return canExecute
            ? new KeybindingResolution(
                true,
                KeybindingResolutionStatus.Ready,
                commandId,
                entry.Scope,
                null)
            : new KeybindingResolution(
                false,
                KeybindingResolutionStatus.CommandUnavailable,
                commandId,
                entry.Scope,
                null);
    }

    /// <summary>按焦点范围的查找规则定位导致无法唯一确定的默认冲突。</summary>
    private KeybindingConflict? FindConflictForScope(KeyCombination shortcut, KeybindingScope scope)
    {
        KeybindingConflict? own = FindConflict(shortcut, scope);
        if (own is not null)
        {
            return own;
        }

        return scope is KeybindingScope.Canvas or KeybindingScope.Panel or KeybindingScope.TextInput
            ? FindConflict(shortcut, KeybindingScope.Global)
            : null;
    }

    /// <summary>在键表冲突快照中查找指定组合键与范围的记录。</summary>
    private KeybindingConflict? FindConflict(KeyCombination shortcut, KeybindingScope scope)
    {
        IReadOnlyList<KeybindingConflict>? conflicts = _keybindings.GetConflicts();
        if (conflicts is null)
        {
            return null;
        }

        foreach (KeybindingConflict conflict in conflicts)
        {
            if (conflict is not null && conflict.Shortcut == shortcut && conflict.Scope == scope)
            {
                return conflict;
            }
        }

        return null;
    }

    /// <summary>判断组合键是否属于文本输入与 IME 组合期间被抑制的文本和编辑类无命令修饰键。</summary>
    private static bool IsTextEditingKey(KeyCombination shortcut)
    {
        if ((shortcut.Modifiers & CommandModifiers) != ModifierKeys.None)
        {
            return false;
        }

        return shortcut.Key switch
        {
            KeyCode.A or KeyCode.B or KeyCode.C or KeyCode.D or KeyCode.E or KeyCode.F
                or KeyCode.G or KeyCode.H or KeyCode.I or KeyCode.J or KeyCode.K or KeyCode.L
                or KeyCode.M or KeyCode.N or KeyCode.O or KeyCode.P or KeyCode.Q or KeyCode.R
                or KeyCode.S or KeyCode.T or KeyCode.U or KeyCode.V or KeyCode.W or KeyCode.X
                or KeyCode.Y or KeyCode.Z => true,
            KeyCode.D0 or KeyCode.D1 or KeyCode.D2 or KeyCode.D3 or KeyCode.D4 or KeyCode.D5
                or KeyCode.D6 or KeyCode.D7 or KeyCode.D8 or KeyCode.D9 => true,
            KeyCode.Space or KeyCode.Enter or KeyCode.Backspace or KeyCode.Delete
                or KeyCode.Up or KeyCode.Down or KeyCode.Left or KeyCode.Right
                or KeyCode.Home or KeyCode.End or KeyCode.PageUp or KeyCode.PageDown => true,
            KeyCode.Comma or KeyCode.Period or KeyCode.Slash or KeyCode.Semicolon or KeyCode.Quote
                or KeyCode.Backquote or KeyCode.BracketLeft or KeyCode.BracketRight
                or KeyCode.Backslash or KeyCode.Minus or KeyCode.Equal or KeyCode.Plus
                or KeyCode.Underscore => true,
            KeyCode.NumPad0 or KeyCode.NumPad1 or KeyCode.NumPad2 or KeyCode.NumPad3 or KeyCode.NumPad4
                or KeyCode.NumPad5 or KeyCode.NumPad6 or KeyCode.NumPad7 or KeyCode.NumPad8
                or KeyCode.NumPad9 or KeyCode.NumPadEnter or KeyCode.NumPadAdd
                or KeyCode.NumPadSubtract or KeyCode.NumPadMultiply or KeyCode.NumPadDivide
                or KeyCode.NumPadDecimal => true,
            _ => false,
        };
    }

    private static KeybindingResolution NotHandled()
        => new(false, KeybindingResolutionStatus.NotHandled, null, null, null);

    private static KeybindingResolution Result(KeybindingResolutionStatus status)
        => new(false, status, null, null, null);

    private static KeybindingResolution Ambiguous(KeybindingConflict conflict)
        => new(false, KeybindingResolutionStatus.Ambiguous, null, null, conflict);

    /// <inheritdoc />
    public async Task<KeybindingDispatchResult> ExecuteAsync(
        KeybindingResolution resolution,
        CancellationToken cancellationToken = default)
    {
        string? commandId = resolution.CommandId;
        if (Volatile.Read(ref _stopped) != 0 || resolution.Status != KeybindingResolutionStatus.Ready)
        {
            return Unavailable(commandId);
        }

        if (string.IsNullOrWhiteSpace(commandId))
        {
            return Unavailable(commandId);
        }

        if (cancellationToken.IsCancellationRequested)
        {
            return Canceled(commandId);
        }

        try
        {
            CommandResult? commandResult = await _commands
                .ExecuteAsync(commandId, null, cancellationToken)
                .ConfigureAwait(false);
            return new KeybindingDispatchResult(
                KeybindingDispatchStatus.Executed,
                commandId,
                commandResult);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return Canceled(commandId);
        }
        catch (OperationCanceledException)
        {
            return Failed(commandId);
        }
        catch (InvalidOperationException)
        {
            return Unavailable(commandId);
        }
        catch (ArgumentException)
        {
            return Unavailable(commandId);
        }
        catch (Exception)
        {
            return Failed(commandId);
        }
    }

    private static KeybindingDispatchResult Unavailable(string? commandId)
        => new(KeybindingDispatchStatus.CommandUnavailable, commandId, null);

    private static KeybindingDispatchResult Failed(string? commandId)
        => new(KeybindingDispatchStatus.ExecutionFailed, commandId, null);

    private static KeybindingDispatchResult Canceled(string? commandId)
        => new(KeybindingDispatchStatus.Canceled, commandId, null);

    /// <summary>置停止门；之后的解析与执行不再开始。</summary>
    public void Stop() => Volatile.Write(ref _stopped, 1);
}
