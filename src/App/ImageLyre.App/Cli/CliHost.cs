using System.Collections.Immutable;
using System.Text.Json;
using System.Reflection;
using Cangming.PicoPlugins;
using Cangming.PicoPlugins.Core;
using Cangming.PicoPlugins.Core.Features;
using ImageLyre.App.Startup;
using ImageLyre.Bootstrap;
using ImageLyre.Bootstrap.Diagnostics;
using ImageLyre.Bootstrap.Startup;
using ImageLyre.Contracts;
using ImageLyre.Contracts.Diagnostics;
using ImageLyre.Contracts.Governance;
using ImageLyre.Contracts.Platform;
using ImageLyre.Governance;
using ImageLyre.Shell.Contracts.Menus;
using ImageLyre.Shell.Menus;
using ImageLyre.Localization;
using ImageLyre.UI.Desktop.Localization;
using ImageLyre.UI.Desktop.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace ImageLyre.App.Cli;

/// <summary>无界面宿主：执行一条 CLI 命令并把结果写到指定文本流。</summary>
/// <remarks>
/// <para>
/// 本类只在 <see cref="StartupOptions.Headless"/> 为 <see langword="true"/> 时由 <c>Program.Main</c> 调用，
/// 它不构造 <c>AppBuilder</c>、不创建窗口、不初始化 Avalonia；三条命令只读写传入的文本流，其中 stdout 留给命令结果，
/// stderr 留给诊断与错误，因此调用方必须传入两个不同的写入器。
/// </para>
/// <para>
/// 退出码集中在本类的三个常量里：<see cref="ExitSuccess"/> 表示命令执行成功，<see cref="ExitUsageError"/> 表示参数未知或冲突，
/// <see cref="ExitRuntimeFailure"/> 表示命令已识别但运行期失败；前两者是确定的契约，后者只保证非零，
/// 调用方不应据此区分具体故障。
/// </para>
/// <para>
/// 输出文本是机器可读接口而不是界面文案，因此不经过 <c>ILocalizationService</c>，也不随界面语言切换；
/// 这条判断同时写在 <c>tests/UnitTest.ImageLyre.App/README.md</c> 里，避免后续把 CLI 文案接进本地化服务。
/// </para>
/// </remarks>
public static class CliHost
{
    /// <summary>命令执行成功的退出码。</summary>
    public const int ExitSuccess = 0;

    /// <summary>命令已识别但运行期失败的退出码，例如 Bootstrap 启动失败或命令输出写入失败。</summary>
    public const int ExitRuntimeFailure = 1;

    /// <summary>参数未知、重复或出现多个命令时的退出码。</summary>
    public const int ExitUsageError = 2;

    private const string ProductName = "ImageLyre";

    private static readonly string[] s_helpLines =
    [
        "用法：ImageLyre [--version | --plugins | --help]",
        string.Empty,
        "不带任何命令参数时启动桌面界面。",
        string.Empty,
        "命令：",
        "  --version  输出版本行",
        "  --plugins  以无界面模式启动 Bootstrap，列出插件 Id、名称、状态与是否 Feature",
        "  --help     显示本帮助",
        string.Empty,
        "退出码：",
        "  0  命令执行成功",
        "  1  运行期失败（例如插件启动失败）",
        "  2  未知或冲突的命令行参数",
    ];

