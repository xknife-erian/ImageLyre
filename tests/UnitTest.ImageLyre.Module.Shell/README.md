# UnitTest.ImageLyre.Module.Shell

`ImageLyre.Module.Shell` 的单元测试工程，覆盖 `ShellStringSource` 的中英两套键、`lyre.shell.*` 前缀、未知键与同一键跨语言差异，`ShellModule` 主题命令与菜单生命周期、命令面板菜单项与主题命令 Keywords、扩展菜单与 `lyre.plugins.center` 宿主命令、`OnStartAsync` 回滚、`OnDispose` 兜底与 `ShellModuleContext` 约定，菜单投影的标题回退、命令过滤、诊断码、手势状态与空菜单隐藏，`ShellMenuRefreshScheduler` 的事件合并与打开延后，`ShellMenuCommandInvoker` 的异常隔离，快捷键输入适配的键/修饰键映射、焦点控件分类与输入上下文，以及通过 Avalonia headless 会话对真实 `ShellWindow` 验证菜单渲染、命令面板菜单项的缺失/非 User 隐藏与键表服务缺席/冲突点击、运行期注册/注销显隐、可用性刷新、点击经命令注册表、手势显示、语言切换、释放退订与键盘事件。窗口布局、取壳与非 UI 线程关闭窗口的视觉行为仍由 `UnitTest.ImageLyre.UI.Headless` 的 headless 测试验证。

## 意义

守住壳文案源的契约：`zh-CN` 与 `en-US` 的每个键都有精确文案，键统一以 `lyre.shell.` 开头，未知键返回 `false` 且不写入回退文案；同时守住壳模块在停止、失败与兜底释放时撤销命令与菜单句柄、在未注入上下文时抛出明确异常、不把失败静默降级，菜单在命令缺失、非 User、标题缺失与空菜单时隐藏并记录诊断，手势只来自 Effective 键表条目，以及键盘适配在焦点控件先处理、`Handled` 时序、异常隔离与释放退订上的行为。这些文案是壳菜单、状态栏、空态与语言切换控件唯一的文本来源，任何一处漏键都会让界面在切换语言后出现键名。

## 边界（不放什么）

- 不替代桌面视觉与真实输入验收：本工程的 headless 用例验证 `ShellWindow` 的 `KeyDown` 挂接、菜单渲染、命令点击、刷新、手势与释放路径，不验证真实中文 IME、AltGr、非 QWERTY 布局、真实窗口渲染或桌面启动生命周期；语言切换视觉刷新与多次取壳等仍由 `UnitTest.ImageLyre.UI.Headless` 验证，真实菜单 F1/点击/语言冒烟由桌面试跑覆盖。headless 测试类通过 `[Collection("HeadlessUi")]` 串行执行，避免多个 AtomUI 会话并发清理冲突。
- 不放 Bootstrap 与插件加载：那是 `UnitTest.ImageLyre.Bootstrap` 与 App 测试的范围。
- 不放翻译完整性审计：本工程只守住当前两套语言与已登记键，新增语言或新增键时同步扩测试。

## 依赖方向

引用 `ImageLyre.Module.Shell`、`ImageLyre.Localization`、`ImageLyre.Shell.Menus`、`xunit.v3`、`xunit.runner.visualstudio`、`Microsoft.NET.Test.Sdk`、`FluentAssertions`、`Avalonia.Headless`、`AtomUI.DesignLanguages.AntDesign` 与 `AtomUI.Desktop.Controls.Themes.AntDesign`；不引用 App、Bootstrap 或其他插件。被 `src/ImageLyre.slnx` 的 `/Tests/` 引用。

## 怎么跑

构建走 `dotnet build src/ImageLyre.slnx`；跑测试直接执行产出的测试程序集：

```powershell
dotnet tests\UnitTest.ImageLyre.Module.Shell\bin\Debug\net10.0\UnitTest.ImageLyre.Module.Shell.dll
```

`dotnet test` 在本机沙箱里会因为 MTP 的命名管道被拒而握手失败，这不是测试本身的问题；换到普通终端后 runner 由根 `global.json` 指定为 Microsoft.Testing.Platform。

## 边界变化时改哪份文档

先改 `docs/design/lukan/DESIGN-0001-M1-插件骨架.md` §5.6、`DESIGN-0005-插件形态与依赖约定.md` §2.3/§4 与 `ImageLyre.Module.Shell` 的 README，再改本文件；快捷键输入适配变化先改 `DESIGN-0007` §5 与 `PLAN-0011` T04；菜单执行、可用性、手势与刷新变化先改 `DESIGN-0008` 与 `PLAN-0012` T04；新增语言、键、切换控件或生命周期规则时同步改壳的 `ShellStringKeys`/`ShellStringSource`/`ShellModule` 与本工程测试。
