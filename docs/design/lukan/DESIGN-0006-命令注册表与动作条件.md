# DESIGN-0006：命令注册表与动作条件

| 版本 | 日期 | 状态 | 作者 | 说明 |
| :--- | :--- | :--- | :--- | :--- |
| 0.1 | 2026-12-15 | 历史 | lukan | `PLAN-0008` P1 首项 `ICommandRegistry` 的设计：命令核心契约归 UI 无关的基础 Contracts；命令/动作条件各自为 Module；默认模块契约而非 IoC；`IObservable` 用基础契约自有变更类型，不把 Rx 带进基础层 |
| 0.2 | 2026-12-15 | 待评审 | lukan | 按作者口径把条件状态服务定为 `IActionConditionStateService`、模块定为 `ImageLyre.Module.ActionConditions`；行为/职责不变，去掉过泛的 Context 与误导的 Key |

## 1 目标与范围

本设计决定：

- `ICommandRegistry`、`CommandDescriptor`、`CommandResult` 的命令模型；
- `IActionConditionStateService` 与 `When` 可用性表达式；
- 命令注册表、动作条件的模块归属与模块依赖；
- 命令与菜单、快捷键、Undo/Redo 的边界；
- 与 `DESIGN-0005`（Feature/Module 形态、IoC 固定例外）的接口关系。

不包含：快捷键键表/热键适配（另立设计）、壳/Feature 菜单的 `CommandId` 迁移（集成任务）、命令面板 UI、Undo/Redo 历史表实现、运行期插件启停。

## 2 决策摘要

| 编号 | 决策 |
| :--- | :--- |
| D1 | 命令核心契约放 `ImageLyre.Contracts/Commands`，不依赖 Avalonia/AtomUI；`IKeybindingMap`/热键仍在 `ImageLyre.Shell.Contracts` |
| D2 | 命令不是菜单的附属物；任何 Feature/Module 都可注册命令，可以没有菜单、没有快捷键 |
| D3 | 基础命令契约不引用 `System.Reactive`；`IObservable<T>` 用 BCL 类型，变更载荷由 ImageLyre 定义 |
| D4 | `CommandDescriptor.DisplayName` 为必需的回退显示文本，另加可选 `TitleKey`；注册表不解本地化 |
| D5 | 第一期实现 `When` 表达式求值和 `IActionConditionStateService` 订阅；`CanExecutePredicate` 只在查询时求值，不承诺任意外部状态的自动通知 |
| D6 | `IActionConditionStateService` 与 `ICommandRegistry` 各自为 Module（`ImageLyre.Module.ActionConditions`、`ImageLyre.Module.Commands`）；后者 `Require` + `After` 前者 |
| D7 | 注册表不保存 Undo/Redo 历史；带 `CommandId` 的历史条目必须能解析到已注册命令，文档内部条目可以没有命令身份 |
| D8 | `IMenuRegistry` 按 `ADR-0010` 保持宿主基础设施 IoC 例外；命令注册表不依赖菜单 |
| D9 | 保留 `ICommandRegistry` 命名；它是模块服务实例，不是静态全局对象 |

## 3 契约与归属

### 3.1 基础 Contracts（UI 无关）

```text
ImageLyre.Contracts/Commands/
    ICommandRegistry.cs
    CommandDescriptor.cs
    CommandResult.cs
    CommandRegistryChange.cs
    IActionConditionStateService.cs
    ActionConditionChanged.cs

ImageLyre.Contracts/Input/
    KeyCombination.cs
    KeyCode.cs
    ModifierKeys.cs
```

- 基础 Contracts 不引 Avalonia/AtomUI、不引 `Cangming.*`、不引 `System.Reactive`；`IObservable<T>` 是 BCL；
- 键数据（`KeyCombination`/`KeyCode`/`ModifierKeys`）是纯数据，放基础层供命令的 `DefaultShortcut` 使用；`KeyChord`、`IKeybindingMap`、`IHotkeyManager` 仍归 Shell；
- `IActionConditionStateService` 与命令可用性同属基础层，因为它们也服务无界面 Module/CLI。

