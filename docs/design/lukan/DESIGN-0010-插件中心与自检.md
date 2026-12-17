# DESIGN-0010：插件中心与插件自检

| 版本 | 日期 | 状态 | 作者 | 说明 |
| :--- | :--- | :--- | :--- | :--- |
| 0.1 | 2026-12-17 | 历史 | lukan | 初稿：插件中心为内置核心 Feature，扩展菜单、模态窗口、当前全部产品插件核心、首期只读、槽位基础表；已进入三方评审 |
| 0.2 | 2026-12-17 | 历史 | lukan | 三位专家第一、二轮辩论后的收敛稿：入口/内容分离与宿主兜底、保护/启动关键性两轴、自检宿主级、槽位投影、报告脱敏、R0 内部只读 |
| 0.3 | 2026-12-17 | 历史 | lukan | 第三轮应改处置：策略载体定为 release manifest v2；`IPluginCenterHost`/内容提供者接口、窗口所有权与兜底顺序定稿；自检快照/日志尾/启动失败载荷和 `LYRE-SELF-*` 定形；槽位 `ISlotDiagnostics` 投影；插件页用户/诊断分层；旧运行五读数与空态、报告与 CLI 边界明确 |
| 1.0 | 2026-12-17 | 历史 | lukan | 三位专家最终接受；收口最后应改：提供者异常/窗口显示后语义、启动路径只接受 v2 策略、R0 不把尚未实现的 `lyre doctor` 当现有兜底、`lyre.startup/v1` 固定状态目录与文件；设计不再有阻断项 |
| 1.1 | 2026-12-17 | 已定稿（owner 已确认） | lukan | owner 确认：critical 子集按 Shell/Commands/ActionConditions；当前 13 个 protected 为底座阶段策略、不写成永久机制；R1 重启生效版可先公开；报告不导出完整命令行参数；CLI 排期与契约命名定稿；设计收口 |
| 1.2 | 2026-12-17 | 实施记录（R0，带登记缺口） | lukan | `PLAN-0014` 1.1 落地 R0 实施；本期决策不变，提交、测试/QA、真实冒烟与剩余缺口统一记录在 `PLAN-0014` §8；R1/R2/R3、CLI 命令与市场仍不在本期 |

## 1 目标与范围

本设计把 ImageLyre 的插件治理收敛为**一个菜单入口、一个模态窗口**：宿主 Shell 拥有“扩展”顶层菜单与“插件…”叶子，插件中心 Feature 通过宿主插件中心宿主服务提供窗口内容；窗口内集中呈现插件列表、自检、依赖、槽位、启动与日志。当前版本（R0）是 **G2/G3 的内部只读治理与诊断里程碑**，不对外宣称 CORE-12/IX-12 已完成；插件中心 Feature 仍是内置核心 Feature，窗口与 About/Preference 一样为单实例模态对话框。

当前所有产品插件按用户口径属于**受保护内置插件**，不可由用户停用或卸载；但“保护”不等同于“启动关键”，本设计将 `protected` 与 `critical` 拆成两轴并分别定义失败姿态。首期不提供安装、更新、卸载、启用、禁用、重启按钮；生命周期管理后续按 R0→R1→R2 路线推进，未具备能力前不显示假动作。旧停靠面板、工具栏刷新按钮、旧“插件”顶层菜单与旧 `lyre.plugins.refresh` 命令退役。

范围：插件中心窗口与宿主入口、保护/关键策略、插件与依赖投影、自检快照/日志/报告、基础槽位投影、启动失败面与 CLI 可复用数据、旧能力迁移。不做：复杂槽位模型与层级图、运行期插件生命周期、G4 安装/更新/卸载界面、市场/签名/权限/许可、MCP、Agent 分区、遥测；这些在后续设计中登记并保留扩展点。R0 不实施新的 CLI 子命令，但宿主快照/报告必须可被后续 CLI/Agent 复用；R0 的故障兜底使用现有 `lyre plugins`、日志与 `lyre.startup/v1`；`lyre doctor` 仍是尚未实现的 P0 契约命令，不作为 R0 既有能力。

## 2 约束与术语

### 2.1 职责与入口

