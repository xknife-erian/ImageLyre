# ICommandRegistry 引入分析

| 项目 | 内容 |
| :--- | :--- |
| 日期 | 2026-12-15 |
| 主题 | cangming `ICommandRegistry` 是否/如何引入 ImageLyre |
| 状态 | 分析完成，待设计决策 |
| 对应计划 | `docs/plans/lukan/PLAN-0008-cangming契约引入.md` P1 |\n| 设计裁决 | `docs/design/lukan/DESIGN-0006-命令注册表与动作条件.md` 1.0（已评审，三视角十二轮）；本文件保留分析过程，早期关于契约归属/Rx/When 字面子集的建议已被设计取代 |
| 相关约束 | `PLAN-0009` 插件形态统一（默认模块契约、IoC 例外）；`PLAN-0008` D1–D5 |

## 1 结论摘要

1. `ICommandRegistry` 值得引入：命令不是菜单的附属物；任何插件（Feature 或 Module）都可以把“可被显式触发的动作”注册成命令，菜单只是其中一个消费者。ImageLyre 的菜单已经预留 `CommandId`/`Gesture`，但还没有命令注册、执行、可用性查询与变更流，菜单点击仍是 `MenuItemDefinition.Invoke` 直接委托。
2. **不能只把 cangming 的 `InMemoryCommandRegistry` 原样搬过来**：它不解析 `CommandDescriptor.When`，也不订阅 `IActionConditionStateService`；`AvailableCommandsChanged` 只在注册/注销时触发，不覆盖 `CanExecute` 状态变化。契约声明的语义比默认实现多。
3. ImageLyre 第一期建议实现：
   - 注册/注销/执行/查询（复制 cangming 语义）；
   - `When` 表达式求值 + `IActionConditionStateService` 订阅，使动作条件变化能驱动可用性；
   - `CanExecutePredicate` 只在查询时求值，不承诺任意外部状态的自动通知（见 §4.3）；
   - 不依赖 Avalonia；作为 `ImageLyre.Shell.Contracts` 契约与独立 Module 实现。
4. 命令与菜单/快捷键是三个不同概念：命令是“可执行动作的身份与执行面”，菜单是入口结构，快捷键是触发方式；菜单仍由 `MenuItemDefinition.TitleKey` 显示，`CommandDescriptor.DisplayName` 先作诊断/未来命令面板文本，快捷键归 `IKeybindingMap`。命令可以没有菜单、没有快捷键，也可以同时出现在多个入口。
5. 第一批工作应先做契约与模块实现，壳/Feature 菜单迁到 `CommandId` 是后续集成，不要与命令注册表实现混在一个任务里。

## 2 现状盘点

### 2.1 ImageLyre 已有的菜单/命令字段

`ImageLyre.Shell.Contracts.Menus.IMenuRegistry` 的 `MenuItemDefinition` 已有：

```csharp
public sealed record MenuItemDefinition(
    string MenuId,
    string Id,
    string TitleKey,
    int Order = 0,
    Func<Task>? Invoke = null,
    string? CommandId = null,
    string? Gesture = null,
    bool IsEnabled = true);
```

`CommandId` 与 `Gesture` 注释明确写着“预留给命令注册表”。当前壳和 Feature 的实际情况：

| 插件 | 菜单项 | CommandId | Gesture | 实际执行 |
| :--- | :--- | :--- | :--- | :--- |
| `Feature.About` | `help → about` | `lyre.help.about` | `F1` | `Invoke: ShowAboutAsync` |
| `Feature.Plugins` | `plugins → refresh` | `lyre.plugins.refresh` | 无 | `Invoke: RefreshGovernanceAsync` |
| `Feature.Preference` | `tools → preferences` | `lyre.tools.preferences` | `Ctrl+,` | `Invoke: ShowPreferencesAsync` |
| `Module.Shell` | `view → light/dark/system` | `lyre.theme.light/dark/system` | 无 | `Invoke: ApplyThemeAsync` |

