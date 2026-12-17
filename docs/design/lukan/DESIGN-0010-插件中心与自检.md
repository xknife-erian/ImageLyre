# DESIGN-0010：插件中心与插件自检

| 版本 | 日期 | 状态 | 作者 | 说明 |
| :--- | :--- | :--- | :--- | :--- |
| 0.1 | 2026-12-17 | 待评审 | lukan | 按 2026-12-17 讨论定稿方向：插件中心是内置核心 Feature，以类似 About/Preference 的模态窗口承载插件自检与管理；“扩展”菜单由宿主拥有；当前所有产品插件暂列核心；槽位先有基础表，Lyre 自有槽位模型另立前置任务 |

## 1 目标与范围

本设计把 ImageLyre 的插件治理从停靠面板和工具栏刷新按钮收敛为**一个菜单入口、一个模态窗口**：宿主 Shell 在“扩展”菜单下拥有一个顶层菜单，插件中心 Feature 向该菜单贡献“插件…”项，点击后在主窗口上打开“插件中心”模态窗口，窗口内集中呈现插件自检、插件列表、依赖、槽位、启动与日志，以及报告复制/导出。该窗口不复制 Mercury 的 WPF 自检窗口，也不复制 Mercury 的 `PluginCenter`、`ISlotRegistry` 或 `SlotGraph` 模型；Mercury 仅作为信息组织和诊断采集的参考。

首期交付的是**可读的自检与只读治理**：所有当前产品插件都是内置核心插件，窗口显示它们的版本、状态、来源、失败原因、依赖与诊断，但不提供停用、卸载、重启操作；槽位只提供当前 cangming `ISlotManager` 能诚实给出的基础表，不伪造声明方、参数类型、容量或层级。安装/更新/卸载与运行期启停、启用/禁用由后续的生命周期协调器接入，当前不在窗口里放不可用按钮，也不让窗口直接调用 `IPluginManager`。

本设计不含：把全部 Mercury SelfChecker 功能移植进来；运行期插件控制；G4 安装/更新/卸载的操作界面；Lyre 槽位模型/复杂槽位图（另立前置设计）；MCP 或其他扩展类别；Agent 分区；插件市场目录与签名策略。

## 2 约束与前置

- **内置核心插件是宿主策略**：核心名单由宿主维护并在启动时校验，插件不得在自己的清单里声明核心身份；当前产品插件全部属于核心，具体名单见 §3。
- **插件中心自身是核心**：它不能出现在自己的可管理列表里，不能被停用或卸载；否则用户会失去管理入口。
- **不学 VS 的窗口/停靠模型**：ImageLyre 不是 VS 的文档/工具窗口架构，插件中心不使用 dock pane；窗口形态沿用 ImageLyre 现有管理窗口的模态对话框。
- **不把 Mercury 槽位层当既有能力**：当前 cangming v1 只提供 `ISlotManager` 的槽位名、显示名、内容与内容变化事件；Lyre 未来的槽位会比 Mercury 更复杂，复杂槽位模型与诊断先做独立设计。
- **现有读模型不废弃**：`IPluginGovernance` 的插件、依赖树、诊断、受限模式继续作为只读数据源；插件中心不另造一套 `PluginCenter`。
- **现有产品插件身份**：复用 `lyre.feature.plugins` 工程与插件 Id，作为插件中心的核心 Feature；不能把它改造成普通可选扩展。
- **模态与生命周期**：窗口按 About/Preference 的方式模态打开；Feature 停止时由 UI 线程关闭窗口；窗口不直接触碰 Bootstrap 类型，启动诊断通过宿主提供只读快照。

## 3 核心插件名单

当前产品插件全部为核心；`lyre.test.broken` 是仅用于故障注入的测试样本，不计入产品核心名单，但在开发构建的插件列表中仍可作为失败样本显示。核心插件的启停、卸载、更新由宿主安装/升级流程或生命周期协调器管理，插件中心的“插件”页只读展示。