- **插件中心本身是内置核心 Feature**：复用 `lyre.feature.plugins` 身份与工程，显示名改为“插件中心”；不提供停用、卸载入口，也不作为可管理的普通扩展出现。它出现在插件列表中以只读“内置核心”行显示。
- **入口由宿主/Shell 保底**：Shell 注册“扩展”顶层菜单及“插件…”叶子，并注册宿主级 `lyre.plugins.center` 命令；插件中心 Feature 通过宿主提供的 `IPluginCenterHost` 注册内容提供者，不拥有菜单或命令的存在性。命令/内容提供者缺失、窗口打开失败时，同一“扩展→插件…”入口打开宿主兜底诊断内容，不增加第二个用户菜单功能。
- **Shell 之前的失败面由宿主负责**：Shell 未启动时不能承诺应用内入口；Welcome/启动画面必须显示结构化失败摘要、失败步骤、日志位置，并提供复制/打开日志；兜底是启动失败面与 CLI。正常启动的唯一用户入口仍是“扩展→插件…”。
- **自检证据与入口分离**：`ISelfCheckDiagnostics` 是宿主级只读服务，桌面和 CLI/Agent 共享同一实现与版本化契约；插件中心 Feature 延迟、可选地消费它，服务缺失或解析失败时窗口显示不可用，不反噬启动。`Help→诊断` 不在本期菜单实现，保留为后续发现性入口；它不能替代启动失败面。
- **不改 VS 停靠模型**：插件中心不是 dock pane，不复制 Mercury 的 WPF 自检窗口、`PluginCenter`、`ISlotRegistry` 或 `SlotGraph`。
- **首期只读是范围边界不是能力承诺**：不放置不可用按钮；当前核心插件无管理动作；外部“插件中心可管理 CORE-12”未交付，见 §7。

### 2.2 四个真源与两个轴

以下四组概念必须分开查询，不允许一个 bool 或一个 `PluginRecord.Origin` 混用：

| 概念 | 真源 | 用途 |
| :--- | :--- | :--- |
| `official` | `release.manifest.json` v2 的 `officialPlugins`（当前 5 个） | 发行身份与既有清单校验；不自动等于保护 |
| `protected` | 同一 v2 策略载体的 `protectedPlugins`（当前 13 个产品插件） | 不可由用户停用/卸载；安装与生命周期服务必须复查 |
| `admitted` | `IPluginAdmissionPolicy`（ADR-0007） | 跨重启启用/禁用的持久策略真源；本设计只读，不绕过 |
| `runtime state` | 插件管理器与 `IPluginGovernance` | 当前运行/失败/降级状态，不是策略身份 |

`protected` 与 `critical` 是两轴：`protected` 管“不能由用户停用/卸载”，`critical` 管“缺失或失败时是否阻断启动/降级”；两者都可从同一模式读取，但不互相推导。`official` 与 `protected` 也必须分开，当前 `official` 5 个、`protected` 13 个不是同一集合。

**单一策略载体**：`release.manifest.json` 升级为 `lyre.release-manifest/v2`，保留 `requiredContracts` 与 `officialPlugins`，新增 `protectedPlugins`、`criticalPlugins`；`ReleaseManifestReader` 读取并校验 v2，启动路径**只接受 v2**，v1 仅允许迁移/工具读取、不得用于启动保护；v1、未知 schema、缺失或非法文件一律产生 `LYRE-PROTECT-001` 并按宿主失败面处理，不能静默降级成空保护。Desktop 与 CLI 组合根使用同一 `IPluginProtectionPolicy` 实例，插件中心按 Id 查询，不在 Feature 或代码常量硬编码名单。`IPluginProtectionPolicy` 为宿主基础设施只读服务（读取 v2 并带 `PolicyVersion`），注册位置写入 `DESIGN-0005`；`protected` 插件缺失/启动失败产生 `LYRE-PROTECT-002` 诊断；非法用户操作被策略拒绝使用 `LYRE-PROTECT-003`。

