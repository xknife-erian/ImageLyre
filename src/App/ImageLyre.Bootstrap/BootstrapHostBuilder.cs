using Cangming.Logs;
using Cangming.PicoPlugins;
using Cangming.PicoPlugins.Core;
using Cangming.PicoPlugins.Default;
using ImageLyre.Bootstrap.Installing;
using ImageLyre.Bootstrap.Startup;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace ImageLyre.Bootstrap;

/// <summary>把现有的插件启动链装配成 Generic Host：一次构建产出一个 <see cref="IHost"/>，宿主启动时执行 HostPlan。</summary>
/// <remarks>
/// <para>
/// 顺序是契约：先初始化 <c>LogHub</c>，再设置 <c>PicoPluginSettings.HasUiRoute</c> 与扫描前缀，随后构建 Host、注册宿主服务，
/// 最后在 <c>Build</c> 之前调用 <c>PicoPluginSystem.Launch</c>，因为 cangming 在扫描阶段读取这些静态设置。
/// <c>NotifyServiceProviderBuilt</c> 与插件启动不在这里发生，它们属于 HostPlan 的插件复合步骤。
/// </para>
/// <para>
/// 进程级限制：<c>LogHub</c> 只允许初始化一次，重复构建复用第一次发布的工厂，因此同一进程的多个宿主共享同一个日志门面；
/// 扫描前缀只在缺失时补齐，<c>HasUiRoute</c> 每次构建按传入模式重设。生产路径一个进程只构建一个宿主，多宿主只用于测试与将来的宿主切换。
/// </para>
/// </remarks>
public static class BootstrapHostBuilder
{
    private static readonly string[] s_pluginAssemblyPrefixes = ["ImageLyre.Module.", "ImageLyre.Feature."];

    private static Version s_defaultHostVersion = new(1, 0, 0, 0);

    /// <summary>由 App 组合根在分派前写入入口程序集版本；测试与嵌入方不调用时保持 1.0.0.0。</summary>
    /// <param name="version">入口程序集版本，不得为 <see langword="null"/>。</param>
    /// <exception cref="ArgumentNullException"><paramref name="version"/> 为 <see langword="null"/>。</exception>
    public static void SetDefaultHostVersion(Version version)
    {
        ArgumentNullException.ThrowIfNull(version);
        s_defaultHostVersion = version;
    }

    /// <summary>按给定日志工厂与宿主模式构建一个尚未启动的 Generic Host。</summary>
    /// <param name="loggerFactory">宿主日志工厂，同时交给 <c>LogHub</c> 与容器；不会被默认 provider 替换。</param>
    /// <param name="mode">宿主模式，只决定扫描期是否保留 Feature。</param>
    /// <param name="configure">宿主追加的服务注册；在机制服务注册之前执行，与迁移前一致，显式注册可覆盖默认实现。</param>
    /// <param name="args">宿主配置参数，原样交给 <see cref="Host.CreateApplicationBuilder(string[])"/>；应用命令参数不应传入。</param>
    /// <param name="hostVersion">宿主产品版本；为 <see langword="null"/> 时取组合根写入的默认值，初始默认 1.0.0.0。</param>
    /// <returns>尚未启动的 <see cref="IHost"/>；调用方负责 <c>StartAsync</c> 与关停。</returns>
    /// <exception cref="ArgumentNullException"><paramref name="loggerFactory"/> 或 <paramref name="args"/> 为 <see langword="null"/>。</exception>
    public static IHost Build(
        ILoggerFactory loggerFactory,
        HostMode mode,
        Action<IServiceCollection>? configure,
        string[] args,
        Version? hostVersion = null)
    {
        ArgumentNullException.ThrowIfNull(loggerFactory);
        ArgumentNullException.ThrowIfNull(args);

        // 兼容守卫：生产组合根已先调用 DefaultLogging.Initialize 发布 LogHub；测试或嵌入方直接 Build 时
        // 仍需一个可用门面，因此在未初始化时才以传入工厂兜底，不覆盖组合根的 NLog 配置。
        if (!LogHub.IsInitialized)
        {
            LogHub.Initialize(loggerFactory);
        }

        // ADR-0023 的数据作用域必须在 Launch 之前设置：app/profile/hostBuild 决定扫描缓存、状态与安装根，
        // 缺任一项时 cangming 会退回无持久化运行，Debug/Release 与多个工作树会落到同一目录。
        PluginAdmissionFailureBehavior admissionFailure = ResolveAdmissionFailureBehavior();
        string? installRoot = Environment.GetEnvironmentVariable("LYRE_PLUGIN_INSTALL_ROOT");
        Version effectiveHostVersion = hostVersion ?? s_defaultHostVersion;
        var options = new PicoPluginsOptions
        {
            StableAppId = "imagelyre",
            Profile = Environment.GetEnvironmentVariable("LYRE_PLUGIN_PROFILE") ?? "prod",
            HostBuildId = Environment.GetEnvironmentVariable("LYRE_PLUGIN_HOST_BUILD") ?? "stable",
            UserDataRoot = string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("LYRE_PLUGIN_USER_DATA"))
                ? null
                : Environment.GetEnvironmentVariable("LYRE_PLUGIN_USER_DATA"),
            InstallRoot = string.IsNullOrWhiteSpace(installRoot) ? null : installRoot,
            AdmissionFailureBehavior = admissionFailure,
        };

