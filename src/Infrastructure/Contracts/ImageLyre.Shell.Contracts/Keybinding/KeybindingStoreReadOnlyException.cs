namespace ImageLyre.Shell.Contracts.Keybinding;

/// <summary>键表处于只读降级状态时调用变更接口抛出的异常。</summary>
/// <remarks>
/// <para>
/// 只读状态来自启动加载失败：原文件保留、整份用户覆盖不加载、当前预设回到 <c>lyre.default</c>；变更调用不修改内存也不写盘。
/// </para>
/// <para>
/// 诊断码通常为 <c>LYRE-KEY-005</c>；当前状态与备份路径从 <see cref="IKeybindingService.StoreStatus"/> 查询。
/// </para>
/// </remarks>
public sealed class KeybindingStoreReadOnlyException : Exception
{
    /// <summary>构造带消息、诊断码与可选内层异常的只读异常。</summary>
    /// <param name="message">解释只读拒绝的文本，原样存入 <see cref="Exception.Message"/>。</param>
    /// <param name="diagnosticCode">固定诊断码，可为 <see langword="null"/>。</param>
    /// <param name="innerException">触发只读状态的底层异常，可为 <see langword="null"/>。</param>
    public KeybindingStoreReadOnlyException(string message, string? diagnosticCode = null, Exception? innerException = null)
        : base(message, innerException)
    {
        DiagnosticCode = diagnosticCode;
    }

    /// <summary>固定诊断码，例如 <c>LYRE-KEY-005</c>；调用方未提供时为 <see langword="null"/>。</summary>
    public string? DiagnosticCode { get; }
}
