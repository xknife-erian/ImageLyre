namespace ImageLyre.Shell.Contracts.Keybinding;

/// <summary>用户设置或替换快捷键时目标组合键已被同范围其他命令占用而抛出的异常。</summary>
/// <remarks>
/// <para>
/// 异常在冲突检查失败、未修改任何条目、未写盘也未发出事件时抛出；调用方据此保持原有绑定并向用户呈现冲突信息。
/// </para>
/// <para>异常实例不可变，只承载冲突数据与调用方给出的消息，不包含 UI 文本或冲突解决逻辑。</para>
/// </remarks>
public sealed class KeybindingConflictException : Exception
{
    /// <summary>以冲突数据构造带默认诊断消息的异常。</summary>
    /// <param name="conflict">冲突描述，不可为 <see langword="null"/>。</param>
    /// <exception cref="ArgumentNullException"><paramref name="conflict"/> 为 <see langword="null"/>。</exception>
    public KeybindingConflictException(KeybindingConflict conflict)
        : this(conflict, CreateDefaultMessage(conflict))
    {
    }

    /// <summary>以冲突数据与调用方消息构造异常。</summary>
    /// <param name="conflict">冲突描述，不可为 <see langword="null"/>。</param>
    /// <param name="message">解释冲突的文本，原样存入 <see cref="Exception.Message"/>；程序判断不得依赖其格式。</param>
    /// <exception cref="ArgumentNullException"><paramref name="conflict"/> 为 <see langword="null"/>。</exception>
    public KeybindingConflictException(KeybindingConflict conflict, string message)
        : base(message)
    {
        ArgumentNullException.ThrowIfNull(conflict);
        Conflict = conflict;
    }

    /// <summary>以冲突数据、调用方消息与内层异常构造异常。</summary>
    /// <param name="conflict">冲突描述，不可为 <see langword="null"/>。</param>
    /// <param name="message">解释冲突的文本，原样存入 <see cref="Exception.Message"/>；程序判断不得依赖其格式。</param>
    /// <param name="innerException">引发冲突的底层异常，可为 <see langword="null"/>。</param>
    /// <exception cref="ArgumentNullException"><paramref name="conflict"/> 为 <see langword="null"/>。</exception>
    public KeybindingConflictException(KeybindingConflict conflict, string message, Exception? innerException)
        : base(message, innerException)
    {
        ArgumentNullException.ThrowIfNull(conflict);
        Conflict = conflict;
    }

    /// <summary>引发异常的组合键、输入范围与占用命令。</summary>
    public KeybindingConflict Conflict { get; }

    private static string CreateDefaultMessage(KeybindingConflict conflict)
    {
        ArgumentNullException.ThrowIfNull(conflict);
        return $"快捷键 {conflict.Shortcut} 在 {conflict.Scope} 范围内已被占用。";
    }
}
