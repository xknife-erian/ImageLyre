namespace ImageLyre.Shell.Contracts.Keybinding;

/// <summary>键表存储的可写状态。</summary>
public enum KeybindingStoreState
{
    /// <summary>存储可写，变更按校验、持久化、提交内存的顺序执行。</summary>
    Writable,

    /// <summary>加载失败后的只读降级状态；当前预设回到 <c>lyre.default</c>，不加载任何用户覆盖，所有变更接口抛 <see cref="KeybindingStoreReadOnlyException"/>。</summary>
    ReadOnly,
}

/// <summary>键表存储的当前状态快照。</summary>
/// <param name="State">可写或只读降级状态。</param>
/// <param name="DiagnosticCode">只读降级时的诊断码，例如 <c>LYRE-KEY-005</c>；可写且无诊断时为 <see langword="null"/>。</param>
/// <param name="BackupPath">只读降级时生成的原文件备份路径；无额外备份副本时为 <see langword="null"/>，原文件仍在原路径。</param>
/// <remarks>
/// <para>
/// 只读状态跨重启保持：原文件仍在原路径，下次启动仍以只读方式加载并报告本状态；用户修复或移除原文件后重启可恢复。
/// </para>
/// <para>状态快照不可变；只读状态只由启动加载失败进入，写盘失败不改变内存与事件；实现不自动重命名、删除或覆盖原文件。</para>
/// </remarks>
public sealed record KeybindingStoreStatus(
    KeybindingStoreState State,
    string? DiagnosticCode,
    string? BackupPath);
