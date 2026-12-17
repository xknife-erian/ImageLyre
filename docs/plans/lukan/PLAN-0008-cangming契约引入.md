# PLAN-0008：cangming 契约引入

| 版本 | 日期 | 状态 | 作者 | 说明 |
| :--- | :--- | :--- | :--- | :--- |
| 0.1 | 2026-12-15 | 历史 | lukan | 按价值与依赖排出 cangming Platform/Shell 契约的引入顺序；先命令与快捷键，再长任务与反馈，再文件/凭据、输出/诊断、平台安全；契约抄录、不引 cangming 包；新状态流用 `IObservable` |
| 0.2 | 2026-12-15 | 历史 | lukan | 按插件形态统一原则补实现形态：命令/键表/动作条件优先做成模块契约，Shell/Feature 用 Require+Use 消费；IoC 只作登记例外；补充 DisplayName 本地化、System.Reactive、IHotkeyManager 与 IMenuRegistry 的前置决策 |
| 0.3 | 2026-12-15 | 历史 | lukan | 首个单项 `ICommandRegistry` 分析完成（`docs/analyses/lukan/2026-12-15-ICommandRegistry引入分析.md`）：发现 cangming InMemory 不解析 When/不订阅动作条件；待设计决策后再写实施计划 |
| 0.4 | 2026-12-15 | 历史 | lukan | `ICommandRegistry` 设计落地：DESIGN-0006（核心契约进基础 Contracts、IObservable 自有载荷无 Rx、命令/动作条件各自为 Module、When 实现、Undo/Redo 边界）；下一步实施计划 |
| 0.5 | 2026-12-15 | 历史 | lukan | 条件状态服务定名 `IActionConditionStateService`，模块定名 `ImageLyre.Module.ActionConditions`；同步 DESIGN-0006 0.2 与分析引用 |
| 0.6 | 2026-12-15 | 历史 | lukan | DESIGN-0006 0.3 处置三视角评审：契约进基础 Contracts 且无 Rx；When 第一期仅布尔、求值归动作条件服务；分派/键过滤/句柄代际/可发现性/本地化/Undo 自闭环；同步任务拆分与 §8 前置决策 |
| 0.7 | 2026-12-15 | 历史 | lukan | DESIGN-0006 0.4：条件契约独立 `ActionConditions` 命名空间、编译句柄原子求值、单 drainer、事件语法、提供方停止语义、取消结果、CommandSurface/参数化命令、诊断码；计划任务/§2.2 同步 |
| 0.8 | 2026-12-15 | 历史 | lukan | DESIGN-0006 0.5：动作条件值域收窄 bool；命令/条件停止语义对称；事件 diff 由 drainer 负责；队列合并/有界；取消/超时分离；本期不注册参数化公共命令；Category/Description 回退与 TryGet 前置；CommandId 稳定性 |
| 0.9 | 2026-12-15 | 历史 | lukan | DESIGN-0006 0.6：Resync 溢出信号、OnStop 等待当前回调、Evaluate 固定最后快照、ExecuteAsync 失败表、默认面 User、同菜单 CommandId 唯一、不做运行时别名、撤销场景收紧 |
| 0.10 | 2026-12-15 | 历史 | lukan | DESIGN-0006 0.7：停止不等待回调改用 stopped 检查、条件 present+bool 与合并规则、Automation 显式 opt-in、Undo 标签可刷新、条件键命名空间、T02b 补 TryGet/helper |
| 0.11 | 2026-12-15 | 历史 | lukan | DESIGN-0006 0.8：订阅方在途计数/资源释放协议、OnStop 等本服务回调、Resync 全量基线、TryGetActionCondition presence、三档 Surface 验收、模板三态 |
| 0.12 | 2026-12-15 | 历史 | lukan | DESIGN-0006 0.9：stopped/in-flight 原子门、UI 异步续体生命周期、连续溢出 Resync 合并、清除停止/参数化残留 |
| 0.13 | 2026-12-15 | 历史 | lukan | DESIGN-0006 0.10：服务侧 drainer 原子门、UI 续体令牌不计数、OnStop 5s 有界等待/管理器 15s 关系、LYRE-STOP-001 资源延迟释放 |
| 0.14 | 2026-12-15 | 历史 | lukan | DESIGN-0006 0.11：OnStop 按插件总预算 BUDGET；全部派生异步工作纳入；cangming 管理器 quiescence 登记为运行期停用/重建前置缺口 |
| 0.15 | 2026-12-15 | 历史 | lukan | DESIGN-0006 0.12：异步通则/截止时间传递写进正文、G-QUIESCE 登记、管理器重启移出本期 |
| 0.16 | 2026-12-15 | 历史 | lukan | DESIGN-0006 0.13：跨线程异步用 in-flight/租约、在飞命令纳入延迟释放、停止验收补齐 |
| 0.17 | 2026-12-15 | 历史 | lukan | DESIGN-0006 0.14：§10/§11 补原子门、共享 deadline、LYRE-STOP-001、派生异步、长命令、G-QUIESCE 负向验收 |
| 0.18 | 2026-12-15 | 历史 | lukan | DESIGN-0006 1.0 通过三视角十二轮评审；下一步写 ICommandRegistry 实施计划与任务书 |
| 0.19 | 2026-12-15 | 历史 | lukan | ICommandRegistry 实施计划已落 PLAN-0010 0.1（T01 Contracts、T02 ActionConditions、T03 Commands、T04 About 真实消费者、T05 收口），待评审后开工 |
| 0.20 | 2026-12-16 | 历史 | lukan | PLAN-0010 1.1 完成：T01/T02 已落地（17 套 568 项、QA/smoke 全过）；T02b 菜单迁移、T03 键表/热键与后续契约仍待做 |
| 0.21 | 2026-12-16 | 正在实施 | lukan | 作者确认 PLAN-0008 进入实施；T01/T02 已完成（PLAN-0010 1.2），T03 键表/热键与 T02b 菜单迁移待分配；P2–P6 未启动 |
| 0.22 | 2026-12-16 | 正在实施 | lukan | T03 键表/热键核心由 PLAN-0011 1.2 完成（IKeybindingService/IKeyboardShortcutDispatcher、shortcuts.toml、Shell F1 适配）；旧 IKeybindingMap/IHotkeyManager/Preference 口径作废；新增 T03b ImageJ 映射/IX-13；T02b 前置已满足；P2–P6 未启动 |
| 0.23 | 2026-12-16 | 正在实施 | lukan | 按 DESIGN-0008 0.2 拆分 T02b：T02b 只做菜单主链；工具栏命令化（T02b-T）、命令面板与快捷键搜索（T02b-P）、命令面三态模板示例（T02b-S）另列；同步范围与验收，避免把未实现的入口算入 T02b |
| 0.24 | 2026-12-16 | 正在实施 | lukan | 对齐 DESIGN-0008 0.3 与 IX-11：缺当前语言但中文回退命中时仍记录缺翻译诊断，`Get` 返回值不变；T02b 完成判据改为不显示裸键或旧语言文本，中文兜底按需求记录诊断 |
| 0.25 | 2026-12-16 | 正在实施 | lukan | T02b 菜单主链由 PLAN-0012 1.1 完成（19 套 887 项、6 份 QA/smoke 与桌面 F1 复核）；T02b-T/T02b-P/T02b-S 待做；T03b ImageJ 映射与 P2–P6 未启动 |
| 0.26 | 2026-12-17 | 正在实施 | lukan | 按 DESIGN-0009 0.3 扩充 T02b-T/P/S 口径：T02b-T 共享 `CommandRegistryICommand`；T02b-P 增加 Shell View 菜单入口与命令面板搜索/最近/手势范围；T02b-S 产出改为指南+可编译三态夹具；菜单路径、全量跨语言标题、Agent/View 分区与壳内 overlay 登记为缺口 |
| 0.27 | 2026-12-17 | 正在实施 | lukan | T02b-T/T02b-P/T02b-S 由 PLAN-0013 1.1 完成（26 src/20 tests、1013 项、6 份 QA/smoke 与桌面命令面板冒烟）；T03b ImageJ 映射与 P2–P6 未启动；命令面板 overlay/Agent/View/Tab 分区、菜单路径/全量跨语言标题与 IME 人工冒烟登记缺口 |
| 0.28 | 2026-12-17 | 正在实施 | lukan | `PLAN-0014` R0 已落地：插件中心与宿主自检、`lyre.plugins.center`/扩展菜单取代旧插件面板入口；`lyre.plugins.refresh` 与 Plugins 工具栏/旧插件菜单退役；T03b ImageJ 映射、P2–P6、CLI `selfcheck`/`doctor` 命令与 G-QUIESCE 仍未交付 |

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
- 命令/动作条件核心（含 `IActionConditionStateService`/编译表达式）放 `ImageLyre.Contracts`；快捷键键表/热键、忙状态、通知、状态栏、输出/诊断面板等与壳/界面耦合的契约放 `ImageLyre.Shell.Contracts`；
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

