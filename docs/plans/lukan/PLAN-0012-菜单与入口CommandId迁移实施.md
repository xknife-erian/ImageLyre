# PLAN-0012：菜单与入口 CommandId 迁移实施

| 版本 | 日期 | 状态 | 作者 | 说明 |
| :--- | :--- | :--- | :--- | :--- |
| 0.1 | 2026-12-16 | 历史 | lukan | 承接 `DESIGN-0008` 1.0 与 `PLAN-0008` 0.24 T02b 菜单主链：本地化 TryGet/命令展示回退、菜单契约与 IMenuRegistry、Feature 命令注册、Shell 菜单执行/可用性/手势/刷新与收口；不含 T02b-T/T02b-P/T02b-S |
| 1.0 | 2026-12-16 | 历史 | lukan | 作者已批准 T02b 开始；按 DESIGN-0008 1.0 执行 T01–T05，T02b-T/T02b-P/T02b-S 不纳入本计划 |
| 1.1 | 2026-12-16 | 已完成（带登记缺口） | lukan | T01–T05 完成：19 套 887 项、6 份 QA/smoke 通过，T02b 菜单主链完成；T02b-T/T02b-P/T02b-S、T03b ImageJ 映射与 P2–P6 未启动，观察项与缺口登记在 §9 |

## 1 目标与范围

本计划把 [DESIGN-0008](../../design/lukan/DESIGN-0008-菜单与入口CommandId迁移.md) 1.0 的 T02b 菜单主链落到可测试、可构建、可在桌面壳验证的实现：补 `ILocalizationService.TryGet` 与 `CommandDisplayText`；将 `MenuItemDefinition` 收敛为 `CommandId` 唯一动作身份并修正 `IMenuRegistry` 同菜单唯一规则；补齐 About/Preferences/Plugins 与 Theme 命令注册；让 ShellWindow 经命令注册表执行、按 `CanExecute` 置灰、按 `IKeybindingService` 显示手势，并合并刷新、处理菜单打开/空菜单/服务先停/窗口释放。

明确不做：T02b-T 工具栏命令化、T02b-P 命令面板 Feature/搜索/最近命令/`Ctrl+K`、T02b-S 三态命令面模板与示例；不实现 T02b-T 的共享 `ICommand` 适配层，不把 About/Plugins 工具栏的 cangming `ICommand` 包装当成已命令化；壳自有「文件」菜单语言项与占位项不再改造。

## 2 输入与前置

- 设计：[DESIGN-0008](../../design/lukan/DESIGN-0008-菜单与入口CommandId迁移.md) 1.0 已评审（平台架构/交互两视角接受）；分析：[菜单入口 CommandId 迁移分析](../../analyses/lukan/2026-12-16-菜单入口CommandId迁移分析.md)。
- 总计划：[PLAN-0008](PLAN-0008-cangming契约引入.md) 0.24 T02b 菜单主链，T02b-T/T02b-P/T02b-S 另列。
- 形态约束：`ADR-0010`、`DESIGN-0005`；Feature/Shell 的模块依赖用 `Require/Optional` + `Use/UseOptional`；`IMenuRegistry`/`ILocalizationService` 仍是 ADR-0010 的宿主 IoC 例外；`IKeybindingService`/`IKeyboardShortcutDispatcher` 保持 Optional，`ICommandRegistry` 为 Shell 必需依赖。
- 当前基线：25 个 src 工程、19 套测试、797 项；本计划不新增工程，新增/更新测试计入既有套件。`ILocalizationService` 目前只有 `LocalizationService` 一个实现；新增成员需同步接口注释、实现与测试。
- 设计前置已满足：`DESIGN-0006` 1.3、`DESIGN-0007` 1.2、`DESIGN-0008` 1.0 已定稿。

## 3 任务总览

```mermaid
flowchart LR
    T01["T01 本地化 TryGet 与命令展示"] --> T02["T02 菜单契约与 IMenuRegistry"]
    T02 --> T03["T03 Feature 命令注册与菜单迁移"]
    T03 --> T04["T04 Shell 菜单执行与刷新"]
    T04 --> T05["T05 收口与验证"]
```

