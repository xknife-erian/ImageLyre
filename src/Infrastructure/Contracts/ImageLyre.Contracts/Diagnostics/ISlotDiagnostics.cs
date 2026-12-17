namespace ImageLyre.Contracts.Diagnostics;

/// <summary>宿主槽位诊断的只读投影入口，供插件中心、报告与测试共享同一份槽位表数据。</summary>
/// <remarks>
/// 返回的 <see cref="SlotTableSnapshot"/> 是 Lyre 侧稳定投影，不携带 cangming v1 的槽位管理器或附件接口；
/// 未接入槽位管理器、宿主没有槽位或采集失败时以 <see cref="SlotTableSnapshot.ErrorCode"/> 与
/// <see cref="SlotTableSnapshot.Error"/> 标明不可用，不返回伪装的空表。
/// </remarks>
public interface ISlotDiagnostics
{
    /// <summary>槽位内容发生变化、整张槽位诊断表需要失效并重新采集的信号。</summary>
    /// <remarks>
    /// <para>
    /// 本事件只表示“整表失效”，不携带新增、移除或参数变化等细粒度信息，也不表示槽位管理器已经完成重新读取；
    /// 订阅方应在收到信号后按需调用 <see cref="CaptureAsync"/> 获取最新快照。多个信号可能对应同一次可见变化，
    /// 订阅方必须自行合并刷新请求，并把回调切回自己的界面线程后再触碰控件。
    /// </para>
    /// <para>
    /// 事件可能由任意线程触发，触发线程取决于槽位生产方；实现方不保证在 UI 线程派发，也不保证信号合并或去重。
    /// 订阅本身不触发事件；未接入槽位管理器、已撤下数据源或实现已释放后不会再触发，接入、撤下与释放动作本身也不触发。
    /// 订阅方应快速返回并自行处理回调异常，避免阻塞或破坏槽位生产方的事件发布。
    /// </para>
    /// </remarks>
    event EventHandler? Changed;

    /// <summary>采集一次槽位诊断快照。</summary>
    /// <param name="cancellationToken">取消令牌；取消时抛出 <see cref="OperationCanceledException"/>。</param>
    /// <returns>槽位表的只读快照；实现可以在整表失效事件后合并重读，也可按需重新采集。</returns>
    Task<SlotTableSnapshot> CaptureAsync(CancellationToken cancellationToken);
}