> 2026-12-16 口径更新：P1 的快捷键契约已按 `DESIGN-0007` 1.2 落成 Lyre 自有 `IKeybindingService`/`IKeyboardShortcutDispatcher`，不再以 cangming 的 `IKeybindingMap`/`IHotkeyManager`/`KeyChord`/Preference 动态键作为第一期目标；cangming 相关契约仅作差异参考。T03b 的 ImageJ 映射与 T02b 的菜单迁移分开跟踪。

## 4 任务

| 任务 | 前置 | 产出 | 完成判据 |
| :--- | :--- | :--- | :--- |
| T01 命令/动作条件契约（已完成） | 无 | `ImageLyre.Contracts/Commands`、`/ActionConditions`、`/Keyboard`（原 `Input`）：命令描述/执行/可用性/CommandSurface/取消结果、布尔 `When`、`IActionConditionStateService` + 编译表达式、键数据；`IObservable` 自有载荷与快照 | 构建 0/0；不引 Avalonia/AtomUI/System.Reactive；契约注释写清线程/回放/hot；不引 cangming 包 |
| T02 命令/动作条件模块实现 | T01 | `ImageLyre.Module.ActionConditions`（状态+When 编译/求值）与 `ImageLyre.Module.Commands`（注册表、键过滤、diff/合并、句柄代际、分发 helper）；壳/Feature 菜单迁移不在本任务 | 两个模块可按默认模块契约解析；重复/非法/句柄/分派/键过滤有 TDD；现有 15 套不回退 |
| T02b 菜单与入口 CommandId 迁移（菜单主链，已完成，PLAN-0012 §9） | T02、T03 core（PLAN-0011 已完成） | 壳/Feature 菜单从 `Invoke` 迁到 `CommandId`；菜单项移除 `Gesture`，手势从 `IKeybindingService` 取；`IMenuRegistry` 改为同菜单 `(MenuId, CommandId)` 唯一、跨菜单允许；补 `ILocalizationService.TryGet`/`CommandDisplayText`；命令注册补齐（About/Preferences/Plugins/Theme）；Shell 菜单执行、可用性、刷新合并与停止处理；不含工具栏、命令面板与模板示例 | 菜单项不再保存或调用 Feature 回调；命令注册、菜单注册、可用性与手势刷新测试全绿；空顶层菜单、缺命令/非 User 命令不展示裸键；`IMenuRegistry` 新规则通过；语言切换不显示裸键或旧语言文本，缺当前语言翻译时按 IX-11 回退中文并记录诊断；工具栏/命令面板/模板明确另列 |
| T02b-T 工具栏命令化（已完成，PLAN-0013 §9） | T02b | `ImageLyre.Shell.Attachments` 共享 `CommandRegistryICommand`（UI 上下文、按命令过滤、Dispose 语义）；About/Plugins 工具栏改用对应命令并订阅可用性；不改变菜单主链 | 工具栏与菜单执行同一 `CommandId`；命令不可用时状态一致；适配器强制 UI 上下文、Dispose 后禁用/空操作；无 Feature 直调 |
| T02b-P 命令面板与快捷键搜索（已完成，PLAN-0013 §9） | T02b；需要独立 UI 设计 | 命令面板 Feature：打开、搜索（当前语言标题/DisplayName/Keywords/分类/描述/CommandId，Keywords 含旧菜单名）、最近命令、`Ctrl+K`/`Ctrl+9` 默认键、快捷键显示、可用性过滤与冲突可达；Shell View 菜单提供 `lyre.commands.palette` 入口；无模态浮动窗口（非壳内 overlay） | 按 T02b-P 计划验收命令面板可查快捷键、可搜索当前语言与 Keywords 中的旧菜单名、冲突或键表缺席时经 View 菜单仍可达；窗口失活关闭、IME 组合安全、最近去重上限与持久化、可用性置灰；菜单路径、全量跨语言标题、Agent/View/Tab 分区与 overlay 作为登记缺口，不冒充完成 |
| T02b-S 命令面三态模板与示例（已完成，PLAN-0013 §9） | T02b | 新增 `docs/guide/01-插件命令三态模板.md`（User/Automation/All 示例、Feature/Module 最小骨架、Keywords/标题/注册/回滚规则）与 `UnitTest.ImageLyre.Module.Commands` 编译级三态夹具；不新建生产插件工程 | 三档 Surface 示例可编译、可审阅；指南含可复制骨架与 README 链接；UI/自动化过滤口径与 DESIGN-0006 一致；计划口径已从“插件模板/README”改为“指南+编译夹具” |
| T03 键表、热键适配与覆盖持久化（核心已完成） | T02 | 由 PLAN-0011 1.2 完成：`ImageLyre.Shell.Contracts/Keybinding` 的 `IKeybindingService`/`IKeyboardShortcutDispatcher` 契约；`ImageLyre.Module.Keybindings` 与 `ImageLyre.Module.KeybindingDispatch` 两个模块；`shortcuts.toml` 专用存储；Shell 可选输入适配与 F1 真实触发；不引入 `IHotkeyManager`/`KeyChord`，不按命令写 Preference 动态键 | 键表冲突确定性报错；应用内快捷键在窗口激活时生效；用户覆盖持久化并可重开；`DefaultShortcut` 为唯一默认来源；以 PLAN-0011 §9 的 19 套 797 项、QA/smoke 与真实 F1 冒烟为验收证据；旧 cangming 形状、`IKeybindingMap` 与 Preference 口径由 DESIGN-0007 1.2 取代 |
| T03b ImageJ 兼容映射与 IX-13 对照（待做） | T03 core；映射所需命令目录内容可用 | `lyre.imagej` 内建预设的完整命令映射；IX-13 的 20 个高频动作键位覆盖与 100% 改动对照；可选 Ctrl、`&` 多物理键、StartupMacros/toolset 导入的差异清单；不包含编辑器 UI | 对照表与映射数据可复核；按 IX-13 验收高频动作 ≥95%、改动 100% 可查；未支持项逐条列出，不声称已导入宏/toolset |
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
| F 纪律 | 构建/测试/QA | 0/0；当前 20 套 1013 项 + 后续新增测试全绿；`verify-m1`/`verify-g2`/`verify-theme`/`smoke` 不回退 |