| 任务 | 前置 | 产出 | 完成判据 |
| :--- | :--- | :--- | :--- |
| T01 本地化 TryGet 与命令展示 | 无 | `ILocalizationService.TryGet`、`LocalizationService`、`ImageLyre.Contracts.Commands.CommandDisplayText` 与测试 | 命中/中文回退/全缺的返回值与诊断测试全绿；命令标题/分类/描述回退不显示裸键 |
| T02 菜单契约与 IMenuRegistry | T01 | `MenuDefinition`/`MenuItemDefinition` 新形状、`IMenuRegistry`/`MenuRegistry` 同菜单唯一规则与测试 | 无 Invoke/Gesture；CommandId 必填；同菜单 ItemId/CommandId 唯一、跨菜单允许；空 Id/标题被拒绝 |
| T03 Feature 命令注册与菜单迁移 | T02 | About/Preference/Plugins 命令注册、菜单 CommandId 化、注册/回滚顺序与测试 | 菜单无 Feature 回调；命令句柄随生命周期；Preference Ctrl+, 迁入 DefaultShortcut；失败回滚 |
| T04 Shell 菜单执行与刷新 | T03 | Shell 命令注册表必需依赖、主题命令、菜单渲染/可用性/手势/刷新合并/打开延后/空菜单隐藏/停止处理与测试 | 点击经命令注册表；CanExecute 置灰；缺失命令隐藏；手势只取 Effective；命令/键表/语言事件合并刷新；反向停序安全 |
| T05 收口与验证 | T01–T04 | 构建/测试/QA/smoke、计划与索引、计数与缺口 | 构建 0/0；全量测试与 QA/smoke 通过；菜单 F1/点击/语言真实冒烟；T02b-T/P/S 明列 |

## 4 任务书

### T01 本地化 TryGet 与命令展示

- 修改 `src/Infrastructure/Contracts/ImageLyre.Contracts/ILocalizationService.cs`：新增 `bool TryGet(string key, out string value)`，注释明确当前语言命中不记诊断、当前语言缺失但 `zh-CN` 回退命中返回 true 并记录一次缺翻译诊断、两者都缺失返回 false 并记录一次诊断、绝不返回裸键；`Get` 返回文本行为不变但诊断按此扩展。更新 `LocalizationService` 实现；不改变 `ILocalizationSource`。
- 新增 `src/Infrastructure/Contracts/ImageLyre.Contracts/Commands/CommandDisplayText.cs`：静态 `TryResolveTitle`/`TryResolveCategory`/`TryResolveDescription`，按 `TitleKey → DisplayName`、`CategoryKey → Category`、`DescriptionKey → Description` 回退；不使用 UI 类型，不返回裸键。
- 在 `UnitTest.ImageLyre.Localization` 与 `UnitTest.ImageLyre.Module.Commands` 先写失败测试（当前语言回退中文仍记录诊断、缺键不返键名、命令展示回退），再实现。修改 `LocalizationServiceTests` 中不冲突的既有断言但不得软化；`Get` 总缺失仍返回键名并只记一次诊断。
- 完成判据：目标工程构建 0/0；新测试全绿；`TryGet` 行为/诊断与 DESIGN-0008 0.3 §3.3 一致；未改 UI/模块实现。

### T02 菜单契约与 IMenuRegistry

- 修改 `ImageLyre.Shell.Contracts/Menus/IMenuRegistry.cs`：
  - `MenuDefinition(string Id, string TitleKey, int Order = 0, bool IsEnabled = true)`，移除未消费的 `CommandId`/`Gesture`；
  - `MenuItemDefinition(string MenuId, string Id, string TitleKey, string CommandId, int Order = 0, bool IsEnabled = true)`，移除 `Invoke`/`Gesture`，`CommandId` 必填；
  - 更新文档：同菜单 ItemId 唯一、同菜单 CommandId 唯一、跨菜单允许同 CommandId；注册表不校验命令存在；菜单事件只在结构变化时触发。
- 修改 `ImageLyre.Shell.Menus/MenuRegistry.cs`：移除全局 `CommandIdExists`；`RegisterItem` 校验非空 CommandId、同菜单 ItemId/CommandId 唯一；`RegisterMenu` 只校验菜单字段；排序/撤销/Changed 语义保持。
- 更新 `UnitTest.ImageLyre.Shell.Menus/MenuRegistryTests.cs`：删除旧五参数/旧 Invoke/Gesture 断言，新增同菜单 CommandId 重复、跨菜单同 CommandId 允许、CommandId 空白拒绝、无 Invoke 的契约形状；测试不得保留过时构造。
- 完成判据：契约/实现/测试构建 0/0；MenuRegistry 目标测试全绿；不做命令存在性校验，不依赖命令注册表。

### T03 Feature 命令注册与菜单迁移