        // 每次 Build 都按当前作用域重建文件策略，避免测试或宿主切换时复用上一作用域的静态拒绝集合。
        var admissionPolicy = new FilePluginAdmissionPolicy(options);
        options.AdmissionPolicy = admissionPolicy;
        PicoPluginSettings.Options = options;
        PicoPluginSettings.AdmissionPolicy = admissionPolicy;
        // T08：安装包的清单身份与 Stage 版本推导共用 plugin.json；没有清单的既有插件仍回落程序集信息。
        PicoPluginSettings.PluginManifestFileName = "plugin.json";

        // ponytail: Bootstrap 的 Build 是同步入口，这里同步等待状态读取；等启动链整体异步化后改为 await 并上移取消。
        admissionPolicy.InitializeAsync().GetAwaiter().GetResult();
        if ((admissionPolicy.State is PluginAdmissionState.Unreadable or PluginAdmissionState.NotInitialized)
            && admissionFailure == PluginAdmissionFailureBehavior.FailStartup)
        {
            throw new InvalidOperationException(
                $"准入状态不可用（{admissionPolicy.State}），按 FailStartup 拒绝启动。");
        }

        // HasUiRoute 是进程级静态开关，每次构建按传入模式重设；扫描前缀只补缺失项，避免重复构建让列表膨胀。
        PicoPluginSettings.HasUiRoute = mode == HostMode.Desktop;
        string[] missingPrefixes = s_pluginAssemblyPrefixes
            .Where(prefix => !PicoPluginSettings.DefaultPluginAssemblyPrefixesList.Contains(prefix))
            .ToArray();
        if (missingPrefixes.Length > 0)
        {
            PicoPluginSettings.AddPluginAssemblyPrefixes(missingPrefixes);
        }

        // 与迁移前保持同一日志分类，CLI 冒烟按文本匹配 HasUiRoute；这里直接用传入工厂，避免 LogHub 首次绑定与测试顺序耦合。
        ILogger scopeLogger = loggerFactory.CreateLogger("ImageLyre.Bootstrap.BootstrapHostBuilder");
        scopeLogger.LogInformation("HasUiRoute={HasUiRoute}", PicoPluginSettings.HasUiRoute);
        scopeLogger.LogInformation(
            "插件作用域 app={App} profile={Profile} hostBuild={HostBuild}",
            PicoPluginSettings.Options.StableAppId,
            PicoPluginSettings.Options.Profile,
            PicoPluginSettings.Options.HostBuildId);

        HostApplicationBuilder builder = Host.CreateApplicationBuilder(args);

        // Host 默认会加 Console/Debug/EventSource provider；清空后把宿主工厂换成调用方提供的实例，stderr 工厂才不会被默认 provider 覆盖。
        builder.Logging.ClearProviders();
        builder.Services.AddSingleton(loggerFactory);

        configure?.Invoke(builder.Services);

        builder.Services.AddSingleton<StartupReport>();
        builder.Services.AddSingleton(HostPlan.Create());
        builder.Services.AddSingleton<IPluginInstallService>(provider => new PluginInstallService(
            options,
            effectiveHostVersion,
            provider.GetRequiredService<ILogger<PluginInstallService>>()));
        builder.Services.AddHostedService<AppBootstrapService>();

        // 扫描与容器注册必须发生在 Build 之前；cangming 在 Launch 时读取 HasUiRoute 与扫描前缀的快照。
        PicoPluginSystem.Launch(builder.Services);

        return builder.Build();
    }

    /// <summary>读取并校验准入状态不可用时的宿主行为；缺省 FailStartup，非法值直接报错。</summary>
    /// <returns>由 <c>LYRE_PLUGIN_ADMISSION_FAILURE</c> 指定的行为。</returns>
    /// <exception cref="InvalidOperationException">环境变量不是三个受支持值之一。</exception>
    private static PluginAdmissionFailureBehavior ResolveAdmissionFailureBehavior()
    {
        string? configured = Environment.GetEnvironmentVariable("LYRE_PLUGIN_ADMISSION_FAILURE");
        if (string.IsNullOrWhiteSpace(configured))
            return PluginAdmissionFailureBehavior.FailStartup;

        if (!Enum.TryParse(configured, ignoreCase: true, out PluginAdmissionFailureBehavior behavior)
            || !Enum.IsDefined(behavior))
        {
            throw new InvalidOperationException(
                $"LYRE_PLUGIN_ADMISSION_FAILURE 的值“{configured}”无效；允许 FailStartup、DenyAll、AllowAll。");
        }

        return behavior;
    }
}