## 6 风险

1. **接口膨胀**：一次引入太多契约会形成大量无消费者接口；按上表逐项开任务，未到优先级的只登记不实现。
2. **实现缺口**：cangming 的默认只是 InMemory；通知、状态栏、文件对话框、热键、凭据必须写真实适配，工期不能按“有默认”估算。
3. **线程与泄漏**：`IObservable` 订阅不清理会拖住窗口；每个 UI 消费者要能证明订阅已释放。
4. **两套语义**：命令/菜单、通知/状态栏/忙、输出/诊断/日志各自边界要先写清，避免用户看到重复入口。
5. **Rx 依赖**：在契约层引 `System.Reactive` 会让插件/CLI 都带上它；先只放在需要的 Shell 契约工程，不扩散到基础契约。
6. **文档/布局延后**：P6 契约现在做没有真实消费者，容易变成空转接口。

## 7 建议的第一批

先开 **P1 命令/快捷键**：

1. T01 命令/动作条件契约（已完成）；
2. T02 ActionConditions/Commands 模块实现（已完成）；
3. T03 键表、热键与覆盖持久化核心（已完成，见 PLAN-0011）；T03b ImageJ 映射与 IX-13 对照待做；
4. T02b 菜单主链（已完成，见 PLAN-0012 §9）；工具栏 T02b-T、命令面板 T02b-P、三态模板 T02b-S 由 PLAN-0013 §9 完成。

