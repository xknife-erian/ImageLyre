using System.Reflection;
using Avalonia.Threading;
using Avalonia.VisualTree;
using FluentAssertions;
using ImageLyre.Contracts.Habits;
using ImageLyre.Module.Shell;
using ImageLyre.Shell.Contracts;
using Xunit;
using AtomMenu = AtomUI.Desktop.Controls.Menu;
using AtomMenuItem = AtomUI.Desktop.Controls.MenuItem;
using AtomPopup = AtomUI.Desktop.Controls.Popup;
using AvaloniaTextBlock = Avalonia.Controls.TextBlock;

namespace ImageLyre.UI.Headless.Tests;

/// <summary>真实 <see cref="ShellWindow"/> 的 headless 冒烟：标题/菜单、Popup 子项、语言切换与关窗。</summary>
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

            AtomMenu menu = FindRootMenu(window);
            string?[] headers = menu.Items.OfType<AtomMenuItem>()
                .Select(item => item.Header?.ToString())
                .ToArray();
            headers.Should().Contain("文件");
            headers.Should().Contain("视图");

            window.Close();
            Dispatcher.UIThread.RunJobs();
        });
    }

    [Fact(DisplayName = "2.展开文件菜单后 Popup 打开并渲染三个子项")]
    public async Task Test002()
    {
        await RunOnHeadlessUiAsync(() =>
        {
            using var harness = ShellWindowHarness.Create();
            ShellWindow window = harness.Window;

            window.Show();
            Dispatcher.UIThread.RunJobs();

            AtomMenuItem file = FindFileMenu(window);
            AtomPopup? popup = OpenSubMenu(file);

            file.IsSubMenuOpen.Should().BeTrue("Open() 后文件菜单应处于展开态");
            popup.Should().NotBeNull("文件菜单应有 PART_Popup");
            popup!.IsOpen.Should().BeTrue("Popup 应在 Open() 后打开");
            popup.Child.Should().NotBeNull("Popup 应有子内容");
            popup.Child!.IsVisible.Should().BeTrue("Popup 子内容应可见");

            string[] popupTexts = popup.Child.GetVisualDescendants()
                .OfType<AvaloniaTextBlock>()
                .Select(block => block.Text ?? string.Empty)
                .Where(text => !string.IsNullOrWhiteSpace(text))
                .ToArray();

            popupTexts.Should().Contain("中文");
            popupTexts.Should().Contain("English");
            popupTexts.Should().Contain("（菜单项由插件提供）");

            window.Close();
            Dispatcher.UIThread.RunJobs();
        });
    }

    [Fact(DisplayName = "3.en-US 后标题与文件菜单头切换为英文，再切回中文")]
    public async Task Test003()
    {
        await RunOnHeadlessUiAsync(() =>
        {
            using var harness = ShellWindowHarness.Create();
            ShellWindow window = harness.Window;

            window.Show();
            Dispatcher.UIThread.RunJobs();

            window.Title.Should().Be("ImageLyre 工作台");
            FindFileMenu(window).Header?.ToString().Should().Be("文件");

            harness.Localization.SetLanguageAsync("en-US").GetAwaiter().GetResult();
            Dispatcher.UIThread.RunJobs();
            window.Title.Should().Be("ImageLyre Workbench");
            FindFileMenu(window).Header?.ToString().Should().Be("File");
            harness.Localization.Current.Name.Should().Be("en-US");

            harness.Localization.SetLanguageAsync("zh-CN").GetAwaiter().GetResult();
            Dispatcher.UIThread.RunJobs();
            window.Title.Should().Be("ImageLyre 工作台");
            FindFileMenu(window).Header?.ToString().Should().Be("文件");

            window.Close();
            Dispatcher.UIThread.RunJobs();
        });
    }

    [Fact(DisplayName = "4.Close() 触发 Closed 并关闭窗口")]
    public async Task Test004()
    {
        await RunOnHeadlessUiAsync(() =>
        {
            using var harness = ShellWindowHarness.Create();
            ShellWindow window = harness.Window;

            window.Show();
            Dispatcher.UIThread.RunJobs();

            bool closed = false;
            window.Closed += (_, _) => closed = true;

            window.Close();
            Dispatcher.UIThread.RunJobs();

            closed.Should().BeTrue("Close() 必须触发 Closed");
            window.IsVisible.Should().BeFalse();
        });
    }

    [Fact(DisplayName = "5.视图菜单展开后三个主题项可见")]
    public async Task Test005()
    {
        await RunOnHeadlessUiAsync(() =>
        {
            using var harness = ShellWindowHarness.Create();
            ShellWindow window = harness.Window;

            window.Show();
            Dispatcher.UIThread.RunJobs();

            AtomMenuItem view = FindViewMenu(window);
            AtomPopup? popup = OpenSubMenu(view);

            popup.Should().NotBeNull("视图菜单应有 PART_Popup");
            popup!.Child.Should().NotBeNull();
            string[] texts = popup.Child!.GetVisualDescendants()
                .OfType<AvaloniaTextBlock>()
                .Select(block => block.Text ?? string.Empty)
                .Where(text => !string.IsNullOrWhiteSpace(text))
                .ToArray();

            texts.Should().Contain("浅色");
            texts.Should().Contain("深色");
            texts.Should().Contain("跟随系统");

            window.Close();
            Dispatcher.UIThread.RunJobs();
        });
    }

    [Fact(DisplayName = "6.重复 Build 取壳返回同一 ShellWindow 实例")]
    public async Task Test006()
    {
        await RunOnHeadlessUiAsync(() =>
        {
            using var harness = ShellWindowHarness.Create();

            object first = harness.Module.Build().Value;
            object second = harness.Module.Build().Value;

            first.Should().BeSameAs(second);
            first.Should().BeSameAs(harness.Shell);
        });
    }

    [Fact(DisplayName = "7.无 IHabitService 时仍构造壳窗口并保持 1280×800 居中几何")]
    public async Task Test007()
    {
        await RunOnHeadlessUiAsync(() =>
        {
            using var harness = ShellWindowHarness.Create();

            harness.Window.Width.Should().Be(1280);
            harness.Window.Height.Should().Be(800);
            harness.Window.WindowStartupLocation.Should().Be(Avalonia.Controls.WindowStartupLocation.CenterScreen);
        });
    }

    [Fact(DisplayName = "8.注入 IHabitService 后按记录恢复 1100×700 几何与手动定位")]
    public async Task Test008()
    {
        await RunOnHeadlessUiAsync(() =>
        {
            var habits = new FakeHabitService();
            habits.Seed(new HabitKey("Width", "window", "main"), 1100d);
            habits.Seed(new HabitKey("Height", "window", "main"), 700d);
            habits.Seed(new HabitKey("Left", "window", "main"), 100d);
            habits.Seed(new HabitKey("Top", "window", "main"), 100d);

            using var harness = ShellWindowHarness.Create(habits);

            harness.Window.Width.Should().Be(1100);
            harness.Window.Height.Should().Be(700);
            harness.Window.WindowStartupLocation.Should().Be(Avalonia.Controls.WindowStartupLocation.Manual);
        });
    }

    [Fact(DisplayName = "9.在非 UI 线程求值壳窗口时抛出明确的 UI 线程异常")]
    public async Task Test009()
    {
        await RunOnHeadlessUiAsync(() =>
        {
            ShellModule module = ShellWindowHarness.CreateStartedModule();
            Exception? captured = null;
            int uiThreadId = Environment.CurrentManagedThreadId;
            int workerThreadId = 0;
            var worker = new Thread(() =>
            {
                workerThreadId = Environment.CurrentManagedThreadId;
                try
                {
                    _ = module.Build().Value;
                }
                catch (Exception ex)
                {
                    captured = ex;
                }
            })
            {
                IsBackground = true,
            };

            worker.Start();
            worker.Join(TimeSpan.FromSeconds(5)).Should().BeTrue("非 UI 线程求值不应等待 UI 线程");
            workerThreadId.Should().NotBe(uiThreadId, "线程夹具必须在非 UI 线程执行");

            captured.Should().BeOfType<InvalidOperationException>()
                .Which.Message.Should().Contain("UI 线程");

            module.StopServiceAsync().GetAwaiter().GetResult().Should().BeTrue();
            module.Dispose();
        });
    }

    [Fact(DisplayName = "10.非 UI 线程调用 Stop 切回 UI 线程释放窗口并撤销主题菜单，Stop×2 幂等")]
    public async Task Test010()
    {
        await RunOnHeadlessUiAsync(() =>
        {
            using var harness = ShellWindowHarness.Create();
            ShellWindow window = harness.Window;
            harness.Menus.Menus.Select(menu => menu.Id).Should().Contain("view");

            bool stopped = false;
            Exception? stopError = null;
            var stopThread = new Thread(() =>
            {
                try
                {
                    stopped = harness.Module.StopServiceAsync().GetAwaiter().GetResult();
                }
                catch (Exception ex)
                {
                    stopError = ex;
                }
            })
            {
                IsBackground = true,
            };

            stopThread.Start();
            while (stopThread.IsAlive)
            {
                Dispatcher.UIThread.RunJobs();
                Thread.Yield();
            }
            stopThread.Join();

            stopError.Should().BeNull();
            stopped.Should().BeTrue();
            harness.Menus.Menus.Should().BeEmpty();
            harness.Localization.SetLanguageAsync("en-US").GetAwaiter().GetResult();
            Dispatcher.UIThread.RunJobs();
            window.Title.Should().Be("ImageLyre 工作台");
            harness.Module.StopServiceAsync().GetAwaiter().GetResult().Should().BeTrue();
            harness.Menus.Menus.Should().BeEmpty();

            Exception? disposeError = null;
            var disposeThread = new Thread(() =>
            {
                try
                {
                    harness.Module.Dispose();
                }
                catch (Exception ex)
                {
                    disposeError = ex;
                }
            })
            {
                IsBackground = true,
            };
            disposeThread.Start();
            disposeThread.Join(TimeSpan.FromSeconds(5)).Should().BeTrue("OnDispose 不应等待 UI 线程");
            disposeError.Should().BeNull();
        });
    }

    [Fact(DisplayName = "11.OnDispose 在后台线程只释放非 UI 菜单句柄，不依赖 UI 线程")]
    public async Task Test011()
    {
        await RunOnHeadlessUiAsync(() =>
        {
            using var harness = ShellWindowHarness.Create();
            harness.Menus.Menus.Select(menu => menu.Id).Should().Contain("view");
            Exception? disposeError = null;

            var disposeThread = new Thread(() =>
            {
                try
                {
                    harness.Module.Dispose();
                }
                catch (Exception ex)
                {
                    disposeError = ex;
                }
            })
            {
                IsBackground = true,
            };
            disposeThread.Start();
            disposeThread.Join(TimeSpan.FromSeconds(5)).Should().BeTrue("OnDispose 不应等待 UI 线程");

            disposeError.Should().BeNull();
            harness.Menus.Menus.Should().BeEmpty();
        });
    }

    [Fact(DisplayName = "12.取壳贡献四个一级槽位，重复取壳不重复贡献")]
    public async Task Test012()
    {
        await RunOnHeadlessUiAsync(() =>
        {
            using var harness = ShellWindowHarness.Create();
            string[] slots = [.. harness.Slots.GetAllSlots().Select(slot => slot.Name)];
            string[] expected = [
                ShellSlots.Toolbar, ShellSlots.Viewport, ShellSlots.Panel, ShellSlots.StatusBar];

            slots.Should().BeEquivalentTo(expected);

            _ = harness.Module.Build().Value;
            harness.Slots.GetAllSlots().Should().HaveCount(4);
        });
    }

    private static AtomMenu FindRootMenu(ShellWindow window) =>
        window.GetVisualDescendants()
            .OfType<AtomMenu>()
            .Single(menu => menu.Items.OfType<AtomMenuItem>()
                .Any(item => item.Header?.ToString() is "文件" or "File"));

    private static AtomMenuItem FindFileMenu(ShellWindow window) =>
        window.GetVisualDescendants()
            .OfType<AtomMenuItem>()
            .Single(item => item.Header?.ToString() is "文件" or "File");

    private static AtomMenuItem FindViewMenu(ShellWindow window) =>
        window.GetVisualDescendants()
            .OfType<AtomMenuItem>()
            .Single(item => item.Header?.ToString() is "视图" or "View");

    /// <summary>打开子菜单并读 AtomUI <c>MenuItem</c> 的 <c>PART_Popup</c>；Popup 是私有字段，测试用反射读取。</summary>
    /// <remarks>
    /// 反射只用于观测 AtomUI 的 Popup 是否真的打开；若未来 AtomUI 改了字段名，本测试应随控件版本一起更新，
    /// 不能把字段名提升为生产契约。
    /// </remarks>
    private static AtomPopup? OpenSubMenu(AtomMenuItem item)
    {
        item.Open();
        Dispatcher.UIThread.RunJobs();

        return (AtomPopup?)typeof(AtomMenuItem)
            .GetField("_popup", BindingFlags.Instance | BindingFlags.NonPublic)?
            .GetValue(item);
    }

    private sealed class FakeHabitService : IHabitService
    {
        private readonly Dictionary<string, object> _values = [];

        public void Seed(HabitKey key, object value) => _values[key.ToString()] = value;

        public T GetValue<T>(HabitKey key, T defaultValue) =>
            TryGetValue(key, out T value) ? value : defaultValue;

        public bool TryGetValue<T>(HabitKey key, out T value)
        {
            if (_values.TryGetValue(key.ToString(), out object? raw) && raw is T typed)
            {
                value = typed;
                return true;
            }

            value = default!;
            return false;
        }

        public void RecordValue<T>(HabitKey key, T value) => _values[key.ToString()] = value!;

        public void Flush()
        {
        }

        public void Reset() => _values.Clear();
    }
}