`ShellWindow.CreateMenuItem` 目前只认 `Invoke`：有 `Invoke` 就挂点击，否则禁用；`Gesture` 只作为右侧文本显示，不参与键盘触发。`IMenuRegistry` 只负责菜单结构与标题，不执行命令。

### 2.2 没有的东西

- 没有 `ICommandRegistry` 实现；
- 没有 `CommandDescriptor`、命令执行结果、命令可用性查询；
- 没有 `IActionConditionStateService`，也没有 `When` 表达式求值；
- 没有 `IKeybindingMap`，菜单 `Gesture` 只是字符串；
- 没有命令中心/命令面板；
- 没有“命令执行统一日志/失败语义”。

## 3 cangming 契约与实现的差异

### 3.1 契约语义

`Cangming.Shell.Contracts.Commands.ICommandRegistry` 规定：

- `RegisterCommand(CommandDescriptor)`：重复 ID 抛 `InvalidOperationException`，返回幂等注销令牌；
- `UnregisterCommand`：不存在静默返回；
- `GetAvailableCommands()`：返回当前可执行命令（考虑权限/CanExecute）；
- `ExecuteAsync`：不存在抛 `ArgumentException`，不可执行抛 `InvalidOperationException`，执行异常由实现决定包装；
- `CanExecute`：不触发执行；
- `GetCommand`：查描述符；
- `AvailableCommandsChanged`：注册/注销或 CanExecute 状态变化时推送；UI 线程、无回放、hot。

`CommandDescriptor`：

- `CommandId`、`DisplayName` 必需；
- `DefaultShortcut` 为 `KeyCombination?`；
- `ExecuteAsync`、`CanExecutePredicate` 为委托；
- `When` 为动作条件表达式；
- `Description`。

`CommandResult`：`IsSuccess`、`ReturnValue`、`ErrorMessage`。

### 3.2 cangming 默认实现的实际行为

`Cangming.Shell.Commands.InMemoryCommandRegistry`：

- 注册/注销/执行/查询/流的基础行为完整；
- **不解析 `When`**（XML 注释明确写 MVP 不解析，留给宿主）；
- **不订阅 `IActionConditionStateService`**，因此动作条件变化不会自动触发 `AvailableCommandsChanged`；
- `GetAvailableCommands` 只用 `CanExecutePredicate(null)` 过滤，不评估 `When`；
- `AvailableCommandsChanged` 只覆盖注册/注销；
- `CanExecute` 会评估 `CanExecutePredicate`，但任意外部状态变化不会通知；
- 执行体异常包装为 `CommandResult.Failed`，`OperationCanceledException` 重抛。

因此，**如果直接照搬这个实现，契约的“CanExecute 状态变化”承诺不成立，`When` 字段是死字段**。ImageLyre 要明确是补实现还是接受第一期限制。

## 4 设计问题与建议

### 4.1 契约归属与依赖

- 放 `ImageLyre.Shell.Contracts/Commands`；不引 Avalonia/AtomUI；
- `AvailableCommandsChanged` 使用 `IObservable<Unit>`，需要 `System.Reactive`；建议只在 `ImageLyre.Shell.Contracts` 引入，`ImageLyre.Contracts` 保持无 Rx；
- 契约语义抄 cangming；不引入 `Cangming.*` 包依赖；Keybinding/默认快捷键类型按归属拆分，命令核心不依赖 UI；
- `CommandId` 命名沿用 ImageLyre 已有的 `lyre.*` 小写风格（`lyre.help.about`、`lyre.tools.preferences`），不改成 cangming 示例的 `File.Save`；ID 只作稳定身份，不作为显示文本。

### 4.2 模块边界

按 `PLAN-0009` 的“默认模块契约”原则：