    /// <summary>执行一条无界面命令并把结果写到指定文本流。</summary>
    /// <param name="options">已解析的启动参数，命令为 <see cref="StartupCommand.Desktop"/> 时非法。</param>
    /// <param name="output">命令输出流，通常是 <see cref="Console.Out"/>；只接收命令结果，不接收日志。</param>
    /// <param name="error">错误与诊断流，通常是 <see cref="Console.Error"/>；命令失败原因与测试回退日志写到这里，生产文件日志不写 stdout。</param>
    /// <param name="cancellationToken">取消令牌，只影响 <see cref="StartupCommand.Plugins"/> 启动 Bootstrap 的等待。</param>
    /// <param name="loggerFactory">生产组合根传入的 NLog 工厂；为 <see langword="null"/> 时使用 stderr 测试回退。</param>
    /// <param name="diagnosticsOptions">宿主自检与启动载荷共享的环境选项；为 <see langword="null"/> 时使用默认值。</param>
    /// <param name="configureServices">可选的宿主服务追加注册，供测试覆盖策略或载荷存储；生产入口不传。</param>
    /// <returns>进程退出码，取值见 <see cref="ExitSuccess"/>、<see cref="ExitRuntimeFailure"/> 与 <see cref="ExitUsageError"/>。</returns>
    /// <exception cref="ArgumentNullException">任一引用参数为 <see langword="null"/>。</exception>
    /// <exception cref="ArgumentException"><paramref name="options"/> 的命令为 <see cref="StartupCommand.Desktop"/>。</exception>
    /// <remarks>
    /// <para>
    /// 分派只按 <see cref="StartupOptions.Command"/> 走四条分支：<c>--version</c> 与 <c>--help</c> 只写文本，
    /// <c>--plugins</c> 先以 <see cref="HostMode.Headless"/> 用 <see cref="BootstrapHostBuilder"/> 构建并启动
    /// <see cref="IHost"/> 再遍历插件，<c>Invalid</c> 只回显原始参数；四条分支都不创建窗口、不初始化 Avalonia。
    /// </para>
    /// <para>
    /// 生产入口传入 NLog 工厂，stdout 仍只写命令结果；单元测试不传工厂时退到 stderr 工厂，
    /// 保持测试对输出的可控性，文件日志不会混入这些用例。
    /// </para>
    /// <para>
    /// 任何运行期异常（包括 Bootstrap 启动失败与取消）都在本方法内捕获，向 <paramref name="error"/> 写一行原因并返回
    /// <see cref="ExitRuntimeFailure"/>；参数为 <see langword="null"/> 与桌面命令误用属于调用方编程错误，仍按异常抛出，
    /// 因为把编程错误伪装成退出码会让入口层的分派缺陷更难发现。
    /// </para>
    /// </remarks>
    public static async Task<int> RunAsync(
        StartupOptions options,
        TextWriter output,
        TextWriter error,
        CancellationToken cancellationToken,
        ILoggerFactory? loggerFactory = null,
        SelfCheckDiagnosticsOptions? diagnosticsOptions = null,
        Action<IServiceCollection>? configureServices = null)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(error);

        if (options.Command == StartupCommand.Desktop)
            throw new ArgumentException("桌面命令不得交给 CliHost 执行。", nameof(options));

        using ILoggerFactory? fallbackFactory = loggerFactory is null ? new StderrLoggerFactory(error) : null;
        ILoggerFactory effectiveFactory = loggerFactory ?? fallbackFactory!;
        if (loggerFactory is not null)
            effectiveFactory.CreateLogger("ImageLyre.Cli").LogInformation("CLI 命令：{Command}", options.Command);

