using ImageLyre.Bootstrap.Diagnostics;
using ImageLyre.Contracts.Diagnostics;
using ImageLyre.Contracts.Governance;
using ImageLyre.Governance;
using Microsoft.Extensions.DependencyInjection;

namespace ImageLyre.Bootstrap.Startup;

/// <summary>宿主诊断与保护服务的注册入口：Desktop 与 CLI 组合根共用同一组服务构造。</summary>
/// <remarks>
/// <para>
/// 本类只做服务注册，不启动宿主、不创建窗口，也不修改插件；Desktop 与 CLI 必须在构建 Host 前调用同一入口，
/// 使 <see cref="IPluginProtectionPolicy"/>、<see cref="IPluginOperationAvailability"/> 与 <see cref="ISelfCheckDiagnostics"/>
/// 使用同一份 v2 清单结果与自检选项。发行清单不可用时不注册空保护策略，而是直接失败，由调用方走宿主失败面。
/// </para>
/// <para>
/// 线程与生命周期：服务均为单例，线程安全性由各自实现保证；服务随宿主容器释放。提供 <see cref="StartupPayloadStore"/>
/// 便于组合根注入状态目录，未提供时使用默认固定目录。
/// </para>
/// </remarks>
public static class HostDiagnosticsRegistration
{
    /// <summary>注册宿主保护、操作可用性、自检与启动载荷服务。</summary>
    /// <param name="services">宿主服务集合，不得为 <see langword="null"/>。</param>
    /// <param name="manifest">已读取的发行清单结果，不得为 <see langword="null"/>。</param>
    /// <param name="options">宿主自检与启动载荷共享的环境选项，不得为 <see langword="null"/>。</param>
    /// <param name="payloadStore">可选启动载荷存储；为 <see langword="null"/> 时使用默认状态目录。</param>
    /// <exception cref="ArgumentNullException">任一必需参数为 <see langword="null"/>。</exception>
    /// <exception cref="InvalidOperationException">发行清单不可用，无法建立保护策略。</exception>
    /// <remarks>
    /// 注册前补齐 <see cref="SelfCheckDiagnosticsOptions.BuildHash"/> 与 <see cref="SelfCheckDiagnosticsOptions.StartupReportPath"/>：
    /// 前者与 <see cref="SelfCheckDiagnostics"/> 共用进程可执行文件哈希，后者指向本次实际写入的
    /// <see cref="StartupPayloadStore.FilePath"/>；自检解析时再按容器中最终生效的载荷存储覆盖一次路径，
    /// 避免后续测试或组合配置替换存储后字段与实际文件不一致。
    /// </remarks>
    public static void Add(
        IServiceCollection services,
        ReleaseManifestReadResult manifest,
        SelfCheckDiagnosticsOptions options,
        StartupPayloadStore? payloadStore = null)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(manifest);
        ArgumentNullException.ThrowIfNull(options);

        ReleaseManifest releaseManifest = manifest.Manifest
            ?? throw new InvalidOperationException(
                $"插件保护策略不可用（{manifest.ProtectionDiagnostic?.Code ?? PluginProtectionDiagnosticCodes.PolicyUnavailable}）："
                + $"{manifest.ProtectionDiagnostic?.Message ?? manifest.Diagnostic?.Message ?? "发行清单不是 lyre.release-manifest/v2。"}");

        StartupPayloadStore store = payloadStore ?? new StartupPayloadStore();
        SelfCheckDiagnosticsOptions effectiveOptions = options with
        {
            BuildHash = string.IsNullOrWhiteSpace(options.BuildHash)
                ? SelfCheckDiagnostics.ComputeBuildHash()
                : options.BuildHash,
            StartupReportPath = store.FilePath,
        };
        services.AddSingleton(manifest);
        services.AddSingleton(effectiveOptions);
        services.AddSingleton<IPluginProtectionPolicy>(new PluginProtectionPolicy(releaseManifest));
        services.AddSingleton<IPluginOperationAvailability, ReadOnlyPluginOperationAvailability>();
        services.AddSingleton<ISelfCheckDiagnostics>(provider =>
        {
            StartupPayloadStore actualStore = provider.GetRequiredService<StartupPayloadStore>();
            SelfCheckDiagnosticsOptions registeredOptions =
                provider.GetRequiredService<SelfCheckDiagnosticsOptions>();
            return new SelfCheckDiagnostics(
                provider.GetRequiredService<StartupReport>(),
                registeredOptions with { StartupReportPath = actualStore.FilePath });
        });
        services.AddSingleton(store);
    }
}