若想先拿到最直接的体验收益，可以先做 **T06 文件对话框 + 凭据**：它能立刻补 Preference 里的路径手输和密码不落 TOML 两个缺口，随后再回到 P1。

P2/P3 不并行开工；P4 以后按消费者出现顺序开。P6 等文档和可调布局落地后另立计划。
## 8 0.2 补充：实现形态与前置决策

`PLAN-0009` 确立了「默认依赖走模块契约、`ISupportUsingIoC`/`ISupportUsingPlugin` 只作例外」后，本计划的 P1 不能只写“契约抄录 + 实现”，实现形态也要先定：

### 8.1 实现形态

- 命令核心契约放 `ImageLyre.Contracts/Commands`，动作条件契约放独立 `ImageLyre.Contracts/ActionConditions`；键数据放 `ImageLyre.Contracts/Keyboard`（2026-12-16 由 `Input` 更名）；命令/条件模型不引 Avalonia/AtomUI/System.Reactive；键表契约 `IKeybindingService`/`IKeyboardShortcutDispatcher` 按 `DESIGN-0007` 1.2 归 `ImageLyre.Shell.Contracts/Keybinding`，不引入 `IHotkeyManager`/`KeyChord`；
- 第一期：`IActionConditionStateService` 由 `ImageLyre.Module.ActionConditions` 提供，`ICommandRegistry` 由 `ImageLyre.Module.Commands` 提供；键表核心由 `ImageLyre.Module.Keybindings` 与 `ImageLyre.Module.KeybindingDispatch` 两个模块提供（PLAN-0011 已完成）；一个模块对外提供一个模块契约；
- Shell 与各 Feature 通过 `DeclareDependencies` 的 `Require/Optional` + context `Use/UseOptional` 消费，不通过 `IIoCManager.Resolve` 取这些模块契约；
- `IMenuRegistry` 已按 `ADR-0010` 定为宿主基础设施 IoC 例外，不再等 `PLAN-0009` 决定；菜单迁 `CommandId` 是独立 T02b，不与命令模块实现混做；
- `IHotkeyManager` 不作为命令快捷键入口；Shell 键盘事件由 `IKeyboardShortcutDispatcher` 与 Shell 输入适配器承担，系统级全局热键另行设计；不再以 IoC 绕过模块契约；
- `IPluginManager` 只用于已有清单扫描（Preference）、不用于解析命令/键表。

