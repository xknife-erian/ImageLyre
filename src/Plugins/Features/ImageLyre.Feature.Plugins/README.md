# ImageLyre.Feature.Plugins

## 意义

G2 的插件治理面板：消费 `IPluginGovernance` 的只读快照，向辅助面板附一页三页签界面（插件 / 依赖 / 运行），向工具栏附刷新按钮，向菜单注册表登记 `CommandId` 为 `lyre.plugins.refresh` 的「插件 → 刷新治理面板」菜单项，并注册同名 User 命令供菜单与工具栏执行。工具栏按钮经 `ImageLyre.Shell.Attachments` 的 `CommandRegistryICommand` 绑定同一 `CommandId`，运行页承载五项运行读数，使 G 的治理与多语言证据可在治理面板落地后继续复跑。

## 边界（不放什么）

- 不放治理计算：行投影由 `ImageLyre.Governance` 的 `GovernancePanelModelBuilder` 完成，本工程只渲染模型。
- 不放启用/禁用/安装/卸载：G2 只读；任何写操作留给 G3/G4。
- 不引用任何 Module 或既有 Feature 工程；只通过契约、附着物词汇与路线包工作。
- 不放运行期摘除：面板标题、工具条标题与状态栏片段在附着时定稿，语言切换只刷新已有控件文本；受限片段只在启动时受限时附着，G3 再改成可刷新。
- 面板不捕获 `PluginsFeatureContext`：附着时只传 `OnStartAsync` 解析出的 `Lazy<T>?` 窄访问器，不把 context 交给 UI；附着一个面板时不解析可选契约，首次加载或显式刷新时才读取。
- 工具栏不保留手写 `ICommand` 包装：按钮命令是 `CommandRegistryICommand`，由 Feature 在 UI 线程的 `RegisterAttachments` 创建并持有；命令不可用时按钮禁用，停止或释放后适配器停止订阅、禁用并无操作。

## 依赖方向

模块依赖声明以 `PluginsFeature.DeclareDependencies` 为准：`Require<ICommandRegistry>` 与 `After<ICommandRegistry>` 用于启动期注册 `lyre.plugins.refresh`，`Optional<IPlatformCapabilities>`、`Optional<IPerformanceMonitor>` 与各自的 `After` 只表达提供者存在时的启动先后；宿主服务与可选契约取用入口是 `PluginsFeatureContext`（`Governance`、`Localization`、`Menus`、`Commands`、`Platform`、`Performance`，其中后两项为 `Lazy<T>?`）。本工程编译引用 `ImageLyre.Contracts`（治理、命令、本地化与运行读数契约）、`ImageLyre.Governance`（只读模型）、`ImageLyre.Shell.Contracts`（槽位与菜单注册表）、`ImageLyre.Shell.Attachments`（`DockPaneAttachment` 与 `CommandRegistryICommand`）、`Cangming.PicoPlugins`（Feature 基类与 IoC 注入）、`Cangming.PicoPlugins.Avalonias`（工具条与状态栏附着）、`Cangming.Toolkit`（显式 Order）、`Cangming.Logs`、`Avalonia` 与 `AtomUI.Desktop.Controls`；不引用 App、Bootstrap、任何 Module 或其它 Feature。必需的是治理、本地化与命令注册表；两个可选契约缺席时运行页显示不可用，面板仍能呈现受限状态。

## 边界变化时改哪份文档

先改 `docs/design/lukan/DESIGN-0005-插件形态与依赖约定.md` §2.1/§2.4/§4/§6、`docs/design/lukan/DESIGN-0009-工具栏命令化与命令面板.md` §3 与 `docs/plans/lukan/PLAN-0009-插件形态统一.md` 的 T07，再改 `docs/design/lukan/DESIGN-0001-M1-插件骨架.md` §5.8–§5.11、`docs/plans/lukan/PLAN-0002-G2-只读治理.md` 的 T08–T11、本文件、`GovernancePanelModelBuilder` 与本工程测试/冒烟脚本。G3 引入槽位撤销或可刷新状态栏后，删除本文件里“附着时定稿”的临时说明。

## 提供什么

- `IMenuRegistry` 上的「插件」顶层菜单与只带 `CommandId` 的「刷新治理面板」菜单项（`lyre.plugins.refresh`），以及 `ICommandRegistry` 上的同名 User 命令（`TitleKey` 复用现有刷新键，执行体触发一次治理刷新并返回成功）。
- `ShellSlots.Panel` 上的三页签治理面板 `PluginsPanel` 与 `ShellSlots.Toolbar` 上的刷新按钮（命令为 `CommandRegistryICommand`，绑定 `lyre.plugins.refresh`）；受限模式下额外贡献 `ShellSlots.StatusBar` 片段。
- `ILocalizationSource` 实现：提供 `lyre.feature.plugins.*` 的中英两套文案。
- 运行读数消费：平台能力与性能监控均为可选项，提供者缺席时运行页显示不可用，面板仍能呈现受限状态。
- 命令面三态（User/Automation/All）的模板与注册/回滚骨架见 [插件命令三态模板](../../../../docs/guide/01-插件命令三态模板.md)。