### 3.2 Shell 侧（后续）

- `KeyChord`、`IKeybindingMap`、`IHotkeyManager` 留在 `ImageLyre.Shell.Contracts/Keybinding`；
- 命令的 `DefaultShortcut` 只描述默认值，不执行、不做冲突检测；键表模块读取命令目录后装载默认绑定；
- 菜单仍使用 `MenuItemDefinition.TitleKey`；菜单从 `Invoke` 迁移到 `CommandId` 是后续集成，不在本设计内。

## 4 命令模型

### 4.1 CommandDescriptor

```csharp
public sealed record CommandDescriptor
{
    public required string CommandId { get; init; }
    public required string DisplayName { get; init; }  // 回退/诊断/无 UI 使用
    public string? TitleKey { get; init; }              // 可选；UI 可本地化
    public string? Category { get; init; }
    public string? Description { get; init; }
    public string? IconGlyph { get; init; }
    public KeyCombination? DefaultShortcut { get; init; }
    public string? When { get; init; }
    public required Func<object?, CancellationToken, Task<CommandResult>> ExecuteAsync { get; init; }
    public Func<object?, bool>? CanExecutePredicate { get; init; }
}
```

- `CommandId` 为稳定标识，沿用 `lyre.<area>.<action>` 小写风格；现有 `lyre.help.about`、`lyre.tools.preferences`、`lyre.plugins.refresh`、`lyre.theme.*` 保留；
- 插件自有命令建议使用 `lyre.<plugin-id>.<action>`，注册表只做全局唯一校验，不做静态前缀禁入（避免把命名策略写死）；
- `TitleKey` 是 ImageLyre 对 cangming `CommandDescriptor` 的增量：菜单已有 `MenuItemDefinition.TitleKey`，命令面板使用它可避免在注册时把语言固化；没有 `TitleKey` 时退回 `DisplayName`；
- `DisplayName` 可由宿主/插件用当前语言填写；注册表不依赖 `ILocalizationService`，语言切换后的命令面板刷新由 UI 消费者处理；
- `DefaultShortcut` 只保存，不在这层执行或校验冲突；键表模块负责。

### 4.2 CommandResult

沿用 cangming：`IsSuccess`、`ReturnValue`、`ErrorMessage`，提供 `Success`/`Failed` 工厂。执行体异常在实现里包装为 `Failed`，取消异常重抛；不把 `Exception` 对象放进结果，日志由执行方/宿主记录。

### 4.3 命令目录不是历史

- `CommandDescriptor` 是“可触发动作”的定义，不是一次已执行操作；
- 注册表不保存 undo 栈、操作参数、快照或执行过的命令实例；
- 一次执行若要可撤销，由文档/编辑器把操作状态放进自己的历史；历史条目可以引用 `CommandId`，但那是文档能力（见 §8.2）。

## 5 注册表语义

### 5.1 注册与注销

- `RegisterCommand`：`CommandDescriptor` 非空；`CommandId` 非空；ID 已存在抛 `InvalidOperationException`；返回幂等的注销句柄；
- `UnregisterCommand`：不存在静默返回；注销后从查询/执行目录移除；注销正在执行的命令不取消已开始的执行（执行持有注册时描述符快照）；
- 注册/注销在锁内改字典，变更流在锁外发出，避免订阅回调阻塞注册；
- `GetCommand` 返回注册时的描述符（不可变 record）。

### 5.2 执行与可用性

