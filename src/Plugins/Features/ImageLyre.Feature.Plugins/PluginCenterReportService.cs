using ImageLyre.Contracts.Diagnostics;

namespace ImageLyre.Feature.Plugins;

/// <summary>插件中心报告服务：包装宿主自检服务与 T02 格式化器，不复制脱敏/上限/原子写规则。</summary>
/// <remarks>
/// 摘要始终不读取日志尾；支持包只有显式传入 <see cref="SelfCheckSupportPackageOptions.IncludeLogTail"/> 时才读取有界日志尾。
/// 自检服务缺失时返回不可用结果；异常由窗口按本地化提示收敛，不向窗口外抛栈。
/// </remarks>
internal sealed class PluginCenterReportService
{
    private readonly ISelfCheckDiagnostics? _selfCheck;

    /// <summary>创建一个报告服务。</summary>
    /// <param name="selfCheck">宿主自检服务；为 <see langword="null"/> 时报告能力整体不可用。</param>
    internal PluginCenterReportService(ISelfCheckDiagnostics? selfCheck)
    {
        _selfCheck = selfCheck;
    }

    /// <summary>当前报告能力是否可用。</summary>
    internal bool IsAvailable => _selfCheck is not null;

    /// <summary>生成不含日志正文的脱敏摘要文本。</summary>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>摘要文本；自检服务缺失时为 <see langword="null"/>。</returns>
    internal async Task<string?> FormatSummaryAsync(CancellationToken cancellationToken)
    {
        if (_selfCheck is null)
            return null;

        SelfCheckSnapshot snapshot = await _selfCheck.CaptureAsync(cancellationToken).ConfigureAwait(false);
        return SelfCheckReportFormatter.FormatSummaryText(snapshot);
    }

    /// <summary>生成支持包预览；只有显式勾选日志尾时才读取有界日志。</summary>
    /// <param name="options">支持包选项。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>支持包预览；自检服务缺失时为 <see langword="null"/>。</returns>
    internal async Task<SelfCheckSupportPackagePreview?> PreviewAsync(
        SelfCheckSupportPackageOptions options,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (_selfCheck is null)
            return null;

        SelfCheckSnapshot snapshot = await _selfCheck.CaptureAsync(cancellationToken).ConfigureAwait(false);
        LogTailResult? tail = null;
        if (options.IncludeLogTail)
        {
            tail = await _selfCheck.ReadRecentLogAsync(
                options.MaxLogLines,
                options.MaxLogBytes,
                cancellationToken).ConfigureAwait(false);
        }

        return SelfCheckReportFormatter.PreviewSupportPackage(snapshot, tail, options);
    }

    /// <summary>把已预览的支持包原子写入输出目录。</summary>
    /// <param name="preview">已生成的预览。</param>
    /// <param name="outputDirectory">输出目录。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>写出结果；失败通过结果返回而不抛栈。</returns>
    internal Task<SelfCheckReportWriteResult> ExportAsync(
        SelfCheckSupportPackagePreview preview,
        string outputDirectory,
        CancellationToken cancellationToken) =>
        SelfCheckReportFormatter.WriteSupportPackageAsync(preview, outputDirectory, cancellationToken);
}
