namespace ImageLyre.Shell.Contracts.Keybinding;

/// <summary>键表把用户覆盖写入存储失败时抛出的异常。</summary>
/// <remarks>
/// <para>
/// 写盘失败时内存与事件均保持不变，原文件保留；诊断码通常为 <c>LYRE-KEY-006</c>，调用方可用它做日志与反馈分类。
/// </para>
/// <para>异常实例不可变；消息是写给诊断与日志的文本，程序判断应以 <see cref="DiagnosticCode"/> 为准。</para>
/// </remarks>
public sealed class KeybindingStoreException : Exception
{
    /// <summary>构造带消息、诊断码与可选内层异常的存储异常。</summary>
    /// <param name="message">解释写入失败的文本，原样存入 <see cref="Exception.Message"/>。</param>
    /// <param name="diagnosticCode">固定诊断码，可为 <see langword="null"/>。</param>
    /// <param name="innerException">触发写入失败的底层异常，可为 <see langword="null"/>。</param>
    public KeybindingStoreException(string message, string? diagnosticCode = null, Exception? innerException = null)
        : base(message, innerException)
    {
        DiagnosticCode = diagnosticCode;
    }

    /// <summary>固定诊断码，例如 <c>LYRE-KEY-006</c>；调用方未提供时为 <see langword="null"/>。</summary>
    public string? DiagnosticCode { get; }
}
