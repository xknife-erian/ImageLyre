# DESIGN-0006：命令注册表与动作条件

| 版本 | 日期 | 状态 | 作者 | 说明 |
| :--- | :--- | :--- | :--- | :--- |
| 0.1 | 2026-12-15 | 历史 | lukan | `PLAN-0008` P1 首项 `ICommandRegistry` 的设计初稿 |
| 0.2 | 2026-12-15 | 历史 | lukan | 条件状态服务定名 `IActionConditionStateService`，模块定名 `ImageLyre.Module.ActionConditions` |
| 0.3 | 2026-12-15 | 待评审 | lukan | 处置平台/运行时/产品三视角评审：契约放基础层且不引 Rx；动作条件服务同时提供状态与 When 求值；明确分派隔离、键过滤、句柄身份、生命周期、可发现性、本地化与 Undo/Redo 自闭环规则 |

## 1 目标与范围

本设计决定：

- `ICommandRegistry`、`CommandDescriptor`、`CommandResult` 的命令模型；
- `IActionConditionStateService`（动作条件状态与 `When` 求值）；
- 命令注册表、动作条件服务的模块归属与依赖；
- 命令与菜单、快捷键、命令面板、Undo/Redo、自动化/CLI 的关系；
- 与服务形态约束 `DESIGN-0005`、`ADR-0010` 的接口边界。

不包含：快捷键键表/热键适配、壳/Feature 菜单迁移、命令面板 UI、Undo/Redo 历史表实现、运行期插件启停。

## 2 决策摘要

| 编号 | 决策 |
| :--- | :--- |
| D1 | 命令核心契约（`ICommandRegistry`、`CommandDescriptor`、`CommandResult`、`IActionConditionStateService`、`KeyCombination` 数据）放 `ImageLyre.Contracts`，UI 无关 |
| D2 | 命令是通用动作身份；任何 Feature/Module 可注册，可以没有菜单、没有快捷键；菜单/快捷键/命令面板只是消费者 |
| D3 | 基础契约不引 `System.Reactive`；对外只暴露 BCL `IObservable<T>` 与 ImageLyre 自有载荷；实现可用 Rx，但不得把 `Subject` 暴露给消费者 |
| D4 | `CommandDescriptor.DisplayName` 为回退/诊断文本；对用户可见命令（`Visibility=User`）必须提供 `TitleKey`，由 UI 消费者在渲染时本地化；`AutomationOnly` 命令可省略 |
| D5 | 第一期 `When` 只支持布尔条件表达式：条件键、`true`/`false`、`!`、`&&`、`||`、括号；数值/字符串比较与字面量后续扩展 |
| D6 | 动作条件服务同时负责状态与 `When` 求值；`ICommandRegistry` 通过模块契约依赖它；命令注册表不拥有条件状态，条件服务不拥有命令 |
| D7 | `ICommandRegistry` 不保存 Undo/Redo 历史；历史条目是自闭环记录（含状态/逆向动作/标签），`CommandId` 仅为来源元数据，命令后续注销不得使历史失效 |
| D8 | `IMenuRegistry` 按 `ADR-0010` 保持宿主基础设施 IoC 例外；命令注册表不依赖菜单 |
| D9 | 保留 `ICommandRegistry` 命名；它是模块服务实例，不是静态全局对象 |
| D10 | 提供 `GetAllCommands()` 供命令面板灰显/解释；`GetAvailableCommands()` 只返回参数为 null 且可执行的命令；参数化/自动化命令用可见性标记区分 |
| D11 | 注册句柄绑定注册时的描述符/代际；注销只移除仍匹配的条目；重复 ID 归注册方处理（插件启动失败并回滚），注册表不静默覆盖 |
| D12 | 分发只改状态时持锁，订阅回调在锁外对观察者快照逐个执行并隔离异常；不持锁求值 `When`/谓词；流同步、有序、无回放，慢订阅者不得阻塞契约承诺（见 §5.4） |
| D13 | 命令 ID 全局唯一；宿主用 `lyre.<domain>.<action>`，插件建议用 `lyre.<plugin-id去除lyre.前缀>.<action>`；动作条件键按所有者前缀约定，第一期不做写入权限校验 |
| D14 | 命令注册表不保存参数化命令的上下文参数；`RequiresParameter` 的命令不进入默认可用目录，消费者必须用具体参数查询 `CanExecute` |

