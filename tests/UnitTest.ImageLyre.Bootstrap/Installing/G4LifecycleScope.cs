using System.Diagnostics;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using Cangming.PicoPlugins;
using ImageLyre.Bootstrap.Installing;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace ImageLyre.Bootstrap.Tests.Installing;

/// <summary>G4 安装生命周期测试的临时作用域：独立用户数据与安装根、真实 App 子进程与公开投影读取。</summary>
/// <remarks>
/// <para>
/// 每次构造都在测试输出目录下建一个唯一基根：用户数据写 <c>user/</c>，安装基根写 <c>installed/</c>，
/// 作用域固定为 app=<c>imagelyre</c>、profile=<c>test</c>、hostBuild=<c>stable</c>，与 App 子进程的环境变量逐项一致。
/// 这样同一台机器上并行或连续运行的用例不会共享准入状态、扫描缓存、安装锁与安装记录。
/// </para>
/// <para>
/// 安装调用只走宿主的 <see cref="PluginInstallService.Stage"/>；激活、提交与回滚全部由 App 子进程里的
/// cangming 启动链完成。测试代码不调用 <c>Activate</c>/<c>Commit</c>/<c>Rollback</c>，也不读取私有记录。
/// </para>
/// </remarks>
internal sealed class G4LifecycleScope : IDisposable
{
    /// <summary>产品稳定标识，与 <c>BootstrapHostBuilder</c> 写死的 app id 一致。</summary>
    internal const string AppId = "imagelyre";

    /// <summary>测试作用域名，与 App 子进程的 <c>LYRE_PLUGIN_PROFILE</c> 一致。</summary>
    internal const string Profile = "test";

    /// <summary>测试安装线，与 App 子进程的 <c>LYRE_PLUGIN_HOST_BUILD</c> 一致。</summary>
    internal const string HostBuild = "stable";

    /// <summary>包目录名；cangming 以 zip 文件名推导包名，扫描又要求目录名以插件前缀开头。</summary>
    internal const string PackageId = "ImageLyre.Module.TestInstall";

    /// <summary>清单与 <c>[Plugin]</c> 一致的插件 Id；<c>--plugins</c> 按清单身份输出它。</summary>
    internal const string PluginId = "lyre.test.install";

    // ponytail: 宿主版本固定 1.0.0.0，与当前 ImageLyre.App 程序集版本一致；产品版本发布策略定稿后改为读入口程序集。
    private static readonly Version s_hostVersion = new(1, 0, 0, 0);

    private readonly string? _previousManifestFileName;

