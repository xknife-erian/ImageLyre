using Cangming.PicoPlugins.Core.Modules;
using ImageLyre.Contracts.Governance;

namespace ImageLyre.Governance;

/// <summary>测试与映射层使用的依赖描述，独立于机制包的 <c>ModuleDependency</c>。</summary>
/// <param name="Contract">被依赖契约类型。</param>
/// <param name="Required">为 <see langword="true"/> 时是硬依赖。</param>
internal sealed record PluginDependencyDescriptor(Type Contract, bool Required);

/// <summary>生成治理快照所需的纯插件描述。</summary>
/// <param name="Id">插件 Id。</param>
/// <param name="Name">显示名。</param>
/// <param name="Version">版本。</param>
/// <param name="State">状态名。</param>
/// <param name="IsModule">是否为 Module。</param>
/// <param name="Origin">来源名。</param>
/// <param name="Assembly">程序集名。</param>
/// <param name="PluginType">插件 CLR 类型；用于反射提供契约。</param>
/// <param name="Dependencies">Requires/Optional 声明。</param>
/// <param name="StartupOrder">After 声明。</param>
/// <param name="FailureReason">失败原因。</param>
internal sealed record PluginDescriptor(
    string Id,
    string Name,
    string Version,
    string State,
    bool IsModule,
    string Origin,
    string Assembly,
    Type? PluginType,
    IReadOnlyList<PluginDependencyDescriptor> Dependencies,
    IReadOnlyList<Type> StartupOrder,
    string? FailureReason);

/// <summary>把纯描述生成不可变治理快照的 builder；不访问插件管理器。</summary>
internal sealed class PluginGovernanceBuilder
{
    private const int MaxDepth = 64;

    /// <summary>生成快照。</summary>
    /// <param name="plugins">插件描述。</param>
    /// <param name="manifest">发行清单；为空表示没有清单。</param>
    /// <param name="manifestDiagnostic">清单读取失败诊断。</param>
    /// <param name="sinkDiagnostics">Bootstrap 采集的失败诊断。</param>
    /// <returns>治理快照。</returns>
    internal PluginSnapshot Build(
        IReadOnlyList<PluginDescriptor> plugins,
        ReleaseManifest? manifest = null,
        GovernanceDiagnostic? manifestDiagnostic = null,
        IReadOnlyList<GovernanceDiagnostic>? sinkDiagnostics = null)
    {
        ArgumentNullException.ThrowIfNull(plugins);

        DateTimeOffset capturedAt = DateTimeOffset.UtcNow;
        IReadOnlyList<GovernanceDiagnostic> sink = sinkDiagnostics ?? [];
        var diagnostics = new List<GovernanceDiagnostic>();
        var seen = new HashSet<string>(StringComparer.Ordinal);

        if (manifestDiagnostic is not null)
        {
            diagnostics.Add(manifestDiagnostic);
            seen.Add(DiagnosticKey(manifestDiagnostic));
        }

        foreach (GovernanceDiagnostic diagnostic in sink)
        {
            diagnostics.Add(diagnostic);
            seen.Add(DiagnosticKey(diagnostic));
        }

        Dictionary<Type, List<PluginDescriptor>> providers = BuildProviderMap(plugins);
        var records = new List<PluginRecord>(plugins.Count);
        foreach (PluginDescriptor plugin in plugins)
        {
            IReadOnlyList<string> providedContracts = ProvidedContractNames(plugin.PluginType);
            int dependencyCount = plugin.Dependencies.Count;
            records.Add(new PluginRecord(
                plugin.Id,
                plugin.Name,
                plugin.Version,
                plugin.State,
                plugin.IsModule,
                plugin.Origin,
                plugin.Assembly,
                providedContracts,
                dependencyCount,
                GradeFor(dependencyCount),
                FailureReasonFor(plugin, sink)));
        }

        var roots = new List<PluginDependencyNode>();
        foreach (PluginDescriptor plugin in plugins)
        {
            foreach (PluginDependencyDescriptor dependency in plugin.Dependencies)
            {
                roots.Add(BuildNode(
                    plugin,
                    dependency.Contract,
                    dependency.Required ? DependencyEdgeKind.Requires : DependencyEdgeKind.Optional,
                    dependency.Required,
                    providers,
                    diagnostics,
                    seen,
                    [],
                    0));
            }

            foreach (Type order in plugin.StartupOrder)
            {
                roots.Add(BuildNode(
                    plugin,
                    order,
                    DependencyEdgeKind.After,
                    required: false,
                    providers,
                    diagnostics,
                    seen,
                    [],
                    0));
            }
        }

        if (manifest is not null)
            AddManifestMismatches(manifest, plugins, diagnostics, seen);

        RestrictedModeStatus restricted = BuildRestricted(manifest, plugins);
        return new PluginSnapshot(
            capturedAt,
            [.. records],
            [.. roots],
            [.. diagnostics],
            restricted);
    }

