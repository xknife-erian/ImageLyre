using ImageLyre.Bootstrap.Startup;

namespace ImageLyre.Presentation.Desktop.Startup;

/// <summary>Presentation 阶段的固定 Plan：按 splash、composition、show 三组组织桌面界面步骤。</summary>
/// <remarks>
/// <para>
/// 组间顺序由 <see cref="Create"/> 的构造参数写死，组内顺序由组自身的 Step 列表决定；<c>splash</c> 组为空，
/// 因为轻量启动画面必须在 Host 启动前出现才能让用户立刻看到反馈，它由 <see cref="DesktopStartup"/> 直接创建，
/// 不进入 Plan。这里的 splash 是启动画面，不是欢迎页；空组仍参与报告分组与顺序断言。
/// </para>
/// <para>
/// 线程：本 Plan 只在 Avalonia UI 线程上执行，步骤在构造期不碰控件，执行期才创建窗口与槽位。
/// </para>
/// </remarks>
internal static class PresentationPlan
{
    /// <summary>创建 Presentation 阶段的固定 Plan。</summary>
    /// <returns>每次调用返回一份新的、组序固定的 Plan；其中的步骤无状态。</returns>
    internal static BootstrapPlan<DesktopBootstrapContext> Create() =>
        new(
        [
            new BootstrapGroup<DesktopBootstrapContext>("splash", []),
            new BootstrapGroup<DesktopBootstrapContext>(
                "composition",
                [
                    new CreateSlotManagerStep(),
                    new InjectSlotManagerStep(),
                    new BuildShellStep(),
                    new AttachFeaturesStep(),
                ]),
            new BootstrapGroup<DesktopBootstrapContext>(
                "show",
                [
                    new ShowMainWindowStep(),
                    new CloseSplashStep(),
                ]),
        ]);
}