### 8.2 前置决策

| 编号 | 问题 | 建议 |
| :--- | :--- | :--- |
| D1 | `CommandDescriptor.DisplayName` 是否承担本地化 | 已定：`Surfaces` 含 `User` 必须给 `TitleKey`；`DisplayName` 只作回退/诊断；Category/Description 也需键并走回退链；UI 消费者渲染时用可判缺键的本地化解析（T02b 补 TryGet/helper），不展示裸键 |
| D2 | 是否在契约工程引 `System.Reactive` | 已定：命令/动作条件在基础 `ImageLyre.Contracts` 不引 Rx，使用 BCL `IObservable<T>` + ImageLyre 变更载荷；实现可内部用 Rx；键表契约后续若需 Unit 再只在 Shell 契约引 |
| D3 | `IHotkeyManager` 的位置 | 已由 DESIGN-0007 1.2 取代：不引入 `IHotkeyManager` 作为命令入口，改由 `IKeyboardShortcutDispatcher` + Shell 输入适配器；系统级全局热键另立设计 |
| D4 | `IMenuRegistry` 是否模块化 | 已由 ADR-0010 定为宿主 IoC 例外；T02b 可迁移菜单但不改其来源；现有 CommandId 全局唯一需改成多入口规则并测试 |
| D5 | 命令/键表/动作条件的模块边界 | 已定：ActionConditions 与 Commands 两模块；键表后续独立；一契约一模块；实现可参考 cangming 但不得照抄裸 Subject/锁内谓词 |

### 8.3 对任务的影响

- **T01** 仍可先做契约，依赖 D2 的结论；契约层不引入 Avalonia；
- **T02** 先交付 ActionConditions 与 Commands 两个实现模块及 TDD；键表核心 T03 已由 PLAN-0011 完成；壳/Feature 菜单在 T02b；
- **T03** 已按 DESIGN-0007/PLAN-0011 完成核心；`IHotkeyManager` 位置决定被取代，T03b ImageJ 映射与 T02b 菜单迁移分别跟踪；
- **T04–T07** 的忙/通知/文件/凭据同样按“能模块化就模块化、UI 适配才用 IoC 例外”执行。

## 9 ICommandRegistry 单项分析

分析文档：[2026-12-15-ICommandRegistry引入分析](analyses/lukan/2026-12-15-ICommandRegistry引入分析.md)。要点：

- 命令不是菜单附属物；任何 Feature/Module 可注册命令，菜单/快捷键/命令面板/自动化只是消费者；
- cangming `InMemoryCommandRegistry` 不解析 `When`、不订阅动作条件，不能原样当完整实现；
- `ICommandRegistry` 是命令容器，不保存 Undo/Redo 历史；带 `CommandId` 的历史条目只作来源元数据，历史记录必须自闭环。

## 10 ICommandRegistry 设计

设计文档：[DESIGN-0006 命令注册表与动作条件](design/lukan/DESIGN-0006-命令注册表与动作条件.md) 1.0 已评审。三视角十二轮评审全部接受，关键处置已落到 1.0：