## 宿主基础设施例外

- `IPluginGovernance`：宿主组合根创建并刷新快照，Feature 通过 `ISupportUsingIoC` 注入 `PluginsFeatureContext` 后读取快照并订阅 `Changed`；这是宿主基础设施固定例外，不作为模块契约。
- `ILocalizationService` 与 `IMenuRegistry`：同样由宿主在 Host 前注册，经 `ISupportUsingIoC` 注入 `PluginsFeatureContext`；Feature 在 `OnStartAsync` 注册文案源与菜单。
- `ICommandRegistry` 是模块契约，经 `Require`/`After` 声明与 `PluginsFeatureContext.Commands` 的 `Lazy` 取得，不通过 IoC 容器获取。
- `IPlatformCapabilities` 与 `IPerformanceMonitor` 是模块契约，走 `Optional` 声明与 context 的 `Lazy<T>?` 取得，不通过 IoC 容器取用；二者都声明 `After` 仅表达提供者存在时的启动先后，不构成存在性保证。

## 释放什么

- `OnStartAsync` 按“文案源 → 命令 → 菜单 → 菜单项”注册并随后订阅治理/语言事件，任一步失败时按逆序释放已登记的命令句柄与菜单句柄、退订已挂事件后向上抛出，由管理器把插件判为 Failed；文案源没有移除接口，属于已知缺口。
- `OnStopAsync` 退订 `IPluginGovernance.Changed` 与 `ILocalizationService.LanguageChanged`，释放工具栏命令适配器、释放 `lyre.plugins.refresh` 命令句柄并撤销菜单与菜单项句柄；已排队的刷新回调在退订后不再刷新面板，面板与工具条/状态栏附着物因槽位无移除 API 仍可能残留，但工具条持有的已释放适配器只能禁用或空操作。
- `OnDispose` 做同一退订、工具栏适配器释放与命令/菜单句柄释放，不触碰窗口、控件或 Dispatcher；本 Feature 不持有窗口或后台任务。
- `OnStartAsync` 解析的 `Lazy<T>?` 访问器随 Feature 释放；面板只持有本地 `Lazy` 引用的窄 `Func<T?>`，不持有 context。

## 测试接缝

- 测试工程 `tests/UnitTest.ImageLyre.Feature.Plugins` 覆盖插件声明、依赖声明（`Require<ICommandRegistry>`、两项 `Optional` 与各自 `After`）、菜单/命令/订阅生命周期、`lyre.plugins.refresh` 命令描述符与经命令注册表执行、工具栏使用 `CommandRegistryICommand` 且命令注销后禁用、停止后点击不再触发、无手写 `RefreshCommand` 类型、`OnStartAsync` 失败回滚、`PluginsFeatureContext` 的 `Commands`/`Platform`/`Performance` 的 `Lazy` 形态、`RegisterAttachments` 不捕获 context 且附着时不对可选契约求值、首次/显式刷新才求值、可选契约缺席不抛异常与面板不吞掉契约异常。
- headless 会话复用 `UnitTest.ImageLyre.UI.Headless` 的夹具；测试只使用内存桩与假模块构建器，不启动完整 HostPlan、不读写用户目录。
- 面板刷新与 `IPluginGovernance.Snapshot` 的真实投影仍由治理测试与冒烟脚本覆盖。

## 怎么跑

构建走 `dotnet build src/ImageLyre.slnx`；测试直接执行产出的程序集：

```powershell
dotnet tests\UnitTest.ImageLyre.Feature.Plugins\bin\Debug\net10.0\UnitTest.ImageLyre.Feature.Plugins.dll
```

## 已知缺口

- cangming v1 的槽位与本地化源没有移除接口，停止后面板、工具条、状态栏附着物与文案源可能残留，归 G3/v2。
- 运行期插件启停与 `Stopped` 提供方语义不在 `PLAN-0009` 承诺内；`After` 只约束存在提供者时的启动先后，不承诺运行期顺序。
- 受限状态栏片段在启动时定稿，运行期治理快照从受限变为正常时不会自动移除；面板顶部受限提示随快照刷新。
- 可选契约的真实异常由 `PluginsPanel.Refresh` 向上传播，Feature 的加载/事件回调记录日志并继续界面事件链；用户界面不把异常伪装成“不可用”行。
- 工具栏刷新按钮已完成 T02b-T 的共享命令桥迁移，不再使用手写 `RefreshCommand`；命令面板与三态模板分别由 `ImageLyre.Feature.CommandPalette` 与 `docs/guide/01-插件命令三态模板.md` 承担。
