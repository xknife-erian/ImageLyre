using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using ImageLyre.Contracts;
using ImageLyre.Contracts.Diagnostics;
using ImageLyre.Contracts.Governance;

namespace ImageLyre.UI.Desktop.PluginCenter;

/// <summary>插件中心内容提供者缺席或打开失败时的最小宿主兜底窗口。</summary>
/// <remarks>
/// 本窗口只提供同入口的最小诊断占位，不实现 T05 的插件中心页面；它读取治理快照与保护策略，并在可用时读取一次自检快照。
/// 窗口在 UI 线程创建、显示与关闭，所有者由调用方提供；关闭后由宿主丢弃引用。
/// </remarks>
internal sealed class PluginCenterFallbackWindow : Window
{
    private readonly TextBlock _selfCheckText;
    private readonly ISelfCheckDiagnostics? _selfCheck;
    private bool _selfCheckCaptured;

    /// <summary>创建最小兜底窗口并填充同步摘要。</summary>
    /// <param name="governance">宿主只读治理快照。</param>
    /// <param name="policy">宿主保护策略。</param>
    /// <param name="selfCheck">自检服务；缺失时为 <see langword="null"/>。</param>
    /// <param name="localization">本地化服务。</param>
    /// <param name="reason">打开失败原因；没有异常时为空。</param>
    internal PluginCenterFallbackWindow(
        IPluginGovernance governance,
        IPluginProtectionPolicy policy,
        ISelfCheckDiagnostics? selfCheck,
        ILocalizationService localization,
        string? reason)
    {
        ArgumentNullException.ThrowIfNull(governance);
        ArgumentNullException.ThrowIfNull(policy);
        ArgumentNullException.ThrowIfNull(localization);

        _selfCheck = selfCheck;
        Title = "插件中心";
        Width = 560;
        MinHeight = 320;
        CanResize = true;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        PluginSnapshot snapshot = governance.Snapshot;
        int failedCount = snapshot.Plugins.Count(plugin => plugin.State == "Failed");
        var panel = new StackPanel
        {
            Margin = new Thickness(24),
            Spacing = 10,
        };
        panel.Children.Add(new TextBlock
        {
            Text = "插件中心内容提供者不可用，当前显示宿主兜底诊断。",
            FontSize = 18,
            FontWeight = FontWeight.SemiBold,
            TextWrapping = TextWrapping.Wrap,
        });
        if (!string.IsNullOrWhiteSpace(reason))
        {
            panel.Children.Add(new TextBlock
            {
                Text = $"打开失败原因：{reason}",
                TextWrapping = TextWrapping.Wrap,
            });
        }

        panel.Children.Add(new TextBlock
        {
            Text = $"插件：{snapshot.Plugins.Count} 个，失败 {failedCount} 个；限制模式：{(snapshot.Restricted.IsRestricted ? "是" : "否")}",
            TextWrapping = TextWrapping.Wrap,
        });
        panel.Children.Add(new TextBlock
        {
            Text = $"保护策略：{policy.PolicyVersion}；受保护 {policy.ProtectedPlugins.Count} 个，启动关键 {policy.CriticalPlugins.Count} 个",
            TextWrapping = TextWrapping.Wrap,
        });
        _selfCheckText = new TextBlock
        {
            Text = selfCheck is null ? "自检：不可用（宿主未提供 ISelfCheckDiagnostics）。" : "自检：读取中…",
            TextWrapping = TextWrapping.Wrap,
        };
        panel.Children.Add(_selfCheckText);

        var closeButton = new Button
        {
            Content = "关闭",
            HorizontalAlignment = HorizontalAlignment.Right,
        };
        closeButton.Click += (_, _) => Close();
        panel.Children.Add(closeButton);
        Content = panel;

        _ = localization;
    }

    /// <summary>在窗口显示前读取一次自检摘要；失败只显示不可用，不阻断兜底窗口。</summary>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>读取完成的任务。</returns>
    internal async Task InitializeAsync(CancellationToken cancellationToken)
    {
        if (_selfCheck is null || _selfCheckCaptured)
            return;

        _selfCheckCaptured = true;
        try
        {
            SelfCheckSnapshot snapshot = await _selfCheck.CaptureAsync(cancellationToken).ConfigureAwait(true);
            _selfCheckText.Text =
                $"自检：{snapshot.Issues.Count} 个问题；日志目录：{snapshot.LogDirectory ?? "不可用"}；最近日志：{snapshot.RecentLogFile ?? "不可用"}";
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _selfCheckText.Text = $"自检：不可用（{ex.Message}）";
        }
    }
}
