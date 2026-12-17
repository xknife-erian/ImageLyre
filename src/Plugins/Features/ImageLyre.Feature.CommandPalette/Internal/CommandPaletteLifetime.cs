namespace ImageLyre.Feature.CommandPalette.Internal;

/// <summary>命令面板 Feature 的活动标记：停止或释放后失效，用于拦截在途命令执行续体对窗口与习惯服务的访问。</summary>
internal sealed class CommandPaletteLifetime : IDisposable
{
    private int _active = 1;

    /// <summary>当前是否仍处于活动状态。</summary>
    public bool IsActive => Volatile.Read(ref _active) == 1;

    /// <summary>永久置为失效；重复调用幂等。</summary>
    public void Dispose()
    {
        Interlocked.Exchange(ref _active, 0);
    }
}
