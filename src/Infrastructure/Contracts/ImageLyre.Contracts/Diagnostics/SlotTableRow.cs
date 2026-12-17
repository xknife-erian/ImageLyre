namespace ImageLyre.Contracts.Diagnostics;

/// <summary>槽位诊断表的一行，表达一个槽位及其附件的只读投影。</summary>
/// <param name="SlotName">槽位在槽位管理器中注册的稳定名称。</param>
/// <param name="DisplayName">槽位显示名，取管理器给出的值。</param>
/// <param name="AttachmentCount">挂到该槽位的附件数量。</param>
/// <param name="AttachmentKinds">与附件顺序一一对应的稳定类别。</param>
public sealed record SlotTableRow(
    string SlotName,
    string DisplayName,
    int AttachmentCount,
    IReadOnlyList<AttachmentKind> AttachmentKinds);
