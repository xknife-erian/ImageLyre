# UnitTest.ImageLyre.UI.Headless

本工程是第 10 套测试，也是本仓第一套真实 UI 测试：用 `Avalonia.Headless` 在无窗口平台上创建真实的 `ShellWindow`，覆盖标题与「文件」菜单头、菜单 Popup 子项、中英切换与关窗，以及 T04 的多次取壳同实例、无/有 `IHabitService` 建窗、非 UI 线程求值失败、非 UI 线程停止切回 UI 线程释放窗口与 `OnDispose` 不触碰 UI，把壳窗口的装配与停止从只能靠进程冒烟与人工点窗口，变成可重复的进程内断言。

## 意义

守住 T02/T03 与 T04 的 UI 自动化边界：壳插件经 `ShellModule.Build()` 交出的确实是同一个 `ShellWindow`，标题取自宿主本地化服务的 `lyre.shell.window.title`，菜单栏能渲染出「文件」顶层；`file.Open()` 后 AtomUI Popup 确实打开并渲染三个子项；切到 `en-US` 后标题与菜单头变为英文，切回 `zh-CN` 后恢复；`Close()` 触发 `Closed`；`ShellModule.StopServiceAsync()` 撤销主题菜单并在 UI 线程释放窗口，`OnDispose` 在后台线程只释放非 UI 句柄。其中菜单展开与中英切换替代了原先由桌面进程环境变量驱动的两个菜单/语言冒烟钩子；`LYRE_SMOKE_CLOSE_MS` 与 `LYRE_SMOKE_GOVERNANCE` 仍由 QA 冒烟脚本覆盖。

## 边界（不放什么）

- 不放生产代码或业务逻辑：测试只消费现有工程，不为测试把类型改成公开，也不复制壳的布局实现。
- 不启动完整 HostPlan：headless 会话里 `Application.Current.ApplicationLifetime` 为 `null`，`DesktopStartup.RunAsync` 需要 `IClassicDesktopStyleApplicationLifetime`，且完整 Bootstrap 还需要插件目录与 `release.manifest.json`。本工程用 `ShellModule` 的真实注入（`IModulesManager`、`SlotManager`、`LocalizationService`、`MenuRegistry`、`IIoCManager`，其中模块管理器提供壳必需的命令注册表替身与可选的 `IHabitService`）+ `Build()` 取壳，等价于宿主启动与 `MainWindowFactory.BuildShell()` 的取壳调用；**插件扫描与 HostPlan 取壳是登记缺口**，不在这里假装覆盖。
- 不引入 `Avalonia.Headless.XUnit`：它编译依赖 `xunit.v3.extensibility.core 3.2.2`，与仓内 xunit.v3 4.0.3 在 discovery 阶段抛 `MissingMethodException`；本工程只用 `Avalonia.Headless` 12.2.0 + `HeadlessUnitTestSession` + 普通 `[Fact]`（T01 实测结论，见 `PLAN-0005`）。
- 不覆盖关窗延时与治理面板：`LYRE_SMOKE_CLOSE_MS` 与 `LYRE_SMOKE_GOVERNANCE` 仍由 `scripts/qa` 的冒烟脚本驱动真实进程；治理面板自动化另立任务。
- 不做截图、像素或渲染性能断言：`UseHeadlessDrawing=true`，只断言控件树与文案。

## 依赖方向

引用 `ImageLyre.Module.Shell`（被测壳）、`ImageLyre.Localization`（真实本地化服务）、`ImageLyre.Shell.Menus`（真实菜单注册表）、`ImageLyre.UI.Desktop`（复用 `DesktopEntry.ConfigureAtomUI`，保证测试与桌面启动的主题/设计语言一致）、`ImageLyre.Contracts` 与 `ImageLyre.Shell.Contracts`（注入点与产物契约）。包依赖为 `xunit.v3`、`xunit.runner.visualstudio`、`Microsoft.NET.Test.Sdk`、`FluentAssertions`、`Avalonia.Headless` 12.2.0、`AtomUI.Desktop.Controls` 与 `Cangming.PicoPlugins`。

不直接引用 `ImageLyre.App`、`ImageLyre.Bootstrap` 或任何 Feature 工程；`ImageLyre.UI.Desktop` 的传递依赖（Bootstrap/Governance）只为复用 `DesktopEntry`，不启动 Host，也不改变任何生产工程的输出与行为。被 `src/ImageLyre.slnx` 的 `/Tests/` 引用。

## 怎么跑

构建走唯一入口 `dotnet build src/ImageLyre.slnx`，或单工程：

```powershell
dotnet build tests\UnitTest.ImageLyre.UI.Headless\UnitTest.ImageLyre.UI.Headless.csproj
```

跑测试直接执行产出的测试程序集（本机沙箱里 `dotnet test` 的 MTP 命名管道可能被拒，直跑最稳）：

```powershell
dotnet tests\UnitTest.ImageLyre.UI.Headless\bin\Debug\net10.0\UnitTest.ImageLyre.UI.Headless.dll
```

runner 由根 `global.json` 指定为 Microsoft.Testing.Platform；单个用例可用 `--filter-method "*Test001*"`。

## 边界变化时改哪份文档

先改 `docs/plans/lukan/PLAN-0005-架构第一期-基础能力.md` 的 T02/T03 判据与 `docs/design/lukan/DESIGN-0001-M1-插件骨架.md` §3.4（壳窗口）与 §3.9（冒烟钩子），再改本文件。新增 headless 依赖、改变取壳边界或把 HostPlan 缺口补上时，同时更新本文件的「依赖方向」与「边界」两节。
