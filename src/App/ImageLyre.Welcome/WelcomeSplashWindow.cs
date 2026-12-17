using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Input.Platform;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;

namespace ImageLyre.Welcome;

/// <summary>Welcome 的极轻量原生启动画面：背景图、产品名、一行状态与失败时的退出按钮。</summary>
/// <remarks>
/// 不加载 AtomUI 或任何主题包，控件与样式都在构造期直接建好；背景图在构造期同步解码一次，
/// 保证首帧就有背景，不在窗口显示后再补加载。
/// </remarks>
internal sealed class WelcomeSplashWindow : Window
{
    private static readonly Uri s_backgroundUri =
        new("avares://ImageLyre.Welcome/Assets/welcome-background.png", UriKind.Absolute);

    private static readonly Color s_fallbackBackground = Color.Parse("#15171A");
    private static readonly Color s_statusForeground = Color.Parse("#D6D6D6");
    private static readonly Color s_failureForeground = Color.Parse("#FF8A80");

    private readonly TextBlock _status;
    private readonly TextBlock _detail;
    private readonly Button _exitButton;
    private readonly Button _copyButton;
    private readonly Button _openLogButton;
    private string? _failureText;
    private string? _logDirectory;

    internal WelcomeSplashWindow()
    {
        Title = "ImageLyre";
        // ponytail: 启动画面固定 640×400（行业常见 600–640×400 档），不做 DPI 或内容自适应；
        // 若要支持多尺寸/超长本地化文案，再引入尺寸策略。
        Width = 640;
        Height = 400;
        CanResize = false;
        WindowDecorations = WindowDecorations.None;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Background = new SolidColorBrush(s_fallbackBackground);

        _status = new TextBlock
        {
            Text = "正在启动…",
            TextWrapping = TextWrapping.Wrap,
            MaxWidth = 480,
            Foreground = new SolidColorBrush(s_statusForeground),
        };
        _detail = new TextBlock
        {
            TextWrapping = TextWrapping.Wrap,
            MaxWidth = 480,
            Foreground = new SolidColorBrush(s_statusForeground),
            IsVisible = false,
        };
        _exitButton = new Button
        {
            Content = "退出",
            HorizontalAlignment = HorizontalAlignment.Left,
            IsVisible = false,
            Background = new SolidColorBrush(Color.Parse("#B315171A")),
            BorderBrush = new SolidColorBrush(Color.Parse("#59FFFFFF")),
            BorderThickness = new Thickness(1),
            Foreground = Brushes.White,
            Padding = new Thickness(14, 6),
        };
        _exitButton.Click += (_, _) => Close();
        _copyButton = CreateFailureButton("复制摘要");
        _copyButton.Click += (_, _) => _ = CopySummaryAsync();
        _openLogButton = CreateFailureButton("打开日志");
        _openLogButton.Click += (_, _) => OpenLogDirectory();
        ApplyFailureButtonStyle(_exitButton);

        var content = new StackPanel
        {
            Margin = new Thickness(32),
            Spacing = 10,
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Bottom,
            Children =
            {
                new TextBlock
                {
                    Text = "ImageLyre",
                    FontSize = 22,
                    FontWeight = FontWeight.SemiBold,
                    Foreground = Brushes.White,
                },
                _status,
                _detail,
                new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Spacing = 8,
                    Children =
                    {
                        _copyButton,
                        _openLogButton,
                        _exitButton,
                    },
                },
            },
        };

        var grid = new Grid();
        grid.Children.Add(new Image
        {
            Source = TryLoadBackground(),
            Stretch = Stretch.UniformToFill,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Stretch,
        });
        grid.Children.Add(new Border
        {
            Background = CreateOverlayBrush(),
            IsHitTestVisible = false,
        });
        grid.Children.Add(content);

