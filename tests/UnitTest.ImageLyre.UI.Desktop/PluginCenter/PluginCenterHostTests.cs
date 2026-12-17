using FluentAssertions;
using ImageLyre.Shell.Contracts.PluginCenter;
using ImageLyre.UI.Desktop.PluginCenter;
using Xunit;

namespace ImageLyre.UI.Desktop.Tests.PluginCenter;

/// <summary>守住 T04 插件中心宿主入口：提供者注册顺序、撤销、缺失/异常兜底与取消语义。</summary>
public sealed class PluginCenterHostTests
{
    [Fact(DisplayName = "1.没有提供者时打开宿主兜底，提供者成功时不再走兜底")]
    public async Task Test001()
    {
        // Arrange
        int fallbacks = 0;
        using var host = new PluginCenterHost(_ =>
        {
            fallbacks++;
            return Task.CompletedTask;
        });
        var provider = new FakeProvider();

        // Act：无提供者
        await host.OpenAsync(CancellationToken.None);
        int afterNoProvider = fallbacks;
        using IDisposable registration = host.RegisterContentProvider(provider);
        await host.OpenAsync(CancellationToken.None);

        // Assert
        afterNoProvider.Should().Be(1);
        provider.OpenCalls.Should().Be(1);
        fallbacks.Should().Be(1);
    }

    [Fact(DisplayName = "2.提供者注销后回退到前一个提供者，全部注销后走宿主兜底")]
    public async Task Test002()
    {
        // Arrange
        int fallbacks = 0;
        using var host = new PluginCenterHost(_ =>
        {
            fallbacks++;
            return Task.CompletedTask;
        });
        var first = new FakeProvider();
        var second = new FakeProvider();
        IDisposable firstRegistration = host.RegisterContentProvider(first);
        IDisposable secondRegistration = host.RegisterContentProvider(second);

        // Act
        await host.OpenAsync(CancellationToken.None);
        secondRegistration.Dispose();
        secondRegistration.Dispose();
        await host.OpenAsync(CancellationToken.None);
        firstRegistration.Dispose();
        await host.OpenAsync(CancellationToken.None);

        // Assert
        second.OpenCalls.Should().Be(1);
        first.OpenCalls.Should().Be(1);
        fallbacks.Should().Be(1);
    }

    [Fact(DisplayName = "3.提供者显示前抛异常时走兜底，取消异常按调用方取消传播")]
    public async Task Test003()
    {
        // Arrange
        int fallbacks = 0;
        using var host = new PluginCenterHost(_ =>
        {
            fallbacks++;
            return Task.CompletedTask;
        });
        using IDisposable failing = host.RegisterContentProvider(
            new FakeProvider { OpenException = new InvalidOperationException("提供者失败") });

        // Act
        await host.OpenAsync(CancellationToken.None);

        // Assert
        fallbacks.Should().Be(1);
        failing.Dispose();

        using var canceled = new CancellationTokenSource();
        canceled.Cancel();
        using IDisposable canceledProvider = host.RegisterContentProvider(
            new FakeProvider { OpenException = new OperationCanceledException() });
        Func<Task> open = () => host.OpenAsync(canceled.Token);
        await open.Should().ThrowAsync<OperationCanceledException>();
        fallbacks.Should().Be(1);
    }

    private sealed class FakeProvider : IPluginCenterContentProvider
    {
        public int OpenCalls { get; private set; }

        public Exception? OpenException { get; set; }

        public Task OpenAsync(CancellationToken cancellationToken)
        {
            OpenCalls++;
            if (OpenException is { } exception)
                throw exception;

            return Task.CompletedTask;
        }
    }
}
