namespace ImageLyre.Module.Shell.Internal;

/// <summary>把命令或键表变更流转换为一次菜单刷新请求的观察者。</summary>
/// <typeparam name="T">变更流的事件类型。</typeparam>
internal sealed class ShellMenuRefreshObserver<T> : IObserver<T>
{
    private readonly Action _onChanged;

    /// <summary>创建观察者。</summary>
    /// <param name="onChanged">收到事件时调用的刷新请求委托。</param>
    public ShellMenuRefreshObserver(Action onChanged)
    {
        ArgumentNullException.ThrowIfNull(onChanged);
        _onChanged = onChanged;
    }

    /// <inheritdoc />
    public void OnNext(T value) => _onChanged();

    /// <inheritdoc />
    public void OnError(Exception error)
    {
    }

    /// <inheritdoc />
    public void OnCompleted()
    {
    }
}
