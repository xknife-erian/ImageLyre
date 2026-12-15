using Avalonia;
using Avalonia.Controls;
using ImageLyre.Contracts.Habits;
using ImageLyre.Contracts.Preferences;

namespace ImageLyre.Module.Shell.Internal;

/// <summary>壳窗口的几何：读数恢复、关闭采集与写回习惯服务。</summary>
/// <remarks>
/// <para>
/// 四个值存进 <c>window.main</c> 分组，依次是 <c>Width</c>、<c>Height</c>、<c>Left</c>、<c>Top</c>，
/// 一律用设备无关单位（DIP）：<c>Width/Height</c> 直接取窗口的 DIP 尺寸，<c>Left/Top</c> 由像素位置按缩放换算，
/// 工作区也按同一缩放从像素换算成 DIP 后再做相交判定；100% 缩放下与像素一致。
/// </para>
/// <para>
/// 恢复的合法性判据分两层：尺寸必须不小于 <see cref="MinWidth"/> 与 <see cref="MinHeight"/>，
/// 且四个值都必须是有限数；给出工作区时还要求窗口与工作区在宽、高两个方向的交集都不小于
/// <see cref="MinVisibleExtent"/>，防住完全离屏的记录，部分离屏按交集大小放行。工作区取不到时只做尺寸合法性。
/// </para>
/// <para>
/// 缩放取不到或非法（小于等于 0、NaN）时按 1 处理，不抛异常；本类只做纯计算，不访问窗口或屏幕对象。
/// </para>
/// </remarks>
internal sealed record WindowGeometry(double Width, double Height, double Left, double Top)
{
    /// <summary>窗口最小宽度，与壳窗口的 <c>MinWidth</c> 一致。</summary>
    public const double MinWidth = 960;

    /// <summary>窗口最小高度，与壳窗口的 <c>MinHeight</c> 一致。</summary>
    public const double MinHeight = 600;

    /// <summary>窗口与工作区在宽、高方向至少保留的可见交集，单位 DIP。</summary>
    public const double MinVisibleExtent = 96;

    private static readonly string[] s_groupNames = ["window", "main"];

    /// <summary>从习惯服务读取几何并校验；缺任一键、非有限数、过小或与工作区相交不足时返回 <see langword="false"/>。</summary>
    /// <param name="habits">习惯服务；为 <see langword="null"/> 时返回 <see langword="false"/>。</param>
    /// <param name="workingArea">主屏工作区的像素矩形；为 <see langword="null"/> 时跳过相交校验。</param>
    /// <param name="scaling">把工作区像素换算成 DIP 的缩放；非法值按 1 处理。</param>
    /// <param name="geometry">通过校验时为读到的几何（DIP），否则为 <see langword="null"/>。</param>
    /// <returns>可恢复返回 <see langword="true"/>。</returns>
    public static bool TryRestore(IHabitService? habits,
                                  PixelRect? workingArea,
                                  double scaling,
                                  out WindowGeometry? geometry)
    {
        geometry = null;

        if (habits is null)
            return false;

        if (!habits.TryGetValue(new PreferenceKey("Width", s_groupNames), out double width)
            || !habits.TryGetValue(new PreferenceKey("Height", s_groupNames), out double height)
            || !habits.TryGetValue(new PreferenceKey("Left", s_groupNames), out double left)
            || !habits.TryGetValue(new PreferenceKey("Top", s_groupNames), out double top))
            return false;

        if (!double.IsFinite(width)
            || !double.IsFinite(height)
            || !double.IsFinite(left)
            || !double.IsFinite(top))
            return false;

        if (width < MinWidth || height < MinHeight)
            return false;

        if (workingArea is { } area)
        {
            double scale = NormalizeScaling(scaling);
            var areaInDip = new Rect(area.X / scale, area.Y / scale, area.Width / scale, area.Height / scale);

            double overlapWidth = Math.Min(left + width, areaInDip.Right) - Math.Max(left, areaInDip.Left);
            double overlapHeight = Math.Min(top + height, areaInDip.Bottom) - Math.Max(top, areaInDip.Top);

            if (overlapWidth < MinVisibleExtent || overlapHeight < MinVisibleExtent)
                return false;
        }

        geometry = new WindowGeometry(width, height, left, top);

        return true;
    }

    /// <summary>采集窗口当前几何；仅 <see cref="WindowState.Normal"/> 且值合法时返回几何，否则返回 <see langword="null"/>。</summary>
    /// <param name="state">窗口状态；最大化、最小化与全屏不采集。</param>
    /// <param name="width">窗口宽度，DIP。</param>
    /// <param name="height">窗口高度，DIP。</param>
    /// <param name="position">窗口像素位置，按 <paramref name="scaling"/> 换算成 DIP 的 Left/Top。</param>
    /// <param name="scaling">像素位置换算成 DIP 的缩放；非法值按 1 处理。</param>
    /// <returns>可保存的几何；不保存时为 <see langword="null"/>。</returns>
    public static WindowGeometry? Capture(WindowState state,
                                          double width,
                                          double height,
                                          PixelPoint position,
                                          double scaling)
    {
        // ponytail: 本任务只存 Normal 几何，不存 WindowState；最大化/最小化/全屏直接跳过采集，
        // 等需要「退出最大化后回到最大化前的尺寸」时再在契约里加状态字段。
        if (state != WindowState.Normal)
            return null;

        if (!double.IsFinite(width) || !double.IsFinite(height) || width < MinWidth || height < MinHeight)
            return null;

        double scale = NormalizeScaling(scaling);

        return new WindowGeometry(width, height, position.X / scale, position.Y / scale);
    }

    /// <summary>把 DIP 几何的 Left/Top 按缩放换算成窗口像素位置。</summary>
    /// <param name="scaling">缩放，非法值按 1 处理。</param>
    /// <returns>四舍五入后的像素位置。</returns>
    public PixelPoint ToPixelPosition(double scaling)
    {
        double scale = NormalizeScaling(scaling);

        return new PixelPoint(
            (int)Math.Round(Left * scale),
            (int)Math.Round(Top * scale));
    }

    /// <summary>把四个值写回习惯服务；只写 <c>window.main</c> 分组下的四个键，不触碰其它键，也不刷盘。</summary>
    /// <param name="habits">习惯服务，不可为 <see langword="null"/>。</param>
    public void Save(IHabitService habits)
    {
        ArgumentNullException.ThrowIfNull(habits);

        habits.RecordValue(new PreferenceKey("Width", s_groupNames), Width);
        habits.RecordValue(new PreferenceKey("Height", s_groupNames), Height);
        habits.RecordValue(new PreferenceKey("Left", s_groupNames), Left);
        habits.RecordValue(new PreferenceKey("Top", s_groupNames), Top);
    }

    private static double NormalizeScaling(double scaling) =>
        double.IsFinite(scaling) && scaling > 0 ? scaling : 1.0;
}
