using Cangming.PicoPlugins;
using Cangming.PicoPlugins.Core;
using Cangming.PicoPlugins.Core.Support;
using FluentAssertions;
using ImageLyre.Contracts;
using ImageLyre.Feature.Plugins;
using Xunit;

namespace UnitTest.ImageLyre.Feature.Plugins;

/// <summary>守住插件中心核心 Feature 的最小壳：身份、启动停止与旧 UI/命令/类型退役。</summary>
public sealed class PluginsFeatureTests
{
    [Fact(DisplayName = "1.插件声明保持 lyre.feature.plugins，显示名为插件中心")]
    public void Test001()
    {
        var attribute = (PluginAttribute?)Attribute.GetCustomAttribute(
            typeof(PluginsFeature),
            typeof(PluginAttribute));

        attribute.Should().NotBeNull();
        attribute!.Id.Should().Be("lyre.feature.plugins");
        attribute.Name.Should().Be("插件中心");
    }

    [Fact(DisplayName = "2.最小壳无需宿主服务即可启动、停止与释放，不声明旧依赖或 IoC 实现")]
    public async Task Test002()
    {
        // Arrange
        var feature = new PluginsFeature();

        // Act
        bool started = await feature.StartServiceAsync();
        bool stopped = await feature.StopServiceAsync();
        feature.Dispose();

        // Assert
        started.Should().BeTrue();
        stopped.Should().BeTrue();
        feature.GetDeclaredDependencies().Should().BeEmpty();
        typeof(PluginsFeature).GetInterfaces().Should().NotContain(typeof(ISupportUsingIoC));
        typeof(PluginsFeature).GetInterfaces().Should().NotContain(typeof(ILocalizationSource));
    }

    [Fact(DisplayName = "3.旧 PluginsPanel、PluginsFeatureContext 与 PluginsStringKeys 类型已退役删除")]
    public void Test003()
    {
        // Act & Assert
        typeof(PluginsFeature).Assembly.GetType("ImageLyre.Feature.Plugins.Internal.PluginsPanel").Should().BeNull();
        typeof(PluginsFeature).Assembly.GetType("ImageLyre.Feature.Plugins.PluginsFeatureContext").Should().BeNull();
        typeof(PluginsFeature).Assembly.GetType("ImageLyre.Feature.Plugins.PluginsStringKeys").Should().BeNull();
    }
}