按 DESIGN-0008 D9/D13，Feature 注册顺序固定为“本地化源 → 命令 → 菜单”，失败逆序清理；本地化源无 RemoveSource 的残留登记为既有缺口。

- **About**：保留 `lyre.help.about` 命令；菜单项改为新形状、移除 `Invoke`/`Gesture`；调整注册顺序为本地化源→命令→菜单；保留 `ExecuteAboutCommandAsync` 作为命令执行体与后续工具栏共享实现；工具栏包装不改为命令化（T02b-T 后续）。
- **Preference**：增加 `Require<ICommandRegistry>()` + `After<ICommandRegistry>()`；注册 `lyre.tools.preferences` 命令（User、TitleKey/DisplayName、执行打开首选项；`DefaultShortcut` 从菜单 `Ctrl+,` 迁为结构化 `KeyCombination(KeyCode.Comma, ModifierKeys.Control)`）；菜单项新形状；移除 `Invoke`/`Gesture`；命令/菜单句柄随启动失败与 OnStop/OnDispose 释放。
- **Plugins**：增加命令注册表依赖；注册 `lyre.plugins.refresh` 命令（执行治理刷新）；菜单项新形状、移除 `Invoke`；工具栏 `RefreshCommand` 暂保留，T02b-T 处理，不伪装成已完成。
- 更新对应 Feature 测试：菜单形状与 CommandId；命令注册/注销随生命周期；菜单点击不再依赖 Feature 回调（菜单中无 Invoke/可经命令注册表进入执行体）；启动失败回滚；Preference 默认键迁移；`About` 工具栏现有行为不回归。
- 完成判据：三个 Feature 构建与测试全绿；菜单/命令句柄生命周期一致；不改 Shell、命令契约或菜单注册表实现。

### T04 Shell 菜单执行与刷新

- `ShellModule`：`Require<ICommandRegistry>()` + `After<ICommandRegistry>()`；保留 `Optional<IHabitService>`、`Optional<IKeyboardShortcutDispatcher>`、`Optional<IKeybindingService>` 与各自启动先后；在 `OnStartAsync` 注册 `lyre.theme.light`/`dark`/`system` 三个 User 命令并注册 View 菜单（菜单项新形状、无 Invoke/Gesture）；命令与菜单句柄随失败/停止/释放清理。`ShellModuleContext` 增加命令注册表与键表服务访问，保持构造/注入不求值。
- `ShellWindow`：接收 `ICommandRegistry` 与可选 `IKeybindingService`；菜单项启用 = `IsEnabled`、命令存在且含 User、`CanExecute`；命令缺失/非 User 隐藏并记录 `LYRE-MENU-001`/`002`；点击只调用 `ExecuteAsync` 并捕获/记录 `LYRE-MENU-004`；菜单项标题先 `TryGet(TitleKey)`，失败回退 `CommandDisplayText.TryResolveTitle`，仍失败隐藏并记 `LYRE-MENU-003`；顶层菜单 `TryGet` 失败或过滤后为空时隐藏并记诊断；菜单手势从 `FindByCommand` 的 `Effective` 条目格式化，不显示 Unbound/Shadowed/Conflict，键表缺席无手势。
- 订阅 `IMenuRegistry.Changed`、`ICommandRegistry.AvailableCommandsChanged`、`IKeybindingService.KeybindingsChanged`、`ILocalizationService.LanguageChanged`；单待处理标志 + 单次 UI 投递合并，连续事件不逐个重建；顶层菜单打开时结构重建延后到关闭；窗口 Dispose 丢弃待处理并退订。`ShellWindow` 不假设命令/键表晚于自己停止：查询用快照、点击捕获停止异常、退订独立。
- 测试：现有 `UnitTest.ImageLyre.Module.Shell` 更新与扩展（命令可用性置灰、缺失/非 User 隐藏、空菜单隐藏、点击经命令、标题回退、手势取键表、刷新合并、菜单打开延后、语言切换、未处理命令异常、命令/键表先停、窗口释放不访问控件、键表缺席无手势）；必要时用 headless 夹具；真实菜单 F1/点击/语言冒烟要求记录。
- 完成判据：Shell 模块/目标测试全绿；菜单无 Feature 回调；F1 菜单手势与命令一致；命令可用性/键表/语言变化刷新；T02b-T/P 仍不在本期。

### T05 收口与验证