    /// <summary>创建一次性的用户数据与安装基根，并启用 <c>plugin.json</c> 清单身份。</summary>
    internal G4LifecycleScope()
    {
        Root = Path.Combine(AppContext.BaseDirectory, "g4-lifecycle-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Root);
        _previousManifestFileName = PicoPluginSettings.PluginManifestFileName;
        PicoPluginSettings.PluginManifestFileName = "plugin.json";
    }

    /// <summary>本次用例独占的临时基根。</summary>
    internal string Root { get; }

    /// <summary>App 子进程与 Stage 共用的用户数据根。</summary>
    internal string UserDataRoot => Path.Combine(Root, "user");

    /// <summary>App 子进程与 Stage 共用的安装基根，不是包目录。</summary>
    internal string InstallBaseRoot => Path.Combine(Root, "installed");

    /// <summary>cangming 按当前作用域推导出的实际安装根。</summary>
    internal string ScopeRoot => Path.Combine(
        InstallBaseRoot,
        AppId,
        Profile,
        HostBuild,
        PluginInstallPaths.CurrentLibrary,
        $"v{PluginInstallPaths.CurrentInstallSchema}");

    /// <summary>夹具包在当前安装根下的公开目录。</summary>
    internal string CurrentPackageDirectory => Path.Combine(ScopeRoot, PackageId);

    /// <summary>构造与 App 子进程同作用域的 cangming 选项。</summary>
    /// <returns>只含公开作用域字段的选项，不注册准入策略。</returns>
    internal PicoPluginsOptions CreateOptions() => new()
    {
        StableAppId = AppId,
        Profile = Profile,
        HostBuildId = HostBuild,
        InstallRoot = InstallBaseRoot,
        UserDataRoot = UserDataRoot,
    };

    /// <summary>创建一个绑定到本作用域与宿主版本的安装服务；仅区间拒绝用例需要覆盖宿主版本。</summary>
    /// <param name="hostVersion">宿主产品版本；为 <see langword="null"/> 时取与当前 App 一致的 1.0.0.0。</param>
    /// <returns>可供 <see cref="Stage"/> 与投影读取使用的服务。</returns>
    internal PluginInstallService CreateService(Version? hostVersion = null) =>
        new(CreateOptions(), hostVersion ?? s_hostVersion, NullLogger<PluginInstallService>.Instance);

    /// <summary>构造夹具包并调用宿主 <see cref="PluginInstallService.Stage"/>；不激活。</summary>
    /// <param name="version">清单版本，例如 <c>1.0.0</c>。</param>
    /// <param name="maximumHost">清单声明的宿主上限；默认 <c>3.0.0</c>。</param>
    /// <param name="includeFailMarker">是否在包根放 <c>fail.marker</c> 驱动启动失败。</param>
    /// <param name="hostVersion">覆盖宿主版本，只用于区间拒绝边界。</param>
    /// <returns>本次 Stage 的公开结果。</returns>
    internal PluginStageOutcome Stage(
        string version,
        string maximumHost = "3.0.0",
        bool includeFailMarker = false,
        Version? hostVersion = null)
    {
        string zip = TestInstallPackageBuilder.Build(
            Root,
            FixtureAssemblyPath,
            version,
            maximumHost,
            includeFailMarker);
        return CreateService(hostVersion).Stage(zip);
    }

    /// <summary>夹具工程真实产出的 DLL 路径；不复制到测试输出，避免被同进程宿主扫描。</summary>
    /// <remarks>
    /// ponytail: 测试工程以 <c>ReferenceOutputAssembly=false</c> 引用夹具工程，因此按固定 bin 布局取产物；
    /// 夹具改为随测试输出复制到隔离目录后，改为从测试基目录取。
    /// </remarks>
    internal static string FixtureAssemblyPath
    {
        get
        {
            string[] configurations = ["Debug", "Release"];
            foreach (string configuration in configurations)
            {
                string path = Path.Combine(
                    RepoRoot,
                    "tests",
                    "fixtures",
                    "ImageLyre.Module.TestInstall",
                    "bin",
                    configuration,
                    "net10.0",
                    "ImageLyre.Module.TestInstall.dll");
                if (File.Exists(path))
                    return path;
            }

            throw new FileNotFoundException(
                "找不到夹具插件程序集；先构建 tests/UnitTest.ImageLyre.Bootstrap/UnitTest.ImageLyre.Bootstrap.csproj。");
        }
    }

    /// <summary>读取实际安装根的一级包目录投影。</summary>
    /// <returns>按包目录名排序的公开投影；没有受管根时为空。</returns>
    internal IReadOnlyList<InstalledPluginProjection> InspectInstalled() => CreateService().InspectInstalled();

    /// <summary>按包目录名找到夹具包投影；未安装时返回 <see langword="null"/>。</summary>
    /// <returns>夹具包投影或 <see langword="null"/>。</returns>
    internal InstalledPluginProjection? FindInstalled() =>
        InspectInstalled().SingleOrDefault(item => string.Equals(item.PackageId, PackageId, StringComparison.Ordinal));

    /// <summary>运行一次真实的 <c>ImageLyre.App.exe --plugins</c>；每次调用都等价于一次进程重启。</summary>
    /// <returns>退出码、stdout 与 stderr。</returns>
    /// <exception cref="TimeoutException">App 未在 60 秒内退出。</exception>
    internal async Task<AppPluginsRun> RunPluginsAsync()
    {
        // ponytail: G4 用例按仓内 Debug 测试口径运行真实 App；发布形态的验证由 scripts/qa 与发布脚本承担。
        string appExe = Path.Combine(
            RepoRoot, "src", "App", "ImageLyre.App", "bin", "Debug", "net10.0", "ImageLyre.App.exe");
        if (!File.Exists(appExe))
            throw new FileNotFoundException($"需要先构建 App 才能运行 G4 生命周期用例：{appExe}", appExe);

        var startInfo = new ProcessStartInfo(appExe)
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
            WorkingDirectory = RepoRoot,
        };
        startInfo.ArgumentList.Add("--plugins");
        startInfo.Environment["LYRE_PLUGIN_USER_DATA"] = UserDataRoot;
        startInfo.Environment["LYRE_PLUGIN_INSTALL_ROOT"] = InstallBaseRoot;
        startInfo.Environment["LYRE_PLUGIN_PROFILE"] = Profile;
        startInfo.Environment["LYRE_PLUGIN_HOST_BUILD"] = HostBuild;
        startInfo.Environment["LYRE_PLUGIN_ADMISSION_FAILURE"] = "FailStartup";

        using var process = Process.Start(startInfo)
            ?? throw new InvalidOperationException("无法启动 ImageLyre.App.exe --plugins。");
        Task<string> stdout = process.StandardOutput.ReadToEndAsync();
        Task<string> stderr = process.StandardError.ReadToEndAsync();

        // ponytail: 单进程顺序等待，60 秒是含插件扫描与真实启动的上限；启动链并发化或出现慢盘后再调。
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(
            timeout.Token,
            TestContext.Current.CancellationToken);
        try
        {
            await process.WaitForExitAsync(linked.Token);
        }
        catch (OperationCanceledException)
        {
            process.Kill(entireProcessTree: true);
            throw new TimeoutException($"App --plugins 未在 60 秒内退出：{UserDataRoot}");
        }

        return new AppPluginsRun(process.ExitCode, await stdout, await stderr);
    }