| 插件 Id | 名称 | 类型 |
| :--- | :--- | :--- |
| `lyre.shell.workbench` | 工作台壳 | Module |
| `lyre.feature.plugins` | 插件中心 | Feature |
| `lyre.feature.about` | 关于 | Feature |
| `lyre.feature.commandpalette` | 命令面板 | Feature |
| `lyre.feature.preference` | 首选项 | Feature |
| `lyre.module.actionconditions` | 动作条件服务 | Module |
| `lyre.module.commands` | 命令注册表 | Module |
| `lyre.module.habits` | 用户习惯服务 | Module |
| `lyre.module.keybindingdispatch` | 快捷键分发 | Module |
| `lyre.module.keybindings` | 快捷键键表 | Module |
| `lyre.module.preferences` | 首选项服务 | Module |
| `lyre.capability.platform` | 平台能力 | Module |
| `lyre.capability.performance` | 性能监控 | Module |

核心名单的准入标准是：缺少它就没有主界面、无法执行命令、无法打开插件管理入口，或无法保存基本用户状态。未来新增插件默认非核心，只有宿主发布决策显式加入名单后才成为核心；核心身份由宿主策略计算，不在插件自身清单中声明。

宿主治理将新增一个只读的保护标记（设计上记为 `PluginProtection`，取值 `Core`/`Optional`），随 `PluginRecord` 投影给界面与安装/生命周期服务；核心记录不提供停用、卸载、更新等操作，安装/卸载/生命周期服务也要在调用前再次检查该名单，不能只靠界面隐藏按钮。

## 4 菜单与窗口结构

“扩展”顶层菜单由 Shell/宿主拥有，插件中心 Feature 只贡献一个“插件…”菜单项；未来 MCP 或其他扩展类别由各自的 Feature 向同一菜单贡献条目。插件中心不再注册顶层“插件”菜单，也不再贡献停靠面板、工具栏刷新按钮或菜单刷新项。

```mermaid
flowchart TD
    Shell[ShellModule 宿主菜单] --> Ext["扩展 / Extensions"]
    Ext --> Plugins["插件… → lyre.plugins.center"]
    Plugins --> Center[插件中心 Feature]
    Center --> Window[插件中心模态窗口]
    Ext -. 未来 .-> Mcp["MCP…"]
    Window --> Overview[概览 / 自检]
    Window --> PluginList[插件]
    Window --> Dependencies[依赖]
    Window --> Slots[槽位]
    Window --> StartupLogs[启动与日志]
```

窗口采用与 About/Preference 相同的单实例模态对话框，由拥有者主窗口居中，依据现有 Feature 窗口模式取主窗口所有者并 `ShowDialog`；主窗口不可操作期间，插件中心内刷新只使用本地数据源与窗口内按钮。窗口可在有拥有者时打开，无拥有者时退回独立显示；Feature 停止时通过 UI 线程关闭窗口。

窗口使用 Lyre 的主题令牌、AtomUI 控件和本地化源，不复制 Mercury 的 XAML 与写死颜色；布局建议为左侧导航加右侧内容区，导航包含概览/自检、插件、依赖、槽位、启动与日志五个区域，具体控件尺寸按 Lyre 现有首选项/关于窗口的视觉规范确定。

## 5 数据与接口契约

### 5.1 现有读模型

`IPluginGovernance` 继续提供 `PluginSnapshot`：插件记录、依赖树、诊断、受限模式。插件中心 Feature 通过宿主 IoC 读取它，订阅 `Changed` 并在 UI 线程刷新；窗口内的刷新按钮可以调用 `IPluginGovernance.Refresh()`，但不再通过旧的 `lyre.plugins.refresh` 菜单/工具栏进入。

`PluginRecord` 增加核心保护投影（§3）供列表与后续管理服务使用；`PluginSnapshot` 的其他字段保持现有语义，不因插件中心新增第二套插件列表。

### 5.2 自检诊断服务

插件中心需要启动链、环境、版本/分支、进程、内存和日志路径等宿主事实，这些数据不在 `IPluginGovernance` 中；新增宿主只读服务 `ISelfCheckDiagnostics`（契约放在合同层，由 DesktopStartup 创建并作为宿主的 IoC 例外提供给插件中心，具体登记进 `DESIGN-0005` 的宿主基础设施表）。Feature 只依赖该只读快照，不引用 `ImageLyre.Bootstrap` 或 `StartupReport` 类型。

```csharp
public interface ISelfCheckDiagnostics
{
    SelfCheckSnapshot Capture();
    string ReadRecentLog(int maxLines);
}
```