执行 `dotnet build src/ImageLyre.slnx --nologo` 全量构建、全量测试、`verify-m1.ps1`、`verify-g2.ps1`、`verify-theme.ps1`、`verify-plugins.ps1`、`smoke-g2.ps1`、`smoke-m1.ps1`；真实桌面冒烟：菜单显示 F1、点击“关于”经命令打开、语言切换菜单标题、命令不可用/缺失路径由测试覆盖。更新 PLAN-0008 0.24/本计划结果、计划索引、相关 README 与测试计数；不修改 T02b-T/T02b-P/T02b-S 的范围，不把它们写成已实现。若发现设计冲突先停止并报告，不以改测试凑绿。

## 5 TDD 与实现纪律

- 行为改动先写失败测试并保留失败输出：本地化 TryGet 诊断、菜单 Registry 规则、命令注册/回滚、Shell 菜单启用/隐藏/手势/刷新/停止；只测当前主题，交付前跑全量。
- 不修改验收标准与设计边界；发现设计缺口先报告架构师。测试不写真实 `%APPDATA%`、不使用 sleep；并发/刷新用 TCS/屏障与 headless UI 夹具。
- 模块依赖保持 `Require/Optional` + `Use/UseOptional`；`ShellModule` 对 `ICommandRegistry` 必需，对键表/分发器可选；Feature 对命令注册表必需；不把 `IMenuRegistry` 改成模块契约。
- 现有工具栏包装（`ShowAboutCommand`/`RefreshCommand`）不属于本计划；不得顺手改造成命令化后宣称 T02b-T 完成。命令面板不得新建 UI 放进本计划。
- 每个任务只提交本任务文件；中间目标工程构建/目标测试类过滤，交付前再全量构建/测试/QA。

## 6 验收

| 编号 | 验收项 | 判据 |
| :--- | :--- | :--- |
| A 本地化/展示 | TryGet 与 CommandDisplayText | 当前语言缺失但中文回退时返回文本并记录诊断；全缺返回 false/`Get` 键名且不展示裸键；命令标题/分类/描述回退测试全绿 |
| B 菜单契约 | CommandId/IMenuRegistry | 无 Invoke/Gesture；CommandId 必填；同菜单 ItemId/CommandId 唯一、跨菜单允许；菜单 Id 全局唯一；Registry 不依赖命令注册表 |
| C Feature 命令 | 注册/回滚/菜单 | About/Preference/Plugins 命令注册与菜单 CommandId 化；Preference Ctrl+, 默认键迁移；不留下 Feature 菜单回调；失败回滚与生命周期测试 |
| D Shell 菜单 | 执行/可用性/手势/刷新 | 点击经 `ICommandRegistry.ExecuteAsync`；CanExecute 置灰、缺失命令隐藏、空顶层菜单隐藏；手势只取 Effective；事件合并与打开延后；供应商先停安全 |
| E 集成 | 真实冒烟 | 桌面菜单显示 F1、点击关于经命令、语言切换标题/描述刷新；命令不可用/缺失路径测试覆盖；无键表宿主菜单可显示但无手势 |
| F 范围 | T02b 边界 | 工具栏/命令面板/三态模板明确为 T02b-T/P/S 后续，未在本计划实现，不被写成已完成 |
| G 回归 | 构建/测试/QA | 0 警告 0 错误；全量测试与 6 份 QA/smoke 通过；不回归现有菜单/关于/首选项/插件面板/主题/建表行为 |

## 7 风险与未决项

- 本地化新增 `TryGet` 改变 `Get` 诊断范围（当前语言缺失但中文回退命中开始记录）；必须同步接口注释与既有测试，避免只改实现不改契约。
- `IMenuRegistry` 形状变化是公共契约变更；所有菜单贡献者与测试必须一次性迁移，不能保留旧 Invoke/Gesture 兼容重载，否则会形成双轨。
- Shell 菜单打开期间延后重建需要读取顶层菜单打开状态；若 AtomUI 控件 API 无法可靠判断，必须停止报告并选择安全替代（例如关闭后刷新或保留焦点参数），不能悄悄改成打开时整树重建。
- 工具栏/命令面板尚未实现；T02b 完成后“四个入口同源”仍不成立，只在菜单与命令目录层面成立，计划/需求验收不能据此宣称 IX-15 全闭环。
- 缺翻译中文兜底会发生局部混用；按 IX-11 记录诊断并在验收中明示；若产品改为当前语言优先，需要单独修订需求与设计。
- 命令/键表供应商先停时 Shell 只能查询最后快照；真实停序与 G-QUIESCE 的运行期停用/重建仍是后续风险，不在本计划内保证。

## 8 后续任务

