using FluentAssertions;
using ImageLyre.Contracts.Governance;
using Xunit;

namespace ImageLyre.Governance.Tests;

/// <summary>守住 R0 插件操作可用性投影：全部操作不可用、带原因，未知插件同样返回统一投影。</summary>
public sealed class PluginOperationAvailabilityTests
{
    [Fact(DisplayName = "1.R0 对插件返回全部操作且全部不可用并附原因")]
    public void Test001()
    {
        // Arrange
        var availability = new ReadOnlyPluginOperationAvailability();

        // Act
        IReadOnlyList<PluginOperationAvailability> operations = availability.GetOperations("lyre.feature.about");

        // Assert
        operations.Select(entry => entry.Operation).Should().Equal(Enum.GetValues<PluginOperation>());
        operations.Should().OnlyContain(entry => !entry.IsAvailable);
        operations.Should().OnlyContain(entry => !string.IsNullOrWhiteSpace(entry.UnavailableReason));
        operations.Should().OnlyContain(entry => !entry.RequiresRestart);
    }

    [Fact(DisplayName = "2.未知插件也返回相同的 R0 操作投影")]
    public void Test002()
    {
        // Arrange
        var availability = new ReadOnlyPluginOperationAvailability();

        // Act
        IReadOnlyList<PluginOperationAvailability> known = availability.GetOperations("lyre.feature.about");
        IReadOnlyList<PluginOperationAvailability> unknown = availability.GetOperations("lyre.unknown");

        // Assert
        unknown.Should().Equal(known);
        unknown.Should().OnlyContain(entry => !entry.IsAvailable);
    }
}
