using ImageLyre.Bootstrap.Diagnostics;
using ImageLyre.Contracts.Diagnostics;

namespace ImageLyre.Bootstrap.Startup;

/// <summary>把启动报告与自检选项组合成固定启动失败载荷；不写文件、不改变宿主状态。</summary>
/// <remarks>
/// 载荷生成只做纯映射，写入与失败隔离由 <see cref="AppBootstrapService"/> 或组合根负责；根因取异常链的最内层异常，
/// 失败步骤取报告中第一条 Failed 记录。成功时由调用方决定是否生成已完成载荷。
/// </remarks>
internal static class StartupPayloadComposer
{
    /// <summary>生成一次启动失败载荷。</summary>
    /// <param name="report">当前启动报告。</param>
    /// <param name="options">宿主自检与启动载荷共享选项。</param>
    /// <param name="error">导致启动失败的异常。</param>
    /// <returns>可直接交给 <see cref="StartupPayloadStore"/> 的失败载荷。</returns>
    /// <exception cref="ArgumentNullException">任一参数为 <see langword="null"/>。</exception>
    internal static StartupPayload CreateFailure(
        StartupReport report,
        SelfCheckDiagnosticsOptions options,
        Exception error)
    {
        ArgumentNullException.ThrowIfNull(report);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(error);

        Exception rootCause = error.GetBaseException();
        return new StartupPayload
        {
            LaunchId = string.IsNullOrWhiteSpace(options.LaunchId)
                ? Guid.NewGuid().ToString("N")
                : options.LaunchId,
            CapturedAt = DateTimeOffset.UtcNow,
            Success = false,
            RootCauseType = rootCause.GetType().Name,
            RootCauseMessage = rootCause.Message,
            FailedStepId = report.Records.FirstOrDefault(record => record.Outcome == StepOutcome.Failed)?.Id,
            LogDirectory = options.LogDirectory,
            LogDirectoryFallbackReason = options.LogDirectoryUnavailableReason,
            StartupReportPath = options.StartupReportPath,
            BuildHash = options.BuildHash,
            SessionId = options.SessionId,
            Steps =
            [
                .. report.Records.Select(record => new StartupStepSnapshot(
                    record.Id,
                    record.Group,
                    record.Phase.ToString(),
                    record.Outcome.ToString(),
                    record.Elapsed.TotalMilliseconds,
                    record.ErrorType,
                    record.RolledBack,
                    record.Diagnostics?.Select(diagnostic => new StartupStepDiagnostic(
                        diagnostic.Module,
                        diagnostic.Message)).ToArray() ?? [])),
            ],
        };
    }

    /// <summary>生成一次启动成功载荷，保留已完成的启动步骤供下一次失败面读取。</summary>
    /// <param name="report">当前启动报告。</param>
    /// <param name="options">宿主自检与启动载荷共享选项。</param>
    /// <returns>可交给 <see cref="StartupPayloadStore"/> 的成功载荷。</returns>
    /// <exception cref="ArgumentNullException">任一参数为 <see langword="null"/>。</exception>
    internal static StartupPayload CreateSuccess(
        StartupReport report,
        SelfCheckDiagnosticsOptions options)
    {
        ArgumentNullException.ThrowIfNull(report);
        ArgumentNullException.ThrowIfNull(options);

        return new StartupPayload
        {
            LaunchId = string.IsNullOrWhiteSpace(options.LaunchId)
                ? Guid.NewGuid().ToString("N")
                : options.LaunchId,
            CapturedAt = DateTimeOffset.UtcNow,
            Success = true,
            LogDirectory = options.LogDirectory,
            LogDirectoryFallbackReason = options.LogDirectoryUnavailableReason,
            StartupReportPath = options.StartupReportPath,
            BuildHash = options.BuildHash,
            SessionId = options.SessionId,
            Steps =
            [
                .. report.Records.Select(record => new StartupStepSnapshot(
                    record.Id,
                    record.Group,
                    record.Phase.ToString(),
                    record.Outcome.ToString(),
                    record.Elapsed.TotalMilliseconds,
                    record.ErrorType,
                    record.RolledBack,
                    record.Diagnostics?.Select(diagnostic => new StartupStepDiagnostic(
                        diagnostic.Module,
                        diagnostic.Message)).ToArray() ?? [])),
            ],
        };
    }
}