- 核心契约（命令、动作条件、KeyCombination 数据）放基础 `ImageLyre.Contracts`；基础契约不引 `System.Reactive`，`IObservable<T>` 用自有载荷；实现可用 Rx 但不暴露 `Subject`；
- `When` 第一期只支持布尔表达式；动作条件服务同时负责状态与编译/求值，命令模块注册时编译并缓存引用键集，条件变化只重算受影响命令；
- 命令/动作条件模块各自为 `Pico` Module；命令模块 `Require + After` 动作条件；无 IoC/Plugin 注入；菜单 `IMenuRegistry` 按 ADR-0010 仍是宿主 IoC 例外；
- `CommandSurface`（User/Automation/All）默认 `User`，三档验收（User 仅 UI/Automation 仅 CLI·Agent/All 三处）；本期不注册参数化公共命令；`User` 命令必须有 `TitleKey`；Category/Description 必须键；新增 `GetAllCommands(surface)`/`TryGetActionCondition`；
- 分派规则：写操作不等待观察者；条件与命令各一个串行 drainer，锁外算 diff/分发、异常隔离；同流不并发，跨流每流至多一个在途；条件队列按 key 合并/有界，溢出 Resync 重建全量基线（连续溢出合并）；服务侧 drainer 与订阅方均用 stopped/in-flight 原子门；OnStop 按插件总预算（默认 5s，覆盖所有等待）、超时 LYRE-STOP-001 且资源延迟释放；UI 续体不计数、按令牌，跨线程异步用 in-flight/租约，在飞命令纳入延迟释放；When 编译句柄在最后快照上求值；
- 注册句柄绑定注册代际，旧句柄不误删新命令；插件 `OnStart` 失败回滚，`OnStop` 取消/等待本插件在飞命令；
- Undo/Redo 历史自闭环，标签保存本地化键/可刷新提供方，命令注销不使历史失效；当前无文档模型，不实现 undo/redo 契约；
- 菜单/快捷键/工具栏/命令面板统一以 CommandId 执行、CanExecute 置灰、Gesture 从键表取；`IMenuRegistry` 改为同菜单 `(MenuId, CommandId)` 唯一、跨菜单允许；该迁移与 TryGet/helper 是独立 T02b；
- 第一批实施顺序：T01 契约（已完成）→ T02 ActionConditions/Commands 模块（已完成）→ T03 键表/热键核心（已完成）→ T02b 菜单主链（已完成，PLAN-0012 §9）→ T02b-T/T02b-P/T02b-S（已完成，PLAN-0013 §9）；T03b ImageJ 映射按命令目录内容推进。
- 前置缺口 G-QUIESCE（不在本期实现）：运行期单插件停用/重建须解决 cangming 管理器的 quiescence（强制停止超时/重建不得 Dispose 仍在回调或命令中的旧实例，或由插件实现延迟释放）；本期只做协作式宿主关停，不启用运行期停用/重建。

下一步：T03 键表/热键核心按 PLAN-0011 §9 验收，T02b 菜单主链按 PLAN-0012 §9 验收，T02b-T/T02b-P/T02b-S 按 PLAN-0013 §9 验收；待做 T03b ImageJ 映射/IX-13 对照；P2–P6 未启动，G-QUIESCE 仍为运行期停用/重建前置缺口；命令面板 overlay/Agent/View/Tab 分区、菜单路径与全量跨语言搜索、IME 人工冒烟仍为登记缺口。

## 11 PLAN-0014 后续变化（2026-12-17）

`PLAN-0014` 1.1 完成 `DESIGN-0010` 1.1 的 R0：v2 发行清单与保护/操作可用性、宿主自检与 `lyre.startup/v1` 启动载荷、槽位诊断投影、Shell「扩展→插件…」与宿主级 `lyre.plugins.center`、About 同款只读插件中心窗口。旧顶部「插件」菜单、停靠面板、工具栏刷新按钮与 `lyre.plugins.refresh` 已退役；`lyre.plugins.center` 由 Shell 注册且无默认快捷键。`PLAN-0013` 的 Plugins 工具栏不再是现行交付物，About 工具栏与命令面板保留。当前收口计数为 26 src/20 tests、1084 项全绿（详见 `PLAN-0014` §8）；T03b ImageJ 映射、P2–P6、G-QUIESCE、CLI `lyre selfcheck`/`lyre doctor` 命令、R1+ 安装/启停/卸载与市场能力仍未交付，不因本次入口收敛而关闭。
