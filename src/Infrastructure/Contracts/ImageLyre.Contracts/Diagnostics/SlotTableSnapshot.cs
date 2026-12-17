namespace ImageLyre.Contracts.Diagnostics;

/// <summary>一次槽位诊断采集的完整快照。</summary>
/// <param name="CapturedAt">快照生成时刻，使用 UTC。</param>
/// <param name="Rows">槽位行，按槽位管理器返回的顺序排列；不可用时为空。</param>
/// <param name="ErrorCode">诊断错误码；完整采集成功时为 <see langword="null"/>。</param>
/// <param name="Error">可读错误原因；完整采集成功时为 <see langword="null"/>。</param>
public sealed record SlotTableSnapshot(
    DateTimeOffset CapturedAt,
    IReadOnlyList<SlotTableRow> Rows,
    string? ErrorCode,
    string? Error);
