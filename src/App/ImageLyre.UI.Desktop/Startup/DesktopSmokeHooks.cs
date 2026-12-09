using System.Globalization;
using Avalonia.Controls;
using Avalonia.Threading;
using ImageLyre.Contracts.Governance;

namespace ImageLyre.UI.Desktop.Startup;

/// <summary>桌面宿主级冒烟回调：靠环境变量驱动窗口自关与治理快照输出，挂在 PresentationPlan 之外。</summary>
/// <remarks>
/// <para>
/// 两个回调都不进入 Plan：它们是 M1 的测试脚手架，不是产品启动语义。菜单展开与语言切换已由
/// <c>UnitTest.ImageLyre.UI.Headless</c> 的 headless 测试替代（PLAN-0005 T03）；关窗按计划保留，
/// 治理钩子保留到 G2 面板有自动化。环境变量缺失或取值非法时回调什么都不做，不改变正常启动路径。
/// </para>
/// <para>
/// 线程：两个回调都由 <see cref="DesktopStartup"/> 在 Avalonia UI 线程上调用，内部再用 <see cref="Dispatcher.UIThread"/> 的
/// 后台优先级排队，避免与窗口首次显示的布局争抢同一帧。
/// </para>
/// </remarks>
internal static class DesktopSmokeHooks
{
    /// <summary>按 <c>LYRE_SMOKE_GOVERNANCE=1</c> 约定在主窗体显示后打印治理快照的条目数、受限状态与诊断数。</summary>
    /// <param name="governance">本次启动共用的治理实例，与面板和 CLI 读同一份快照。</param>
    /// <remarks>
    /// 存在的理由：G2 治理面板是否真的渲染出全部条目需要一个可断言的出口；治理自动化另立任务前保留本钩子，
    /// 读的是同一实例的快照，面板与它不一致就说明面板自己缓存了一份数据。
    /// </remarks>
    internal static void Governance(IPluginGovernance governance)
    {
        ArgumentNullException.ThrowIfNull(governance);

        if (!string.Equals(Environment.GetEnvironmentVariable("LYRE_SMOKE_GOVERNANCE"), "1", StringComparison.Ordinal))
            return;

        // ponytail: 治理钩子保留到 G2 面板有自动化（PLAN-0005 T03），届时与 smoke-g2 的断言一起删除。
        Dispatcher.UIThread.Post(
            () =>
            {
                try
                {
                    PluginSnapshot snapshot = governance.Snapshot;
                    Console.Error.WriteLine(
                        $"冒烟：治理条目={snapshot.Plugins.Count}，受限={snapshot.Restricted.IsRestricted}，诊断={snapshot.Diagnostics.Count}");
                }
                catch (Exception ex)
                {
                    Console.Error.WriteLine($"冒烟：治理快照读取失败：{ex.GetType().Name}：{ex.Message}");
                    Environment.ExitCode = 1;
                }
            },
            DispatcherPriority.Background);
    }

    /// <summary>按 <c>LYRE_SMOKE_CLOSE_MS</c> 约定在窗口打开后定时关闭它。</summary>
    /// <param name="window">要监听的窗口；主窗体与失败时的启动画面共用这一方法。</param>
    /// <remarks>
    /// 环境变量缺失、不是整数或不为正数时什么都不做；窗口已经可见时立即启动定时器，否则等 <c>Opened</c>。
    /// 定时器只在 UI 线程上创建与启动，同一窗口只启动一次。
    /// </remarks>
    internal static void CloseAfterDelay(Window window)
    {
        ArgumentNullException.ThrowIfNull(window);

        string? raw = Environment.GetEnvironmentVariable("LYRE_SMOKE_CLOSE_MS");
        if (!int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out int delay) || delay <= 0)
            return;

        bool started = false;

        void StartTimer()
        {
            if (started)
                return;

            started = true;
            var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(delay) };
            timer.Tick += (_, _) =>
            {
                timer.Stop();
                window.Close();
            };
            timer.Start();
        }

        // ponytail: 按 T03 计划保留 CLOSE_MS，供 smoke-m1/smoke-g2 的桌面进程自动关窗；等两条脚本不再需要自动关窗时删除。
        if (window.IsVisible)
            StartTimer();
        else
            window.Opened += (_, _) => StartTimer();
    }
}
