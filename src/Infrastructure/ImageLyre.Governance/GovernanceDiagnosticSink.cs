using ImageLyre.Contracts.Governance;

namespace ImageLyre.Governance;

/// <summary>线程安全的诊断收集器：Bootstrap 推入，治理层读取独立副本。</summary>
public sealed class GovernanceDiagnosticSink : IGovernanceDiagnosticSink
{
    private readonly object _gate = new();
    private readonly List<GovernanceDiagnostic> _items = [];

    /// <summary>记录一条诊断。</summary>
    /// <param name="diagnostic">诊断，不可为 <see langword="null"/>。</param>
    public void Report(GovernanceDiagnostic diagnostic)
    {
        ArgumentNullException.ThrowIfNull(diagnostic);

        lock (_gate)
            _items.Add(diagnostic);
    }

    /// <summary>读取诊断的独立副本。</summary>
    /// <returns>按写入顺序排列的诊断数组。</returns>
    public IReadOnlyList<GovernanceDiagnostic> Snapshot()
    {
        lock (_gate)
            return [.. _items];
    }
}
