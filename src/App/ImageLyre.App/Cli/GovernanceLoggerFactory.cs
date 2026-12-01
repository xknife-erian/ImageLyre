using ImageLyre.Contracts.Governance;
using Microsoft.Extensions.Logging;

namespace ImageLyre.App.Cli;

/// <summary>记录型日志工厂：只把 Error 级别复制进治理 sink，文本、级别与类别仍原样交给内层工厂。</summary>
/// <remarks>
/// 包装发生在 <c>LogHub.Initialize</c> 之前，因此构造失败与启动失败的 Error 日志能被治理层看到；
/// 本类不改写消息、不改级别、不丢弃内层输出，sink 写入异常也被吞掉，避免诊断影响日志主路径。
/// </remarks>
internal sealed class GovernanceLoggerFactory : ILoggerFactory
{
    private readonly ILoggerFactory _inner;
    private readonly IGovernanceDiagnosticSink _sink;

    /// <summary>创建记录型日志工厂。</summary>
    /// <param name="inner">原始日志工厂，不可为 <see langword="null"/>。</param>
    /// <param name="sink">治理诊断 sink，不可为 <see langword="null"/>。</param>
    internal GovernanceLoggerFactory(ILoggerFactory inner, IGovernanceDiagnosticSink sink)
    {
        ArgumentNullException.ThrowIfNull(inner);
        ArgumentNullException.ThrowIfNull(sink);
        _inner = inner;
        _sink = sink;
    }

    /// <inheritdoc />
    public ILogger CreateLogger(string categoryName) =>
        new GovernanceLogger(_inner.CreateLogger(categoryName), _sink);

    /// <inheritdoc />
    public void AddProvider(ILoggerProvider provider) => _inner.AddProvider(provider);

    /// <inheritdoc />
    public void Dispose() => _inner.Dispose();

    private sealed class GovernanceLogger(ILogger inner, IGovernanceDiagnosticSink sink) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull =>
            inner.BeginScope(state);

        public bool IsEnabled(LogLevel logLevel) => inner.IsEnabled(logLevel);

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            inner.Log(logLevel, eventId, state, exception, formatter);

            if (logLevel != LogLevel.Error)
                return;

            string message = formatter(state, exception);
            string code = message.Contains("构造失败", StringComparison.Ordinal)
                              ? DiagnosticCodes.PluginConstructionFailed
                              : message.Contains("附着失败", StringComparison.Ordinal)
                                  ? DiagnosticCodes.AttachmentFailed
                                  : DiagnosticCodes.PluginStartupFailed;

            try
            {
                // ponytail: sink 只保留消息，插件匹配在治理层按类型全名或 Id 子串完成。
                sink.Report(new GovernanceDiagnostic(code, message, null, null));
            }
            catch
            {
                // 诊断采集不得影响原日志路径。
            }
        }
    }
}