    /// <summary>恢复进程级清单文件名并删除本次用例的临时基根。</summary>
    public void Dispose()
    {
        PicoPluginSettings.PluginManifestFileName = _previousManifestFileName;
        try
        {
            if (Directory.Exists(Root))
                Directory.Delete(Root, recursive: true);
        }
        catch (IOException)
        {
            // 临时目录清理失败不影响用例结论。
        }
        catch (UnauthorizedAccessException)
        {
            // 同上。
        }
    }

    private static string RepoRoot
    {
        get
        {
            DirectoryInfo? directory = new(AppContext.BaseDirectory);
            while (directory is not null)
            {
                if (File.Exists(Path.Combine(directory.FullName, "src", "ImageLyre.slnx")))
                    return directory.FullName;

                directory = directory.Parent;
            }

            throw new InvalidOperationException($"找不到仓库根，测试基目录为 {AppContext.BaseDirectory}");
        }
    }
}

/// <summary>一次 <c>--plugins</c> 进程运行的退出码与原始输出。</summary>
/// <param name="ExitCode">进程退出码。</param>
/// <param name="StandardOutput">stdout 原文，只含插件清单与汇总行。</param>
/// <param name="StandardError">stderr 原文，含诊断日志。</param>
internal sealed record AppPluginsRun(int ExitCode, string StandardOutput, string StandardError)
{
    /// <summary>stdout 与 stderr 的合并文本，只在失败消息里用于定位。</summary>
    internal string AllOutput => StandardOutput + "\n" + StandardError;

    /// <summary>按 Id 在 <c>--plugins</c> 文本里找一条插件记录。</summary>
    /// <param name="pluginId">要匹配的插件 Id。</param>
    /// <returns>插件 Id 与状态；未出现时返回 <see langword="null"/>。</returns>
    internal AppPluginListing? FindPlugin(string pluginId)
    {
        AppPluginListing? current = null;
        foreach (string rawLine in StandardOutput.Split('\n'))
        {
            string line = rawLine.TrimEnd('\r');
            if (line.StartsWith("Id: ", StringComparison.Ordinal))
            {
                if (current is not null && string.Equals(current.Id, pluginId, StringComparison.Ordinal))
                    return current;

                current = new AppPluginListing(line["Id: ".Length..].Trim(), string.Empty);
            }
            else if (line.StartsWith("状态: ", StringComparison.Ordinal) && current is not null)
            {
                current = current with { State = line["状态: ".Length..].Trim() };
            }
        }

        return current is not null && string.Equals(current.Id, pluginId, StringComparison.Ordinal)
            ? current
            : null;
    }
}

