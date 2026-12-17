namespace ImageLyre.Contracts.Governance;

/// <summary>后续插件管理操作的种类。</summary>
public enum PluginOperation
{
    /// <summary>安装本地插件包。</summary>
    Install,

    /// <summary>更新已安装插件。</summary>
    Update,

    /// <summary>卸载插件。</summary>
    Uninstall,

    /// <summary>启用已禁用的插件。</summary>
    Enable,

    /// <summary>禁用插件。</summary>
    Disable,

    /// <summary>重启插件生效。</summary>
    Restart,
}

/// <summary>指定插件的一项管理操作可用性投影。</summary>
/// <param name="Operation">操作种类。</param>
/// <param name="IsAvailable">当前版本是否允许执行该操作。</param>
/// <param name="UnavailableReason">不可用原因；可用时为 <see langword="null"/>。</param>
/// <param name="RequiresRestart">该操作生效是否要求重启；R0 不可用的操作不声明重启语义时为 <see langword="false"/>。</param>
public sealed record PluginOperationAvailability(
    PluginOperation Operation,
    bool IsAvailable,
    string? UnavailableReason,
    bool RequiresRestart);

/// <summary>宿主只读的插件管理操作可用性服务；UI 与后续生命周期服务据此显示操作或解释不可用原因。</summary>
/// <remarks>
/// <para>
/// R0 对每个插件返回全部操作且全部不可用，并给出原因；UI 不得自行推断能力或显示管理按钮。后续 R1/R2 实现管理动作时
/// 仍需同时检查保护策略与准入策略，不能只读本投影。
/// </para>
/// <para>读取允许任意线程；未知插件 Id 仍返回当前版本的统一投影，不依赖插件运行状态。</para>
/// </remarks>
public interface IPluginOperationAvailability
{
    /// <summary>返回指定插件全部管理操作的当前可用性。</summary>
    /// <param name="pluginId">插件 Id。</param>
    /// <returns>覆盖全部 <see cref="PluginOperation"/> 值的只读投影。</returns>
    IReadOnlyList<PluginOperationAvailability> GetOperations(string pluginId);
}
