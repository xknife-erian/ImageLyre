namespace ImageLyre.Contracts.Diagnostics;

/// <summary>自检快照与报告的 schema 标识。</summary>
public static class SelfCheckSchema
{
    /// <summary>当前自检快照与公共报告的 schema 版本。</summary>
    public const string Version = "lyre.selfcheck/v1";
}

/// <summary>自检诊断的封闭错误码集；自检错误不进入治理诊断。</summary>
public static class SelfCheckDiagnosticCodes
{
    /// <summary>自检快照不可用。</summary>
    public const string SnapshotUnavailable = "LYRE-SELF-001";

    /// <summary>日志不可读、不可用或被截断。</summary>
    public const string LogUnavailable = "LYRE-SELF-002";

    /// <summary>启动报告不可用。</summary>
    public const string StartupReportUnavailable = "LYRE-SELF-003";

    /// <summary>某个自检字段不可用。</summary>
    public const string FieldUnavailable = "LYRE-SELF-004";

    /// <summary>自检报告或启动载荷写出失败。</summary>
    public const string ReportWriteFailed = "LYRE-SELF-005";

    /// <summary>全部封闭错误码。</summary>
    public static IReadOnlyList<string> All { get; } =
    [
        SnapshotUnavailable,
        LogUnavailable,
        StartupReportUnavailable,
        FieldUnavailable,
        ReportWriteFailed,
    ];
}

/// <summary>一个自检字段的可用性状态。</summary>
public enum SelfCheckAvailabilityState
{
    /// <summary>字段已采集。</summary>
    Available,

    /// <summary>该字段在当前宿主形态下不适用。</summary>
    NotApplicable,

    /// <summary>字段采集失败或来源未提供。</summary>
    Unavailable,
}

/// <summary>自检字段的可用性条目，用来区分不适用与采集失败。</summary>
/// <param name="Field">字段名，例如 <c>Git</c> 或 <c>LogDirectory</c>。</param>
/// <param name="State">字段可用性状态。</param>
/// <param name="Reason">不可用或不适用时的原因；可用时为 <see langword="null"/>。</param>
public sealed record SelfCheckAvailability(
    string Field,
    SelfCheckAvailabilityState State,
    string? Reason = null);

/// <summary>自检发现的结构化问题，携带封闭诊断码、消息与字段归属。</summary>
/// <param name="Code">封闭集内的 <c>LYRE-SELF-*</c> 诊断码。</param>
/// <param name="Message">人类可读的问题说明。</param>
/// <param name="Field">关联字段名；非字段问题时为 <see langword="null"/>。</param>
public sealed record SelfCheckIssue(string Code, string Message, string? Field = null);

/// <summary>启动步骤中的一条降级诊断。</summary>
/// <param name="Module">失败的插件、模块或组件名。</param>
/// <param name="Message">失败原因。</param>
public sealed record StartupStepDiagnostic(string Module, string Message);

/// <summary>启动报告与自检报告共享的一条步骤投影。</summary>
/// <param name="Id">步骤标识。</param>
/// <param name="Group">步骤所属组。</param>
/// <param name="Phase">执行阶段，取值来自 Host/Presentation 枚举。</param>
/// <param name="Outcome">执行结局，取值来自 Completed/Aborted/Failed/Degraded 枚举。</param>
/// <param name="ElapsedMs">步骤耗时，单位毫秒。</param>
/// <param name="ErrorType">失败或降级时的异常类型名；无异常时为 <see langword="null"/>。</param>
/// <param name="RolledBack">是否已执行回滚。</param>
/// <param name="Diagnostics">降级诊断，按发生顺序排列。</param>
public sealed record StartupStepSnapshot(
    string Id,
    string Group,
    string Phase,
    string Outcome,
    double ElapsedMs,
    string? ErrorType,
    bool RolledBack,
    IReadOnlyList<StartupStepDiagnostic> Diagnostics);