/// <summary><c>--plugins</c> 里一条插件的公开字段。</summary>
/// <param name="Id">插件 Id。</param>
/// <param name="State">运行期状态文本，例如 <c>Running</c> 或 <c>Failed</c>。</param>
internal sealed record AppPluginListing(string Id, string State);

/// <summary>按 G4 夹具的版本矩阵构造可安装 zip：根部清单、入口 DLL 与可选失败 marker。</summary>
internal static class TestInstallPackageBuilder
{
    // ponytail: 版本固定为 1.0.0/2.0.0/3.0.0，与 PLAN-0005 T09 的装升降低矩阵一致；矩阵变化时先改计划再看这里。
    /// <summary>构造一个夹具包并返回 zip 路径。</summary>
    /// <param name="root">临时基根；zip 写到 <c>packages/{version}/</c> 下。</param>
    /// <param name="sourceAssembly">夹具工程产出的入口程序集路径。</param>
    /// <param name="version">清单版本。</param>
    /// <param name="maximumHost">宿主版本上限；用于区间拒绝用例。</param>
    /// <param name="includeFailMarker">是否包含 <c>fail.marker</c>。</param>
    /// <returns>zip 的绝对路径。</returns>
    internal static string Build(
        string root,
        string sourceAssembly,
        string version,
        string maximumHost,
        bool includeFailMarker)
    {
        string zipPath = Path.Combine(root, "packages", version, G4LifecycleScope.PackageId + ".zip");
        Directory.CreateDirectory(Path.GetDirectoryName(zipPath)!);
        if (File.Exists(zipPath))
            File.Delete(zipPath);

        using var archive = ZipFile.Open(zipPath, ZipArchiveMode.Create);
        WriteTextEntry(archive, "plugin.json", CreateManifest(version, maximumHost));
        // 入口 DLL 取夹具工程的实际产物；包名必须与 zip 文件名、目录名、DLL 文件名三者一致。
        archive.CreateEntryFromFile(
            sourceAssembly,
            G4LifecycleScope.PackageId + ".dll",
            CompressionLevel.Optimal);

        if (includeFailMarker)
            WriteTextEntry(archive, "fail.marker", "fail");

        return zipPath;
    }

    private static string CreateManifest(string version, string maximumHost) =>
        JsonSerializer.Serialize(
            new Dictionary<string, object?>
            {
                ["v"] = 1,
                ["id"] = G4LifecycleScope.PluginId,
                ["name"] = "安装夹具",
                ["version"] = NormalizeVersion(version),
                ["lyre"] = new Dictionary<string, object?>
                {
                    ["requiresHost"] = new Dictionary<string, string?>
                    {
                        ["min"] = "1.0.0",
                        ["max"] = maximumHost,
                    },
                },
            },
            new JsonSerializerOptions { WriteIndented = true });

    // ponytail: cangming 0.1.12.1204 的 ResolvePackageVersion 用 Version.ToString(4) 落安装键，
    // 三段版本会抛 ArgumentException；按 DESIGN-0004 §4.2 统一写四段，用例仍以 1.0.0 称呼 v1。
    // cangming 修掉三段落键后改回原样透传，并同步夹具 README。
    private static string NormalizeVersion(string version)
    {
        Version parsed = Version.Parse(version);
        return new Version(
            parsed.Major,
            Math.Max(parsed.Minor, 0),
            Math.Max(parsed.Build, 0),
            Math.Max(parsed.Revision, 0)).ToString(4);
    }

    private static void WriteTextEntry(ZipArchive archive, string entryName, string content)
    {
        ZipArchiveEntry entry = archive.CreateEntry(entryName);
        using var stream = entry.Open();
        using var writer = new StreamWriter(stream, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        writer.Write(content);
    }
}