- `ExecuteAsync(commandId, parameter, ct)`：命令不存在抛 `ArgumentException`；`CanExecute` 为 false 抛 `InvalidOperationException`；执行体异常包装 `CommandResult.Failed`；取消异常重抛；
- `CanExecute(commandId, parameter)`：命令不存在返回 false；先求值 `When`，再求值 `CanExecutePredicate`；两者任一失败/抛异常返回 false；
- `GetAvailableCommands()`：返回以 `parameter=null` 可执行的命令，按 `CommandId` 顺序；用于命令面板/发现；
- `CanExecutePredicate` 的外部状态变化没有通知源：本设计不做任意 predicate 自动通知；需要实时可用性变化的命令应通过动作条件（`When`）或执行时查询体现。这个问题由 `IActionConditionStateService` 与消费者刷新解决，不引入隐式轮询。

### 5.3 变更流

```csharp
public enum CommandChangeKind { Registered, Unregistered, AvailabilityChanged }
public readonly record struct CommandRegistryChange(CommandChangeKind Kind, string? CommandId);
IObservable<CommandRegistryChange> AvailableCommandsChanged { get; }
```

- 注册/注销：`Kind=Registered/Unregistered`，带 `CommandId`；
- 动作条件变化导致可用命令集合变化：`Kind=AvailabilityChanged`，`CommandId=null` 表示一次批量重算（消费者查询快照，不按单条命令推断）；
- 不新增 `event`/`IObservable` 孪生接口；流是 hot、无回放；快照方法 `GetAvailableCommands`/`CanExecute` 是权威查询；
- **触发线程**：注册/注销在调用线程，动作条件变化在设置键的线程；基础契约不承诺 UI 线程；UI 消费者自行 `ObserveOn`/Dispatcher，窗口/页面 Dispose 时退订；
- 高频变化由消费者合并/节流；注册表本身不引入 UI 计时器。

### 5.4 线程与生命周期

- 注册表内部线程安全；订阅回调在锁外执行并隔离异常（一个订阅者异常不阻断其他订阅者/注册）；
- 模块停止时停止监听动作条件、释放订阅；命令句柄由注册它的 Feature/Module 在 `OnStopAsync` 释放，注册表不替插件清理；
- 命令模块不是静态全局单例；它是 `BasePicoModule<ICommandRegistry>` 的单例服务，context 只在模块内。

## 6 动作条件与 When

### 6.0 设计目标

`IActionConditionStateService` 是应用级、运行时的“动作条件表”，不是命令注册表的子模块，也不是设置/习惯/事件总线。

1. **统一条件源**：给命令、菜单、工具栏、快捷键、界面显隐提供同一份动态条件，例如 `editor.hasFocus`、`document.isDirty`、`selection.hasItems`、`user.isAdmin`；命令的 `When` 只读这一份条件，不在每个插件里再造判断源。
2. **写读解耦**：壳、文档、Feature 写 key；命令注册表、菜单、界面只读/订阅；写者不需要知道谁在消费，消费者不需要知道谁在写；跨插件只通过 `IActionConditionStateService` 契约。
3. **快照 + 变更流**：`GetActionCondition` 是查询时的权威快照；`ActionConditionChanged` 是 hot、无回放的变更流；消费者按快照查询、按流刷新；等值不推送，移除推 null。
4. **简单、确定、可测试**：值是简单值（bool/enum/string/数值/null），dot 分层键有稳定命名；不求值命令、不执行业务、不抛业务异常；测试可以直接设置 key 来模拟焦点/文档/权限状态，不必造 UI。
5. **无 UI 依赖**：服务和契约不引 Avalonia/AtomUI；可运行在无界面 Module/CLI；流不承诺 UI 线程，UI 消费者自行调度。
6. **作用域明确**：第一期是一个应用级、描述“当前激活动作条件”的条件表；没有多窗口/多编辑器的独立 scope。多窗口场景若需要每窗口独立条件，必须另立独立 scope，不能用全局 key 假装每窗口状态（这是后续扩展点，不在本期）。
7. **生命周期与边界**：运行期临时状态，不持久化、不进入 Preferences/Habits；没有文档/编辑历史；大对象、敏感信息、高频遥测不放这里。key 若由插件写入，插件停止时应自行移除（当前 v1 不做运行期停用通知，登记缺口）。

