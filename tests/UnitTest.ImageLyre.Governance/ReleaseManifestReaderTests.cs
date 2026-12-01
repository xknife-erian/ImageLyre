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
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact(DisplayName = "3.合法清单解析出必需契约与官方插件 Id")]
    public void Test003()
    {
        string path = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.json");
        File.WriteAllText(path, """
            {
              "schema": "lyre.release-manifest/v1",
              "requiredContracts": [
                { "contract": "ImageLyre.Contracts.Platform.IPlatformCapabilities", "reason": "平台能力是其他能力的前置" }
              ],
              "officialPlugins": [ "lyre.shell.workbench" ]
            }
            """);

        try
        {
            ReleaseManifestReadResult result = ReleaseManifestReader.Read(path);

            result.Diagnostic.Should().BeNull();
            result.Manifest.Should().NotBeNull();
            result.Manifest!.Schema.Should().Be("lyre.release-manifest/v1");
            result.Manifest.RequiredContracts.Single().Should().Be(
                new RequiredContract("ImageLyre.Contracts.Platform.IPlatformCapabilities", "平台能力是其他能力的前置"));
            result.Manifest.OfficialPlugins.Should().ContainSingle("lyre.shell.workbench");
        }
        finally
        {
            File.Delete(path);
        }
    }
}
