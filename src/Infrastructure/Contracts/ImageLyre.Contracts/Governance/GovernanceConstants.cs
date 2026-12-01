namespace ImageLyre.Contracts.Governance;

/// <summary>治理记录里的插件状态名；只列设计冻结的三种展示状态，其余状态保留枚举名。</summary>
public static class PluginStateName
{
    /// <summary>插件已成功启动并正常运行。</summary>
    public const string Running = "Running";

    /// <summary>插件构造或启动失败。</summary>
    public const string Failed = "Failed";

    /// <summary>插件被运行期禁用。</summary>
    public const string Disabled = "Disabled";
}

/// <summary>依赖树的边类型；三类边各有唯一来源，不互相混用。</summary>
public static class DependencyEdgeKind
{
    /// <summary>硬依赖，来自 <c>Require</c>。</summary>
    public const string Requires = "Requires";

    /// <summary>可选依赖，来自 <c>Optional</c>。</summary>
    public const string Optional = "Optional";

    /// <summary>启动顺序声明，来自 <c>After</c>，不计入依赖分级。</summary>
    public const string After = "After";
}

/// <summary>依赖分级，只看 Requires 与 Optional 的直接依赖数量。</summary>
public static class DependencyGrade
{
    /// <summary>0 个直接依赖。</summary>
    public const string None = "None";

    /// <summary>1 至 3 个直接依赖。</summary>
    public const string Low = "Low";

    /// <summary>4 至 10 个直接依赖。</summary>
    public const string Medium = "Medium";

    /// <summary>超过 10 个直接依赖。</summary>
    public const string High = "High";
}

/// <summary>封闭诊断码集合；新增码必须先修订设计 §5.8。</summary>
public static class DiagnosticCodes
{
    /// <summary>插件构造抛异常。</summary>
    public const string PluginConstructionFailed = "plugin.construction_failed";

    /// <summary>插件启动失败。</summary>
    public const string PluginStartupFailed = "plugin.startup_failed";

    /// <summary>依赖契约没有提供方。</summary>
    public const string ContractMissing = "contract.missing";

    /// <summary>同一契约有多个提供方。</summary>
    public const string ContractMultipleProviders = "contract.multiple_providers";

    /// <summary>依赖图出现环。</summary>
    public const string DependencyCycle = "dependency.cycle";

    /// <summary>Feature 附着失败。</summary>
    public const string AttachmentFailed = "attachment.failed";

    /// <summary>发行清单缺失或格式非法。</summary>
    public const string ManifestInvalid = "manifest.invalid";

    /// <summary>发行清单登记了不存在的官方插件。</summary>
    public const string ManifestMismatch = "manifest.mismatch";
}