    private static PluginDependencyNode BuildNode(
        PluginDescriptor owner,
        Type contract,
        string edgeKind,
        bool required,
        IReadOnlyDictionary<Type, List<PluginDescriptor>> providers,
        List<GovernanceDiagnostic> diagnostics,
        HashSet<string> seen,
        HashSet<string> path,
        int depth)
    {
        providers.TryGetValue(contract, out List<PluginDescriptor>? matches);
        PluginDescriptor? provider = matches?.FirstOrDefault();
        bool missing = provider is null;
        bool duplicate = matches is { Count: > 1 };

        if (missing && required)
        {
            AddDiagnostic(
                diagnostics,
                seen,
                new GovernanceDiagnostic(
                    DiagnosticCodes.ContractMissing,
                    $"插件 {owner.Id} 需要的契约 {contract.FullName} 没有提供方。",
                    owner.Id,
                    contract.FullName));
        }

        if (duplicate)
        {
            AddDiagnostic(
                diagnostics,
                seen,
                new GovernanceDiagnostic(
                    DiagnosticCodes.ContractMultipleProviders,
                    $"契约 {contract.FullName} 有多个提供方，运行时取第一个。",
                    null,
                    contract.FullName));
        }

        if (provider is null)
            return new PluginDependencyNode(contract.FullName ?? contract.Name, null, edgeKind, missing, duplicate, []);

        if (depth >= MaxDepth || path.Contains(provider.Id))
        {
            AddDiagnostic(
                diagnostics,
                seen,
                new GovernanceDiagnostic(
                    DiagnosticCodes.DependencyCycle,
                    $"依赖图在插件 {provider.Id} 处出现环或超过最大深度，已截断。",
                    null,
                    null));
            return new PluginDependencyNode(contract.FullName ?? contract.Name, provider.Id, edgeKind, missing, duplicate, []);
        }

        var nextPath = new HashSet<string>(path, StringComparer.Ordinal) { provider.Id };
        var children = new List<PluginDependencyNode>();
        foreach (PluginDependencyDescriptor dependency in provider.Dependencies)
        {
            children.Add(BuildNode(
                provider,
                dependency.Contract,
                dependency.Required ? DependencyEdgeKind.Requires : DependencyEdgeKind.Optional,
                dependency.Required,
                providers,
                diagnostics,
                seen,
                nextPath,
                depth + 1));
        }

        foreach (Type order in provider.StartupOrder)
        {
            children.Add(BuildNode(
                provider,
                order,
                DependencyEdgeKind.After,
                required: false,
                providers,
                diagnostics,
                seen,
                nextPath,
                depth + 1));
        }

        return new PluginDependencyNode(
            contract.FullName ?? contract.Name,
            provider.Id,
            edgeKind,
            missing,
            duplicate,
            [.. children]);
    }

