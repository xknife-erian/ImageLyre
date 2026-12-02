using System.Diagnostics;

namespace ImageLyre.Bootstrap.Startup;

/// <summary>进程入口的启动计时基准：由 <c>Program.Main</c> 第一行标记，供启动画面与主窗体打印分段耗时。</summary>
/// <remarks>
/// <para>
/// 基准是一个 <see cref="Stopwatch.GetTimestamp"/> 值，另存若干命名标记；只分配一个短列表，不读环境。
/// 放在无 UI 的 Bootstrap 中，使 CLI 主入口标记时间也不必解析桌面 Presentation 程序集。
/// </para>
/// <para>
/// 标记用于定位「首帧之前的时间花在哪」：进程入口、AppBuilder 配置、App 构造、生命周期回调、启动画面创建。
/// 没有这组数据时，讨论启动优化只能凭感觉；有了它，才知道该砍哪一段。
/// </para>
/// </remarks>
public static class StartupTiming
{
    private static readonly Lock s_gate = new();
    private static readonly List<(string Name, double Milliseconds)> s_marks = [];
    private static long s_processEntryTimestamp;

    /// <summary>在进程入口第一行记录时间戳；重复调用以最后一次为准。</summary>
    public static void MarkProcessEntry() => s_processEntryTimestamp = Stopwatch.GetTimestamp();

    /// <summary>记录一个命名标记，时间为从进程入口到此刻的毫秒数。</summary>
    /// <param name="name">标记名，写清这一步做了什么。</param>
    public static void Mark(string name)
    {
        double milliseconds = MillisecondsSinceProcessEntry();
        lock (s_gate)
            s_marks.Add((name, milliseconds));
    }

    /// <summary>把已记录的标记按顺序写到 stderr，供人工与脚本读取。</summary>
    /// <param name="prefix">行首前缀，便于脚本过滤，例如 <c>启动分段</c>。</param>
    public static void Dump(string prefix)
    {
        (string Name, double Milliseconds)[] marks;
        lock (s_gate)
            marks = [.. s_marks];

        foreach ((string name, double milliseconds) in marks)
        {
            Console.Error.WriteLine(
                $"{prefix}：{name}={milliseconds.ToString("F1", System.Globalization.CultureInfo.InvariantCulture)} 毫秒");
        }
    }

    /// <summary>从进程入口到当前时刻的毫秒数；尚未标记时返回 0。</summary>
    /// <returns>耗时毫秒数。</returns>
    public static double MillisecondsSinceProcessEntry()
    {
        long timestamp = Volatile.Read(ref s_processEntryTimestamp);
        return timestamp == 0 ? 0 : Stopwatch.GetElapsedTime(timestamp).TotalMilliseconds;
    }
}
