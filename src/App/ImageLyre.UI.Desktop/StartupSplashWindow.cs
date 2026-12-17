using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Layout;
using Avalonia.Media;
using ImageLyre.Bootstrap.Welcome;
using ImageLyre.Contracts;
using ImageLyre.UI.Desktop.Localization;

namespace ImageLyre.UI.Desktop;

/// <summary>极轻量的启动画面：原生 Avalonia 窗口，只显示产品名与一行状态；失败时同一窗口显示原因与退出。</summary>
/// <remarks>
/// <para>
/// 这个窗口不是欢迎页：没有版本、介绍、AtomUI 主题控件、图标或动画，只用少量 <see cref="TextBlock"/> 与初始隐藏的
/// 失败操作按钮，在第一个 <c>await</c> 之前同步创建并挂到桌面主窗口，让用户在插件启动前立刻看到反馈。
/// 状态文案使用 <c>lyre.app.product</c>、<c>lyre.app.starting</c>、<c>lyre.app.failed</c> 与 <c>lyre.app.exit</c>，
/// 失败摘要与日志操作沿用本地失败面的最小中文提示。
/// </para>
/// <para>
/// 线程与生命周期：构造、<see cref="ShowFailure"/> 与关闭都必须在 Avalonia UI 线程执行；壳窗口显示后由
/// <see cref="Startup.PresentationPlan"/> 的关闭步骤关闭。失败时复用本实例，不另建窗口。语言切换不要求刷新本窗口。
/// </para>
/// </remarks>
public sealed class StartupSplashWindow : Window
{
    private readonly ILocalizationService _localization;
    private readonly TextBlock _status;
    private readonly TextBlock _detail;
    private readonly Button _exitButton;
    private readonly Button _copyButton;
    private readonly Button _openLogButton;
    private string? _failureText;
    private string? _logDirectory;

    /// <summary>创建一个只显示产品名与启动状态的轻量窗口。</summary>
    /// <param name="localization">文案服务，窗口只使用产品名、启动中、失败与退出四类键。</param>
    /// <exception cref="ArgumentNullException"><paramref name="localization"/> 为 <see langword="null"/>。</exception>
    public StartupSplashWindow(ILocalizationService localization)
    {
        ArgumentNullException.ThrowIfNull(localization);

        _localization = localization;
        string product = localization.Get(AppStringKeys.Product);

        Title = product;
        Width = 360;
        Height = 140;
        CanResize = false;
        WindowDecorations = Avalonia.Controls.WindowDecorations.None;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Background = Brushes.White;

        _status = new TextBlock
        {
            Text = localization.Get(AppStringKeys.Starting),
            TextWrapping = TextWrapping.Wrap,
        };
        _detail = new TextBlock
        {
            TextWrapping = TextWrapping.Wrap,
            IsVisible = false,
        };

        _exitButton = new Button
        {
            Content = localization.Get(AppStringKeys.Exit),
            HorizontalAlignment = HorizontalAlignment.Right,
            IsVisible = false,
        };
        _exitButton.Click += (_, _) => Close();
        _copyButton = new Button
        {
            Content = "复制摘要",
            IsVisible = false,
        };
        _copyButton.Click += (_, _) => _ = CopySummaryAsync();
        _openLogButton = new Button
        {
            Content = "打开日志",
            IsVisible = false,
        };
        _openLogButton.Click += (_, _) => OpenLogDirectory();

        Content = new StackPanel
        {
            Margin = new Thickness(20),
            Spacing = 12,
            Children =
            {
                new TextBlock
                {
                    Text = product,
                    FontSize = 20,
                    FontWeight = FontWeight.SemiBold,
                },
                _status,
                _detail,
                new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Spacing = 8,
                    HorizontalAlignment = HorizontalAlignment.Right,
                    Children =
                    {
                        _copyButton,
                        _openLogButton,
                        _exitButton,
                    },
                },
            },
        };
    }

    /// <summary>失败时当前显示的状态文本，供启动日志记录。</summary>
    internal string StatusText => _status.Text ?? string.Empty;

    /// <summary>把同一窗口转为失败提示：状态行改为原因，并显示退出按钮。</summary>
    /// <param name="exception">启动期异常，不得为 <see langword="null"/>。</param>
    /// <exception cref="ArgumentNullException"><paramref name="exception"/> 为 <see langword="null"/>。</exception>
    /// <remarks>
    /// 失败前缀经 <see cref="ILocalizationService.Get"/> 取 <c>lyre.app.failed</c>；缺键时退回中文「启动失败：」，
    /// 异常消息始终保留。这里不重建窗口，也不显示版本或介绍。
    /// </remarks>
    public void ShowFailure(Exception exception)
        => ShowFailure(exception, logDirectory: null, fallbackReason: null);

    /// <summary>把同一窗口转为失败提示，并接收宿主给出的实际日志目录与回退原因。</summary>
    /// <param name="exception">启动期异常，不得为 <see langword="null"/>。</param>
    /// <param name="logDirectory">宿主实际使用的日志目录；为 <see langword="null"/> 时读取启动载荷中的值。</param>
    /// <param name="fallbackReason">日志目录回退原因；为 <see langword="null"/> 时读取启动载荷中的值。</param>
    /// <exception cref="ArgumentNullException"><paramref name="exception"/> 为 <see langword="null"/>。</exception>
    public void ShowFailure(Exception exception, string? logDirectory, string? fallbackReason = null)
    {
        ArgumentNullException.ThrowIfNull(exception);

        string prefix = _localization.Get(AppStringKeys.Failed);
        if (string.Equals(prefix, AppStringKeys.Failed, StringComparison.Ordinal))
            prefix = "启动失败：";

        WelcomeStartupSummary summary = WelcomeProtocol.ReadStartupSummary();
        string? actualLogDirectory = string.IsNullOrWhiteSpace(logDirectory)
            ? summary.LogDirectory
            : logDirectory;
        string? actualFallbackReason = string.IsNullOrWhiteSpace(fallbackReason)
            ? summary.LogDirectoryFallbackReason
            : fallbackReason;
        string detail = ComposeFailureDetail(summary, actualLogDirectory, actualFallbackReason);
        _failureText = $"{prefix}{exception.Message}{Environment.NewLine}{detail}";
        _status.Text = $"{prefix}{exception.Message}";
        _status.Foreground = Brushes.Firebrick;
        _detail.Text = detail;
        _detail.IsVisible = true;
        _logDirectory = actualLogDirectory;
        _copyButton.IsVisible = true;
        _openLogButton.IsVisible = !string.IsNullOrWhiteSpace(actualLogDirectory);
        _exitButton.IsVisible = true;

        if (!IsVisible)
            Show();
    }

    internal static string ComposeFailureDetail(
        WelcomeStartupSummary summary,
        string? logDirectory = null,
        string? fallbackReason = null)
        => WelcomeProtocol.FormatFailureDetail(summary, logDirectory, fallbackReason);

    private async Task CopySummaryAsync()
    {
        if (string.IsNullOrWhiteSpace(_failureText))
            return;

        try
        {
            var clipboard = TopLevel.GetTopLevel(this)?.Clipboard;
            if (clipboard is not null)
                await clipboard.SetTextAsync(_failureText);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"启动画面：复制失败摘要失败：{ex.GetType().Name}：{ex.Message}");
        }
    }

    private void OpenLogDirectory()
    {
        if (string.IsNullOrWhiteSpace(_logDirectory))
            return;

        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = _logDirectory,
                UseShellExecute = true,
            });
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"启动画面：打开日志目录失败：{ex.GetType().Name}：{ex.Message}");
        }
    }
}