`critical` 当前策略子集为 `lyre.shell.workbench`、`lyre.module.commands`、`lyre.module.actionconditions`（没有 Shell/命令链就无法使用软件），owner 已确认；`lyre.feature.plugins` 是 protected 但非 critical，以便其启动失败时由宿主入口兜底。`StartPluginsStep` 及宿主组合根必须在启动后按 `IPluginProtectionPolicy` 显式检查 critical 插件状态，不能只依赖启动顺序或失败传播“碰巧”成立；critical 缺失/失败产生启动失败或受限结果，protected 非关键插件失败只进入降级并显示影响。`critical` 子集是策略数据，可调整而不改窗口/机制，但调整必须经过宿主发布策略并同步测试。

## 3 当前发行策略与保护

当前版策略：13 个产品插件全部 `protected`；`critical` 为 §2.2 的三项；`lyre.test.broken` 是测试故障样本，不是产品 protected/critical，开发构建中可显示其失败状态。`requiredContracts` 的既有受限模式规则继续生效，不与 `criticalPlugins` 合并成第二套判断。

| 插件 Id | 名称 | Protected | Critical |
| :--- | :--- | :--- | :--- |
| `lyre.shell.workbench` | 工作台壳 | 是 | 是 |
| `lyre.feature.plugins` | 插件中心 | 是 | 否 |
| `lyre.feature.about` | 关于 | 是 | 否 |
| `lyre.feature.commandpalette` | 命令面板 | 是 | 否 |
| `lyre.feature.preference` | 首选项 | 是 | 否 |
| `lyre.module.actionconditions` | 动作条件服务 | 是 | 是 |
| `lyre.module.commands` | 命令注册表 | 是 | 是 |
| `lyre.module.habits` | 用户习惯服务 | 是 | 否 |
| `lyre.module.keybindingdispatch` | 快捷键分发 | 是 | 否 |
| `lyre.module.keybindings` | 快捷键键表 | 是 | 否 |
| `lyre.module.preferences` | 首选项服务 | 是 | 否 |
| `lyre.capability.platform` | 平台能力 | 是 | 否 |
| `lyre.capability.performance` | 性能监控 | 是 | 否 |

**与既有文档的偏差**：`ADR-0001` 与 PRD 的“官方预装、可替换/可禁用”描述与本发行策略“全部产品插件受保护、用户不可停用/卸载”存在口径冲突；本设计不改变机制层，只将当前发行策略登记为 v2 策略数据。owner 已确认在底座阶段先按本设计执行，不把 13 个 protected 写成永久机制身份；ADR/PRD 差异登记为当前发行偏差，待 G4/市场阶段重新评估并同步修订，不能在未同步文档时宣称两条口径同时成立。

## 4 入口、窗口与失败路径

```mermaid
flowchart TD
    Host[宿主/Shell] --> Ext["扩展 / Extensions 菜单"]
    Ext --> Leaf["插件… / Plugins…"]
    Leaf --> Command["宿主命令 lyre.plugins.center"]
    Command --> Provider{"插件中心内容提供者可用?"}
    Provider -- 是 --> Window["插件中心模态窗口（Feature 拥有）"]
    Provider -- 否/异常 --> Fallback["同入口宿主兜底诊断窗口"]
    Window --> PluginPage["插件"]
    Window --> DiagGroup["诊断"]
    DiagGroup --> Overview["概览 / 自检"]
    DiagGroup --> Dependencies["依赖"]
    DiagGroup --> Slots["槽位"]
    DiagGroup --> Logs["启动与日志"]
    Fail[Shell 未启动] --> FailureSurface["lyre.startup/v1 失败载荷 → Welcome/启动画面 + CLI"]
```

入口由宿主命令与插件中心内容提供者分离；命令与叶子菜单不依赖插件中心 Feature 的启动成功。宿主提供 `IPluginCenterHost` 与 `IPluginCenterContentProvider`（放在宿主契约层，不引用 Avalonia 窗口类型）：

```csharp
public interface IPluginCenterContentProvider
{
    Task OpenAsync(CancellationToken cancellationToken);
}

public interface IPluginCenterHost
{
    IDisposable RegisterContentProvider(IPluginCenterContentProvider provider);
    Task OpenAsync(CancellationToken cancellationToken);
}
```

上述两个接口归 `ImageLyre.Shell.Contracts`，不引用 Avalonia 窗口类型；窗口由正常路径的插件中心 Feature 打开，宿主兜底窗口由宿主打开。

