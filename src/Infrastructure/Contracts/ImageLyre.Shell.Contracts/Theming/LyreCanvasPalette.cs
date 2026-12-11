namespace ImageLyre.Shell.Contracts.Theming;

/// <summary>画布台面与叠加件的 ARGB 常量，不依赖任何 UI 框架类型。</summary>
/// <remarks>
/// <para>
/// 图像内容不随主题改变，因此压在图上的一对颜色两套同值：<see cref="Ink"/> 画比例尺、坐标与像素值标签，
/// <see cref="Edge"/> 做叠加件的 1px 外沿。它们没有对应的 AtomUI Token，也不进 <c>Lyre.theme.xml</c>，
/// 否则会与「单一取值真源」冲突。
/// </para>
/// <para>
/// <c>surface.canvas</c> 同样没有全局 Token：视口自绘控件按解析后的明暗在 <see cref="CanvasLight"/> 与
/// <see cref="CanvasDark"/> 之间取值。契约层只给 <see cref="uint"/>，Avalonia 消费方用
/// <c>Color.FromUint32</c> 转成画刷；这样契约工程仍不引用 Avalonia 与 AtomUI。
/// 值来自 <c>docs/reference/2026-11-20-appearance/color-tokens.md</c> §2 与 §8。
/// </para>
/// </remarks>
public static class LyreCanvasPalette
{
    /// <summary>叠加件与标签的前景色，明暗同值；对 <see cref="Edge"/> 的对比度为 18.14:1。</summary>
    public const uint Ink = 0xFFF5F7FA;

    /// <summary>叠加件与标签的 1px 外沿色，明暗同值；保证任意图像上都有边界。</summary>
    public const uint Edge = 0xFF0B0D0F;

    /// <summary>亮色画布台面：图像四周的底。</summary>
    public const uint CanvasLight = 0xFFE8EAED;

    /// <summary>暗色画布台面：图像四周的底。</summary>
    public const uint CanvasDark = 0xFF0D0F11;
}
