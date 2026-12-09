using Avalonia.Headless;

namespace ImageLyre.UI.Headless.Tests;

/// <summary>headless UI 测试的公共入口：为每个用例建立独立的 Avalonia 会话，并在它自己的 UI 线程上执行。</summary>
/// <remarks>
/// <para>
/// 会话由 <see cref="HeadlessUnitTestSession"/> 在独立线程上创建并运行 Dispatcher；测试体必须通过
/// <see cref="HeadlessUnitTestSession.Dispatch(Action, CancellationToken)"/> 进入该线程，否则控件构造与
/// 属性变更都发生在错误的线程上。
/// </para>
/// <para>
/// 每个用例独立会话，保证执行顺序、语言与控件树互不影响；代价是每个用例都要启动一次 Avalonia。
/// </para>
/// </remarks>
public abstract class HeadlessUiTestBase
{
    // ponytail: 每个用例一个 session，优先隔离与可重复；套件变大后改为程序集级共享 session，并在用例结束时清理窗口与事件。

    /// <summary>在独立的 headless 会话中执行测试体。</summary>
    /// <param name="action">在 Avalonia UI 线程上执行的测试体，内部可安全创建与操作控件。</param>
    /// <returns>测试体执行完成的任务；测试体异常原样抛给 xunit，作为真实失败。</returns>
    /// <exception cref="ArgumentNullException"><paramref name="action"/> 为 <see langword="null"/>。</exception>
    protected static Task RunOnHeadlessUiAsync(Action action)
    {
        ArgumentNullException.ThrowIfNull(action);

        // 必须把会话的启动、阻塞等待与 Dispose 都放在线程池线程上，不能直接 await Dispatch：
        // Dispatch 的完成回调可能在 Dispatcher 线程上同步续跑，会话 Dispose 里的 _dispatchTask.Wait()
        // 会等待当前线程自己而死锁。Task.Run 让 Dispose 留在非 Dispatcher 线程，Dispatcher 得以退出。
        return Task.Run(() =>
        {
            using var session = HeadlessUnitTestSession.StartNew(typeof(HeadlessTestAppBuilder));

            session.Dispatch(action, CancellationToken.None).GetAwaiter().GetResult();
        });
    }
}
