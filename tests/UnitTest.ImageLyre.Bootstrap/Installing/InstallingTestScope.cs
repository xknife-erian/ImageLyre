using System.IO.Compression;
using System.Text;
using System.Text.Json;
using Cangming.PicoPlugins;
using ImageLyre.Bootstrap.Installing;

namespace ImageLyre.Bootstrap.Tests.Installing;

/// <summary>安装测试用的临时基根、作用域 marker、zip 与投影目录夹具。</summary>
internal sealed class InstallingTestScope : IDisposable
{
    private readonly string? _previousManifestFileName;

    internal InstallingTestScope()
    {
        Root = Path.Combine(AppContext.BaseDirectory, "installing-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Root);
        _previousManifestFileName = PicoPluginSettings.PluginManifestFileName;
        PicoPluginSettings.PluginManifestFileName = "plugin.json";
    }

    internal string Root { get; }

    internal string BaseRoot => Path.Combine(Root, "installed");

    internal string ScopeRoot => Path.Combine(
        BaseRoot,
        AppId,
        Profile,
        HostBuild,
        PluginInstallPaths.CurrentLibrary,
        $"v{PluginInstallPaths.CurrentInstallSchema}");

    internal const string AppId = "imagelyre";
    internal const string Profile = "t07";
    internal const string HostBuild = "headless";

    internal string PackageId { get; } = "lyre.test.install";

    internal PicoPluginsOptions CreateOptions() => new()
    {
        StableAppId = AppId,
        Profile = Profile,
        HostBuildId = HostBuild,
        InstallRoot = BaseRoot,
        UserDataRoot = Root,
    };

    internal string ScopeDirectory(string profile = Profile, string hostBuild = HostBuild, int schema = 1) =>
        Path.Combine(
            BaseRoot,
            AppId,
            profile,
            hostBuild,
            PluginInstallPaths.CurrentLibrary,
            $"v{schema}");

    internal void CreateMarker(
        string? profile = null,
        string? hostBuild = null,
        string? app = null,
        string? library = null,
        int schema = 1)
    {
        string directory = ScopeDirectory(profile ?? Profile, hostBuild ?? HostBuild, schema);
        Directory.CreateDirectory(directory);
        var marker = new
        {
            app = app ?? AppId,
            profile = profile ?? Profile,
            hostBuild = hostBuild ?? HostBuild,
            library = library ?? PluginInstallPaths.CurrentLibrary,
            installSchema = schema,
        };
        File.WriteAllText(
            Path.Combine(directory, PluginInstallPaths.ScopeFileName),
            JsonSerializer.Serialize(marker, new JsonSerializerOptions { WriteIndented = true }),
            new UTF8Encoding(false));
    }

    internal string CreateZip(
        string packageId,
        string manifestJson,
        bool includeRootManifest = true,
        bool includePlaceholderDll = true,
        string manifestEntryName = "plugin.json")
    {
        string path = Path.Combine(Root, packageId + ".zip");
        using var archive = ZipFile.Open(path, ZipArchiveMode.Create);

        if (includeRootManifest || !string.IsNullOrEmpty(manifestEntryName))
        {
            ZipArchiveEntry manifest = archive.CreateEntry(
                includeRootManifest ? "plugin.json" : manifestEntryName);
            using var writer = new StreamWriter(manifest.Open(), new UTF8Encoding(false));
            writer.Write(manifestJson);
        }

        if (includePlaceholderDll)
        {
            // cangming Stage 只校验包根入口程序集存在；测试用已编译程序集作为占位文件，不加载它。
            ZipArchiveEntry dll = archive.CreateEntry(packageId + ".dll");
            using Stream target = dll.Open();
            using FileStream source = File.OpenRead(typeof(PluginInstallService).Assembly.Location);
            source.CopyTo(target);
        }

        return path;
    }

    internal string WritePackageManifest(string packageId, string version, bool underScope = true)
    {
        string directory = underScope ? Path.Combine(ScopeRoot, packageId) : Path.Combine(Root, packageId);
        Directory.CreateDirectory(directory);
        File.WriteAllText(
            Path.Combine(directory, "plugin.json"),
            JsonSerializer.Serialize(new { id = packageId, version }),
            new UTF8Encoding(false));
        return directory;
    }

    internal static string ValidManifest(
        string packageId,
        string version = "1.2.3.4",
        string? minimum = null,
        string? maximum = null,
        int? manifestVersion = null)
    {
        var document = new Dictionary<string, object?>
        {
            ["id"] = packageId,
            ["version"] = version,
        };
        if (manifestVersion is not null)
            document["v"] = manifestVersion;
        if (minimum is not null || maximum is not null)
        {
            var range = new Dictionary<string, string?>();
            if (minimum is not null)
                range["min"] = minimum;
            if (maximum is not null)
                range["max"] = maximum;
            document["lyre"] = new { requiresHost = range };
        }

        return JsonSerializer.Serialize(document);
    }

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
}
