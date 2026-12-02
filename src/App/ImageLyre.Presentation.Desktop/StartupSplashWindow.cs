using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using ImageLyre.Contracts;
using ImageLyre.Presentation.Desktop.Localization;

namespace ImageLyre.Presentation.Desktop;

/// <summary>极轻量的启动画面：原生 Avalonia 窗口，只显示产品名与一行状态；失败时同一窗口显示原因与退出。</summary>
/// <remarks>
/// <para>
/// 这个窗口不是欢迎页：没有版本、介绍、AtomUI 主题控件、图标或动画，只用两个 <see cref="TextBlock"/> 与一个初始隐藏的
/// <see cref="Button"/>，在第一个 <c>await</c> 之前同步创建并挂到桌面主窗口，让用户在插件启动前立刻看到反馈。
/// 文案只使用 <c>lyre.app.product</c>、<c>lyre.app.starting</c>、<c>lyre.app.failed</c> 与 <c>lyre.app.exit</c> 四类键。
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
    private readonly Button _exitButton;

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

        _exitButton = new Button
        {
            Content = localization.Get(AppStringKeys.Exit),
            HorizontalAlignment = HorizontalAlignment.Right,
            IsVisible = false,
        };
        _exitButton.Click += (_, _) => Close();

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
                _exitButton,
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
    {
        ArgumentNullException.ThrowIfNull(exception);

        string prefix = _localization.Get(AppStringKeys.Failed);
        if (string.Equals(prefix, AppStringKeys.Failed, StringComparison.Ordinal))
            prefix = "启动失败：";

        _status.Text = $"{prefix}{exception.Message}";
        _status.Foreground = Brushes.Firebrick;
        _exitButton.IsVisible = true;

        if (!IsVisible)
            Show();
    }
}