/// <summary>宿主自检的结构化只读快照。</summary>
/// <remarks>
/// <para>
/// 快照是宿主进程内的结构化事实，不作为 CLI/Agent 的公共输出；对外输出必须经
/// <see cref="SelfCheckReportFormatter"/> 脱敏为摘要或支持包。字段缺失时由 <see cref="Availability"/> 与
/// <see cref="Issues"/> 标明不可用原因，不用空串冒充已采集。
/// </para>
/// <para>
/// 模式开关只保留无路径、无会话值的参数；原始命令行参数不进入快照。
/// </para>
/// </remarks>
public sealed record SelfCheckSnapshot
{
    /// <summary>快照 schema 版本。</summary>
    public string SchemaVersion { get; init; } = SelfCheckSchema.Version;

    /// <summary>采集时刻。</summary>
    public DateTimeOffset CapturedAt { get; init; }

    /// <summary>本次进程启动标识，用于关联同一启动的载荷与报告。</summary>
    public string LaunchId { get; init; } = string.Empty;

    /// <summary>Welcome 会话标识；没有 Welcome 会话时为 <see langword="null"/>。</summary>
    public string? SessionId { get; init; }

    /// <summary>本次启动是否由 Welcome 会话拉起。</summary>
    public bool WelcomeSessionAssociated { get; init; }

    /// <summary>应用版本。</summary>
    public string AppVersion { get; init; } = string.Empty;

    /// <summary>构建配置，例如 Debug 或 Release。</summary>
    public string BuildConfig { get; init; } = string.Empty;

    /// <summary>构建哈希；无法取得时为 <see langword="null"/>。</summary>
    public string? BuildHash { get; init; }

    /// <summary>Git 提交哈希；无法取得时为 <see langword="null"/>。</summary>
    public string? GitCommit { get; init; }

    /// <summary>Git 分支；无法取得时为 <see langword="null"/>。</summary>
    public string? GitBranch { get; init; }

    /// <summary>操作系统描述。</summary>
    public string OsDescription { get; init; } = string.Empty;

    /// <summary>运行时描述。</summary>
    public string RuntimeVersion { get; init; } = string.Empty;

    /// <summary>进程架构。</summary>
    public string ProcessArchitecture { get; init; } = string.Empty;

    /// <summary>进程 Id。</summary>
    public int ProcessId { get; init; }

    /// <summary>进程启动时间；无法取得时为 <see langword="null"/>。</summary>
    public DateTimeOffset? ProcessStartTime { get; init; }

    /// <summary>可执行文件路径；无法取得时为 <see langword="null"/>。</summary>
    public string? ExecutablePath { get; init; }

    /// <summary>无路径、无会话值的模式开关。</summary>
    public IReadOnlyList<string> ModeSwitches { get; init; } = [];

    /// <summary>与启动报告同一时间轴的步骤投影。</summary>
    public IReadOnlyList<StartupStepSnapshot> StartupSteps { get; init; } = [];

    /// <summary>从进程入口到采集时刻的耗时，单位毫秒。</summary>
    public double StartupElapsedMs { get; init; }

    /// <summary>进程工作集字节数。</summary>
    public long WorkingSetBytes { get; init; }

    /// <summary>当前线程数。</summary>
    public int ThreadCount { get; init; }

    /// <summary>宿主实际使用的日志目录；不可用时为 <see langword="null"/>。</summary>
    public string? LogDirectory { get; init; }

    /// <summary>实际日志目录中最近的日志文件；尚未产生日志时为 <see langword="null"/>。</summary>
    public string? RecentLogFile { get; init; }

    /// <summary>最后一次启动报告的路径；未提供时为 <see langword="null"/>。</summary>
    public string? StartupReportPath { get; init; }

    /// <summary>自检问题列表。</summary>
    public IReadOnlyList<SelfCheckIssue> Issues { get; init; } = [];

    /// <summary>各字段的可用性状态。</summary>
    public IReadOnlyList<SelfCheckAvailability> Availability { get; init; } = [];
}