## 3 契约与归属

### 3.1 基础 Contracts（UI 无关）

```text
ImageLyre.Contracts/Commands/
    ICommandRegistry.cs
    CommandDescriptor.cs
    CommandResult.cs
    CommandRegistryChange.cs
    CommandVisibility.cs
    IActionConditionStateService.cs
    ActionConditionChanged.cs

ImageLyre.Contracts/Input/
    KeyCombination.cs
    KeyCode.cs
    ModifierKeys.cs
```

- 不引 Avalonia/AtomUI、`Cangming.*`、`System.Reactive`；`IObservable<T>` 为 BCL；
- 键数据（`KeyCombination`/`KeyCode`/`ModifierKeys`）为纯数据，放基础层供 `DefaultShortcut` 使用；`KeyChord`、`IKeybindingMap`、`IHotkeyManager` 仍归 Shell；
- 基础契约的字段扩展遵守 `ImageLyre.Contracts` 的“只增不改”：`CommandDescriptor` 为 sealed record，只允许新增可选 init 成员；新增 required 成员或删改语义必须另立 ADR。

### 3.2 ActionConditionChanged

```csharp
public enum ActionConditionChangeKind { Set, Removed }
public readonly record struct ActionConditionChanged(
    string Key,
    object? Value,
    ActionConditionChangeKind Kind);
```

- `Set` 与 `Removed` 可区分；值可为 null（Set null 与 Removed 不混）；
- `Value` 仅供消费者过滤/诊断，权威值仍以 `GetActionCondition` 为准。

### 3.3 Shell 侧（后续）

- `KeyChord`、`IKeybindingMap`、`IHotkeyManager` 留在 `ImageLyre.Shell.Contracts/Keybinding`；
- 命令的 `DefaultShortcut` 只保存默认值；键表模块读取命令目录后装载默认绑定；命令注册表不执行、不校验快捷键冲突；
- 菜单仍使用 `MenuItemDefinition.TitleKey`；菜单从 `Invoke` 到 `CommandId` 的迁移是后续集成。

## 4 命令模型

### 4.1 CommandDescriptor

```csharp
public enum CommandVisibility { User, AutomationOnly }

public sealed record CommandDescriptor
{
    public required string CommandId { get; init; }
    public required string DisplayName { get; init; }    // 回退、诊断；非本地化
    public string? TitleKey { get; init; }               // User 可见命令必填
    public CommandVisibility Visibility { get; init; } = CommandVisibility.User;
    public bool RequiresParameter { get; init; }
    public string? Category { get; init; }               // 回退文本
    public string? CategoryKey { get; init; }            // 可选本地化分类键
    public string? Description { get; init; }
    public string? DescriptionKey { get; init; }
    public IReadOnlyList<string>? Keywords { get; init; } // 别名/旧菜单名搜索
    public string? IconGlyph { get; init; }
    public KeyCombination? DefaultShortcut { get; init; }
    public string? When { get; init; }
    public required Func<object?, CancellationToken, Task<CommandResult>> ExecuteAsync { get; init; }
    public Func<object?, bool>? CanExecutePredicate { get; init; }
}
```

- `CommandId` 为稳定标识；全局唯一；宿主/插件命名建议见 D13；
- `DisplayName` 必填但只作回退/诊断；面向用户的命令必须给 `TitleKey`，由 UI 消费者使用 `ILocalizationService` 在渲染时解析；没有 `TitleKey` 的 User 命令由注册表拒绝注册（`ArgumentException`），AutomationOnly 可省略；
- 同一动作的菜单项 `TitleKey` 与命令 `TitleKey` 必须复用同一个键；命令面板、菜单、描述/分类都按当前语言解析，缺键回退 `DisplayName`，不得展示裸键；
- `Visibility=AutomationOnly` 的命令不出现在菜单/命令面板/Agent 工具清单；`Keywords` 供搜索别名；
- `RequiresParameter=true` 的命令不进入默认 `GetAvailableCommands`；需要参数的消费者用 `CanExecute(id, parameter)`/`ExecuteAsync(id, parameter)`；
- `DefaultShortcut` 是默认值来源，不是执行入口；`Gesture` 迁移后必须从键表读取，禁止新菜单项手写快捷键。

