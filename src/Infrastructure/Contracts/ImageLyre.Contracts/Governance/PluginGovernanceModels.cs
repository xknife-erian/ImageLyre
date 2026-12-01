namespace ImageLyre.Contracts.Governance;

/// <summary>一次治理快照；所有集合都是只读值，读取方不得原地修改。</summary>
/// <param name="CapturedAt">快照生成时刻，使用 UTC。</param>
/// <param name="Plugins">插件记录，按管理器返回的稳定顺序排列。</param>
/// <param name="Roots">依赖树根节点；每个节点代表一条依赖边，子节点是提供方的直接依赖。</param>
/// <param name="Diagnostics">构造、启动、附着、契约、依赖环与清单诊断。</param>
/// <param name="Restricted">发行清单要求的契约是否齐全。</param>
public sealed record PluginSnapshot(
    DateTimeOffset CapturedAt,
    IReadOnlyList<PluginRecord> Plugins,
    IReadOnlyList<PluginDependencyNode> Roots,
    IReadOnlyList<GovernanceDiagnostic> Diagnostics,
    RestrictedModeStatus Restricted);

/// <summary>一个插件的治理记录；失败原因来自 Bootstrap 采集的 sink，不从日志文本二次解析。</summary>
/// <param name="Id">插件 Id。</param>
/// <param name="Name">插件显示名。</param>
/// <param name="Version">插件版本。</param>
/// <param name="State">运行状态，取值见 <see cref="PluginStateName"/>；其它状态保留枚举名。</param>
/// <param name="IsModule">是否为提供契约的 Module。</param>
/// <param name="Origin">来源，取 <c>PluginOrigin</c> 的名称。</param>
/// <param name="Assembly">程序集名；来源未提供时退回插件类型所在程序集。</param>
/// <param name="ProvidedContracts">反射 <c>IModuleBuilder&lt;T&gt;</c> 得到的契约全名。</param>
/// <param name="DependencyCount">Requires 与 Optional 的直接依赖数量，不计 After。</param>
/// <param name="Grade">依赖分级，取值见 <see cref="DependencyGrade"/>。</param>
/// <param name="FailureReason">构造、启动或附着失败原因；没有失败时为 <see langword="null"/>。</param>
public sealed record PluginRecord(
    string Id,
    string Name,
    string Version,
    string State,
    bool IsModule,
    string Origin,
    string Assembly,
    IReadOnlyList<string> ProvidedContracts,
    int DependencyCount,
    string Grade,
    string? FailureReason);

/// <summary>依赖树的一个节点：一条从消费者指向提供方的边，以及提供方的后续依赖。</summary>
/// <param name="Contract">被依赖契约的全名。</param>
/// <param name="ProviderPluginId">实际提供方 Id；缺失时为 <see langword="null"/>。</param>
/// <param name="EdgeKind">边类型，取值见 <see cref="DependencyEdgeKind"/>。</param>
/// <param name="MissingProvider">没有插件提供该契约。</param>
/// <param name="DuplicateProvider">同一契约有多个提供方，运行时仍取第一个。</param>
/// <param name="Children">提供方的直接依赖；环或深度截断时为空。</param>
public sealed record PluginDependencyNode(
    string Contract,
    string? ProviderPluginId,
    string EdgeKind,
    bool MissingProvider,
    bool DuplicateProvider,
    IReadOnlyList<PluginDependencyNode> Children);

/// <summary>一条治理诊断；Code 必须来自 <see cref="DiagnosticCodes"/> 的封闭集合。</summary>
/// <param name="Code">诊断码。</param>
/// <param name="Message">可读原因，包含足够的定位信息。</param>
/// <param name="PluginId">相关插件 Id；不针对单个插件时为 <see langword="null"/>。</param>
/// <param name="Contract">相关契约全名；不针对契约时为 <see langword="null"/>。</param>
public sealed record GovernanceDiagnostic(
    string Code,
    string Message,
    string? PluginId,
    string? Contract);

/// <summary>受限模式状态：只由清单 requiredContracts 中缺提供方的契约触发。</summary>
/// <param name="IsRestricted">至少一个必需契约没有提供方。</param>
/// <param name="MissingContracts">缺失契约的全名列表。</param>
/// <param name="Reason">受限原因；不受限时为 <see langword="null"/>。</param>
public sealed record RestrictedModeStatus(
    bool IsRestricted,
    IReadOnlyList<string> MissingContracts,
    string? Reason);