- 插件中心 Feature 在 `OnStartAsync` 注册内容提供者，在 `OnStopAsync` 释放注册；提供者打开自己的模态窗口（像 About/Preference 一样取主窗口拥有者），宿主命令只调用 `IPluginCenterHost.OpenAsync`，不直接依赖 Feature 类型。
- 没有提供者、提供者抛异常且尚未显示窗口时，宿主打开同一入口的兜底诊断窗口，使用 `IPluginGovernance`、`IPluginProtectionPolicy` 与 `ISelfCheckDiagnostics` 的最小内容；凡是逃出 `OpenAsync` 的异常一律视为窗口尚未显示，窗口显示后的异常必须由提供者内部捕获并关闭自身，不得再向外抛，宿主不得叠加第二个模态窗口。Feature 在停止/释放时撤销提供者，宿主后续点击落到兜底内容。
- Shell 本身失败时只能由 Welcome/启动画面失败面、`lyre.startup/v1` 文件、日志和现有 CLI 承担；不假装应用内菜单存在。
- `lyre.plugins.center` 是宿主级 User 命令，标题/描述/Keywords 使用宿主本地化源，无默认快捷键；旧 `lyre.plugins.refresh` 没有真实 Automation 消费者，**退役删除**，并在 `DESIGN-0006` 的稳定 CommandId 规则中登记为显式破坏性变更；若未来出现真实 Agent/自动化消费者，另立任务定义和测试。
- 旧 `plugins` 顶层菜单、工具栏刷新按钮、停靠面板、旧菜单刷新项全部退役；`PluginsPanel` 相关测试同步迁移，不作为回归保留。

窗口为 About 同款单实例模态对话框，拥有者主窗口居中；窗口左侧导航分两组：**插件**（插件）与**诊断**（概览/自检、依赖、槽位、启动与日志）。默认首屏为概览/自检的健康结论；可调整大小，窗口打开时主窗不可操作。未来安装/启停若需要与主窗并行，再另立交互设计，不在本期模态内加入长期管理。

## 5 数据与接口契约

### 5.1 治理、保护与策略

`IPluginGovernance` 的 `PluginSnapshot` 继续提供插件、依赖树、诊断与受限模式，**不修改 `PluginRecord`、`lyre.plugins/v1` 与现有 CLI Schema**。插件中心新增宿主只读 `IPluginProtectionPolicy`（`PolicyVersion`、`IsProtected`/`IsCritical`），契约归 `ImageLyre.Contracts.Governance`，与 v2 发行清单同源、Desktop/CLI 共用；插件中心按 Id 连接治理记录与策略，不向 `PluginRecord` 加字段。`IsAdmitted`、`PackageId` 等准入/安装信息暂不加入冻结的 v1 schema，未来管理/运营用新的版本化投影提供；`Origin` 继续只表示 cangming 运行域，不冒充用户理解的安装来源。

`IPluginOperationAvailability` 是后续管理动作的能力投影（操作、Unavailable 原因、是否需要重启）；R0 对每个插件返回全部不可用及原因，UI 不自行推断能力或显示按钮。安装服务与未来生命周期协调器在执行前同时检查 `IPluginProtectionPolicy` 与准入策略；窗口不直接调用 `IPluginManager`、安装服务或状态机。签名、发布者、权限、许可、信任状态属于后续版本化投影，本期不显示空列或伪造字段。

### 5.2 自检诊断服务与报告

`ISelfCheckDiagnostics` 是宿主级只读服务，Desktop 与 CLI/无界面宿主都注册同一实现；插件中心通过 `ISupportUsingIoC` 延迟、可选地解析，缺失时显示不可用，不在 `OnStart` 强制求值，不将 Feature 启动失败与诊断数据耦合。接口采用版本化快照：

```csharp
public interface ISelfCheckDiagnostics
{
    Task<SelfCheckSnapshot> CaptureAsync(CancellationToken cancellationToken);
    Task<LogTailResult> ReadRecentLogAsync(int maxLines, int maxBytes, CancellationToken cancellationToken);
}

public sealed record LogTailResult(
    bool Available,
    string? LogFile,
    int BytesRead,
    IReadOnlyList<string> Lines,
    bool Truncated,
    string? ErrorCode,
    string? Reason);
```

