namespace ImageLyre.Contracts.Diagnostics;

/// <summary>宿主槽位诊断的只读投影入口，供插件中心、报告与测试共享同一份槽位表数据。</summary>
/// <remarks>
/// 返回的 <see cref="SlotTableSnapshot"/> 是 Lyre 侧稳定投影，不携带 cangming v1 的槽位管理器或附件接口；
/// 未接入槽位管理器、宿主没有槽位或采集失败时以 <see cref="SlotTableSnapshot.ErrorCode"/> 与
/// <see cref="SlotTableSnapshot.Error"/> 标明不可用，不返回伪装的空表。
/// </remarks>
public interface ISlotDiagnostics
{
    /// <summary>采集一次槽位诊断快照。</summary>
    /// <param name="cancellationToken">取消令牌；取消时抛出 <see cref="OperationCanceledException"/>。</param>
    /// <returns>槽位表的只读快照；实现可以在整表失效事件后合并重读，也可按需重新采集。</returns>
    Task<SlotTableSnapshot> CaptureAsync(CancellationToken cancellationToken);
}