- `ICommandRegistry` 由一个 Module 插件提供（建议名 `ImageLyre.Module.Commands`）；它不依赖其他模块；
- `IActionConditionStateService` 由独立 Module（建议 `ImageLyre.Module.ActionConditions`）提供；`When` 需要它，命令模块可以 `Optional<IActionConditionStateService>`（没有动作条件时 `When` 视为不可用或按契约失败，需在设计中定）；
- `IKeybindingMap` 是后续独立 Module，它可 `Require<ICommandRegistry>` 装载默认快捷键；本分析不展开键表；
- Shell/Feature 用 `Require/Optional` + `Use/UseOptional` 消费，不用 IoC；
- 本分析阶段不决定 `IHotkeyManager` 的宿主适配位置，这属于 PLAN-0008 D3。

### 4.3 可用性/`When` 语义

三个候选：

- **A（推荐第一期）**：命令模块订阅 `IActionConditionStateService.ActionConditionChanged`，在动作条件变化时重新求值并推送 `AvailableCommandsChanged`；`GetAvailableCommands`/`CanExecute` 同时考虑 `When` 与 `CanExecutePredicate`。`CanExecutePredicate` 的外部状态变化没有通知源，查询时总是实时求值；只有在动作条件变化或注册/注销时推流。把“任意 predicate 状态自动通知”明确标为不支持，未来若需要再加 `Refresh`/状态流。
- **B**：只实现 `CanExecutePredicate`，`When` 字段保留但不求值，声明为后续；这会让契约字段长期无消费者，且 PLAN-0008 的“真实消费者”要求不满足，不推荐。
- **C**：扩展契约，加 `ICommandStateSource`/`RefreshCommand` 通知；超出抄录范围，第一期不做。

需要设计阶段定：`When` 表达式语法是否完整支持 `&&/||/!/==/!=/括号/true/false/null`；语法错误、缺动作条件、类型不匹配分别按“不可用/失败/记录诊断”哪一种处理。建议：求值异常或语法错误按不可用处理，并留一次诊断；不让错误打断命令中心。

### 4.4 执行与失败语义

- 沿用 cangming：不存在抛 `ArgumentException`；不可执行抛 `InvalidOperationException`；执行体异常包装 `CommandResult.Failed`；取消重抛；
- `CommandResult.Failed` 只带消息，无法区分异常类型；ImageLyre 可以在实现里记日志，不改变返回形状；
- 执行期间注销或替换命令：取注册时的描述符快照，执行继续；注销不取消正在执行的任务。需要设计确认是否允许“注销时取消命令”，第一期建议不允许；
- 命令 ID 重复：注册抛异常。Feature 的注册失败是插件启动失败还是只禁用该项，需要设计定；建议保持 cangming 的抛出，由插件生命周期在启动阶段暴露。

### 4.5 显示名、菜单标题与快捷键

- 菜单显示继续用 `MenuItemDefinition.TitleKey` + `ILocalizationService`；`CommandDescriptor.DisplayName` 只作诊断/未来命令面板文本；
- `DisplayName` 是否承担本地化（D1）留到设计阶段确认：若命令面板/命令搜索需要的本地化显示，需补 `TitleKey` 或设计重注册策略；第一期不让命令注册表依赖本地化服务；
- `DefaultShortcut`（`KeyCombination`）与 `KeyChord`（多段）是后续 `IKeybindingMap` 的输入；命令注册表只保存，不执行快捷键；
- `Gesture` 字段在菜单中只作显示；键表落地前，菜单显示字符串仍是手写值。

### 4.6 IObservable 规则

- `AvailableCommandsChanged`：UI 线程、无回放、快照 `GetAvailableCommands`；实现里不要泄露 `Subject`，对外只给 `IObservable`；
- 事件频率：动作条件高频变化时，`AvailableCommandsChanged` 应合并/节流到 UI 帧或最小间隔，避免命令面板每次键变都重建；
- `IActionConditionStateService.ActionConditionChanged` 的设计在 DESIGN-0006 定为 hot、无回放（快照由 `GetActionCondition` 提供），不沿用 cangming 的 `BehaviorSubject` 订阅即推最后一条语义；命令模块的订阅在模块停止时释放；
- 不新增 `event`/`IObservable` 孪生接口。