`SelfCheckSnapshot` 应至少包含：应用版本、构建配置、Git 提交/分支（不可得时为未知/空）、OS、运行时版本、进程架构、进程 Id、进程启动时间、可执行文件路径、命令行参数、宿主/启动链耗时与步骤摘要、工作集内存、日志目录、日志文件路径、日志健康摘要；采集失败按“未知/空”降级，不抛出到窗口或启动流程。`ReadRecentLog` 读取当前日志尾部，最多按调用方指定的行数，读取失败返回可诊断的空结果而不是抛异常。该服务在桌面宿主注册；CLI/无界面宿主不加载需要桌面窗口的 Feature 时不需要创建。

启动步骤摘要来自现有 `StartupReport`/`StartupTiming` 的只读投影，窗口不解析日志文本来还原启动链；日志摘要只作为展示，不替代结构化步骤。日志尾读取与报告导出属于 UI 可触发的只读操作，窗口关闭/Feature 停止时不再读取。

### 5.3 槽位基础数据

首期槽位表直接读取现有 `ISlotManager`（通过 Feature 的 `ISupportSlotManager` 注入），在窗口打开、槽位内容变化和手动刷新时读取 `GetAllSlots` 与 `GetSlotContents`，只展示：

| 列 | 来源 | 说明 |
| :--- | :--- | :--- |
| 槽位名 | `SlotInfo.Name` | 稳定槽位标识 |
| 显示名 | `SlotInfo.DisplayName` | 可空时以槽位名显示 |
| 附件数 | `GetSlotContents(slotName).Count` | 当前附着数量 |
| 附件类型 | 附件对象类型名 | 只读摘要，不伪造业务名称 |

当前模型没有声明方、参数类型、容量、保留标记、层级、所有者或槽位诊断计数器，因此这些列和问题类型不在首期出现，也不能用空值伪装；`ISlotManager` 注入失败或宿主没有槽位时，槽位页显示本地化的“当前不可用/无槽位”状态，窗口其余区域继续可用。未来 Lyre 槽位模型/诊断服务落地后，在同一槽位页的数据源上增加这些列与层级图，窗口结构不变。

### 5.4 命令与菜单

- `lyre.plugins.center`：User 命令，标题/描述/Keywords 通过本地化源提供，无默认快捷键；Shell 的“扩展”菜单项指向此命令；执行体只负责在 UI 线程打开插件中心模态窗口。
- `lyre.plugins.refresh`：保留官方 CommandId 作为治理刷新命令，降为 Automation 面，不再有菜单、工具栏、默认快捷键或命令面板可见项；保留它是为了不让已有自动化调用直接失效，窗口刷新不依赖该命令。
- Shell 新增“扩展”顶层菜单标题键；插件中心只注册一个菜单项；旧 `plugins` 顶层菜单、`lyre.plugins.refresh` 菜单项、工具栏按钮、停靠面板逐步退役，测试与 README 同步。

## 6 窗口内容与行为

### 6.1 概览/自检

首屏显示整体健康：启动结果与启动链步骤、受限模式/缺失契约、失败插件数量、诊断数量、依赖与槽位的基本计数，以及应用版本/构建、环境、工作集和日志位置。自检数据来自 `ISelfCheckDiagnostics`，插件与依赖计数来自 `IPluginGovernance`，槽位计数来自基础槽位数据；概览不重复计算另一份插件状态。

### 6.2 插件

插件表按 `IPluginGovernance.Plugins` 展示 Id、名称、版本、状态、来源、Module/Feature、提供契约、依赖数量、分级、失败原因与保护标记。核心插件以只读“内置核心”样式显示，没有停用/卸载/更新按钮；当前所有产品插件都是核心，因此首期这一页没有可执行的管理操作。未来非核心插件出现时，只有宿主生命周期/安装服务明确报告支持的操作才显示按钮，窗口不自行调用 `IPluginManager` 或安装服务。

### 6.3 依赖

依赖页继续使用 `PluginSnapshot.Roots` 的树形读模型和 `Diagnostics`，展示缺失提供方、重复提供方、依赖环、启动顺序与提供方状态；问题项可定位到插件/契约。该页不复制 Mercury 的 `PluginDependencyReport`，也不从界面层反推依赖图。

### 6.4 槽位

槽位页按 §5.3 展示基础表，订阅 `ISlotManager.SlotContentChanged` 刷新；表格为空时显示空态，不把“无附件”当成错误，不伪造层级或诊断。基础表作为未来复杂槽位页的第一层，后续增加复杂模型时保持窗口导航和筛选入口不推翻。

### 6.5 启动与日志

