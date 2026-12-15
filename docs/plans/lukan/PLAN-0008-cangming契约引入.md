# PLAN-0008：cangming 契约引入

| 版本 | 日期 | 状态 | 作者 | 说明 |
| :--- | :--- | :--- | :--- | :--- |
| 0.1 | 2026-12-15 | 历史 | lukan | 按价值与依赖排出 cangming Platform/Shell 契约的引入顺序；先命令与快捷键，再长任务与反馈，再文件/凭据、输出/诊断、平台安全；契约抄录、不引 cangming 包；新状态流用 `IObservable` |
| 0.2 | 2026-12-15 | 历史 | lukan | 按插件形态统一原则补实现形态：命令/键表/动作条件优先做成模块契约，Shell/Feature 用 Require+Use 消费；IoC 只作登记例外；补充 DisplayName 本地化、System.Reactive、IHotkeyManager 与 IMenuRegistry 的前置决策 |
| 0.3 | 2026-12-15 | 历史 | lukan | 首个单项 `ICommandRegistry` 分析完成（`docs/analyses/lukan/2026-12-15-ICommandRegistry引入分析.md`）：发现 cangming InMemory 不解析 When/不订阅动作条件；待设计决策后再写实施计划 |
| 0.4 | 2026-12-15 | 历史 | lukan | `ICommandRegistry` 设计落地：DESIGN-0006（核心契约进基础 Contracts、IObservable 自有载荷无 Rx、命令/动作条件各自为 Module、When 实现、Undo/Redo 边界）；下一步实施计划 |
| 0.5 | 2026-12-15 | 待评审 | lukan | 条件状态服务定名 `IActionConditionStateService`，模块定名 `ImageLyre.Module.ActionConditions`；同步 DESIGN-0006 0.2 与分析引用 |

## 1 目标

把 cangming 中**对 ImageLyre 当前与下一阶段有真实消费者**的契约，按可独立交付的顺序引入；不追求“一套 cangming 全部铺开”。每个引入的契约都必须同时有：

- 本仓契约（`ImageLyre.Contracts` 或 `ImageLyre.Shell.Contracts`，视 UI 依赖）；
- 至少一个真实消费者或明确的下一消费者；
- 一个实现（插件模块或宿主适配器）与测试；
- 不重复已有自建契约。

## 2 边界与原则

### 2.1 已有自建，不替换

| 能力 | 本仓已有 | 决策 |
| :--- | :--- | :--- |
| 首选项 | `IPreferencesService` + Preference 插件/界面 | 不引 cangming `IPreferencesManager` |
| 习惯 | `IHabitService` + `HabitKey`/`HabitService` 插件 | 不引 cangming `IUserStateMemory` |
| 本地化 | `ImageLyre.Contracts.ILocalizationService` | 不引 Shell `ILocalizationService` |
| 菜单 | `ImageLyre.Shell.Contracts.IMenuRegistry` | 不引 `IMenuService`/`IMenuItem`；只把菜单项接到命令 Id |
| 主题 | `ImageLyre.Shell.Contracts.IThemeService` | 不引 Shell `IThemeManager` |
| 平台能力/性能 | 已抄录 `IPlatformCapabilities`/`IPerformanceMonitor` | 不重复引入 |
| 设置项元数据 | Preference 的 `PreferencePaletteParams` | 不引 `ISettingsDefinitionProvider` |
| 生命周期/宿主 | Bootstrap/DesktopStartup/`IApplicationShell` 自有 | 不引 `IApplicationShell`/`IWorkbenchLifecycleManager` |

### 2.2 契约归属

- 与 UI 无关：平台任务、凭据、文件对话框、全局异常、诊断、崩溃报告等放 `ImageLyre.Contracts`；
- 与壳/界面耦合：命令、快捷键、忙状态、通知、状态栏、输出/诊断面板等放 `ImageLyre.Shell.Contracts`；
- 契约不引 Avalonia/AtomUI；实现可以在 `ImageLyre.UI.Desktop`、壳/Feature 插件或新建基础设施工程。