### 4.8 与 Undo/Redo 的关系

`ICommandRegistry` 和 Undo/Redo 是两个不同层面的东西，不能合并：

| 概念 | 职责 | 归属 |
| :--- | :--- | :--- |
| `ICommandRegistry` | 动作的身份、注册/注销、显式执行、可用性、发现 | 全局命令服务 |
| Undo/Redo（命令模式/历史栈） | 某份文档/编辑器的状态历史、撤销/重做操作对象与快照 | 文档/编辑器能力（如 `IUndoRedoCommands`），不是注册表 |

- 注册表**不保存** undo 栈、快照、`CommandDescriptor` 或执行委托；`CommandDescriptor` 是“可触发的动作”，不是“可撤销的历史操作”；
- 动作是否可撤销由动作实现者/文档编辑器决定；命令执行调文档的编辑方法，编辑器把对应的操作/快照放进自己的 undo 栈；
- 未来有文档模型时，可以注册 `lyre.edit.undo`、`lyre.edit.redo` 两个命令，执行体路由到当前文档的 `IUndoRedoCommands.Undo/Redo`；菜单/工具栏/快捷键都调这两个命令；
- 这两个命令的可用性来自**当前文档**的 `CanUndo`/`CanRedo`（以及激活文档变化、`CanUndoChanged`/`CanRedoChanged`），不是注册表能自行知道的；需要文档管理器/壳更新动作条件或提供命令状态源，不能只靠静态 `When`；
- 菜单的动态标题（如“撤销 输入文本”）来自 `IUndoRedoCommands.UndoActionName`/`RedoActionName`，不是 `CommandDescriptor.DisplayName`；第一阶段可以让菜单显示通用“撤销/重做”，动态标题随文档模型一起设计；
- 当前 ImageLyre 没有文档模型，因此本期 ICommandRegistry 工作不引入 `IUndoRedoCommands`、不注册 undo/redo，也不把 undo 栈塞进命令模块；等文档/编辑器落地后再接。

这也说明“命令模式（Command Pattern）”和“命令注册表（Command Registry）”不是同一个词：前者是实现可撤销操作的一种手段，后者是动作目录；两者可以协作，但不能互相替代。
### 4.8a 补充：ICommandRegistry 作为命令容器，Undo/Redo 表引用注册命令

作者进一步明确：不要求 `ICommandRegistry` 自己实现 undo/redo，但 **`ICommandRegistry` 是命令的容器；Undo/Redo 历史表里的 command 可以是 `ICommandRegistry` 中的命令；不在容器里的 action 可能进不了 `IUndoRedoCommands` 的表**。这与“注册表不持有历史”并不矛盾，但要把“命令定义/实例”和“历史条目”分开：

```text
ICommandRegistry：CommandId → 命令定义（描述、执行、可用性）
IUndoRedoCommands：当前文档的历史条目，每条引用一个 CommandId + 本次操作的状态/参数
```

- 注册表是**命令目录/容器**；undo/redo 的历史表是**文档的执行记录**；
- 一条历史条目应带有它对应的 `CommandId`，这个命令必须在命令容器中存在（否则不能作为“可撤销命令”进入历史表）；命令容器不保存撤销栈，但提供身份、执行入口和可用性；
- 历史条目还需要保存**本次操作的状态/参数**（快照、逆向操作或 undo/redo 处理器）；只有 `CommandId` 不足以撤销，注册表也不负责保存这些状态；
- 不能因为“可撤销”就要求所有命令都实现 undo；`ICommandRegistry` 中的命令可以分成普通命令与可撤销命令（是否需要单独的 `IUndoableCommand` 能力接口，设计阶段定）；
- 当前 ImageLyre 没有文档模型，本期仍不实现 undo/redo 历史，只把上述关系作为后续设计约束；命令注册表不引入 `IUndoRedoCommands` 依赖。

