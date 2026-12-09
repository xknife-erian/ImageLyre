using System.Text;

namespace ImageLyre.Welcome;

/// <summary>Welcome 的最小追加写日志：只记录启动异常与握手失败，不引入 NLog 或任何日志引擎。</summary>
/// <remarks>
/// <para>
/// 启动器与 App 并行运行，首帧预算按百毫秒计；本类型只在错误路径调用，正常路径不创建目录、不写文件，
/// 因此不会进入首帧热路径。目录默认是 <c>%LocalAppData%\ImageLyre.Welcome\logs</c>，可用
/// <c>LYRE_LOG_DIR</c> 覆盖（测试与可移植部署）。
/// </para>
/// <para>
/// 进程内用一把锁串行化追加；目录创建、文件打开与写入的任何异常都被吞掉。Welcome 的职责是显示启动画面，
/// 日志失败不能反过来阻断启动或替换掉原来的失败提示。
/// </para>
/// </remarks>
internal static class WelcomeLog
{
    private const string FileName = "welcome.log";

    private static readonly object s_gate = new();

    /// <summary>追加一条错误记录；失败静默。</summary>
    /// <param name="message">错误摘要。</param>
    /// <param name="exception">可选异常，完整堆栈随记录写入。</param>
    internal static void Error(string message, Exception? exception = null)
    {
        try
        {
            string directory = ResolveDirectory();
            Directory.CreateDirectory(directory);
            string line = $"{DateTimeOffset.Now:O} [Error] {message}";
            if (exception is not null)
                line += Environment.NewLine + exception;

            lock (s_gate)
            {
                File.AppendAllText(
                    Path.Combine(directory, FileName),
                    line + Environment.NewLine,
                    new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            }
        }
        catch
        {
            // 日志失败不阻断启动，也不覆盖启动画面的失败提示。
        }
    }

    /// <summary>解析日志目录：显式覆盖优先，否则落到 Welcome 自己的 LocalAppData 目录。</summary>
    /// <returns>日志目录路径；不保证目录已存在。</returns>
    private static string ResolveDirectory()
    {
        string? configured = Environment.GetEnvironmentVariable("LYRE_LOG_DIR");
        if (!string.IsNullOrWhiteSpace(configured))
            return configured;

        return Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "ImageLyre.Welcome",
            "logs");
    }
}
