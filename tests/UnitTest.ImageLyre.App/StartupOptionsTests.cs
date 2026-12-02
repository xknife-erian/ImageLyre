using FluentAssertions;
using ImageLyre.App.Startup;
using Xunit;

namespace ImageLyre.App.Tests;

/// <summary>守住 <see cref="StartupOptions.Parse"/> 的命令白名单、原始参数保留与无效参数判定。</summary>
public sealed class StartupOptionsTests
{
    #region 桌面与三条命令

    [Fact(DisplayName = "1.空参数判为无效，必须由 Welcome session 或 --dev 显式进入桌面")]
    public void Test001()
    {
        // Act
        var options = StartupOptions.Parse([]);

        // Assert
        options.Command.Should().Be(StartupCommand.Invalid);
        options.Headless.Should().BeTrue();
        options.IsDirect.Should().BeFalse();
        options.RawArguments.Should().BeEmpty();
    }

    [Theory(DisplayName = "2.三条命令参数各自解析为对应命令并进入无界面分支")]
    [InlineData("--version", StartupCommand.Version)]
    [InlineData("--plugins", StartupCommand.Plugins)]
    [InlineData("--help", StartupCommand.Help)]
    public void Test002(string argument, StartupCommand expected)
    {
        // Act
        var options = StartupOptions.Parse([argument]);

        // Assert
        options.Command.Should().Be(expected);
        options.Headless.Should().BeTrue();
        options.RawArguments.Should().ContainSingle().Which.Should().Be(argument);
    }

    #endregion

    #region 无效参数

    [Fact(DisplayName = "3.两个命令同时出现时判为无效并保留原始参数顺序")]
    public void Test003()
    {
        // Act
        var options = StartupOptions.Parse(["--version", "--plugins"]);

        // Assert
        options.Command.Should().Be(StartupCommand.Invalid);
        options.Headless.Should().BeTrue();
        options.RawArguments.Should().Equal("--version", "--plugins");
    }

    [Fact(DisplayName = "4.未识别的参数判为无效并保留原文")]
    public void Test004()
    {
        // Act
        var options = StartupOptions.Parse(["--bogus"]);

        // Assert
        options.Command.Should().Be(StartupCommand.Invalid);
        options.Headless.Should().BeTrue();
        options.RawArguments.Should().ContainSingle().Which.Should().Be("--bogus");
    }

    [Fact(DisplayName = "5.T05 的 --headless 开关已收窄，传入后判为无效")]
    public void Test005()
    {
        // Act
        var options = StartupOptions.Parse(["--headless"]);

        // Assert
        options.Command.Should().Be(StartupCommand.Invalid);
        options.RawArguments.Should().ContainSingle().Which.Should().Be("--headless");
    }

    [Fact(DisplayName = "6.同一条命令重复出现也按多个命令处理并判为无效")]
    public void Test006()
    {
        // Act
        var options = StartupOptions.Parse(["--help", "--help"]);

        // Assert
        options.Command.Should().Be(StartupCommand.Invalid);
        options.RawArguments.Should().Equal("--help", "--help");
    }

    #endregion

    #region 参数校验

    [Fact(DisplayName = "7.参数为 null 时抛 ArgumentNullException 并指明参数名")]
    public void Test007()
    {
        // Act
        var act = () => StartupOptions.Parse(null!);

        // Assert
        act.Should().Throw<ArgumentNullException>().WithParameterName("args");
    }

    [Fact(DisplayName = "8.plugins 与 platform 子命令解析为对应命令，--text 单独可选")]
    public void Test008()
    {
        StartupOptions plugins = StartupOptions.Parse(["plugins"]);
        StartupOptions pluginsText = StartupOptions.Parse(["plugins", "--text"]);
        StartupOptions platform = StartupOptions.Parse(["platform"]);
        StartupOptions platformText = StartupOptions.Parse(["platform", "--text"]);

        plugins.Command.Should().Be(StartupCommand.PluginsCommand);
        plugins.Text.Should().BeFalse();
        pluginsText.Command.Should().Be(StartupCommand.PluginsCommand);
        pluginsText.Text.Should().BeTrue();
        platform.Command.Should().Be(StartupCommand.Platform);
        platform.Text.Should().BeFalse();
        platformText.Command.Should().Be(StartupCommand.Platform);
        platformText.Text.Should().BeTrue();
    }

    [Theory(DisplayName = "9.新子命令的多余参数或裸 --text 判为无效")]
    [InlineData("plugins", "extra")]
    [InlineData("platform", "extra")]
    [InlineData("--text")]
    [InlineData("plugins", "--text", "extra")]
    public void Test009(params string[] arguments)
    {
        StartupOptions options = StartupOptions.Parse(arguments);

        options.Command.Should().Be(StartupCommand.Invalid);
        options.Text.Should().BeFalse();
        options.RawArguments.Should().Equal(arguments);
    }

    [Fact(DisplayName = "10.M1 三开关不带 --text，保持原命令与文本标志")]
    public void Test010()
    {
        StartupOptions version = StartupOptions.Parse(["--version"]);
        StartupOptions plugins = StartupOptions.Parse(["--plugins"]);

        version.Command.Should().Be(StartupCommand.Version);
        version.Text.Should().BeFalse();
        plugins.Command.Should().Be(StartupCommand.Plugins);
        plugins.Text.Should().BeFalse();
    }

    [Fact(DisplayName = "11.--dev 是唯一进程内直连入口，session 模式只接受空参数")]
    public void Test011()
    {
        StartupOptions direct = StartupOptions.Parse(["--dev"]);
        StartupOptions session = StartupOptions.Parse([], sessionMode: true);

        direct.Command.Should().Be(StartupCommand.Desktop);
        direct.IsDirect.Should().BeTrue();
        direct.Headless.Should().BeFalse();
        direct.RawArguments.Should().ContainSingle().Which.Should().Be("--dev");

        session.Command.Should().Be(StartupCommand.Desktop);
        session.IsDirect.Should().BeFalse();
        session.RawArguments.Should().BeEmpty();
    }

    [Theory(DisplayName = "12.--dev 与命令或 session 额外参数互斥")]
    [InlineData("--dev", "--version")]
    [InlineData("--dev", "plugins")]
    [InlineData("plugins", "--dev")]
    [InlineData("--dev", "--text")]
    public void Test012(params string[] arguments)
    {
        StartupOptions options = StartupOptions.Parse(arguments);

        options.Command.Should().Be(StartupCommand.Invalid);
        options.IsDirect.Should().BeFalse();
    }

    [Fact(DisplayName = "13.session 模式不允许多余参数")]
    public void Test013()
    {
        StartupOptions options = StartupOptions.Parse(["--session"], sessionMode: true);

        options.Command.Should().Be(StartupCommand.Invalid);
        options.RawArguments.Should().ContainSingle().Which.Should().Be("--session");
    }

    #endregion
}