`SelfCheckSnapshot` 的事实字段固定为：`SchemaVersion`（`lyre.selfcheck/v1`）、`CapturedAt`、`LaunchId`、`SessionId`、`AppVersion`、`BuildConfig`、`BuildHash`、Git 提交/分支、OS/运行时/进程架构、进程 Id/启动时间/可执行文件路径、用户参数（可脱敏）、`StartupSteps`（步骤 Id/组/阶段/结局/耗时/回滚/诊断，来自 `StartupReport` 与 `StartupTiming` 的共同时间轴）、工作集内存、实际日志目录/最近日志文件、Welcome/App 会话关联、`Issues`（错误码/消息/字段归属）与各可用性状态。Git、日志路径等采不到时标为不可用/未知原因，不把“不适用”和“采集失败”混成空串；`LYRE-SELF-*` 为封闭诊断码集（`001` 快照不可用、`002` 日志不可读/截断、`003` 启动报告不可用、`004` 字段不可用、`005` 报告写出失败，具体命名在实现前补齐），自检错误不进入治理诊断，也不经治理包装器。

**原始快照与脱敏报告分离**：`SelfCheckSnapshot` 是宿主进程内的结构化事实，不作为 CLI/Agent 公共输出；`SelfCheckReportFormatter` 输出脱敏报告模型（`lyre.selfcheck/v1` 的公共 JSON/摘要）和可读文本。摘要默认不含原始日志正文，脱敏用户名/主机名/会话/命令参数，保留可执行的下一步；支持包导出必须显式勾选日志尾、先预览再写文件，日志尾按行数与字节双上限、带截断标记，报告总量受 SYS-005 的 20 MB 口径约束，原子写、UTF-8、文件名带时间戳与构建哈希，不自动联网。**owner 已确认不提供完整命令行参数导出**，命令行参数只保留无路径/无会话值的模式开关，支持包和摘要都不得还原原始参数。日志读取使用实际日志目录（含临时目录回退与轮转说明），不重算默认路径；读取异步、可取消、有界，不在 UI 线程做无界 I/O。

**CLI/Agent 出口**：CLI 方案定为：后续 CLI 任务按现有 P0 契约实现 `lyre doctor`（环境、路径、沙箱宿主、版本，输出保持 `lyre.doctor/v1`），并新增 `lyre selfcheck --json` 输出脱敏的 `lyre.selfcheck/v1` 完整报告；两者共用宿主 `ISelfCheckDiagnostics`，`lyre schema` 同步登记 `lyre.selfcheck/v1`，`lyre.doctor/v1` 不做不兼容改动。契约归 `ImageLyre.Contracts.Diagnostics`，实现由桌面与 CLI 共享宿主层提供。R0 不实现上述命令，仅共享宿主实现与报告格式化；R0 故障兜底使用现有 `lyre plugins`、`lyre.startup/v1` 与日志，`lyre doctor` 不在 R0 既有命令中。不得出现桌面专属的第三套采集。

**启动失败载荷**：宿主约定固定文件 `%LOCALAPPDATA%\ImageLyre\startup-last.json`（schema `lyre.startup/v1`，宿主状态目录可注入，原子写），以 `LaunchId` 关联同一次启动；文件记录失败/成功步骤、根因类型与消息、日志目录、启动报告路径、构建哈希。App 在启动失败和主窗口显示前尽量写入；Welcome 与 `--dev` 启动画面按同一固定路径只读读取，显示摘要、失败步骤、复制与打开日志；文件不存在或读取失败时显示最小原因与日志目录，不阻塞启动。若该状态目录不可写、现有日志逻辑回退到临时目录，宿主须通过 Welcome 会话管道或退出信息同时携带实际日志目录与回退原因，失败面不得只凭固定路径推断日志位置；若写入与通道都失败，失败面仍显示最小原因与明确的可查日志目录说明，不能把错误吞掉。`StartupReport` 只在内存中的现状由宿主负责落盘为最后一次启动报告，采集/写入失败不反噬启动。

### 5.3 槽位基础表与投影