**非目标**：不保存“当前文档”内容、不充当命令历史、不做完整状态管理/依赖追踪、不做 UI 绑定框架、不做权限判定（权限另有 `IAuthorizationContext` 等契约）；`When` 只读条件，不执行命令。
### 6.1 IActionConditionStateService

```csharp
public interface IActionConditionStateService
{
    void SetActionCondition(string key, object? value);
    object? GetActionCondition(string key);
    void RemoveActionCondition(string key);
    IObservable<ActionConditionChanged> ActionConditionChanged { get; }
}
```

- key 为 dot 分层字符串，不能为空；`GetActionCondition` 缺键/值为 null 返回 null；
- `SetActionCondition` 等值跳过（按 `Equals`）；`RemoveActionCondition` 移除后推 null；
- 流是 hot、无回放；快照 `GetActionCondition` 是权威查询；不用 BehaviorSubject 的“订阅即推最后一条”语义，避免基础契约依赖 Rx；
- 触发线程：调用 setter/remover 的线程；消费者自行调度。

### 6.2 When 表达式

第一期支持 cangming 定义的子集：

```text
expr := or
or   := and ("||" and)*
and  := unary ("&&" unary)*
unary:= "!" unary | comparison
comparison := primary (("==" | "!=") primary)?
primary := "(" expr ")" | true | false | null | string | number | key
```

- 求值环境是 `IActionConditionStateService`；`key` 不存在按 null；
- `bool`/`string`/数值比较按精确值；类型不匹配或表达式语法错误返回 false 并记一次诊断（不抛出、不打断命令中心）；
- 不支持属性访问、算术、函数调用、正则；需要时另立扩展，不把表达式语言无限扩张；
- 求值器属于命令实现模块内部，不作为公共契约；未来若命令面板/插件需要自定义 `When` 求值，再考虑扩展点。

## 7 模块实现与依赖

### 7.1 ImageLyre.Module.ActionConditions

- 插件 Id：`lyre.module.actionconditions`，`BasePicoModule<IActionConditionStateService>`；
- context：本模块自有 `ActionConditionsModuleContext`，无模块依赖；服务实现维护字典与变更流；
- 不依赖 Avalonia/IoC；无 UI；不实现 `IPreferenceManifest`；
- `OnStopAsync`/`OnDispose` 完成订阅清理/资源释放；`Module` 返回单实例。

### 7.2 ImageLyre.Module.Commands

- 插件 Id：`lyre.module.commands`，`BasePicoModule<ICommandRegistry>`；
- `DeclareDependencies`：`Require<IActionConditionStateService>()` + `After<IActionConditionStateService>()`；
- context 以 `Lazy<IActionConditionStateService>` 暴露依赖；命令模块构造/注入阶段不求值；
- `OnStartAsync` 订阅动作条件变化；`OnStopAsync` 退订；服务实现可抄 cangming InMemory 的命令字典与执行语义，再补 When 求值/变更流；
- 这是默认模块契约路径，不用 `ISupportUsingIoC`、不用 `ISupportUsingPlugin`、不用 `FindModuleBuilder`；
- 不依赖菜单/壳/Avalonia；命令模块可在无 UI 宿主运行。

### 7.3 壳与 Feature

- 壳/Feature 通过 `Require<ICommandRegistry>()` + `Use<ICommandRegistry>()` 获取；需要 `When` 动作条件的命令消费者也要按需 `Require<IActionConditionStateService>()`；
- 菜单注册表 `IMenuRegistry` 仍是 `ADR-0010`/`DESIGN-0005` 固定的宿主基础设施 IoC 例外；菜单项后续以 `CommandId` 引用命令，但本设计不改壳菜单取 IoC 的方式；
- 命令注册和注销由提供命令的插件在 `OnStartAsync`/`OnStopAsync` 管理；注册表不持有 Feature 的 context。

