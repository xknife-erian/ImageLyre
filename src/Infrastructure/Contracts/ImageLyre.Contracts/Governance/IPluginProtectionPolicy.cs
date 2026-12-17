namespace ImageLyre.Contracts.Governance;

/// <summary>宿主只读插件保护策略：查询 v2 发行清单登记的 protected 与 critical 两轴。</summary>
/// <remarks>
/// <para>
/// 策略由 <c>lyre.release-manifest/v2</c> 的 <c>protectedPlugins</c> 与 <c>criticalPlugins</c> 生成，实例由宿主创建并在
/// Desktop 与 CLI 共用；两个轴独立查询，不互相推导，也不在 Feature 或代码常量中硬编码插件名单。
/// </para>
/// <para>
/// 读取允许任意线程；未知、空白或 <see langword="null"/> 的插件 Id 通过查询方法返回 <see langword="false"/>，不抛异常。
/// 策略只表达保护与启动关键身份，不表达运行状态、准入或安装状态。
/// </para>
/// </remarks>
public interface IPluginProtectionPolicy
{
    /// <summary>策略来源版本，取发行清单的 schema 标识（当前为 <c>lyre.release-manifest/v2</c>）。</summary>
    string PolicyVersion { get; }

    /// <summary>来源清单登记的 protected 插件 Id 只读快照，按清单顺序排列。</summary>
    IReadOnlyList<string> ProtectedPlugins { get; }

    /// <summary>来源清单登记的 critical 插件 Id 只读快照，按清单顺序排列。</summary>
    IReadOnlyList<string> CriticalPlugins { get; }

    /// <summary>判断插件是否受保护，即用户不可停用或卸载。</summary>
    /// <param name="pluginId">插件 Id；未知、空白或 <see langword="null"/> 时返回 <see langword="false"/>。</param>
    /// <returns>插件位于 protected 列表时为 <see langword="true"/>。</returns>
    bool IsProtected(string pluginId);

    /// <summary>判断插件是否属于启动关键子集。</summary>
    /// <param name="pluginId">插件 Id；未知、空白或 <see langword="null"/> 时返回 <see langword="false"/>。</param>
    /// <returns>插件位于 critical 列表时为 <see langword="true"/>。</returns>
    bool IsCritical(string pluginId);
}