当前 cangming v1 的 `ISlotManager.GetAllSlots/GetSlotContents/SlotContentChanged` 只作为宿主 `ISlotDiagnostics` 的适配器输入；`ISlotDiagnostics`/`SlotTableSnapshot` 契约归 `ImageLyre.Contracts.Diagnostics`，窗口、测试、报告只消费 Lyre 侧只读投影，不能把 v1 API 写进 UI 契约：

```csharp
public interface ISlotDiagnostics
{
    Task<SlotTableSnapshot> CaptureAsync(CancellationToken cancellationToken);
}

public sealed record SlotTableSnapshot(
    DateTimeOffset CapturedAt,
    IReadOnlyList<SlotTableRow> Rows,
    string? ErrorCode,
    string? Error);

public sealed record SlotTableRow(
    string SlotName,
    string DisplayName,
    int AttachmentCount,
    IReadOnlyList<AttachmentKind> AttachmentKinds);
```

`AttachmentKind` 是 Lyre 的稳定类别（ToolbarButton/DockPane/StatusBar/Content/Other），适配器从不稳定的 CLR 附件类型映射，未知类型归 Other 并可在详情显示实际类型；`SlotContentChanged` 只作为“整表失效”信号，收到后重新读取完整快照并按事件合并，不假装有槽位新增/移除/参数变化事件。快照带 `capturedAt`、错误/完整性状态，缺失 `ISlotManager` 时返回不可用状态而非空表伪通过。首期列为槽位名、显示名、附件数、附件类别；槽位页和自检报告都消费同一 `SlotTableSnapshot`（报告摘要包含该只读投影），不各读一套 v1 数据。未来 v2 提供 descriptor/owner/parameter/capacity/层级/诊断等再加列或图，属于新的槽位模型设计，不能声称在当前 v1 adapter 后“未来只加列”。

### 5.4 运行读数与旧运行页

旧 `PluginsPanel` 的“运行”页五项读数为操作系统、内存、线程、CPU、运行时长。R0 将它们迁入概览/自检并列出固定来源：

| 读数 | R0 来源 | 降级 |
| :--- | :--- | :--- |
| 操作系统 | 宿主 `ISelfCheckDiagnostics` 环境事实（不依赖 Platform 插件） | 显示不可用/未知 |
| 内存（工作集） | 宿主诊断 BCL 进程读数 | 显示不可用 |
| 运行时长 | 宿主诊断进程启动时间与当前时间 | 显示不可用 |
| 线程数、CPU | 可选 `IPerformanceMonitor` | 插件缺席/失败显示“不可用（性能监控未提供）” |

同一读数只保留一个权威口径；自检窗口在 Performance/Platform 全部失败时仍能显示宿主可采集的事实。旧 `PluginsPanel` 的“运行”页签随停靠面板退役，但五项读数不静默消失。

## 6 窗口内容与行为

### 6.1 概览/自检

首屏先给健康结论（正常/降级/受限/失败）、受影响能力与下一步，再给启动步骤/耗时、构建/环境、进程与内存、日志位置；旧运行五项按 §5.4 展示并标注来源。Performance/Platform 缺席时仍能显示宿主诊断数据；风险项给出本地化下一步和建议的复制/导出操作。

### 6.2 插件

插件页作为用户层只展示名称、版本、状态、失败原因、内置核心标记；Id、Module/Feature、依赖数、分级、提供契约与准入/安装状态放在详情/诊断层。核心插件以“内置核心（随应用发布，不可停用/卸载）”分组并附说明，插件中心自身也以只读行显示；`protected`/`critical` 两轴不直接要求普通用户理解，`critical` 仅在诊断层表达失败影响（如“可能导致启动失败”）。当前版本空态文案为“本版本仅包含内置核心插件，不支持安装、停用或卸载第三方插件”，不显示空的“可选”分组、市场占位或停用/卸载/更新按钮；`Origin` 不作安装来源；未来非核心插件的管理按钮只由 `IPluginOperationAvailability` 与宿主协调器决定。

### 6.3 依赖

依赖页继续消费 `PluginSnapshot.Roots` 与 `Diagnostics`，展示缺失提供方、重复提供方、依赖环、启动顺序与提供方状态；问题项定位到插件/契约，不复制 Mercury 的依赖模型或从界面反推。核心/关键标记来自策略，不替代依赖诊断。

### 6.4 槽位

