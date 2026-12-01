namespace ImageLyre.Contracts.Governance;

/// <summary>宿主向治理层推送失败诊断的线程安全入口。</summary>
/// <remarks>
/// 构造、启动与附着失败发生在治理实例刷新之前，Bootstrap 必须先把它们推入本 sink；治理层按插件 Id 或类型全名匹配，
/// 不从日志文本反推。实现必须允许任意线程调用 <see cref="Report"/>，并返回不含内部可变引用的快照。
/// </remarks>
public interface IGovernanceDiagnosticSink
{
    /// <summary>记录一条诊断；空诊断由实现拒绝。</summary>
    /// <param name="diagnostic">要记录的诊断，不可为 <see langword="null"/>。</param>
    void Report(GovernanceDiagnostic diagnostic);

    /// <summary>读取当前诊断的独立副本；调用方修改返回列表不影响 sink。</summary>
    /// <returns>按写入顺序排列的诊断。</returns>
    IReadOnlyList<GovernanceDiagnostic> Snapshot();
}
