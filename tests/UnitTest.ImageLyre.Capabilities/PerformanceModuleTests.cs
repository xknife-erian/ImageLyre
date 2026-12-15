using Cangming.PicoPlugins.Core.Modules;
using FluentAssertions;
using ImageLyre.Contracts.Platform;
using Xunit;

namespace ImageLyre.Module.Performance.Tests;

/// <summary>守住性能监控模块的上下文属性形态与平台能力依赖声明。</summary>
public sealed class PerformanceModuleTests
{
    [Fact(DisplayName = "1.PerformanceModuleContext.Capabilities 以 Lazy 暴露平台能力")]
    public void Test001()
    {
        // Arrange
        Type propertyType = typeof(PerformanceModuleContext)
            .GetProperty(nameof(PerformanceModuleContext.Capabilities))!
            .PropertyType;

        // Act & Assert
        propertyType.Should().Be(typeof(Lazy<IPlatformCapabilities>));
    }

    [Fact(DisplayName = "2.PerformanceModule 声明平台能力为必需依赖并排在启动之前")]
    public void Test002()
    {
        // Arrange
        var module = new PerformanceModule();

        // Act
        var dependencies = module.GetDeclaredDependencies();
        IReadOnlyList<Type> order = module.GetDeclaredStartupOrder();

        // Assert
        dependencies.Should().ContainSingle()
            .Which.Should().Be(new ModuleDependency(typeof(IPlatformCapabilities), true));
        order.Should().Equal(typeof(IPlatformCapabilities));
    }
}