槽位页展示 §5.3 的 `SlotTableSnapshot` 基础表，属于诊断组的高级内容；按 `SlotContentChanged` 整表失效合并重读，手动刷新读取最新快照；不展示声明方、参数、容量或层级，不把无附件当错误。未来复杂槽位模型另立设计，本页的导航/筛选保留，数据源与投影可替换；窗口/测试不得直接引用 `ISlotManager` 类型。

### 6.5 启动与日志

展示 `lyre.startup/v1` 的启动步骤/环境摘要、实际日志目录/文件、最近日志尾部；提供“复制摘要”和“导出支持包”两个操作。摘要默认不含原始日志正文；导出需选择/预览日志尾、显示截断与脱敏说明、遵守行/字节与总大小上限并原子写入；失败给出本地化原因，不弹栈、不使窗口崩溃。日志尾读取异步、可取消、有界；后台 I/O 错误不污染治理诊断。

### 6.6 刷新、语言与停止

窗口打开时订阅治理 `Changed`、语言 `LanguageChanged` 与槽位内容变化；后台事件经 UI 线程合并刷新（单待处理/单次投递，沿用 DESIGN-0008 的合并模式），静态快照与实时读数分离，只有显式刷新或定时采集重读日志/性能；不启动插件命令或生命周期操作，允许受控后台 I/O 与取消。语言切换重建标题/表头/按钮文案，所有新增文案中英文齐全；关闭窗口释放订阅、取消在途读取，Feature 停止时 UI 线程关闭窗口，`OnDispose` 不触碰控件。关闭后的读取续体不得触碰已释放窗口或报告服务。

## 7 管理能力与路线

R0（本设计）：插件中心只读窗口、自检/依赖/槽位基础表/启动日志/脱敏报告，旧停靠面板/工具栏刷新/旧菜单/旧 refresh 命令退役；不宣称 CORE-12/IX-12。

R1（后续独立任务）：接现有 G4 `IPluginInstallService.Stage` 与 `IPluginAdmissionPolicy`，提供本地包安装/更新/卸载/禁用并明确**重启后生效**；安装前展示包身份、版本、宿主兼容区间、来源/权限等真源能提供的字段，核心保护在服务层拒绝；owner 已允许该“重启生效”版本先对外发布，但仍不等于 CORE-12 的“无需重启”，不得冒充完成，CORE-12 保持开放。

R2（G3/G-QUIESCE 后）：宿主生命周期协调器处理运行期启用/禁用/重启、依赖与槽位撤销、失败回滚与审计；窗口再评估非模态/进度交互，仍经协调器与策略检查，不直接调用 `IPluginManager`。

R3（市场阶段）：市场目录、发布者/签名/权限/许可、更新通道、回滚、MCP/Agent 等新投影与安全模型按 ADR-0009 重评门/独立设计处理；当前 `PluginRecord.Origin` 与 `IPluginGovernance` 不冒充这些字段。

## 8 迁移与验收

