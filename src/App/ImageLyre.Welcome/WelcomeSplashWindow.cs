using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;

namespace ImageLyre.Welcome;

/// <summary>Welcome 的极轻量原生启动画面：产品名、一行状态与失败时的退出按钮。</summary>
internal sealed class WelcomeSplashWindow : Window
{
    private readonly TextBlock _status;
    private readonly Button _exitButton;

    internal WelcomeSplashWindow()
    {
        Title = "ImageLyre";
        Width = 360;
        Height = 180;
        CanResize = false;
        WindowDecorations = WindowDecorations.None;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Background = Brushes.White;

        _status = new TextBlock
        {
            Text = "正在启动…",
            TextWrapping = TextWrapping.Wrap,
        };
        _exitButton = new Button
        {
            Content = "退出",
            HorizontalAlignment = HorizontalAlignment.Right,
            IsVisible = false,
        };
        // 本进程不加载任何主题包，按钮的默认模板也不存在；这里给一个最小边框模板，
        // 外观按系统默认的灰底细边框处理，只为失败态提供一个可点的退出入口。
        _exitButton.Template = new FuncControlTemplate<Button>(
            (_, _) => new Border
            {
                Background = Brushes.LightGray,
                BorderBrush = Brushes.Gray,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(2),
                Padding = new Thickness(12, 4),
                Child = new ContentPresenter { Content = "退出" },
            });
        _exitButton.Click += (_, _) => Close();

        Content = new StackPanel
        {
            Margin = new Thickness(20),
            Spacing = 12,
            Children =
            {
                new TextBlock
                {
                    Text = "ImageLyre",
                    FontSize = 20,
                    FontWeight = FontWeight.SemiBold,
                },
                _status,
                _exitButton,
            },
        };
    }

    internal void SetStatus(string text)
    {
        _status.Text = text;
        Console.Error.WriteLine($"欢迎：画面={text}");
    }

    internal void ShowFailure(string reason)
    {
        _status.Text = reason;
        _status.Foreground = Brushes.Firebrick;
        _exitButton.IsVisible = true;
        ArmSmokeCloseOnFailure();
    }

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