### 2.3 依赖方式

- **不引 cangming 包**：沿用本仓抄录契约的做法，避免把演进权交回上游；
- `IObservable<T>` 本身是 BCL；cangming 契约里的 `System.Reactive.Unit` 与操作符需要 `System.Reactive`。第一期只在需要的 Shell 契约工程加这个包，`ImageLyre.Contracts` 尽量保持无 Rx；若平台契约也需要 `Unit`，再单独评估；
- 默认实现可以照搬 cangming 的 InMemory 版本作起点，但“能持久化/能显示”的都必须另写适配或插件，不能把 InMemory 当生产实现。

### 2.4 `IObservable` 规则

- 持续变化的状态/事件用 `IObservable`；单次结果用 `Task`，低频 CRUD 用同步/异步方法；
- 每个状态流配快照属性；注释三要素：触发线程、回放语义、hot；
- 服务不捕获 UI 线程；订阅方在 UI 边界 `ObserveOn`，窗口/Feature Dispose 时退订；
- 业务失败不 `OnError` 打死整条流，走结果/诊断；只有致命流才终止；
- 高频流必须节流/合并；不新增 `event`/`IObservable` 孪生接口；旧契约（本地化、主题、菜单）不翻修，需要时用 `Observable.FromEvent` 边界适配；
- 无界 `ReplaySubject`、`Subject` 外泄、字段里不清理的订阅，评审直接退回。

## 3 引入清单与优先级

| 优先级 | 契约 | 价值 | 默认实现/缺口 |
| :--- | :--- | :--- | :--- |
| P1 | `ICommandRegistry`、`IKeybindingMap`、`IActionConditionStateService`、`IHotkeyManager`、`IGlobalHotkeyManager`、`KeyCombination`/`KeyChord`、`CommandDescriptor`/`CommandResult` | 命令中心、快捷键覆盖与冲突、when 上下文；菜单 `CommandId/Gesture` 已有预留 | 前三者有 cangming InMemory 可抄；热键管理器需 Avalonia/Win32 适配 |
| P2 | `IBackgroundTaskManager`、`BackgroundTaskDescriptor`/`Status`/`Context`；`IBusyManager`；`INotificationService`、`INotificationCenter`、`IStatusBarManager` | 长任务排队/取消/进度，统一忙与通知反馈 | `IBackgroundTaskManager`、`IBusyManager`、`INotificationCenter` 有 InMemory；通知/状态栏需 AtomUI 适配 |
| P3 | `IFileDialogManager`、`ICredentialStore` | 首选项路径/文件路径可浏览；密码与 token 有安全归处 | 两者无默认实现；文件对话框接 Avalonia StorageProvider，凭据接平台凭据库 |
| P4 | `IOutputChannelManager`/`IOutputChannel`；`IDiagnosticAggregator` | 用户可见输出面板与问题面板，区别于日志 | 两者有 InMemory；面板 UI 与日志接入另行设计 |
| P5 | `IGlobalExceptionHandler`、`IDiagnosticService`、`ICrashReportService`、`IExternalChangeNotifier` | 未处理异常、诊断、崩溃报告、外部文件变更 | 视日志/治理/文档能力落地情况再决定；`IExternalChangeNotifier` 需文档 |
| P6（延后） | 文档系统、`IDocumentManager`、`IDocumentViewModel`、`IMostRecentlyUsedDocuments`、`IDocumentSessionPersistence`、`IUILayoutPersistence`、`IWorkbenchWindowStateManager`、编辑/查找/打印/拖放等 | 多图像文档与工作区 | 等 ImageLyre 有文档模型与可调布局后再立，不在本计划引入 |