这里还剩一个边界要拍板：**是否严格规定“所有可撤销操作都必须先在 ICommandRegistry 注册”**。

- 严格：好处是身份统一、可发现、可做权限/可用性；代价是每次内部编辑（拖拽、输入）都要有命令 ID，注册表会被内部操作淹没；
- 宽松（推荐）：用户可触发、需要出现在命令面板/菜单/快捷键/菜单标题里的动作才注册为命令；内部编辑可以是文档本地历史条目，不进入全局命令目录。历史表可以同时容纳“带 CommandId 的条目”和“无命令身份的文档内部条目”。

设计阶段应确认采用严格还是宽松；这决定 `IUndoRedoCommands` 历史表是否要求每条都必须有 `CommandId`，以及插件卸载时历史条目如何失效。
### 4.9 命名评估：ICommandRegistry 是否贴切

结论：**保留 `ICommandRegistry`，不重命名**。

理由：

- `Registry` 表达“登记、查重、查找”的容器语义，与作者定义的“ICommandRegistry 是 command 的容器”一致；`RegisterCommand`/`UnregisterCommand`/`GetCommand` 都符合这个词；
- 命令可以由菜单、工具栏、快捷键、命令面板、Undo/Redo 历史表引用；这些消费者只认 CommandId，不改变容器名；
- `ExecuteAsync`/`CanExecute`/`GetAvailableCommands` 让接口不只是“注册表”，但注册中心暴露执行与查询是惯例（VS Code、JetBrains 均用 command registry/service；注册中心是命令定义的权威来源）；
- `ICommandCatalog` 更像只读清单，弱化动态注册/注销；`ICommandContainer` 太实现化；`ICommandService` 过于泛化且丢失“登记与查重”语义；
- 它不是静态全局单例：实现是 `ImageLyre.Module.Commands` 模块提供的单例服务，名字叫 Registry 不等于 static；这一点要在 XML 注释与 README 写清；
- `IUndoRedoCommands` 是文档历史能力，不是命令容器；历史条目引用命令的 CommandId，不改变 `ICommandRegistry` 的名字与职责。

不需要为了 Undo/Redo 改名；需要的是在设计文档里明确“Registry 是命令定义/身份的权威容器，不是历史栈、不是菜单、不是快捷键”。
## 5 与现有模块/Feature 的影响面

| 位置 | 影响 |
| :--- | :--- |
| `IMenuRegistry` / `MenuItemDefinition` | 契约暂不改；`CommandId/Gesture` 已有；后续让壳按 `CommandId` 执行、按 `Gesture` 从键表取值 |
| `ShellWindow.CreateMenuItem` | 后续把点击从 `Invoke` 改为命令执行；需要 `ICommandRegistry` 与可选 `IKeybindingMap` |
| `Feature.About` / `Plugins` / `Preference` | 后续把 `Invoke` 与 CommandId 对应到命令注册；保留菜单标题键 |
| `ImageLyre.Module.Shell` | 后续可 `Require<ICommandRegistry>`；主题菜单的三个 `lyre.theme.*` 要注册命令 |
| `ImageLyre.Module.PreferenceService` | 不相关；仍用 `ISupportUsingPlugin` 扫描 manifest |
| `PLAN-0009` | 命令/动作条件模块必须遵守 Feature/Module 模板、一插件一 context；引入前先看 T02b 对宿主服务的结论 |

## 6 风险

1. **契约比实现大**：照搬 InMemory 会留下 `When` 和可用性流缺口；必须明确补实现或降级契约。
2. **CanExecute 无通知源**：predicate 依赖的外部状态变化无法自动推流，第一期只能查询时求值 + 动作条件驱动；不要写成“全部状态变化都能通知”。
3. **命令与菜单耦合**：命令注册表本身不依赖菜单；如果先改菜单再建命令服务，会出现两套执行入口；按 T01/T02 顺序拆开。
4. **插件生命周期**：Feature/Module 的 `OnStart` 注册命令、`OnStop` 注销；重复 ID/注销失败要可诊断；不能把命令句柄丢掉。
5. **Rx 依赖**：`Unit` 让 Shell.Contracts 带走 System.Reactive；若命令核心契约移到 `ImageLyre.Contracts`，改用基础契约自己的变更类型，避免 CLI/插件被迫带 Rx。
6. **命名/本地化**：`lyre.*` 现有 ID 不要重命名；DisplayName 的本地化策略不能和菜单 TitleKey 混成两套真相。

