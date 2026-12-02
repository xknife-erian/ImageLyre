using System.Text;

namespace ImageLyre.Bootstrap.Welcome;

/// <summary>启动画面进程与主程序之间的单行文本协议，Welcome 工程用源码链接共享本文件。</summary>
/// <remarks>
/// <para>
/// 行格式只有三种：<c>MESSAGE &lt;base64&gt;</c>、<c>READY</c> 与 <c>FAILED &lt;base64&gt;</c>；管道名为
/// <c>imagelyre.welcome.&lt;session&gt;</c>，会话由 Welcome 生成、主程序通过 <c>--session</c> 接收。
/// base64 承载 UTF-8 文本，避免状态或异常消息里的换行破坏单行协议。
/// </para>
/// <para>
/// 本文件不引用任何 ImageLyre 或 UI 类型，因此 Welcome 可以只链接它而不引用 Bootstrap 工程；
/// 三端管道统一使用 <c>NamedPipeServerStream</c>/<c>NamedPipeClientStream</c>。
/// </para>
/// </remarks>
public static class WelcomeProtocol
{
    /// <summary>主程序接收的会话参数名。</summary>
    public const string SessionOption = "--session";

    /// <summary>主程序接收的启动画面进程 Id 参数名。</summary>
    public const string SplashPidOption = "--splash-pid";

    /// <summary>进度消息行前缀。</summary>
    public const string MessagePrefix = "MESSAGE ";

    /// <summary>主窗体就绪行。</summary>
    public const string Ready = "READY";

    /// <summary>失败消息行前缀。</summary>
    public const string FailedPrefix = "FAILED ";

    /// <summary>按会话生成命名管道名。</summary>
    /// <param name="session">Welcome 生成的会话标识，不得为空白。</param>
    /// <returns>形如 <c>imagelyre.welcome.&lt;session&gt;</c> 的管道名。</returns>
    public static string PipeName(string session)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(session);
        return $"imagelyre.welcome.{session}";
    }

    /// <summary>把文本编码为 base64 行载荷。</summary>
    /// <param name="text">任意 UTF-8 文本。</param>
    /// <returns>base64 字符串。</returns>
    public static string Encode(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return Convert.ToBase64String(Encoding.UTF8.GetBytes(text));
    }

    /// <summary>把 base64 行载荷解码为文本。</summary>
    /// <param name="payload">base64 字符串。</param>
    /// <returns>UTF-8 文本；载荷非法时返回空串，由调用方按协议错误处理。</returns>
    public static string Decode(string? payload)
    {
        if (string.IsNullOrWhiteSpace(payload))
            return string.Empty;

        try
        {
            return Encoding.UTF8.GetString(Convert.FromBase64String(payload));
        }
        catch (FormatException)
        {
            return string.Empty;
        }
    }

    /// <summary>构造进度消息行。</summary>
    public static string MessageLine(string text) => MessagePrefix + Encode(text);

    /// <summary>构造失败消息行。</summary>
    public static string FailedLine(string reason) => FailedPrefix + Encode(reason);
}
