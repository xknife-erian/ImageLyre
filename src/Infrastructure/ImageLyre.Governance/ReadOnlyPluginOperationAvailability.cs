using ImageLyre.Contracts.Governance;

namespace ImageLyre.Governance;

/// <summary>R0 只读插件操作可用性投影：对每个插件返回全部操作且全部不可用并附原因。</summary>
/// <remarks>
/// 本实现不查询插件管理器，也不因插件是否为受保护、是否已安装或运行状态改变结果；后续 R1/R2 提供真实管理操作时
/// 由新实现替换本类，调用方仍然只依赖 <see cref="IPluginOperationAvailability"/>。实例无可变状态，读取允许任意线程。
/// </remarks>
public sealed class ReadOnlyPluginOperationAvailability : IPluginOperationAvailability
{
    private const string UnavailableReason = "当前版本为只读阶段，不提供插件安装、更新、卸载、启用、禁用或重启操作。";

    private static readonly IReadOnlyList<PluginOperationAvailability> s_operations =
        Array.AsReadOnly(
            Enum.GetValues<PluginOperation>()
                .Select(operation => new PluginOperationAvailability(operation, false, UnavailableReason, false))
                .ToArray());

    /// <inheritdoc />
    public IReadOnlyList<PluginOperationAvailability> GetOperations(string pluginId) => s_operations;
}