### 4.2 CommandResult

沿用 cangming：`IsSuccess`、`ReturnValue`、`ErrorMessage`，提供 `Success`/`Failed` 工厂。

- 执行体异常包装为 `Failed`；取消分类：只有调用方 `cancellationToken.IsCancellationRequested` 时原样重抛 `OperationCanceledException`，命令内部超时/取消按 `Failed` 处理（错误信息说明取消）；
- `ErrorMessage` 是执行时刻的可读消息（当前语言），不要求失败后随语言切换重算；诊断日志保留错误类型/堆栈，不把异常对象放进结果；
- 失败反馈出口由 UI/通知层负责（现状先写日志/状态栏，P2 通知服务落地后接通知中心），命令注册表不弹 UI。

### 4.3 命令目录不是历史

- `CommandDescriptor` 是动作定义，不保存一次执行的状态；注册表不保存 undo 栈、参数或命令实例；
- 文档/编辑器的历史条目必须自闭环：包含本次操作的状态/逆向动作和显示标签（标签键或已解析文本快照）；`CommandId` 只是来源元数据，命令注销/插件卸载不得让已有历史失效或静默清空；
- “可撤销”是文档/编辑器的行为规则：改变结果的动作必须通过文档/编辑器提供撤销；视图缩放、选择、显隐等视图类动作不进入历史；注册表不强制判定，但命令实现/文档能力在集成时按此规则验收；
- 当前 ImageLyre 无文档模型，本期不引入 `IUndoRedoCommands`、不注册 `lyre.edit.undo/redo`；未来撤销菜单标题来自历史条目（可随语言刷新），不来自命令 `DisplayName`。

## 5 注册表语义

### 5.1 注册、注销与句柄

- `RegisterCommand`：描述符非空、ID 非空、可见性/TitleKey 规则成立；ID 已存在抛 `InvalidOperationException`，不覆盖；
- 句柄保存注册时的描述符引用/注册代际；`Dispose` 仅在当前条目仍是该注册时移除；旧句柄迟到释放不得删掉重新注册的同 ID 命令；重复注销幂等；
- 注册/注销在锁内改字典，在锁外通知；注销正在执行的命令不取消已开始的执行（执行持有注册时快照）；
- 注册失败（重复 ID/非法 TitleKey/非法 When）上抛给调用方；插件应在 `OnStartAsync` 捕获并回滚本次已注册的全部句柄，插件启动失败、不留下僵尸命令；注册表写一条诊断（如果实现有日志出口）；
- 命令执行体可能访问已停止插件的资源是插件生命周期问题：注册命令的插件在 `OnStopAsync` 自己取消/等待本插件在飞命令（可用自己的 CTS 与调用方 token linked），再释放服务；注册表不自动取消在飞执行；
- `OnStopAsync` 不代表 `OnDispose` 自动执行（按 `DESIGN-0005`）；命令句柄释放必须放 `OnStopAsync`。

### 5.2 查询与可用性

- `GetCommand(id)` 返回注册时不可变描述符；
- `GetAvailableCommands()` 返回 `Visibility` 不限、`RequiresParameter=false` 且 `CanExecute(id, null)` 为 true 的命令，按 `CommandId` 排序；
- `GetAllCommands()` 返回全部注册描述符，供命令面板灰显、解释不可用状态；
- `CanExecute(id, parameter)`：不存在返回 false；`When` 为 false/无效、`CanExecutePredicate` 返回 false 或抛异常都返回 false；谓词/When 求值不得持锁；
- `CanExecutePredicate` 必须廉价、纯、无副作用、可重入；任意外部状态的变化不自动通知，需要动态可用性的命令用 `When` 条件（写入方更新动作条件）；命令面板 UI 若按真实参数判定启用，必须调用 `CanExecute(id, parameter)`，不能只看目录；
- `GetAvailableCommands` 不承诺反映任意 predicate 状态；UI 在命令目录/动作条件变化时刷新。

