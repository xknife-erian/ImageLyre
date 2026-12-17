# UnitTest.ImageLyre.Feature.CommandPalette

`ImageLyre.Feature.CommandPalette` 的单元测试：依赖声明、两个 User 命令的描述符与默认键、中英文案完整性、启动失败回滚、窗口属性与单实例、焦点归还、失活关闭、Ctrl+K/Ctrl+9 模式切换、搜索结果与模式矩阵、最近命令持久化与失败隔离、手势、IME 组合与退化路径、刷新、执行成功/失败/异常、停止/释放与在途续体。

## 意义

命令面板的正确性分布在三类容易各自漂移的边界上：搜索必须只基于当前语言字段与 `Keywords` 且把不可用命令置灰仍保留；最近命令必须按 CommandId 去重、限十条并在 UI 线程读写习惯服务；窗口键盘路径必须在 IME 组合态与未知态下不误执行 Esc/Enter/上下键。本工程用真实 headless Avalonia 会话创建窗口，并用手写假命令注册表、键表、习惯服务与 IME 状态接缝驱动这些边界，防止「窗口打开但快捷键误触发」「历史被注销悄悄删除」「组合中输入法候选被窗口抢键」这类跨层回归。

## 边界（不放什么）

- 不放真实命令注册表、键表、习惯服务或插件扫描：命令注册表、键表与习惯服务按契约手写假实现；真实命令执行、键表持久化与习惯存储由 `UnitTest.ImageLyre.Module.Commands`、`UnitTest.ImageLyre.Module.Keybindings` 与 `UnitTest.ImageLyre.Module.HabitService` 覆盖。
- 不启动完整宿主或真实桌面窗口，不读写用户目录，不模拟真实中文 IME 候选窗：IME 用例通过注入的组合状态与包装客户端验证窗口分派，真实中文 IME 由桌面人工冒烟覆盖并在 Feature README 登记。
- 不做截图、主题像素或渲染性能断言；headless 只断言控件状态、焦点、模型与订阅。

## 依赖方向

引用 `ImageLyre.Feature.CommandPalette`、`ImageLyre.Localization`（真实本地化服务用于文案键完整性）与 `UnitTest.ImageLyre.UI.Headless`（复用 AtomUI/Avalonia headless 会话），包依赖为 `xunit.v3`、`xunit.runner.visualstudio`、`Microsoft.NET.Test.Sdk` 与 `FluentAssertions`。不引用其他 Feature、Module 或 App 工程；被 `src/ImageLyre.slnx` 的 `/Tests/` 引用。

## 测试口径

先用桩类型与方法体抛出 `NotImplementedException` 取得失败测试，再逐项实现到绿；交付前做改坏验证（把搜索的多词全命中条件、最近去重逻辑与 IME 组合键分派分别临时改坏，对应用例必须变红，还原后绿）。用例不使用 sleep、真实用户目录或依赖测试执行顺序。

## 怎么跑

构建走 `dotnet build src/ImageLyre.slnx`；跑测试直接执行产出的测试程序集：

```powershell
dotnet tests\UnitTest.ImageLyre.Feature.CommandPalette\bin\Debug\net10.0\UnitTest.ImageLyre.Feature.CommandPalette.dll
```

## 边界变化时改哪份文档

先改 `docs/plans/lukan/PLAN-0013-工具栏命令面板与三态模板实施.md` T02、`docs/design/lukan/DESIGN-0009-工具栏命令化与命令面板.md` §4/§6 与 Feature README，再改用例；新增 overlay、Agent/View/Tab 分区或菜单路径搜索时同步更新设计与本工程覆盖范围。
