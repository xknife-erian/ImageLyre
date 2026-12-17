namespace ImageLyre.Bootstrap.Welcome;

/// <summary>主程序向启动画面进程发送进度与结果的窄接口。</summary>
/// <remarks>
/// 实现必须吞掉管道异常：启动画面是可选的反馈通道，连接失败或对端提前退出都不能阻塞主程序启动。
/// </remarks>
public interface IWelcomeNotifier
{
    /// <summary>发送一条进度文本。</summary>
    void Message(string text);

    /// <summary>主窗体已经显示，通知 Welcome 关闭启动画面。</summary>
    void Ready();

    /// <summary>启动失败，通知 Welcome 显示原因。</summary>
    void Failed(string reason);

    /// <summary>向 Welcome 发送宿主实际使用的日志目录与回退原因。</summary>
    /// <param name="logDirectory">实际日志目录，不得为空白。</param>
    /// <param name="fallbackReason">日志目录回退原因；未回退时为 <see langword="null"/>。</param>
    void LogDirectory(string logDirectory, string? fallbackReason = null);
}

/// <summary>本次启动是否由 Welcome 拉起；Notifier 为空表示管道连接失败但仍处于外部启动模式。</summary>
/// <param name="SessionId">Welcome 生成的会话标识。</param>
/// <param name="Notifier">可用的进度通道；连接失败时为 <see langword="null"/>。</param>
public sealed record WelcomeSession(string SessionId, IWelcomeNotifier? Notifier);