### 5.3 变更流

```csharp
public enum CommandChangeKind { Registered, Unregistered, AvailabilityChanged }
public readonly record struct CommandRegistryChange(CommandChangeKind Kind, string? CommandId);
IObservable<CommandRegistryChange> AvailableCommandsChanged { get; }
```

- 注册/注销：`Registered`/`Unregistered`，带 `CommandId`；
- 可用集合变化：`AvailabilityChanged`，`CommandId=null` 表示批量重算；消费者重查 `GetAllCommands`/`CanExecute`，不按单条命令推断；
- 命令模块在注册时用 `IActionConditionStateService.TryCompileCondition` 编译 `When`，缓存引用的键集；仅当动作条件的变更 key 命中某命令的键集时重算该命令；
- 只有可用集合（按 `GetAvailableCommands` 的有效结果）真实变化才发 `AvailabilityChanged`；无变化不发；
- 一次动作条件写入引发的多次注册/注销/条件变化在命令模块内合并；分发期间收到的新变化排队，不递归重入；
- 流 hot、无回放；`AvailableCommandsChanged` 是通知，快照查询是权威。

### 5.4 线程、分发与重入

- 内部状态锁只覆盖字典/队列/代际读取与写入；**不在锁内**调用 `When`、谓词、`Equals`（用户值比较）或订阅者；
- 分发用实现层的共享 multicast helper：取观察者快照，锁外按顺序逐个调用，单个订阅者异常捕获并记录，不影响其他订阅者或流本身，不调用 `OnError`；
- 允许分发期间订阅/退订：分发中新增的订阅者从下一次变更接收；分发中退订的订阅者可能仍收到当前这次快照的一条（写明）且之后不再收到；
- 流同步执行在调用线程上，慢订阅者会延后调用方；契约要求订阅回调快速返回，UI 消费者自行调度（`ObserveOn`/Dispatcher）；不在基础契约中承诺 UI 线程或后台线程；
- 不把 `Subject` 作为公共返回；实现可用 Rx，但必须接入共享 helper 或等价隔离逻辑；命令句柄、条件流订阅由所属模块在 `OnStopAsync` 释放。

## 6 动作条件服务与 When

### 6.0 设计目标

`IActionConditionStateService` 是应用级、运行时的动作条件表，供命令、菜单、工具栏、快捷键、界面显隐共用；它不是设置、习惯、历史或事件总线。

1. 统一条件源；写者（壳、文档、Feature）与消费者（命令/键表/菜单/UI）解耦；
2. 快照 `GetActionCondition` + hot 变更流；等值不推、Remove 推 Removed；
3. 表达式求值与状态同源，避免命令/键表/菜单各写一套 `When` 解析器；
4. 无 UI 依赖、线程安全、不抛业务异常；应用级“当前激活”作用域，多窗口独立 scope 不在本期；
5. 不持久化、不保存文档/历史、不承担权限判断；大对象/敏感信息/高频遥测不放这里。

### 6.1 接口

```csharp
public interface IActionConditionStateService
{
    void SetActionCondition(string key, object? value);
    object? GetActionCondition(string key);
    void RemoveActionCondition(string key);
    IObservable<ActionConditionChanged> ActionConditionChanged { get; }

    bool TryCompileCondition(string expression, out IReadOnlySet<string> referencedKeys, out string? error);
    bool EvaluateCondition(string expression);
}
```

- key 为 dot 分层字符串、不能为空；`SetActionCondition` 等值（布尔值按 bool 比较）不推送；`RemoveActionCondition` 推 `Removed`；
- 值模型先以 bool 为主（`When` 只解释 bool；非 bool/缺键按 false，并可由消费者记一次诊断）；字符串/数值等值模型后续另定；
- `TryCompileCondition` 在注册时校验语法并返回引用键集；`EvaluateCondition` 用于无需依赖键集的消费者；错误返回 false + error 文本，不抛；
- 流 hot、无回放；快照 `GetActionCondition` 为权威；同步分发语义同 §5.4（共享 helper、异常隔离、无锁回调）；
- 键命名空间：宿主保留 `lyre.*`；条件键建议 `editor.*`、`document.*`、`selection.*`、`user.*`、`shell.*`，插件建议 `plugin.<plugin-id>.*`；第一期不做写入 ACL/所有者校验，冲突为 last-writer-wins，并在文档/日志中说明；后续需要 ACL 时另立设计。

