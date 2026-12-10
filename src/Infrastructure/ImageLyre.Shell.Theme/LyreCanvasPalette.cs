using Avalonia.Media;
using Avalonia.Styling;

namespace ImageLyre.Shell.Theme;

/// <summary>画布台面与叠加件的颜色常量：前两枚不随主题切换，<c>surface.canvas</c> 按解析后的明暗取值。</summary>
/// <remarks>
/// <para>
/// 图像内容本身不随主题改变，因此压在图上的一对颜色两套同值：<see cref="Ink"/> 画比例尺、坐标与像素值标签，
/// <see cref="Edge"/> 做叠加件的 1px 外沿。它们不是 AtomUI 的 Token，也不进 <c>Lyre.theme.xml</c>，
/// 否则会与 <c>DESIGN-0003</c> §4.4 的「单一取值真源」冲突。
/// </para>
/// <para>
/// <c>surface.canvas</c> 同样没有对应的全局 Token：图像视口是自绘控件，按 <see cref="ThemeVariant"/> 取
/// <see cref="CanvasLight"/> 或 <see cref="CanvasDark"/>。T03 的视口接入消费本类；在那之前没有第二个消费者，
/// 本类也不缓存主题快照，避免与 AtomUI 的原子发布脱节。值来自
/// <c>docs/reference/2026-11-20-appearance/color-tokens.md</c> §2 与 §8。
/// </para>
/// </remarks>
public static class LyreCanvasPalette
{
    /// <summary>叠加件与标签的前景色，明暗同值；对 <see cref="Edge"/> 的对比度为 18.14:1。</summary>
    public static readonly Color Ink = Color.Parse("#F5F7FA");

    /// <summary>叠加件与标签的 1px 外沿色，明暗同值；保证任意图像上都有边界。</summary>
    public static readonly Color Edge = Color.Parse("#0B0D0F");

    /// <summary>亮色画布台面：图像四周的底。</summary>
    public static readonly Color CanvasLight = Color.Parse("#E8EAED");

    /// <summary>暗色画布台面：图像四周的底。</summary>
    public static readonly Color CanvasDark = Color.Parse("#0D0F11");

    /// <summary>按解析后的主题变体取画布台面色。</summary>
    /// <param name="variant">视口当前的有效变体，通常来自 <c>ActualThemeVariant</c>。</param>
    /// <returns>暗色变体返回 <see cref="CanvasDark"/>，其余返回 <see cref="CanvasLight"/>。</returns>
    /// <remarks>只接受浅色与深色两种结果；自定义变体按浅色处理，与 <c>DESIGN-0003</c> §4.6 的明暗两套模型一致。</remarks>
    public static Color Canvas(ThemeVariant variant) =>
        variant == ThemeVariant.Dark ? CanvasDark : CanvasLight;
}