明确不引：`IPreferencesManager`、`IUserStateMemory`、`ILocalizationService`、`IMenuService`、`IMenuItem`、`IThemeManager`、`ISettingsDefinitionProvider`、`IApplicationShell`、`IWorkbenchLifecycleManager`、`IPlatformCapabilities`、`IPerformanceMonitor`（已有/自建）。

## 4 任务

| 任务 | 前置 | 产出 | 完成判据 |
| :--- | :--- | :--- | :--- |
| T01 命令/快捷键契约 | 无 | `ImageLyre.Shell.Contracts/Commands` 与 `/Keybinding`：命令描述、注册/执行、可用性、`When`、键表、组合键；`IObservable` 流与快照 | 构建 0/0；不引 Avalonia；契约注释写清线程/回放/hot；不引 cangming 包 |
| T02 命令实现与壳接入 | T01 | 命令注册表/动作条件/键表实现（可抄 InMemory）；壳菜单从 `Invoke` 迁移到 `CommandId`，Gesture 从键表取；基础命令（打开、保存、关闭、首选项、关于等） | 菜单点击经命令执行；快捷键冲突确定性报错；已有命令行为不回归；TDD 覆盖 |
| T03 热键适配与覆盖持久化 | T02 | Avalonia `IHotkeyManager` 适配；快捷键用户覆盖存入 Preference（`shortcuts.*`）；设置页显示/修改 | 应用内快捷键在窗口激活时生效；覆盖持久化并可重开；冲突/无效键有明确失败 |
| T04 后台任务与忙状态 | T01 可并行（不依赖命令） | `IBackgroundTaskManager`、`IBusyManager` 契约与实现（插件或基础设施）；状态栏/壳接进度 | 启动任务可取消、进度可见；完成/失败/超时有通知；TDD 覆盖队列/取消/并发 |
| T05 通知与状态栏 | T04 | `INotificationService`（可加 `INotificationCenter`）、`IStatusBarManager` 的 AtomUI/壳适配；与壳状态栏槽位的关系写清 | Toast/通知历史/状态栏消息可用；不出现两套状态栏；亮/暗主题可读 |
| T06 文件对话框与凭据 | 无（建议在 T01 前可独立做） | `IFileDialogManager` Avalonia 适配；`ICredentialStore` 平台适配；Preference 路径/密码编辑器接上 | 首选项文件/路径可选；密码类型不再落 TOML；凭据不写日志/不落偏好 |
| T07 输出与诊断 | T04/T05 | `IOutputChannelManager` + `IDiagnosticAggregator` 契约/实现/面板；与日志/治理定义边界 | 输出通道追加/清空/显示；问题条目按 owner 提交；日志不混入问题面板 |
| T08 平台安全（可选） | T05/T07 | `IGlobalExceptionHandler`/`IDiagnosticService`/`ICrashReportService`/`IExternalChangeNotifier` 按需引入 | 每项有真实消费者与失败路径测试；未做项留缺口 |
| T09 收口 | T01–T08 选定范围 | A–F 记录、文档/设计回写、计划索引 | 构建/测试/QA；缺口登记 |

## 5 验收

| 编号 | 动作 | 判据 |
| :--- | :--- | :--- |
| A 契约归属 | 检查 `ImageLyre.Contracts`/`Shell.Contracts` | 不含 Avalonia/AtomUI；不引 cangming 包；不新增孪生接口 |
| B 流语义 | 抽查所有新 `IObservable` | 有快照属性或明确无状态；线程/回放/hot 注释齐全；订阅方可释放；高频流有节流 |
| C 消费者 | 每个引入契约 | 至少一个真实调用点；不是“先建接口等以后用” |
| D 失败路径 | 命令冲突、键表冲突、任务取消、文件取消、凭据失败、通知失败 | 均有确定性结果/诊断，不静默、不拖垮启动 |
| E 主题 | 通知/状态栏/首选项设置页 | 亮/暗可读，无固定颜色字面量；`verify-theme` 不回退 |
| F 纪律 | 构建/测试/QA | 0/0；既有 14 套 + 新增测试全绿；`verify-m1`/`verify-g2`/`verify-theme`/`smoke` 不回退 |

