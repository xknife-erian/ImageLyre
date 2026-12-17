namespace ImageLyre.Contracts.Diagnostics;

/// <summary>启动失败载荷的 schema 标识。</summary>
public static class StartupPayloadSchema
{
    /// <summary>当前启动载荷 schema 版本。</summary>
    public const string Version = "lyre.startup/v1";
}

/// <summary>固定文件 <c>startup-last.json</c> 承载的最后一次启动载荷。</summary>
/// <remarks>
/// <para>
/// 载荷用于把一次启动的步骤结果、根因、实际日志目录、报告路径与构建哈希交给 Welcome、启动画面与
/// CLI 失败面；它不作为运行时服务的第二套启动报告来源，自检报告消费的是
/// <see cref="SelfCheckSnapshot"/> 的脱敏投影。
/// </para>
/// <para>
/// 写入必须原子，失败不得反噬启动；读取失败由失败面显示最小原因与日志目录。
/// </para>
/// </remarks>
public sealed record StartupPayload
{
    /// <summary>载荷 schema 版本。</summary>
    public string Schema { get; init; } = StartupPayloadSchema.Version;

    /// <summary>本次启动标识。</summary>
    public string LaunchId { get; init; } = string.Empty;

    /// <summary>启动结果的采样时刻。</summary>
    public DateTimeOffset CapturedAt { get; init; }

    /// <summary>本次启动是否成功。</summary>
    public bool Success { get; init; }

    /// <summary>根因异常类型；无失败时为 <see langword="null"/>。</summary>
    public string? RootCauseType { get; init; }

    /// <summary>根因消息；无失败时为 <see langword="null"/>。</summary>
    public string? RootCauseMessage { get; init; }

    /// <summary>首个失败步骤标识；无失败时为 <see langword="null"/>。</summary>
    public string? FailedStepId { get; init; }

    /// <summary>宿主实际使用的日志目录。</summary>
    public string? LogDirectory { get; init; }

    /// <summary>日志目录回退到临时目录时的原因；未回退时为 <see langword="null"/>。</summary>
    public string? LogDirectoryFallbackReason { get; init; }

    /// <summary>最后一次启动报告的路径。</summary>
    public string? StartupReportPath { get; init; }

    /// <summary>构建哈希。</summary>
    public string? BuildHash { get; init; }

    /// <summary>Welcome 会话标识；没有时为 <see langword="null"/>。</summary>
    public string? SessionId { get; init; }

    /// <summary>启动步骤投影。</summary>
    public IReadOnlyList<StartupStepSnapshot> Steps { get; init; } = [];

    /// <summary>启动期的结构化问题。</summary>
    public IReadOnlyList<SelfCheckIssue> Issues { get; init; } = [];
}