        try
        {
            return options.Command switch
            {
                StartupCommand.Version => await WriteVersionAsync(output),
                StartupCommand.Plugins => await WritePluginsAsync(
                    output, effectiveFactory, cancellationToken, diagnosticsOptions),
                StartupCommand.PluginsCommand => await WritePluginsCommandAsync(
                    output, options.Text, effectiveFactory, cancellationToken, diagnosticsOptions, configureServices),
                StartupCommand.Platform => await WritePlatformCommandAsync(
                    output, options.Text, effectiveFactory, cancellationToken, diagnosticsOptions),
                StartupCommand.Help => await WriteHelpAsync(output),
                StartupCommand.Invalid => await WriteInvalidAsync(options, error),
                _ => throw new ArgumentOutOfRangeException(nameof(options), options.Command, "未知的启动命令。"),
            };
        }
        catch (Exception ex)
        {
            await error.WriteLineAsync($"运行失败：{ex.GetType().Name}：{ex.Message}");
            return ExitRuntimeFailure;
        }
    }

    /// <summary>输出产品名与当前程序集版本。</summary>
    /// <param name="output">命令输出流。</param>
    /// <returns>恒为 <see cref="ExitSuccess"/>。</returns>
    private static async Task<int> WriteVersionAsync(TextWriter output)
    {
        string version = typeof(CliHost).Assembly.GetName().Version?.ToString() ?? "0.0.0.0";
        await output.WriteLineAsync($"{ProductName} {version}");
        return ExitSuccess;
    }

    /// <summary>启动无界面 Host，列出插件并输出汇总行。</summary>
    /// <param name="output">命令输出流，只接收插件清单。</param>
    /// <param name="loggerFactory">组合根日志工厂；测试回退时为 stderr 工厂。</param>
    /// <param name="cancellationToken">取消令牌，只取消宿主启动的等待。</param>
    /// <returns>插件清单写完后恒为 <see cref="ExitSuccess"/>；启动失败由调用方统一捕获。</returns>
    /// <remarks>
    /// 每个插件占一个四行区块，字段依次为 Id、名称、状态与是否 Feature；状态取插件实例的 <c>State</c>，
    /// Feature 判定取 <see cref="IPicoFeatures"/> 标记接口，汇总行同时给出插件总数与 Feature 数。
    /// 启动前注册本地化实例与菜单注册表供壳插件解析：CLI 自己的输出不走本地化，但插件启动链要求宿主容器里有
    /// <see cref="ILocalizationService"/> 与 <see cref="IMenuRegistry"/>，否则壳插件会在 <c>OnStartAsync</c> 落 Failed；
    /// 壳不再用 catch 吞掉菜单注册失败，因此无界面宿主也必须补齐菜单注册表。
    /// </remarks>
    private static async Task<int> WritePluginsAsync(
        TextWriter output,
        ILoggerFactory loggerFactory,
        CancellationToken cancellationToken,
        SelfCheckDiagnosticsOptions? diagnosticsOptions)
    {
        var localization = new LocalizationService();
        localization.AddSource(new AppStringSource());
        var menus = new MenuRegistry();
        ReleaseManifestReadResult manifest = ReleaseManifestReader.Read(
            Path.Combine(AppContext.BaseDirectory, "release.manifest.json"));
        SelfCheckDiagnosticsOptions effectiveDiagnostics = diagnosticsOptions ?? new SelfCheckDiagnosticsOptions();
        if (string.IsNullOrWhiteSpace(effectiveDiagnostics.LaunchId))
            effectiveDiagnostics = effectiveDiagnostics with { LaunchId = Guid.NewGuid().ToString("N") };

        IHost host = BootstrapHostBuilder.Build(
            loggerFactory,
            HostMode.Headless,
            services =>
            {
                services.AddSingleton<ILocalizationService>(localization);
                services.AddSingleton<IMenuRegistry>(menus);
                HostDiagnosticsRegistration.Add(services, manifest, effectiveDiagnostics);
                services.AddSingleton<SlotDiagnosticsAdapter>();
                services.AddSingleton<ISlotDiagnostics>(provider =>
                    provider.GetRequiredService<SlotDiagnosticsAdapter>());
            },
            args: []);
        try
        {
            await host.StartAsync(cancellationToken);
            IPluginManager manager = host.Services.GetRequiredService<IPluginManager>();
            IImmutableList<IPicoPlugin> plugins = manager.Plugins;
            int featureCount = 0;

            await output.WriteLineAsync("插件清单（无界面宿主）：");
            foreach (IPicoPlugin plugin in plugins)
            {
                PluginInfo info = TryReadPluginInfo(plugin) ?? manager.GetPluginInfo(plugin.GetType());
                bool isFeature = plugin is IPicoFeatures;
                if (isFeature)
                    featureCount++;

                await output.WriteLineAsync();
                await output.WriteLineAsync($"Id: {info.Id}");
                await output.WriteLineAsync($"名称: {info.Name}");
                await output.WriteLineAsync($"状态: {plugin.State}");
                await output.WriteLineAsync($"Feature: {(isFeature ? "是" : "否")}");
            }

            await output.WriteLineAsync();
            await output.WriteLineAsync($"共 {plugins.Count} 个插件，其中 Feature {featureCount} 个");

            // ponytail: 插件清单是纯文本，G2 的插件面板会替换这里的呈现方式；替换时保留 Id、名称、状态与 Feature 四个字段。
            return ExitSuccess;
        }
        finally
        {
            try
            {
                await host.StopAsync(CancellationToken.None);
            }
            finally
            {
                host.Dispose();
            }
        }
    }

    /// <summary>启动 CLI 宿主的 Generic Host，并注册治理、清单与失败采集。</summary>
    /// <param name="loggerFactory">组合根日志工厂，治理装饰器包在它外层。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>已启动且治理快照已刷新的宿主。</returns>
    /// <remarks>
    /// 与桌面共用同一插件集，因此扫描模式取 <see cref="HostMode.Desktop"/>；但不初始化 Avalonia、不创建窗口。
    /// 两处宿主服务必须显式注册：<see cref="ILocalizationService"/> 供壳插件在启动动作里注册文案源，
    /// <see cref="ImageLyre.Shell.Contracts.Menus.IMenuRegistry"/> 供壳与 Feature 登记菜单。
    /// </remarks>
    private static async Task<IHost> StartCliBootstrapAsync(
        ILoggerFactory loggerFactory,
        CancellationToken cancellationToken,
        SelfCheckDiagnosticsOptions? diagnosticsOptions = null,
        Action<IServiceCollection>? configureServices = null)
    {
        var sink = new GovernanceDiagnosticSink();
        var governanceFactory = new GovernanceLoggerFactory(loggerFactory, sink);
        var localization = new LocalizationService();
        localization.AddSource(new AppStringSource());
        var menus = new MenuRegistry();
        ReleaseManifestReadResult manifest = ReleaseManifestReader.Read(
            Path.Combine(AppContext.BaseDirectory, "release.manifest.json"));
        SelfCheckDiagnosticsOptions effectiveDiagnostics = diagnosticsOptions ?? new SelfCheckDiagnosticsOptions();
        if (string.IsNullOrWhiteSpace(effectiveDiagnostics.LaunchId))
            effectiveDiagnostics = effectiveDiagnostics with { LaunchId = Guid.NewGuid().ToString("N") };

        IHost host = BootstrapHostBuilder.Build(
            governanceFactory,
            HostMode.Desktop,
            services =>
            {
                services.AddSingleton<ILocalizationService>(localization);
                services.AddSingleton<IMenuRegistry>(menus);
                services.AddSingleton<IGovernanceDiagnosticSink>(sink);
                HostDiagnosticsRegistration.Add(services, manifest, effectiveDiagnostics);
                services.AddSingleton<IPluginGovernance>(provider => new PluginGovernance(
                    provider.GetRequiredService<IPluginManager>(),
                    sink,
                    manifest.Manifest,
                    manifest.Diagnostic));
                services.AddSingleton<SlotDiagnosticsAdapter>();
                services.AddSingleton<ISlotDiagnostics>(provider =>
                    provider.GetRequiredService<SlotDiagnosticsAdapter>());
                configureServices?.Invoke(services);
            },
            args: []);

        await host.StartAsync(cancellationToken);
        host.Services.GetRequiredService<IPluginGovernance>().Refresh();
        return host;
    }

    /// <summary>停止并释放 CLI 宿主。</summary>
    /// <param name="host">本次命令启动的宿主。</param>
    /// <returns>关停完成的任务。</returns>
    private static async Task StopHostAsync(IHost host)
    {
        try
        {
            await host.StopAsync(CancellationToken.None);
        }
        finally
        {
            host.Dispose();
        }
    }

    /// <summary>输出治理快照：默认 JSON 信封，<c>--text</c> 输出人读文本。</summary>
    /// <param name="output">命令输出流。</param>
    /// <param name="text">是否输出人读文本。</param>
    /// <param name="loggerFactory">组合根日志工厂。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>成功时为 <see cref="ExitSuccess"/>。</returns>
    private static async Task<int> WritePluginsCommandAsync(
        TextWriter output,
        bool text,
        ILoggerFactory loggerFactory,
        CancellationToken cancellationToken,
        SelfCheckDiagnosticsOptions? diagnosticsOptions = null,
        Action<IServiceCollection>? configureServices = null)
    {
        IHost host = await StartCliBootstrapAsync(
            loggerFactory, cancellationToken, diagnosticsOptions, configureServices);
        try
        {
            PluginSnapshot snapshot = host.Services.GetRequiredService<IPluginGovernance>().Snapshot;

            if (text)
            {
                await WritePluginsTextAsync(output, snapshot);
            }
            else
            {
                var data = new PluginsData(
                    new RestrictedData(
                        snapshot.Restricted.IsRestricted,
                        snapshot.Restricted.MissingContracts,
                        snapshot.Restricted.Reason),
                    snapshot.Plugins,
                    snapshot.Diagnostics,
                    snapshot.CapturedAt);
                await WriteEnvelopeAsync(output, "plugins", data);
            }

            return ExitSuccess;
        }
        finally
        {
            await StopHostAsync(host);
        }
    }

    /// <summary>输出平台能力矩阵：默认 JSON 信封，<c>--text</c> 输出人读文本。</summary>
    /// <param name="output">命令输出流。</param>
    /// <param name="text">是否输出人读文本。</param>
    /// <param name="loggerFactory">组合根日志工厂。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>成功时为 <see cref="ExitSuccess"/>。</returns>
    private static async Task<int> WritePlatformCommandAsync(
        TextWriter output,
        bool text,
        ILoggerFactory loggerFactory,
        CancellationToken cancellationToken,
        SelfCheckDiagnosticsOptions? diagnosticsOptions = null)
    {
        IHost host = await StartCliBootstrapAsync(loggerFactory, cancellationToken, diagnosticsOptions);
        try
        {
            IPluginManager manager = host.Services.GetRequiredService<IPluginManager>();
            IPlatformCapabilities platform = host.Services.GetService<IPlatformCapabilities>()
                ?? manager.FindModuleBuilder<IPlatformCapabilities>()?.Build().Value
                ?? throw new InvalidOperationException("平台能力未注册：无界面宿主找不到 IPlatformCapabilities。");

            PlatformCapability[] capabilities = Enum.GetValues<PlatformCapability>();
            var data = new PlatformData(
                platform.CurrentOS.ToString(),
                [.. capabilities.Select(capability => new CapabilityData(capability.ToString(), platform.Supports(capability)))],
                DateTimeOffset.UtcNow);

            if (text)
            {
                await output.WriteAsync("平台能力（无界面宿主）：\n");
                await output.WriteAsync($"OS: {data.Os}\n");
                foreach (CapabilityData capability in data.Capabilities)
                    await output.WriteAsync($"{capability.Capability}: {capability.Supported}\n");
                await output.WriteAsync($"捕获时间: {data.CapturedAt:O}\n");
            }
            else
            {
                await WriteEnvelopeAsync(output, "platform", data);
            }

            return ExitSuccess;
        }
        finally
        {
            await StopHostAsync(host);
        }
    }

    /// <summary>以人读文本输出治理快照。</summary>
    /// <param name="output">命令输出流。</param>
    /// <param name="snapshot">治理快照。</param>
    /// <returns>写完成的任务。</returns>
    private static async Task WritePluginsTextAsync(TextWriter output, PluginSnapshot snapshot)
    {
        await output.WriteAsync("插件治理（无界面宿主）：\n");
        await output.WriteAsync($"受限: {snapshot.Restricted.IsRestricted}\n");
        await output.WriteAsync($"受限原因: {snapshot.Restricted.Reason ?? "<null>"}\n");
        if (snapshot.Restricted.MissingContracts.Count > 0)
            await output.WriteAsync($"缺失契约: {string.Join(", ", snapshot.Restricted.MissingContracts)}\n");

        foreach (PluginRecord plugin in snapshot.Plugins)
        {
            await output.WriteAsync($"Id: {plugin.Id}\n");
            await output.WriteAsync($"名称: {plugin.Name}\n");
            await output.WriteAsync($"版本: {plugin.Version}\n");
            await output.WriteAsync($"状态: {plugin.State}\n");
            await output.WriteAsync($"Module: {plugin.IsModule}\n");
            await output.WriteAsync($"来源: {plugin.Origin}\n");
            await output.WriteAsync($"程序集: {plugin.Assembly}\n");
            await output.WriteAsync($"提供契约: {string.Join(", ", plugin.ProvidedContracts)}\n");
            await output.WriteAsync($"依赖: {plugin.DependencyCount}（{plugin.Grade}）\n");
            await output.WriteAsync($"失败原因: {plugin.FailureReason ?? "<null>"}\n");
            await output.WriteAsync("\n");
        }

        foreach (GovernanceDiagnostic diagnostic in snapshot.Diagnostics)
        {
            await output.WriteAsync(
                $"诊断 {diagnostic.Code}: {diagnostic.Message}（pluginId={diagnostic.PluginId ?? "<null>"}, contract={diagnostic.Contract ?? "<null>"}）\n");
        }

        await output.WriteAsync($"捕获时间: {snapshot.CapturedAt:O}\n");
    }

    /// <summary>把 <c>data</c> 包进 <c>lyre.cli/v1</c> 信封写到 stdout。</summary>
    /// <param name="output">命令输出流。</param>
    /// <param name="command">命令名，例如 <c>plugins</c>。</param>
    /// <param name="data">按命令 schema 的负载。</param>
    /// <returns>写完成的任务。</returns>
    private static async Task WriteEnvelopeAsync(TextWriter output, string command, object data)
    {
        var envelope = new CliEnvelope(
            "lyre.cli/v1",
            "1.0",
            typeof(CliHost).Assembly.GetName().Version?.ToString() ?? "0.0.0.0",
            command,
            "read",
            Guid.NewGuid().ToString("N"),
            null,
            true,
            data,
            [],
            null);

        await output.WriteAsync(JsonSerializer.Serialize(envelope, s_jsonOptions));
        await output.WriteAsync("\n");
    }

    private static readonly JsonSerializerOptions s_jsonOptions = new(JsonSerializerDefaults.Web);

    private sealed record CliEnvelope(
        string Schema,
        string ContractVersion,
        string ToolVersion,
        string Command,
        string Mode,
        string InvocationId,
        string? PlanHash,
        bool Ok,
        object Data,
        IReadOnlyList<string> Warnings,
        object? Error);

    private sealed record PluginsData(
        RestrictedData Restricted,
        IReadOnlyList<PluginRecord> Plugins,
        IReadOnlyList<GovernanceDiagnostic> Diagnostics,
        DateTimeOffset CapturedAt);

    private sealed record RestrictedData(
        bool IsRestricted,
        IReadOnlyList<string> MissingContracts,
        string? Reason);

    private sealed record PlatformData(
        string Os,
        IReadOnlyList<CapabilityData> Capabilities,
        DateTimeOffset CapturedAt);

    private sealed record CapabilityData(string Capability, bool Supported);

    /// <summary>优先读取构造失败占位条目保留的扫描期插件信息。</summary>
    /// <param name="plugin">插件实例。</param>
    /// <returns>占位条目公开的 <c>Info</c>；普通插件没有该属性时返回 <see langword="null"/>。</returns>
    /// <remarks>
    /// cangming 的 <c>BrokenPlugin</c> 在构造期把扫描到的 <c>[Plugin]</c> 元数据保存在公开的 <c>Info</c> 属性里，
    /// 但 <c>GetPluginInfo(plugin.GetType())</c> 只会按占位类型重查，从而丢掉真实 Id 与名称；CLI 先读这个属性，
    /// 读不到再回退管理器，保证故障样本仍以 <c>lyre.capability.broken</c> 与「故障样本」出现在清单里。
    /// </remarks>
    private static PluginInfo? TryReadPluginInfo(IPicoPlugin plugin)
    {
        PropertyInfo? infoProperty = plugin.GetType().GetProperty(
            "Info",
            BindingFlags.Instance | BindingFlags.Public);

        return infoProperty?.GetValue(plugin) as PluginInfo;
    }

    /// <summary>输出用法、三条命令与退出码约定。</summary>
    /// <param name="output">命令输出流。</param>
    /// <returns>恒为 <see cref="ExitSuccess"/>。</returns>
    private static async Task<int> WriteHelpAsync(TextWriter output)
    {
        foreach (string line in s_helpLines)
            await output.WriteLineAsync(line);

        return ExitSuccess;
    }

    /// <summary>把原始参数回显到错误流，并给出一行用法要点。</summary>
    /// <param name="options">解析结果，提供原始参数。</param>
    /// <param name="error">错误流。</param>
    /// <returns>恒为 <see cref="ExitUsageError"/>。</returns>
    private static async Task<int> WriteInvalidAsync(StartupOptions options, TextWriter error)
    {
        if (options.RawArguments.Count == 0)
        {
            await error.WriteLineAsync("桌面模式必须由启动器带 --session 启动；调试请使用 --dev。");
            await error.WriteLineAsync("用法：ImageLyre --dev | ImageLyre [--version | --plugins | --help]。");
            return ExitUsageError;
        }

        string rawArguments = string.Join(' ', options.RawArguments);
        await error.WriteLineAsync($"未知或冲突的参数：{rawArguments}");
        await error.WriteLineAsync("用法：ImageLyre --dev | ImageLyre [--version | --plugins | --help]。");
        return ExitUsageError;
    }
}