- **策略/核心**：`release.manifest.json` v2 携带 `officialPlugins`/`protectedPlugins`/`criticalPlugins`，`ReleaseManifestReader` 校验；13 个产品插件 protected、critical 子集按 §2.2；`IPluginProtectionPolicy` 宿主共享、Feature 不硬编码名单；`critical` 缺失/失败由宿主启动步骤显式判断；protected 非关键失败降级；`lyre.plugins/v1` 与 `PluginRecord` 不新增字段；ADR/PRD 偏差已登记并同步修订。
- **入口/兜底**：Shell 注册“扩展→插件…”及宿主 `lyre.plugins.center` 命令；`IPluginCenterHost`/`IPluginCenterContentProvider` 有测试覆盖注册顺序、停止撤销、提供者缺失/抛异常兜底、已显示后异常不叠加窗口；Shell 未启动时 `lyre.startup/v1` 失败面可用；正常只有一个菜单入口；`lyre.plugins.refresh` 删除并登记破坏性变更；旧菜单/工具栏/停靠面板退役。
- **自检**：`ISelfCheckDiagnostics` 桌面与 CLI 同实现、可选延迟解析；`SelfCheckSnapshot`/`LogTailResult` 字段、可用性、`LYRE-SELF-*` 封闭集、实际日志目录、有界异步日志、摘要/导出脱敏与上限/预览/截断、不导出完整命令行参数、自检错误不污染治理；`lyre.startup/v1` 固定状态文件写入/读取；`ISlotDiagnostics` 与自检报告共用槽位投影；R0 的 CLI 兜底使用现有 `lyre plugins`/日志/启动载荷，后续 `lyre doctor` + `lyre selfcheck --json`（`lyre.selfcheck/v1`）登记 schema 与命令。
- **槽位**：窗口/测试不引用 `ISlotManager`；v1 适配器输出稳定 `SlotTableSnapshot`，`SlotContentChanged` 合并整表失效；缺失服务/空槽位/类型不可映射有降级；未来 v2 只替换适配器与投影版本。
- **窗口**：About 同款模态、单实例、插件/诊断两组导航、首屏健康结论、插件自身只读行、用户层不暴露 critical/Module 等技术列、空态说明、旧运行五读数与来源/降级、语言切换、合并刷新、关闭/停止竞态、报告失败路径均有测试；不宣称 CORE-12/IX-12。
- **文档同步**：IX-12/IX-13、外观规格的“插件”菜单与“唯一模态窗口”口径、PRD 的“官方预装、可替换”、`DESIGN-0005` 宿主基础设施表（`IPluginProtectionPolicy`、`ISelfCheckDiagnostics`、`ISlotDiagnostics`、`IPluginCenterHost`）、`DESIGN-0006` 的 `lyre.plugins.refresh` 删除、`DESIGN-0008` 菜单兜底、CLI 契约/`lyre schema`、Feature/Shell README 与 QA/smoke 旧入口检查、Feature.Plugins README 中 `lyre.capability.broken` 旧 Id 等文档误差。

## 9 Owner 确认与设计收口

2026-12-17，owner 已确认以下实施口径，设计 1.1 收口：

1. `critical` 子集采用 Shell/Commands/ActionConditions，其余保护插件只降级不阻断；13 个 `protected` 与 `critical` 子集写入 v2 发行清单。
2. 当前底座阶段按“13 个 protected、用户不可停用/卸载”执行，不写成永久机制身份；ADR/PRD 的“官方可替换/可禁用”差异登记为当前发行偏差，待 G4/市场阶段重新评估。
3. R0 只作内部 G2/G3、不对外宣称 CORE-12/IX-12；R1 的“重启生效”本地安装/更新/卸载/禁用允许先公开，但 CORE-12 保持开放。
4. 报告摘要默认不含日志正文，所有报告和摘要均不导出完整命令行参数，仅保留无路径/无会话值的模式开关；支持包仍需日志尾显式勾选、预览、脱敏与上限。
5. `lyre selfcheck --json` 与 `lyre.doctor` 的排期和契约按 §5.2：后续 CLI 任务实现 `lyre doctor`（`lyre.doctor/v1` 不变）与 `lyre selfcheck --json`（`lyre.selfcheck/v1` 新登记），共用宿主自检实现；R0 不新增命令。
6. 契约归属定为：`IPluginProtectionPolicy` 在 `ImageLyre.Contracts.Governance`；`ISelfCheckDiagnostics`、`ISlotDiagnostics` 在 `ImageLyre.Contracts.Diagnostics`；`IPluginCenterHost`/`IPluginCenterContentProvider` 在 `ImageLyre.Shell.Contracts`；宿主实现由 Desktop/Cli 组合根共享注册并同步 `DESIGN-0005`。

## 10 R0 实施记录

`PLAN-0014` 1.1 的 T01–T06 已按本设计落地：v2 发行清单与保护/操作可用性、宿主自检/`lyre.startup/v1`、槽位投影、Shell「扩展→插件…」与宿主兜底、只读插件中心窗口和旧插件 UI 退役均进入现行构建。提交清单、全量构建/测试计数、6 份 QA/smoke、真实桌面/兜底/启动失败面冒烟与登记缺口见 `docs/plans/lukan/PLAN-0014-插件中心与自检实施.md` §8；本文不将只读插件中心写成 CORE-12/IX-12 完成，也不把 R1 安装/更新/卸载、运行期启停、市场或 CLI `selfcheck`/`doctor` 命令写成已交付。
