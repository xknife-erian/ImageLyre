using System.Diagnostics;

namespace ImageLyre.Welcome;

/// <summary>Welcome 进程入口计时：首帧、READY 与总耗时都以进程入口为基准。</summary>
internal static class WelcomeClock
{
    private static long s_entryTimestamp;

    internal static void MarkEntry() => s_entryTimestamp = Stopwatch.GetTimestamp();

    internal static double MillisecondsSinceEntry()
    {
        long timestamp = Volatile.Read(ref s_entryTimestamp);
        return timestamp == 0 ? 0 : Stopwatch.GetElapsedTime(timestamp).TotalMilliseconds;
    }

    internal static void Log(string name) =>
        Console.Error.WriteLine(
            $"欢迎耗时：{name}={MillisecondsSinceEntry().ToString("F1", System.Globalization.CultureInfo.InvariantCulture)} 毫秒");
}
