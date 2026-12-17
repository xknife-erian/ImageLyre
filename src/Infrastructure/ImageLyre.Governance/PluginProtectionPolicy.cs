using ImageLyre.Contracts.Governance;

namespace ImageLyre.Governance;

/// <summary>由 v2 发行清单生成只读保护策略：按插件 Id 查询 protected 与 critical 两轴。</summary>
/// <remarks>
/// <para>
/// 策略只读取 <see cref="ReleaseManifest.ProtectedPlugins"/> 与 <see cref="ReleaseManifest.CriticalPlugins"/>，
/// 两个集合独立保存；实现不查询插件管理器，也不判断运行状态或准入。
/// </para>
/// <para>构造后不可变，读取允许任意线程；未知、空白或 <see langword="null"/> 的插件 Id 查询返回 <see langword="false"/>。</para>
/// </remarks>
public sealed class PluginProtectionPolicy : IPluginProtectionPolicy
{
    private readonly HashSet<string> _protected;
    private readonly HashSet<string> _critical;

    /// <summary>由一个 v2 发行清单创建保护策略。</summary>
    /// <param name="manifest">已成功读取的发行清单，不可为 <see langword="null"/>。</param>
    /// <exception cref="ArgumentNullException"><paramref name="manifest"/> 为 <see langword="null"/>。</exception>
    /// <exception cref="ArgumentException"><paramref name="manifest"/> 不是 <c>lyre.release-manifest/v2</c>。</exception>
    public PluginProtectionPolicy(ReleaseManifest manifest)
    {
        ArgumentNullException.ThrowIfNull(manifest);

        if (!string.Equals(manifest.Schema, ReleaseManifest.CurrentSchema, StringComparison.Ordinal))
            throw new ArgumentException("插件保护策略只接受 lyre.release-manifest/v2。", nameof(manifest));

        PolicyVersion = manifest.Schema;
        ProtectedPlugins = manifest.ProtectedPlugins.ToArray();
        CriticalPlugins = manifest.CriticalPlugins.ToArray();
        _protected = new HashSet<string>(ProtectedPlugins, StringComparer.Ordinal);
        _critical = new HashSet<string>(CriticalPlugins, StringComparer.Ordinal);
    }

    /// <inheritdoc />
    public string PolicyVersion { get; }

    /// <inheritdoc />
    public IReadOnlyList<string> ProtectedPlugins { get; }

    /// <inheritdoc />
    public IReadOnlyList<string> CriticalPlugins { get; }

    /// <inheritdoc />
    public bool IsProtected(string pluginId) =>
        !string.IsNullOrWhiteSpace(pluginId) && _protected.Contains(pluginId);

    /// <inheritdoc />
    public bool IsCritical(string pluginId) =>
        !string.IsNullOrWhiteSpace(pluginId) && _critical.Contains(pluginId);
}