### 6.2 When 表达式（第一期）

```text
expr := or
or   := and ("||" and)*
and  := unary ("&&" unary)*
unary:= "!" unary | primary
primary := "(" expr ")" | true | false | key
```

- 条件值只按 bool 解释：true 为真，false/null/缺键/非 bool 为假；
- 不支持字符串/数字字面量与 `==`/`!=`（第二期在值类型模型确定后扩展；届时需更新本设计）；
- 语法错误在 `RegisterCommand`（或 `TryCompileCondition`）时返回 error，命令注册失败、命令不进入目录；运行期缺键/非 bool 按 false，命令模块按命令 ID 对同一 key 只记一次诊断；
- 表达式不含属性访问、算术、函数调用、正则；不把表达式语言无限扩张；
- `When` 仅是条件表达式，不执行命令、不修改状态。

## 7 模块实现

### 7.1 ImageLyre.Module.ActionConditions

- 插件 Id：`lyre.module.actionconditions`；`BasePicoModule<IActionConditionStateService>`；
- 自有 `ActionConditionsModuleContext`（`BaseModuleContext`），无模块依赖；
- 服务实现状态字典、条件流、When 编译/求值；可内部使用 Rx，但对外只给 BCL `IObservable`，使用共享分发 helper；
- 不依赖 Avalonia/IoC；`Module` 返回单实例；`OnStopAsync` 释放订阅/资源。

### 7.2 ImageLyre.Module.Commands

- 插件 Id：`lyre.module.commands`；`BasePicoModule<ICommandRegistry>`；
- `DeclareDependencies`：`Require<IActionConditionStateService>()` + `After<IActionConditionStateService>()`；
- context 以 `Lazy<IActionConditionStateService>` 暴露；构造/注入不求值；
- `OnStartAsync` 订阅 `ActionConditionChanged`，`OnStopAsync` 退订；实现命令字典、注册代际、When 键索引、可用性 diff/合并，可参考 cangming InMemory 但不得照抄裸 `Subject` 与锁内谓词；
- 不依赖菜单/壳/Avalonia/IoC；命令模块可在无 UI 宿主运行。

### 7.3 壳与 Feature

- 壳/Feature `Require<ICommandRegistry>()` + `Use` 消费；需要直接读条件或求值的消费者再 `Require<IActionConditionStateService>()`；
- `IMenuRegistry` 按 `ADR-0010` 保持宿主基础设施 IoC 例外；菜单命令化是后续集成；
- 命令注册/注销由提供命令的插件在 `OnStartAsync`/`OnStopAsync` 管理，失败回滚；注册表不持有 Feature context；
- 注册命令的插件对在飞命令负责取消/等待；命令模块停止时退订条件流，不替插件取消命令。

## 8 集成边界（本设计不改代码，但规则先定）

### 8.1 菜单/工具栏/快捷键/命令面板

- 统一动作身份为 `CommandId`；菜单、右键、工具栏、快捷键、命令面板执行同一命令；
- 菜单项同时有 `Invoke` 与 `CommandId` 时，迁移期以 `CommandId` 为权威；`Invoke` 仅作过渡并记录诊断；迁移完成后菜单不再直接调用业务方法；
- 菜单/工具栏可用性必须由 `ICommandRegistry.CanExecute`（含 `When` 与谓词）决定并订阅 `AvailableCommandsChanged`/条件刷新；菜单写死 `IsEnabled` 不能覆盖命令可用性；
- `Gesture` 只从 `IKeybindingMap` 获取；`DefaultShortcut` 为唯一默认来源；键表上线后禁止手写 `Gesture` 文本；
- 同一命令可出现在多个菜单项/工具栏/快捷键/命令面板；`IMenuRegistry` 当前对 `CommandId` 做全局唯一校验，集成阶段必须改为按 `(MenuId, ItemId)` 唯一（或明确限制单菜单入口）；本设计推荐允许同一命令多入口，需同步契约注释、`MenuRegistry` 实现与测试；
- 主题三选一的选中态不属于命令目录字段；由条件键/菜单状态或独立菜单状态表达，集成任务另定；
- 工具栏/快捷键/命令面板调用方统一重查 `CanExecute`，处理“点击到执行之间失效”的竞态；重复触发是否单飞由命令实现决定（长任务用 P2 忙/后台任务）。