## 8 与菜单、快捷键、Undo/Redo 的关系

### 8.1 菜单与快捷键

- 菜单是入口结构，命令是动作身份；`MenuItemDefinition.Invoke` 的迁移是后续集成任务；
- 菜单标题继续用 `TitleKey`；命令的 `DisplayName`/可选 `TitleKey` 用于命令目录/命令面板；
- `DefaultShortcut` 只有数据；`IKeybindingMap`/`IHotkeyManager` 后续设计，不在本设计里声称快捷键已可用；
- `Gesture` 菜单显示在键表落地前仍是手写文本，不能被当作已生效的快捷键。

### 8.2 Undo/Redo

- `ICommandRegistry` 不引入 `IUndoRedoCommands`、不保存历史；
- 未来文档历史条目如果引用 `CommandId`，该命令应在创建条目时能解析到注册命令；文档内部低层编辑可以是不带 `CommandId` 的本地历史条目，否则会把内部控制操作也强塞进全局命令目录；
- 历史条目还需要本次操作的状态/逆向动作；只有 CommandId 不足以撤销，注册表不保存这些状态；
- `IUndoRedoCommands` 及其 `CanUndoChanged`/`CanRedoChanged` 属于文档能力，未来另立设计；当前 ImageLyre 无文档模型，本期不引入、不注册 `lyre.edit.undo/redo`；
- 动态可用性（当前文档能否撤销）需要文档管理器/壳更新动作条件或提供状态源，不能只靠静态 `When`；这是后续文档/命令集成要解决的问题。

## 9 非目标与限制

- 不实现快捷键键表、热键适配、菜单迁移、命令面板 UI；
- 不实现 Undo/Redo 历史、文档模型、`IUndoRedoCommands`；
- 不做命令权限/授权过滤（`IAuthorizationContext` 后续）；
- 不做命令参数化发现的隐藏标记；参数化命令是否进入命令面板后续定；
- 不做任意外部 predicate 的自动通知；
- 不改变 `DESIGN-0001`/`ADR-0010` 的 Feature/Module 形态与宿主基础设施例外清单。

## 10 测试与验收（实现阶段）

- 契约：基础 Contracts 不引 Avalonia/AtomUI/System.Reactive/Cangming；
- 注册表：重复 ID、注销幂等、执行不存在/不可执行、异常包装、取消重抛、注销中执行快照、线程安全；
- `When`：全部语法、缺键/null、类型不符、语法错误、动作条件变更驱动 `AvailableCommandsChanged`；
- 动作条件：等值跳过、Remove 推 null、无回放/快照、并发读写；
- 模块：`ActionConditions`/`Commands` 的 `Module` 属性、`Require/After` 依赖、`OnStop` 退订、真实启动可解析、无非默认 IoC；
- 生命周期：Feature 注册/注销命令；注册表不替 Feature 清理句柄；订阅退订无泄漏；
- 回归：现有 14 套测试与 QA 不回退；壳/菜单/主题不改动。

## 11 待评审

1. 命令 `TitleKey` 可选字段是否接受（对 cangming `CommandDescriptor` 的 ImageLyre 增量）？
2. `When` 第一批是否支持数值/字符串字面量与比较，还是先只支持布尔键与 `! && || ()`？
3. `AvailableCommandsChanged` 的 `AvailabilityChanged` 批量载荷是否足够，还是需要逐命令 ID？
4. `Undo/Redo` 的历史条目“带 CommandId 必须可解析、内部条目可无 ID”的宽松规则是否接受？
5. 命令核心契约进基础 `ImageLyre.Contracts` 是否确认？若确认，基座从此不含 `System.Reactive` 的承诺要写进 `ImageLyre.Contracts/README.md`。
