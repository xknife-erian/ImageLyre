using AtomUI;
using AtomUI.DesignLanguages.AntDesign;
using AtomUI.Desktop.Controls;
using AtomUI.Desktop.Controls.Themes.AntDesign;
using Avalonia;
using Avalonia.Headless;

namespace ImageLyre.Module.Shell.Tests;

/// <summary>壳模块 headless 按键测试用的最小 Avalonia Application。</summary>
/// <remarks>AtomUI 的源生成器要求 Application 为 partial；本类型不注册任何产品或启动逻辑。</remarks>
public sealed partial class ShellHeadlessApplication : Application
{
}

/// <summary>把 AtomUI 桌面控件与 Ant Design 设计语言组合到 headless 平台，供真实 <see cref="ShellWindow"/> 测试启动。</summary>
public static class ShellHeadlessAppBuilder
{
    /// <summary>构建 headless 测试应用。</summary>
    /// <returns>已接入 AtomUI 主题与 headless 平台的构建器。</returns>
    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<ShellHeadlessApplication>()
            .UseAtomUI(builder =>
            {
                builder.UseDesktopControls();
                builder.UseAntDesign(language => language.AddDesktopControls());
            })
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = true });
}

/// <summary>在每个用例独立的 headless 会话与 UI 线程上执行测试体。</summary>
public abstract class ShellHeadlessUiTestBase
{
    /// <summary>在独立 headless 会话中执行测试体。</summary>
    /// <param name="action">在 Avalonia UI 线程上执行的测试体。</param>
    /// <returns>测试体完成的任务；异常原样抛给 xunit。</returns>
    /// <exception cref="ArgumentNullException"><paramref name="action"/> 为 <see langword="null"/>。</exception>
    protected static Task RunOnHeadlessUiAsync(Action action)
    {
        ArgumentNullException.ThrowIfNull(action);

        // 会话的启动、等待与释放都放在线程池线程，避免 Dispatch 完成回调在 Dispatcher 线程上同步续行后自锁。
        return Task.Run(() =>
        {
            using var session = HeadlessUnitTestSession.StartNew(typeof(ShellHeadlessAppBuilder));

            session.Dispatch(action, CancellationToken.None).GetAwaiter().GetResult();
        });
    }
}