1. T02b-T：`CommandId → ICommand` 共享适配层与 About/Plugins 工具栏命令化。
2. T02b-P：命令面板 Feature（打开、搜索、最近命令、`Ctrl+K`、手势/可用性/冲突可达）与独立 UI 设计。
3. T02b-S：User/Automation/All 三态命令面模板与示例。
4. T03b ImageJ 映射、T02b 之外的 P2–P6 与 G-QUIESCE。

## 9 执行结果

| 任务 | 提交 | 结果 |
| :--- | :--- | :--- |
| T01 本地化 TryGet 与命令展示 | `77bf236` | `ILocalizationService.TryGet` 与 `LocalizationService` 缺翻译诊断口径落地，新增 `CommandDisplayText` 标题/分类/描述回退；Localization 测试 7→14 项、Commands 86→114 项 |
| T02 菜单契约与 IMenuRegistry | `9756730` | `MenuDefinition`/`MenuItemDefinition` 收敛为 `CommandId` 唯一动作身份并移除 `Invoke`/`Gesture`，同菜单 `ItemId`/`CommandId` 唯一、跨菜单允许，空白 `CommandId` 被拒绝；Shell.Menus 15→23 项 |
| T03 Feature 命令注册与菜单迁移 | `42ddd07` | About/Preference/Plugins 补命令注册、菜单 `CommandId` 化与“文案源→命令→菜单→菜单项”注册及失败逆序回滚；Preference 48→51 项、Plugins 8→12 项、About 20 项 |
| T04 Shell 菜单执行与刷新 | `5e663d2` | 壳必需 `ICommandRegistry` 并注册三个主题命令，菜单投影/可用性/手势/点击异常隔离/事件合并/打开延后/空菜单隐藏落地；Shell 121→161 项 |
| T05 收口与验证 | `0911abf` | 全量构建、19 套测试、6 份 QA/smoke 与桌面 F1 复核；`AGENTS.md` 保持 25 src/19 tests 未改；14 份 Feature/Shell/契约/测试 README 回写当前口径 |

验收证据（2026-12-16）：

- 构建：`dotnet build src/ImageLyre.slnx --nologo` 0 警告 0 错误。
- 全量测试：19 套合计 887 项，Errors 0、Failed 0、Skipped 0，测试进程退出码 0；较 PLAN-0011 基线 797 项新增 90 项。变更套件为 Localization 14、Commands 114、Shell.Menus 23、Feature.About 20、Feature.Preference 51、Feature.Plugins 12、Shell 161，其余 12 套维持 PLAN-0011 基线。
- QA：`verify-m1.ps1` 7 项、`verify-g2.ps1` 6 项、`verify-theme.ps1` 3 项、`verify-plugins.ps1` 4 项（债务 0）、`smoke-g2.ps1` 6 项、`smoke-m1.ps1` 5 项全部 PASS。
- 真实桌面冒烟：T04 报告已覆盖菜单显示 F1、点击「关于」经命令打开与英文切换；T05 复核桌面 `--dev` 启动与 F1，因本会话前台窗口被其他应用占用而改为向主窗投递 `WM_KEYDOWN`，窗口列表出现「关于 ImageLyre」，stderr 无 `LYRE-MENU-*` 诊断，三个 Feature 均报告菜单已注册。菜单打开/点击与语言切换的真实窗口路径以 T04 报告及 headless Shell 测试为准。
- 工程与测试计数：本计划不新增工程，src 25（24 常驻 + 1 仅随 Debug 的故障样本）、测试 19 套；`AGENTS.md` 与 `tests/README.md` 的 25/19 口径仍然正确，未改动。
- 观察项：空顶层菜单在标题解析失败或过滤后没有可见项时只记录普通警告日志，不使用固定诊断码（`DESIGN-0008` D11 当前只定义 `LYRE-MENU-001`–`004`）；菜单手势当前按 `KeyCombination` 的通用 `Ctrl/Alt/Shift/Win` 文本显示，平台本地化显示留待后续。两项均未新增设计或修改生产代码来掩盖，已在 `ImageLyre.Module.Shell` README 的已知缺口登记。
- 未完成范围：T02b-T 工具栏命令化（About/Plugins 工具栏仍为 cangming `ICommand` 包装，共享适配层未建）、T02b-P 命令面板与快捷键搜索、T02b-S 三态命令面模板、T03b ImageJ 全量映射/IX-13，以及 P2–P6 均未启动；既有 `ILocalizationService` 无 `RemoveSource`、槽位附着不可撤销与 `G-QUIESCE` 仍为登记缺口。