## 7 待设计阶段决策

1. `When` 是否第一期实现？建议实现，且只支持 cangming 定义的表达式子集；
2. `AvailableCommandsChanged` 是否只由注册/注销 + 动作条件变化触发？建议是，明确 predicate 外部状态不自动通知；
3. `DisplayName` 是否承担本地化，还是只作诊断/未来命令面板文本；
4. `IActionConditionStateService` 是否同期引入；命令模块对它是 `Optional` 还是 `Required`；
5. 命令注册失败（重复 ID/非法命令）按插件启动失败还是命令不可用处理；
6. 是否允许注销正在执行的命令（建议不取消、快照继续）；
7. `ICommandRegistry` 是否与 `IKeybindingMap` 共用模块；建议分离，一契约一模块；
8. 命令 ID 命名规范是否固定为 `lyre.<area>.<action>`，现有 ID 全部保留；
9. 命令是否允许不带菜单/快捷键注册（后台/自动化命令）；建议允许；
10. 命令核心契约放 `ImageLyre.Contracts` 还是 `ImageLyre.Shell.Contracts`；后台 Module/CLI 是否也要注册命令；
11. 命令的“可发现性”是否需要隐藏/仅自动化标记；参数化命令是否进入命令面板；\n12. Undo/Redo 与命令注册表的关系：同意“注册表不持有历史，文档拥有历史，未来以 `lyre.edit.undo/redo` 路由到当前文档”的方向；当前无文档模型，本期不实现。\n13. Undo/Redo 历史条目是否必须引用 `ICommandRegistry` 中注册的 CommandId；是否允许文档本地无命令身份的历史条目（宽松 vs 严格）。\n14. 命名结论：保留 `ICommandRegistry`；实现为模块服务，不是静态全局对象。
## 8 下一步

本分析不修改代码。下一份产物应是 `DESIGN-0005`（或独立设计小节）：确定 §7 的决策、契约字段/错误语义、`When` 求值器与模块依赖、测试边界；之后再写 ICommandRegistry 的实施计划与任务书。
### 4.7 命令不是菜单命令：通用注册面

作者明确：**不是只有菜单项才能是 command，任何定义成 command 的动作都可以注册**。这会改变契约归属与消费者边界：

- 命令是**可被显式触发的动作**，不是菜单的同义词；菜单、工具栏、快捷键、命令面板、上下文菜单、自动化/CLI 都只是消费者；
- 任何插件（不只是 Feature）都可以注册命令；后台 Module 可以注册没有菜单、没有快捷键的命令，供命令面板/自动化/CLI 或其他消费者调用；
- 命令可以不注册菜单、不设置 Gesture；`ICommandRegistry` 不应依赖 `IMenuRegistry` 或 UI；
- 命令仍有边界：它面向“显式调用”，不是插件之间的通用 RPC/服务定位器。插件间功能协作优先用模块契约；命令用于用户/自动化可调用的公开动作，跨插件调用它必须接受命令的可用性、参数与生命周期语义；
- `DisplayName`/`Category`/`Description` 因而不是菜单标题的替代，而是命令可发现性的元数据；是否需要独立隐藏标记（例如仅内部自动化可用的命令）留到设计阶段；
- 需要设计阶段决定命令核心契约的归属：`ImageLyre.Shell.Contracts`（UI 命令）还是 `ImageLyre.Contracts`（后台/CLI 也可注册）；这会决定 `IObservable<Unit>` 与 `System.Reactive` 是否进入基础契约。