### 8.2 Undo/Redo

- 注册表不持有历史；未来 `IUndoRedoCommands`/历史条目是文档能力；历史条目自闭环，`CommandId` 只作来源元数据；
- 带 `CommandId` 的条目在创建时可解析到注册命令即可，命令后续注销或插件卸载不改变历史继续撤销；无 `CommandId` 的文档内部条目允许存在，不作为全局命令暴露；
- 可撤销规则：改变结果的动作必须由文档/编辑器提供撤销；视图类动作不入历史；注册表不强制；
- 动态撤销菜单标题/可用性来自历史与文档（`UndoActionName` 等），不来自命令 `DisplayName`；后续文档设计另立契约。

## 9 非目标与限制

- 不实现快捷键键表/热键适配、壳/Feature 菜单迁移、命令面板 UI；
- 不实现 Undo/Redo 历史、文档模型、`IUndoRedoCommands`；
- 不做命令权限/授权过滤；不做运行期插件启停；不做跨进程/分布式命令；
- 不做 `When` 字符串/数值比较、属性访问、函数；不做参数化命令的发现参数；
- 不把 `IActionConditionStateService` 做成设置/习惯/事件总线；不做多窗口独立 scope；
- 不修改 `ADR-0010`/`DESIGN-0005` 的宿主 IoC 例外清单。

## 10 测试与验收（后续实现）

- 契约：基础 Contracts 不引 Avalonia/AtomUI/System.Reactive/Cangming；
- 注册表：重复 ID、非法 TitleKey、非法 When、句柄代际、旧句柄不误删、注销幂等、执行不存在/不可执行、异常包装、取消分类、注销中执行快照、All/Available 查询、可见性/参数过滤；
- When：全部布尔语法、缺键/非 bool、语法错误、注册期编译失败、键过滤只重算受影响命令、diff/合并、分发中重入；
- 条件服务：等值跳过、Set null 与 Removed 区分、快照、流无回放、observer 异常隔离、订阅/退订时序、无锁回调/谓词/Equals、并发 set/subscribe；
- 模块：ActionConditions/Commands `Module` 属性、Require/After、OnStop 退订、真实启动解析、无非默认 IoC；
- 插件生命周期：OnStart 失败回滚、OnStop 取消/等待在飞命令、命令句柄释放；
- 回归：现有测试与 QA 不回退；壳/菜单/主题不改动。

## 11 最小用户场景（集成验收）

1. F1（关于）连按两次：单实例窗口激活，不重复打开；
2. Ctrl+,（首选项）连续触发：单实例/正确失败反馈；
3. 首选项窗口打开时切换语言：菜单与命令显示不混用旧语言；
4. 插件停止/卸载后：命令从菜单/面板消失，已存在的文档历史仍可撤销或按文档策略处理；
5. 快捷键冲突后：命令仍在命令面板可达并可触发；
6. 主题三选一：当前主题有选中态，快捷入口结果一致；
7. 命令执行失败/取消/长任务：用户看到可理解的失败/进度/取消，不重复启动。

## 12 扩展规则

- `CommandDescriptor`/`CommandResult`/`ActionConditionChanged` 的扩展只允许新增可选 init 成员；新增 required 字段、删除/改变语义须新 ADR；
- 条件值类型若扩展到字符串/数值，必须同时定义比较/类型提升/诊断规则并更新 `When` 设计；
- 若命令/动作条件需要 scoped context、权限过滤或运行期停用清理，另立设计，不在本契约里悄悄扩展字段。
