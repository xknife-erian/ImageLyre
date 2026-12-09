using Avalonia.Threading;
using Avalonia.VisualTree;
using FluentAssertions;
using ImageLyre.Module.Shell;
using Xunit;
using AtomMenu = AtomUI.Desktop.Controls.Menu;
using AtomMenuItem = AtomUI.Desktop.Controls.MenuItem;

namespace ImageLyre.UI.Headless.Tests;

/// <summary>真实 <see cref="ShellWindow"/> 的第一条 headless 冒烟：窗口类型、标题与文件菜单头。</summary>
/// <remarks>
/// 本类只建立骨架，不覆盖 T03 的菜单展开、语言切换与关窗断言；那些行为由后续测试补齐。
/// </remarks>
public sealed class HeadlessShellWindowTests : HeadlessUiTestBase
{
    [Fact(DisplayName = "1.headless 下创建真实 ShellWindow 并读到标题与文件菜单头")]
    public async Task Test001()
    {
        await RunOnHeadlessUiAsync(() =>
        {
            using var harness = ShellWindowHarness.Create();
            ShellWindow window = harness.Window;

            window.Show();
            Dispatcher.UIThread.RunJobs();

            harness.Shell.Should().BeOfType<ShellWindow>($"{nameof(ShellModule.Build)} 必须交出真实壳窗口");
            window.Title.Should().Be("ImageLyre 工作台");

            AtomMenu menu = window.GetVisualDescendants().OfType<AtomMenu>().Single();
            AtomMenuItem file = menu.Items.OfType<AtomMenuItem>().Single();
            file.Header?.ToString().Should().Be("文件");

            window.Close();
            Dispatcher.UIThread.RunJobs();
        });
    }
}
