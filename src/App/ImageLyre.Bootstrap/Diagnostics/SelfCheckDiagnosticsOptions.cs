namespace ImageLyre.Bootstrap.Diagnostics;

/// <summary>宿主向自检服务提供的真实环境与关联信息。</summary>
/// <remarks>
/// <para>
/// 这些值由组合根在启动期采集并注入，自检服务不重算默认日志目录、不读取命令行原始参数；
/// <see cref="RawArguments"/> 只用于提取无路径、无会话值的模式开关。
/// </para>
/// <para>
/// 未提供的值由服务按 BCL 宿主事实尽力补齐；采集不到时通过快照的可用性与问题条目标明原因，
/// 不用空串冒充已采集。
/// </para>
/// </remarks>
public sealed record SelfCheckDiagnosticsOptions
{
    /// <summary>宿主实际使用的日志目录，例如 <c>DefaultLogging.Initialize</c> 的返回值。</summary>
    public string? LogDirectory { get; init; }

    /// <summary>实际日志目录不可用时宿主给出的原因。</summary>
    public string? LogDirectoryUnavailableReason { get; init; }

    /// <summary>本次进程启动标识；未提供时由服务生成并在实例生命周期内固定。</summary>
    public string? LaunchId { get; init; }

    /// <summary>Welcome 会话标识；没有 Welcome 会话时为 <see langword="null"/>。</summary>
    public string? SessionId { get; init; }

    /// <summary>本次启动是否由 Welcome 会话拉起。</summary>
    public bool WelcomeSessionAssociated { get; init; }

    /// <summary>应用版本；未提供时从入口程序集读取。</summary>
    public string? AppVersion { get; init; }

    /// <summary>构建配置；未提供时从入口程序集配置属性读取。</summary>
    public string? BuildConfig { get; init; }

    /// <summary>构建哈希；未提供时尝试对入口程序集计算 SHA-256。</summary>
    public string? BuildHash { get; init; }

    /// <summary>Git 提交哈希。</summary>
    public string? GitCommit { get; init; }

    /// <summary>Git 分支。</summary>
    public string? GitBranch { get; init; }

    /// <summary>Git 信息不可用时宿主给出的原因。</summary>
    public string? GitUnavailableReason { get; init; }

    /// <summary>可执行文件路径；未提供时读取当前进程路径。</summary>
    public string? ExecutablePath { get; init; }

    /// <summary>进程启动时间。</summary>
    public DateTimeOffset? ProcessStartTime { get; init; }

    /// <summary>进程 Id。</summary>
    public int? ProcessId { get; init; }

    /// <summary>操作系统描述。</summary>
    public string? OperatingSystem { get; init; }

    /// <summary>运行时描述。</summary>
    public string? RuntimeVersion { get; init; }

    /// <summary>进程架构。</summary>
    public string? ProcessArchitecture { get; init; }

    /// <summary>工作集字节数。</summary>
    public long? WorkingSetBytes { get; init; }

    /// <summary>当前线程数。</summary>
    public int? ThreadCount { get; init; }

    /// <summary>进程原始命令行参数，仅用于提取模式开关。</summary>
    public IReadOnlyList<string>? RawArguments { get; init; }

    /// <summary>最后一次启动报告路径。</summary>
    public string? StartupReportPath { get; init; }

    /// <summary>进程入口到采集时刻的耗时覆盖值，单位毫秒；为 <see langword="null"/> 时读取 <c>StartupTiming</c>。</summary>
    public double? StartupElapsedMs { get; init; }
}