展示环境、启动步骤与耗时、日志目录/文件、日志健康摘要、最近日志尾部，提供复制当前诊断报告与导出报告；报告由内部纯格式化逻辑生成，包含快照、治理快照、槽位基础表与用户选择范围内的日志尾，不包含凭据或未脱敏的敏感配置；导出失败只提示失败，不让窗口崩溃。

### 6.6 刷新、语言与停止

窗口打开时订阅 `IPluginGovernance.Changed`、本地化 `LanguageChanged` 与槽位内容变化；后台事件切 UI 线程后整体刷新当前页；语言切换重建标题/表头/按钮文案。手动刷新调用治理刷新与自检重新采集；不在窗口内启动新的命令或工具线程。关闭窗口释放订阅；Feature 停止时在 UI 线程关闭模态窗口并释放资源，`OnDispose` 只做非 UI 兜底；窗口关闭后不继续读取日志或槽位。

## 7 管理能力的后续边界

首期只读是当前核心名单下的诚实状态；窗口的插件页和统一模型为后续管理留出投影，但不在本期假装已有能力：

1. 安装/更新/卸载：接现有 G4 `IPluginInstallService` 的 Stage/安装投影与后续生命周期流程；核心插件不通过该入口卸载或替换。
2. 启用/禁用、启动/停止、重启：需要宿主生命周期协调器处理命令/菜单/快捷键/槽位撤销、依赖方处理、失败回滚与 G-QUIESCE；协调器未提供前 UI 不显示可用操作。
3. 市场化来源、签名/权限、市场目录与更新检查：另立需求与设计，不在本设计内假定可用。

所有管理动作都必须经宿主协调器并检查核心保护；窗口不得直接调用 `IPluginManager`、安装服务或第二套状态机。

## 8 迁移与验收

- **菜单与入口**：Shell 拥有“扩展”菜单；插件中心 Feature 只贡献“插件…”项；旧顶层“插件”菜单、`lyre.plugins.refresh` 用户菜单/工具栏、`PluginsPanel` 停靠附件退役；`lyre.plugins.refresh` 保留为 Automation 刷新命令；`lyre.plugins.center` 打开模态窗口。
- **核心保护**：当前 13 个产品插件核心标记为只读；`lyre.test.broken` 非产品核心；核心列表不能由插件自声明；插件中心自身不能被停用/卸载。
- **自检**：概览、启动链、环境、内存、日志、报告复制/导出可用；`ISelfCheckDiagnostics` 不依赖 Feature 直接读 Bootstrap；日志/自检读取失败有本地化降级。
- **插件/依赖**：继续消费 `IPluginGovernance`，核心标记可读，诊断/受限/依赖树不回归；无管理按钮在没有协调器时出现。
- **槽位**：基础表显示真实槽位名/显示名/附件数/附件类型，随 `SlotContentChanged` 刷新；不显示伪造字段；`ISlotManager` 缺失时安全降级。
- **窗口与生命周期**：单实例模态窗口与 About/Preference 一致；关闭、停止、语言切换、后台治理事件、导出与错误路径有 headless/集成测试；旧停靠面板/工具栏测试移除不造成行为回归。
- **范围**：不包含运行期启停/安装卸载 UI、复杂槽位模型、MCP；这些后续任务有独立设计与计划，不写成完成。

## 9 待评审问题

1. `lyre.plugins.refresh` 降为 Automation 面、保留官方 CommandId 的处理是否接受；是否希望彻底移除该 Id。
2. 当前所有产品插件（含 about/preference/commandpalette 等 Feature）都列核心，是否符合“当前已做的基础都是核心插件”的口径；`lyre.test.broken` 仅测试样本的处理是否接受。
3. 自检诊断服务放在 host IoC 例外（需要同步修订 `DESIGN-0005`）是否接受；还是希望把窗口放到宿主 Presentation 层而不新增 Feature 服务。
4. 首期明确不做运行期启停，仅保留只读插件页与自检；是否接受“安装/更新/卸载也留到后续任务”，还是首期就接 G4 Stage 的安装入口。
5. 槽位基础表是否接受当前只展示槽位名/显示名/附件数/附件类型；复杂槽位模型另立 `DESIGN` 与任务后，是否沿用同一槽位页扩展。
6. 窗口在 Agent/MCP 场景是否需要一个非 UI 的只读诊断快照出口（CLI/自动化）；本设计当前只定义窗口读模型，不新增 CLI 命令。
