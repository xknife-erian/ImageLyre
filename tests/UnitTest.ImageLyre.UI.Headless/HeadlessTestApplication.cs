using AtomUI;
using Avalonia;
using Avalonia.Headless;
using ImageLyre.UI.Desktop;

namespace ImageLyre.UI.Headless.Tests;

/// <summary>headless 测试用的最小 Avalonia Application；不需要窗口生命周期，也不承载产品启动逻辑。</summary>
/// <remarks>
/// AtomUI 的源生成器要求 Application 为 partial，才能补齐本地化与启动图宿主；
/// 本类型只作为 <see cref="HeadlessTestAppBuilder"/> 的宿主类型，不注册任何服务或窗口。
/// </remarks>
public sealed partial class HeadlessTestApplication : Application
{
}

/// <summary>把桌面启动使用的 AtomUI 配置与 headless 平台组合起来，供 <c>HeadlessUnitTestSession</c> 启动。</summary>
/// <remarks>
/// <para>
/// 主题与设计语言直接复用 <see cref="DesktopEntry.ConfigureAtomUI"/>，不在这里重复
/// <c>UseDesktopControls</c>/<c>UseAntDesign</c>，避免测试与桌面启动的主题配置漂移。
/// </para>
/// <para>
/// 不要改用 <c>UseAtomUIPlatformDetect</c>：Windows 上它会选择 Win32 后端，与 headless 平台冲突。
/// </para>
/// </remarks>
public static class HeadlessTestAppBuilder
{
    /// <summary>构建 headless 测试应用。</summary>
    /// <returns>已经接入 AtomUI 主题与 headless 平台的构建器。</returns>
    /// <remarks>
    /// <c>UseHeadlessDrawing=true</c> 不启动 Skia 渲染；本工程只断言控件树与文案，不做截图或像素断言。
    /// 需要真实渲染时改为 false，并在 README 记录新的渲染前置。
    /// </remarks>
    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<HeadlessTestApplication>()
            .UseAtomUI(DesktopEntry.ConfigureAtomUI)
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = true });
}
