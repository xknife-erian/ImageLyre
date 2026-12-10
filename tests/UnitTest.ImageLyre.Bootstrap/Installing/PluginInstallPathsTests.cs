using System.Reflection;
using Cangming.PicoPlugins;
using FluentAssertions;
using ImageLyre.Bootstrap.Installing;
using Xunit;

namespace ImageLyre.Bootstrap.Tests.Installing;

/// <summary>守住安装根的 marker 发现、schema 兼容、损坏与多根处置。</summary>
public sealed class PluginInstallPathsTests
{
    [Fact(DisplayName = "1.当前作用域的唯一 v1 marker 被发现")]
    public void Test001()
    {
        using var scope = new InstallingTestScope();
        scope.CreateMarker();

        PluginInstallScope result = PluginInstallPaths.FindScopeRoot(scope.BaseRoot, scope.CreateOptions());

        result.ScopeRoot.Should().Be(scope.ScopeRoot);
        result.Diagnostics.Should().BeEmpty();
    }

    [Fact(DisplayName = "2.没有 marker 时返回空 root，不把基根当包目录")]
    public void Test002()
    {
        using var scope = new InstallingTestScope();
        Directory.CreateDirectory(scope.BaseRoot);

        PluginInstallScope result = PluginInstallPaths.FindScopeRoot(scope.BaseRoot, scope.CreateOptions());

        result.ScopeRoot.Should().BeNull();
        result.Diagnostics.Should().BeEmpty();
    }

    [Fact(DisplayName = "3.损坏 marker 返回空 root 并给出 ScopeMarkerUnreadable")]
    public void Test003()
    {
        using var scope = new InstallingTestScope();
        Directory.CreateDirectory(scope.ScopeRoot);
        File.WriteAllText(Path.Combine(scope.ScopeRoot, PluginInstallPaths.ScopeFileName), "{ broken");

        PluginInstallScope result = PluginInstallPaths.FindScopeRoot(scope.BaseRoot, scope.CreateOptions());

        result.ScopeRoot.Should().BeNull();
        result.Diagnostics.Should().ContainSingle(item => item.Code == "ScopeMarkerUnreadable");
    }

    [Fact(DisplayName = "4.作用域不匹配的 marker 不采用")]
    public void Test004()
    {
        using var scope = new InstallingTestScope();
        scope.CreateMarker(profile: "other");

        PluginInstallScope result = PluginInstallPaths.FindScopeRoot(scope.BaseRoot, scope.CreateOptions());

        result.ScopeRoot.Should().BeNull();
        result.Diagnostics.Should().Contain(item => item.Code == "ScopeMismatch");
    }

    [Fact(DisplayName = "5.多个当前 v1 根按损坏返回空 root")]
    public void Test005()
    {
        using var scope = new InstallingTestScope();
        scope.CreateMarker();
        string second = Path.Combine(scope.BaseRoot, "second", "imagelyre", "t07", "headless",
            PluginInstallPaths.CurrentLibrary, "v1");
        Directory.CreateDirectory(second);
        File.Copy(
            Path.Combine(scope.ScopeRoot, PluginInstallPaths.ScopeFileName),
            Path.Combine(second, PluginInstallPaths.ScopeFileName));

        PluginInstallScope result = PluginInstallPaths.FindScopeRoot(scope.BaseRoot, scope.CreateOptions());

        result.ScopeRoot.Should().BeNull();
        result.Diagnostics.Should().Contain(item => item.Code == "MultipleCurrentScopes");
    }

    [Fact(DisplayName = "6.更高 schema 仍保留唯一 v1，并写 SchemaOutdated 诊断")]
    public void Test006()
    {
        using var scope = new InstallingTestScope();
        scope.CreateMarker();
        scope.CreateMarker(schema: 2);

        PluginInstallScope result = PluginInstallPaths.FindScopeRoot(scope.BaseRoot, scope.CreateOptions());

        result.ScopeRoot.Should().Be(scope.ScopeRoot);
        result.Diagnostics.Should().Contain(item => item.Code == "SchemaOutdated");
    }

    [Fact(DisplayName = "7.更低 schema 只记诊断，不替代当前根")]
    public void Test007()
    {
        using var scope = new InstallingTestScope();
        scope.CreateMarker(schema: 0);

        PluginInstallScope result = PluginInstallPaths.FindScopeRoot(scope.BaseRoot, scope.CreateOptions());

        result.ScopeRoot.Should().BeNull();
        result.Diagnostics.Should().Contain(item => item.Code == "LowerSchemaIgnored");
    }

    [Fact(DisplayName = "8.宿主常量与 cangming internal InstallSchema 契约一致")]
    public void Test008()
    {
        Type? paths = typeof(PicoPluginsOptions).Assembly.GetType(
            "Cangming.PicoPlugins.Default.Internal.PluginDataPaths");
        paths.Should().NotBeNull();

        FieldInfo? schemaField = paths!.GetField(
            "InstallSchema",
            BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
        schemaField.Should().NotBeNull();
        schemaField!.GetValue(null).Should().Be(PluginInstallPaths.CurrentInstallSchema);
    }
}
