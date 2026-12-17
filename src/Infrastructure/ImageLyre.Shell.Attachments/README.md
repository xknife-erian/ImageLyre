# ImageLyre.Shell.Attachments

## 意义

本工程承载**壳怎样接住一个界面项**的应用词汇：`DockPaneAttachment` 把「一页面板」表达成机制能识别、渲染层能挂载、排序规则能比较的对象；`CommandRegistryICommand` 把命令注册表里的一条命令适配成工具栏按钮可绑定的 `System.Windows.Input.ICommand`，让 About 与 Plugins 的工具栏和菜单共享同一 `CommandId`、同一可用性查询与同一执行入口。`DockPaneAttachment` 要实现 `Cangming.PicoPlugins` 的 `IFeatureAttachment`、`Cangming.Toolkit` 的 `IOrderable`，并携带 Avalonia 的 `Control`——这三件事决定了它既不能进机制包，也不能进契约层；`CommandRegistryICommand` 依赖 `ICommandRegistry` 契约与 UI 同步上下文，属于壳侧应用桥接而不是基础契约。

它与 cangming 路线包把 `ToolbarButtonAttachment`、`ContentAttachment` 放在 `Cangming.PicoPlugins.Avalonias` 是同一位置：基座只留机制，应用词汇归应用。本工程因此不叫 `.Contracts`，也不算契约层。

## 边界（不放什么）

- 不放槽位名与窗口标记：它们在 `ImageLyre.Shell.Contracts`，本工程引用它而不是复制常量；
- 不放壳的布局与渲染：本工程只描述"一页面板是什么"，`SlotPanel` 的覆写与挂载逻辑在壳插件工程里；
- 不放机制实现：只引用 `Cangming.PicoPlugins` 的附着物契约与 `Cangming.Toolkit` 的排序契约，不引用任何 cangming 实现包；
- 不放业务内容：内容控件由使用方传入，本工程不创建视图、不解析模板、不持有数据；
- 不放生命周期管理：M1 不提供运行期摘除，内容控件与窗口同生命周期。
- 不放业务动作：`CommandRegistryICommand` 只按 `CommandId` 查询与执行 `ICommandRegistry`，不注册命令、不改菜单、不保存业务状态，也不引用任何 Feature；没有 UI `SynchronizationContext` 时构造失败，不把可用性事件悄悄投递到后台线程。

## 依赖方向

引用 `Cangming.PicoPlugins`（`IFeatureAttachment`）、`Cangming.Toolkit`（`IOrderable`、`OrderRule`）、`Avalonia`（`Control`）与 `ImageLyre.Contracts`（`ICommandRegistry`、`CommandResult`）；被壳插件与各表达插件引用。不引用任何插件工程，也不引用 `ImageLyre.Shell.Contracts`——槽位名在那边，附着物与槽位名是两个正交的词汇。

## 边界变化时改哪份文档

先改 `docs/design/lukan/DESIGN-0001-M1-插件骨架.md` §3.1、§5.3 与本文件，再改壳插件与引用方；工具栏命令桥变化先改 `DESIGN-0009` §3 与 `PLAN-0013` T01；若要把某类附着物塞回契约层，必须先回答基线 §10.2 那条「契约层不得引用 UI 类型」，并按 `docs/adr/lukan/ADR-0001-插件机制架构基线.md` §5.4 另开 ADR，不允许在实现里顺手开口子。

## 提供什么

- `DockPaneAttachment`：可挂到辅助面板槽位的页面描述。
- `CommandRegistryICommand`：以 `ICommandRegistry` 与 `CommandId` 构造的 `ICommand` + `IDisposable` 适配器；构造要求 UI `SynchronizationContext`，`CanExecute` 实时查询并隔离异常，`Execute` 异步执行并把结果与异常回调到该上下文，只对自身命令的注册/注销与批量可用性事件触发 `CanExecuteChanged`，`Dispose` 后禁用、空操作、丢弃排队通知并停止订阅。
- 命令面三态（User/Automation/All）与工具栏命令桥的模板骨架见 [插件命令三态模板](../../../docs/guide/01-插件命令三态模板.md)。

## 测试接缝

- 适配器测试位于 `tests/UnitTest.ImageLyre.Module.Shell`：使用手写命令注册表替身与手动 `SynchronizationContext` 覆盖构造失败、当前/显式上下文、实时可用性、成功/失败/异常回调、非阻塞执行、事件过滤、释放丢弃排队通知与重复释放，不使用真实窗口或 sleep。