        Content = grid;
    }

    internal void SetStatus(string text)
    {
        _status.Text = text;
        Console.Error.WriteLine($"欢迎：画面={text}");
    }

    internal void ShowFailure(string reason, string? detail = null, string? logDirectory = null)
    {
        _status.Text = reason;
        _status.Foreground = new SolidColorBrush(s_failureForeground);
        _failureText = string.IsNullOrWhiteSpace(detail) ? reason : $"{reason}{Environment.NewLine}{detail}";
        _detail.Text = detail ?? "启动载荷不可用。";
        _detail.IsVisible = true;
        _logDirectory = logDirectory;
        _copyButton.IsVisible = true;
        _openLogButton.IsVisible = !string.IsNullOrWhiteSpace(logDirectory);
        _exitButton.IsVisible = true;
        ArmSmokeCloseOnFailure();
    }

    private static Button CreateFailureButton(string text) =>
        new()
        {
            Content = text,
            HorizontalAlignment = HorizontalAlignment.Left,
            IsVisible = false,
            Background = new SolidColorBrush(Color.Parse("#B315171A")),
            BorderBrush = new SolidColorBrush(Color.Parse("#59FFFFFF")),
            BorderThickness = new Thickness(1),
            Foreground = Brushes.White,
            Padding = new Thickness(14, 6),
        };

    // 本进程不加载任何主题包，按钮的默认模板也不存在；这里给一个最小边框模板，
    // 深色半透明底 + 1px 浅边，适配背景图上的失败态。
    private static void ApplyFailureButtonStyle(Button button)
    {
        button.Template = new FuncControlTemplate<Button>(
            (source, _) => new Border
            {
                Background = source.Background,
                BorderBrush = source.BorderBrush,
                BorderThickness = source.BorderThickness,
                CornerRadius = new CornerRadius(4),
                Padding = source.Padding,
                Child = new TextBlock
                {
                    Text = source.Content?.ToString() ?? string.Empty,
                    Foreground = source.Foreground,
                },
            });
    }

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
            Console.Error.WriteLine($"欢迎：复制失败摘要失败：{ex.GetType().Name}：{ex.Message}");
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
            Console.Error.WriteLine($"欢迎：打开日志目录失败：{ex.GetType().Name}：{ex.Message}");
        }
    }

    // ponytail: 资源缺失/解码异常只回退纯色，不写日志、不阻塞启动；换资源格式或需要现场诊断时再评估是否上报。
    // 背景只在构造期解码一次，避免首帧后补加载导致闪白。
    /// <summary>加载窗口背景；资源缺失或解码失败时返回 <see langword="null"/>，由纯色底兜底。</summary>
    /// <returns>解码后的背景位图；失败时为 <see langword="null"/>。</returns>
    private static Bitmap? TryLoadBackground()
    {
        try
        {
            using Stream stream = AssetLoader.Open(s_backgroundUri);
            return new Bitmap(stream);
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>底部更深的黑色渐变遮罩，保证左下角白色文字在浅色纹理上仍可读。</summary>
    /// <returns>透明到约 69% 黑的纵向渐变画刷。</returns>
    private static LinearGradientBrush CreateOverlayBrush() =>
        // ponytail: 顶部透明、55% 处约 22% 黑、底部约 69% 黑；既保留中部纹理，又保证左下白字可读。
        // 换更亮/更暗的背景图时再调这三个 alpha，不要把遮罩重新压回旧版的 0x66/0xD9。
        new()
        {
            StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
            EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
            GradientStops = new GradientStops
            {
                new GradientStop(Color.FromArgb(0x00, 0, 0, 0), 0),
                new GradientStop(Color.FromArgb(0x38, 0, 0, 0), 0.55),
                new GradientStop(Color.FromArgb(0xB0, 0, 0, 0), 1),
            },
        };

    /// <summary>只有失败态才自动关闭，正常路径必须等 READY，避免 1500ms smoke 设置提前关掉启动画面。</summary>
    private void ArmSmokeCloseOnFailure()
    {
        if (!int.TryParse(Environment.GetEnvironmentVariable("LYRE_SMOKE_CLOSE_MS"), out int delay) || delay <= 0)
            return;

        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(delay) };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            Close();
        };
        timer.Start();
    }
}
