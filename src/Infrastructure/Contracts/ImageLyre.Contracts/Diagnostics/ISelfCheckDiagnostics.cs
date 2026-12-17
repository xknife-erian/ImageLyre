namespace ImageLyre.Contracts.Diagnostics;

/// <summary>宿主级只读自检服务：采集结构化快照并读取最近日志尾。</summary>
/// <remarks>
/// <para>
/// 桌面与 CLI/无界面宿主共享同一实现；插件中心可经 <c>ISupportUsingIoC</c> 延迟、可选地解析，
/// 缺失时显示不可用而不是让 Feature 启动失败。服务不注册 IoC 自身，由宿主组合根注册。
/// </para>
/// <para>
/// 采集与读取均为异步、有界、可取消；日志路径来自宿主实际使用的目录，不在服务内重算默认路径。
/// </para>
/// </remarks>
public interface ISelfCheckDiagnostics
{
    /// <summary>采集一次当前宿主的自检快照。</summary>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>采集到的结构化快照。</returns>
    Task<SelfCheckSnapshot> CaptureAsync(CancellationToken cancellationToken);

    /// <summary>读取实际日志目录中最近日志的尾部。</summary>
    /// <param name="maxLines">最多返回的行数，不能为负。</param>
    /// <param name="maxBytes">最多读取的字节数，不能为负。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>有界的日志尾结果；日志不可用或有界截断时通过 <see cref="LogTailResult.ErrorCode"/> 说明。</returns>
    Task<LogTailResult> ReadRecentLogAsync(int maxLines, int maxBytes, CancellationToken cancellationToken);
}

/// <summary>最近日志尾的只读结果。</summary>
/// <param name="Available">是否取得了可用的日志文件；目录或文件不可读时为 <see langword="false"/>。</param>
/// <param name="LogFile">实际读取的日志文件路径；不可用时可为 <see langword="null"/>。</param>
/// <param name="BytesRead">实际从文件读取的字节数，不超过调用方上限。</param>
/// <param name="Lines">按原顺序返回的尾部行。</param>
/// <param name="Truncated">是否因行数或字节上限发生截断。</param>
/// <param name="ErrorCode">失败或截断时的诊断码，取 <c>LYRE-SELF-002</c>；正常时为 <see langword="null"/>。</param>
/// <param name="Reason">失败或截断的原因。</param>
public sealed record LogTailResult(
    bool Available,
    string? LogFile,
    int BytesRead,
    IReadOnlyList<string> Lines,
    bool Truncated,
    string? ErrorCode,
    string? Reason);
