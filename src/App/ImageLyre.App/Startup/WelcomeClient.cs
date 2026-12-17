using System.IO.Pipes;
using System.Text;
using ImageLyre.Bootstrap.Welcome;

namespace ImageLyre.App.Startup;

/// <summary>App 到 Welcome 的单行协议客户端；连接失败时静默降级为无启动画面。</summary>
/// <remarks>
/// 只做短超时连接与尽力写入，任何管道异常都被吞掉，绝不反向阻塞主程序启动。
/// </remarks>
internal sealed class WelcomeClient : IWelcomeNotifier, IDisposable
{
    private readonly NamedPipeClientStream _pipe;
    private readonly StreamWriter _writer;
    private readonly Lock _gate = new();
    private bool _closed;

    private WelcomeClient(NamedPipeClientStream pipe, StreamWriter writer)
    {
        _pipe = pipe;
        _writer = writer;
    }

    /// <summary>尝试连接 Welcome 的命名管道。</summary>
    /// <param name="session">Welcome 生成的会话。</param>
    /// <param name="splashPid">Welcome 进程 Id，仅用于协议对齐，客户端不需要主动使用。</param>
    /// <returns>客户端；超时、对端不存在或平台拒绝时返回 <see langword="null"/>。</returns>
    public static WelcomeClient? TryConnect(Guid session, int? splashPid)
    {
        _ = splashPid;
        NamedPipeClientStream? pipe = null;
        try
        {
            pipe = new NamedPipeClientStream(
                ".",
                WelcomeProtocol.PipeName(session.ToString("N")),
                PipeDirection.Out,
                PipeOptions.Asynchronous);
            pipe.Connect(300);
            var writer = new StreamWriter(pipe, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false))
            {
                AutoFlush = false,
                NewLine = "\n",
            };
            return new WelcomeClient(pipe, writer);
        }
        catch
        {
            pipe?.Dispose();
            return null;
        }
    }

    /// <inheritdoc />
    public void Message(string text) => Write(WelcomeProtocol.MessageLine(text));

    /// <inheritdoc />
    public void Ready()
    {
        Write(WelcomeProtocol.Ready);
        Dispose();
    }

    /// <inheritdoc />
    public void Failed(string reason) => Write(WelcomeProtocol.FailedLine(reason));

    /// <inheritdoc />
    public void LogDirectory(string logDirectory, string? fallbackReason = null) =>
        Write(WelcomeProtocol.LogDirectoryLine(logDirectory, fallbackReason));

    /// <inheritdoc />
    public void Dispose()
    {
        lock (_gate)
        {
            if (_closed)
                return;

            _closed = true;
            try
            {
                _writer.Dispose();
            }
            catch
            {
                // 对端已退出时释放也可能失败，不能影响主进程。
            }
        }
    }

    private void Write(string line)
    {
        lock (_gate)
        {
            if (_closed)
                return;

            try
            {
                _writer.WriteLine(line);
                _writer.Flush();
            }
            catch
            {
                _closed = true;
            }
        }
    }
}