    private static Dictionary<Type, List<PluginDescriptor>> BuildProviderMap(IReadOnlyList<PluginDescriptor> plugins)
    {
        var map = new Dictionary<Type, List<PluginDescriptor>>();
        foreach (PluginDescriptor plugin in plugins)
        {
            if (plugin.PluginType is null)
                continue;

            foreach (Type contract in ProvidedContractTypes(plugin.PluginType))
            {
                if (!map.TryGetValue(contract, out List<PluginDescriptor>? list))
                {
                    list = [];
                    map[contract] = list;
                }

                list.Add(plugin);
            }
        }

        return map;
    }

    private static IEnumerable<Type> ProvidedContractTypes(Type pluginType) =>
        pluginType.GetInterfaces()
            .Where(type => type.IsGenericType &&
                           type.GetGenericTypeDefinition() == typeof(IModuleBuilder<>))
            .Select(type => type.GetGenericArguments()[0])
            .Distinct();

    private static IReadOnlyList<string> ProvidedContractNames(Type? pluginType)
    {
        if (pluginType is null)
            return [];

        return [.. ProvidedContractTypes(pluginType)
            .Select(type => type.FullName ?? type.Name)
            .Distinct(StringComparer.Ordinal)];
    }

    private static string GradeFor(int dependencyCount) => dependencyCount switch
    {
        0 => DependencyGrade.None,
        <= 3 => DependencyGrade.Low,
        <= 10 => DependencyGrade.Medium,
        _ => DependencyGrade.High,
    };

    private static string? FailureReasonFor(PluginDescriptor plugin, IReadOnlyList<GovernanceDiagnostic> sink)
    {
        if (!string.IsNullOrWhiteSpace(plugin.FailureReason))
            return plugin.FailureReason;

        GovernanceDiagnostic? diagnostic = sink.FirstOrDefault(item =>
            (item.Code is DiagnosticCodes.PluginConstructionFailed or
                       DiagnosticCodes.PluginStartupFailed or
                       DiagnosticCodes.AttachmentFailed) &&
            (item.PluginId == plugin.Id ||
             (plugin.PluginType is not null &&
              item.Message.Contains(plugin.PluginType.FullName ?? plugin.PluginType.Name, StringComparison.Ordinal))));

        return diagnostic?.Message;
    }

    private static void AddManifestMismatches(
        ReleaseManifest manifest,
        IReadOnlyList<PluginDescriptor> plugins,
        List<GovernanceDiagnostic> diagnostics,
        HashSet<string> seen)
    {
        var ids = new HashSet<string>(plugins.Select(plugin => plugin.Id), StringComparer.Ordinal);
        foreach (string official in manifest.OfficialPlugins)
        {
            if (ids.Contains(official))
                continue;

            AddDiagnostic(
                diagnostics,
                seen,
                new GovernanceDiagnostic(
                    DiagnosticCodes.ManifestMismatch,
                    $"发行清单登记的官方插件 {official} 不在当前插件快照中。",
                    official,
                    null));
        }
    }

    private static RestrictedModeStatus BuildRestricted(
        ReleaseManifest? manifest,
        IReadOnlyList<PluginDescriptor> plugins)
    {
        if (manifest is null)
            return new RestrictedModeStatus(false, [], null);

        var provided = new HashSet<string>(
            plugins.SelectMany(plugin => ProvidedContractNames(plugin.PluginType)),
            StringComparer.Ordinal);
        var missing = manifest.RequiredContracts
            .Select(required => required.Contract)
            .Where(contract => !provided.Contains(contract))
            .ToArray();

        return missing.Length == 0
                   ? new RestrictedModeStatus(false, [], null)
                   : new RestrictedModeStatus(
                       true,
                       missing,
                       $"缺少必需契约：{string.Join("、", missing)}");
    }

    private static void AddDiagnostic(
        List<GovernanceDiagnostic> diagnostics,
        HashSet<string> seen,
        GovernanceDiagnostic diagnostic)
    {
        if (seen.Add(DiagnosticKey(diagnostic)))
            diagnostics.Add(diagnostic);
    }

    private static string DiagnosticKey(GovernanceDiagnostic diagnostic) =>
        $"{diagnostic.Code}\u001f{diagnostic.PluginId}\u001f{diagnostic.Contract}";
}
