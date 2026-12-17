using FluentAssertions;
using ImageLyre.Contracts.Governance;
using Xunit;

namespace ImageLyre.Governance.Tests;

/// <summary>守住发行清单的缺失、非法与合法三条读取路径。</summary>
public sealed class ReleaseManifestReaderTests
{
    [Fact(DisplayName = "1.清单文件不存在时返回 manifest.invalid 而不抛异常")]
    public void Test001()
    {
        string path = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.json");

        ReleaseManifestReadResult result = ReleaseManifestReader.Read(path);

        result.Manifest.Should().BeNull();
        result.Diagnostic.Should().NotBeNull();
        result.Diagnostic!.Code.Should().Be(DiagnosticCodes.ManifestInvalid);
        result.Diagnostic.Message.Should().Contain("不存在");
        result.ProtectionDiagnostic.Should().NotBeNull();
        result.ProtectionDiagnostic!.Code.Should().Be(PluginProtectionDiagnosticCodes.PolicyUnavailable);
        result.ProtectionDiagnostic.Message.Should().Contain("不存在");
    }

    [Fact(DisplayName = "2.清单 JSON 非法时返回 manifest.invalid 而不抛异常")]
    public void Test002()
    {
        string path = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.json");
        File.WriteAllText(path, "{ not-json");

        try
        {
            ReleaseManifestReadResult result = ReleaseManifestReader.Read(path);

            result.Manifest.Should().BeNull();
            result.Diagnostic.Should().NotBeNull();
            result.Diagnostic!.Code.Should().Be(DiagnosticCodes.ManifestInvalid);
            result.ProtectionDiagnostic.Should().NotBeNull();
            result.ProtectionDiagnostic!.Code.Should().Be(PluginProtectionDiagnosticCodes.PolicyUnavailable);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact(DisplayName = "3.合法 v2 清单解析出必需契约、官方插件、protected 与 critical 列表")]
    public void Test003()
    {
        // Arrange & Act
        ReleaseManifestReadResult result = ReadJson("""
            {
              "schema": "lyre.release-manifest/v2",
              "requiredContracts": [
                { "contract": "ImageLyre.Contracts.Platform.IPlatformCapabilities", "reason": "平台能力是其他能力的前置" }
              ],
              "officialPlugins": [ "lyre.shell.workbench" ],
              "protectedPlugins": [ "lyre.shell.workbench", "lyre.feature.about" ],
              "criticalPlugins": [ "lyre.shell.workbench" ]
            }
            """);

        // Assert
        result.Diagnostic.Should().BeNull();
        result.ProtectionDiagnostic.Should().BeNull();
        result.Manifest.Should().NotBeNull();
        result.Manifest!.Schema.Should().Be("lyre.release-manifest/v2");
        result.Manifest.RequiredContracts.Single().Should().Be(
            new RequiredContract("ImageLyre.Contracts.Platform.IPlatformCapabilities", "平台能力是其他能力的前置"));
        result.Manifest.OfficialPlugins.Should().Equal("lyre.shell.workbench");
        result.Manifest.ProtectedPlugins.Should().Equal("lyre.shell.workbench", "lyre.feature.about");
        result.Manifest.CriticalPlugins.Should().Equal("lyre.shell.workbench");
    }

    [Fact(DisplayName = "4.v1 清单在启动读取时被拒绝并产生 LYRE-PROTECT-001")]
    public void Test004()
    {
        // Act
        ReleaseManifestReadResult result = ReadJson("""
            {
              "schema": "lyre.release-manifest/v1",
              "requiredContracts": [
                { "contract": "ImageLyre.Contracts.Platform.IPlatformCapabilities", "reason": "平台能力是其他能力的前置" }
              ],
              "officialPlugins": [ "lyre.shell.workbench" ]
            }
            """);

        // Assert
        result.Manifest.Should().BeNull();
        result.Diagnostic.Should().NotBeNull();
        result.Diagnostic!.Code.Should().Be(DiagnosticCodes.ManifestInvalid);
        result.ProtectionDiagnostic.Should().NotBeNull();
        result.ProtectionDiagnostic!.Code.Should().Be(PluginProtectionDiagnosticCodes.PolicyUnavailable);
        result.ProtectionDiagnostic.Message.Should().Contain("v1").And.Contain("v2");
    }

    [Fact(DisplayName = "5.未知 schema 被拒绝并产生 LYRE-PROTECT-001")]
    public void Test005()
    {
        // Act
        ReleaseManifestReadResult result = ReadJson("""
            {
              "schema": "lyre.release-manifest/v3",
              "requiredContracts": [
                { "contract": "ImageLyre.Contracts.Platform.IPlatformCapabilities", "reason": "平台能力是其他能力的前置" }
              ],
              "officialPlugins": [ "lyre.shell.workbench" ],
              "protectedPlugins": [ "lyre.shell.workbench" ],
              "criticalPlugins": [ "lyre.shell.workbench" ]
            }
            """);

        // Assert
        result.Manifest.Should().BeNull();
        result.ProtectionDiagnostic!.Code.Should().Be(PluginProtectionDiagnosticCodes.PolicyUnavailable);
        result.ProtectionDiagnostic.Message.Should().Contain("v3");
    }

    [Fact(DisplayName = "6.缺少 protectedPlugins 或 criticalPlugins 时被拒绝并产生 LYRE-PROTECT-001")]
    public void Test006()
    {
        // Act
        ReleaseManifestReadResult result = ReadJson("""
            {
              "schema": "lyre.release-manifest/v2",
              "requiredContracts": [
                { "contract": "ImageLyre.Contracts.Platform.IPlatformCapabilities", "reason": "平台能力是其他能力的前置" }
              ],
              "officialPlugins": [ "lyre.shell.workbench" ],
              "protectedPlugins": [ "lyre.shell.workbench" ]
            }
            """);

        // Assert
        result.Manifest.Should().BeNull();
        result.ProtectionDiagnostic!.Code.Should().Be(PluginProtectionDiagnosticCodes.PolicyUnavailable);
        result.ProtectionDiagnostic.Message.Should().Contain("criticalPlugins");
    }

    [Fact(DisplayName = "7.protectedPlugins 为空时被拒绝，不静默降级为空保护")]
    public void Test007()
    {
        // Act
        ReleaseManifestReadResult result = ReadJson("""
            {
              "schema": "lyre.release-manifest/v2",
              "requiredContracts": [
                { "contract": "ImageLyre.Contracts.Platform.IPlatformCapabilities", "reason": "平台能力是其他能力的前置" }
              ],
              "officialPlugins": [ "lyre.shell.workbench" ],
              "protectedPlugins": [],
              "criticalPlugins": [ "lyre.shell.workbench" ]
            }
            """);

        // Assert
        result.Manifest.Should().BeNull();
        result.ProtectionDiagnostic!.Code.Should().Be(PluginProtectionDiagnosticCodes.PolicyUnavailable);
        result.ProtectionDiagnostic.Message.Should().Contain("protectedPlugins");
    }

    [Fact(DisplayName = "8.protectedPlugins/criticalPlugins 含空白或重复 Id 时被拒绝")]
    public void Test008()
    {
        // Act
        ReleaseManifestReadResult blank = ReadJson("""
            {
              "schema": "lyre.release-manifest/v2",
              "requiredContracts": [
                { "contract": "ImageLyre.Contracts.Platform.IPlatformCapabilities", "reason": "平台能力是其他能力的前置" }
              ],
              "officialPlugins": [ "lyre.shell.workbench" ],
              "protectedPlugins": [ "lyre.shell.workbench", " " ],
              "criticalPlugins": [ "lyre.shell.workbench" ]
            }
            """);
        ReleaseManifestReadResult duplicate = ReadJson("""
            {
              "schema": "lyre.release-manifest/v2",
              "requiredContracts": [
                { "contract": "ImageLyre.Contracts.Platform.IPlatformCapabilities", "reason": "平台能力是其他能力的前置" }
              ],
              "officialPlugins": [ "lyre.shell.workbench" ],
              "protectedPlugins": [ "lyre.shell.workbench", "lyre.shell.workbench" ],
              "criticalPlugins": [ "lyre.shell.workbench" ]
            }
            """);

        // Assert
        blank.Manifest.Should().BeNull();
        blank.ProtectionDiagnostic!.Code.Should().Be(PluginProtectionDiagnosticCodes.PolicyUnavailable);
        duplicate.Manifest.Should().BeNull();
        duplicate.ProtectionDiagnostic!.Code.Should().Be(PluginProtectionDiagnosticCodes.PolicyUnavailable);
    }

    private static ReleaseManifestReadResult ReadJson(string json)
    {
        string path = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.json");
        File.WriteAllText(path, json);

        try
        {
            return ReleaseManifestReader.Read(path);
        }
        finally
        {
            File.Delete(path);
        }
    }
}
