namespace ImageLyre.Contracts.Governance;

/// <summary>只读治理入口：向界面与无界面 CLI 提供同一份插件、依赖、诊断与受限状态快照。</summary>
/// <remarks>
/// <para>
/// 线程语义：<see cref="Snapshot"/> 返回不可变值，允许任意线程读取；<see cref="Refresh"/> 可由任意线程调用并产生新快照，
/// 订阅方不得原地修改快照里的集合。实现只在快照完整替换后触发一次 <see cref="Changed"/>，UI 应整体重读快照而不是补丁式更新。
/// </para>
/// <para>
/// 生命周期：实例由宿主创建并贯穿进程，订阅方在销毁时退订 <see cref="Changed"/>；本契约不负责启用、禁用、安装或卸载插件。
/// </para>
/// </remarks>
public interface IPluginGovernance
{
    /// <summary>当前治理快照；在首次刷新前返回空快照。</summary>
    PluginSnapshot Snapshot { get; }

    /// <summary>从插件管理器与诊断 sink 重新生成快照，并触发一次 <see cref="Changed"/>。</summary>
    void Refresh();

    /// <summary>快照被替换后触发；订阅方应在 UI 线程重读 <see cref="Snapshot"/>。</summary>
    event EventHandler? Changed;
}