## 6 风险

1. **接口膨胀**：一次引入太多契约会形成大量无消费者接口；按上表逐项开任务，未到优先级的只登记不实现。
2. **实现缺口**：cangming 的默认只是 InMemory；通知、状态栏、文件对话框、热键、凭据必须写真实适配，工期不能按“有默认”估算。
3. **线程与泄漏**：`IObservable` 订阅不清理会拖住窗口；每个 UI 消费者要能证明订阅已释放。
4. **两套语义**：命令/菜单、通知/状态栏/忙、输出/诊断/日志各自边界要先写清，避免用户看到重复入口。
5. **Rx 依赖**：在契约层引 `System.Reactive` 会让插件/CLI 都带上它；先只放在需要的 Shell 契约工程，不扩散到基础契约。
6. **文档/布局延后**：P6 契约现在做没有真实消费者，容易变成空转接口。

## 7 建议的第一批

先开 **P1 命令/快捷键**：

1. T01 契约；
2. T02 命令实现与壳菜单迁移；
3. T03 热键适配与覆盖持久化。

若想先拿到最直接的体验收益，可以先做 **T06 文件对话框 + 凭据**：它能立刻补 Preference 里的路径手输和密码不落 TOML 两个缺口，随后再回到 P1。

P2/P3 不并行开工；P4 以后按消费者出现顺序开。P6 等文档和可调布局落地后另立计划。
## 8 0.2 补充：实现形态与前置决策

`PLAN-0009` 确立了「默认依赖走模块契约、`ISupportUsingIoC`/`ISupportUsingPlugin` 只作例外」后，本计划的 P1 不能只写“契约抄录 + 实现”，实现形态也要先定：

### 8.1 实现形态

- 契约放 `ImageLyre.Shell.Contracts/Commands` 与 `/Keybinding`；不引 Avalonia/AtomUI；
- `ICommandRegistry`、`IKeybindingMap`、`IActionConditionStateService` 各由一个插件模块提供（一个模块对外提供一个模块契约；`IKeybindingMap` 可硬依赖 `ICommandRegistry` 以装载默认绑定）；
- Shell 与各 Feature 通过 `DeclareDependencies` 的 `Require/Optional` + context `Use/UseOptional` 消费，不通过 `IIoCManager.Resolve` 取这些模块契约；
- 菜单迁移到 `CommandId` 前，先确认 `IMenuRegistry` 是否仍为宿主服务/IoC 例外（见 `PLAN-0009` T02b）；在此之前只做脚本/菜单项的 `CommandId` 预留，不改壳菜单取 `IMenuRegistry` 的方式；
- `IHotkeyManager` 是 Avalonia 输入适配，先登记为宿主 UI 服务例外或独立 UI 模块，二者选一，不悄悄用 IoC 绕过；
- `IPluginManager` 只用于已有清单扫描（Preference）、不用于解析命令/键表。

### 8.2 前置决策

| 编号 | 问题 | 建议 |
| :--- | :--- | :--- |
| D1 | `CommandDescriptor.DisplayName` 是否承担本地化 | 保留 cangming 的字符串字段；菜单显示仍用 `MenuItemDefinition.TitleKey`，命令名先作诊断/命令面板显示；若需运行时切换，另存 `TitleKey` 或重注册，不在 T01 擅自改契约形状 |
| D2 | 是否在 Shell 契约工程引 `System.Reactive` | `AvailableCommandsChanged`/`KeybindingsChanged` 使用 `IObservable<Unit>`；同意只在 `ImageLyre.Shell.Contracts` 引入，基础 `ImageLyre.Contracts` 保持无 Rx；版本集中到 `Directory.Packages.props` |
| D3 | `IHotkeyManager` 的位置 | 先作为 UI 宿主适配（登记 IoC 例外）；等窗口输入抽象稳定后再评估是否做成模块，不为了统一强塞进模块 |
| D4 | `IMenuRegistry` 是否模块化 | 由 `PLAN-0009` T02b 决定；PLAN-0008 的壳菜单 CommandId 迁移排在该结论之后 |
| D5 | 命令/键表/动作条件的模块边界 | 三个模块或一个组合模块？优先一契约一模块，避免一个模块对外多套契约；实现可从 cangming InMemory 抄起，但状态/生命周期需 TDD 锁定 |

### 8.3 对任务的影响

- **T01** 仍可先做契约，依赖 D2 的结论；契约层不引入 Avalonia；
- **T02** 改为先交付命令注册表、键表、动作条件三个实现模块及 TDD，再由独立任务迁壳/Feature 菜单；
- **T03** 的 `ISupportUsingIoC`/`IHotkeyManager` 位置按 D3 登记，不把 IoC 作为默认路径；
- **T04–T07** 的忙/通知/文件/凭据同样按“能模块化就模块化、UI 适配才用 IoC 例外”执行。

这节先作为评审补充；确认 D1–D5 后再把对应任务改写进 §4。
## 9 ICommandRegistry 单项分析

已先完成 P1 第一项的独立分析：[2026-12-15-ICommandRegistry引入分析](analyses/lukan/2026-12-15-ICommandRegistry引入分析.md)。结论摘要：

- 值得引入；但 cangming `InMemoryCommandRegistry` 不解析 `When`、不订阅 `IActionConditionStateService`，`AvailableCommandsChanged` 只覆盖注册/注销；不能原样当完整实现；
- 第一期建议实现 `When` 求值与动作条件订阅，`CanExecutePredicate` 只做查询时求值；不承诺任意 predicate 状态自动通知；
- `AvailableCommandsChanged` 用 `IObservable<Unit>`，只在 `Shell.Contracts` 引 `System.Reactive`；
- 菜单仍用 `TitleKey` 显示，`CommandDescriptor.DisplayName` 只作诊断/未来命令面板文本；`DefaultShortcut` 留给后续 `IKeybindingMap`；
- 命令/键表/动作条件按一契约一模块，不通过 IoC；`IActionConditionStateService` 是否 Required/Optional 留设计阶段定。

下一步：写 `ICommandRegistry` 设计文档，确定分析 §7 的 8 个决策后再写实施计划。
## 10 ICommandRegistry 设计

设计已落：[DESIGN-0006 命令注册表与动作条件](design/lukan/DESIGN-0006-命令注册表与动作条件.md) 0.2 待评审。核心决策：

- 命令核心契约（`ICommandRegistry`、`CommandDescriptor`、`CommandResult`、`IActionConditionStateService`、`KeyCombination` 数据）放 `ImageLyre.Contracts`，UI 无关；
- 基础契约不引 `System.Reactive`，`IObservable<T>` 使用 ImageLyre 自己的变更载荷（`CommandRegistryChange`/`ActionConditionChanged`）；
- 命令/动作条件各自为 Module（`ImageLyre.Module.Commands`、`ImageLyre.Module.ActionConditions`），默认模块契约、无 IoC/Plugin 注入；
- 第一期实现 `When` 求值与动作条件订阅；`CanExecutePredicate` 只在查询时求值，不承诺任意 predicate 自动通知；
- `ICommandRegistry` 不持有 Undo/Redo 历史；带 `CommandId` 的历史条目必须在注册表中可解析，文档内部条目可无命令身份；
- 菜单 `IMenuRegistry` 按 ADR-0010 保持宿主基础设施 IoC 例外；菜单/快捷键集成不在本设计内。

DESIGN-0006 §11 还有 5 个待评审项（TitleKey、When 字面子集、变更载荷粒度、Undo 宽松规则、基础契约归属）；评审后再写实施计划。