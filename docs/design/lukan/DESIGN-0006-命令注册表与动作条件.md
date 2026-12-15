# DESIGN-0006：命令注册表与动作条件

| 版本 | 日期 | 状态 | 作者 | 说明 |
| :--- | :--- | :--- | :--- | :--- |
| 0.1 | 2026-12-15 | 历史 | lukan | `PLAN-0008` P1 首项 `ICommandRegistry` 设计初稿 |
| 0.2 | 2026-12-15 | 历史 | lukan | 条件状态服务定名 `IActionConditionStateService`，模块定名 `ImageLyre.Module.ActionConditions` |
| 0.3 | 2026-12-15 | 历史 | lukan | 处置平台/运行时/产品三视角评审：基础层契约、When 布尔求值、分派隔离、键过滤、句柄代际、可见性/本地化、Undo 自闭环 |
| 0.4 | 2026-12-15 | 待评审 | lukan | 第二轮处置：编译句柄与原子求值、单 drainer 串行分派、提供方停止语义、事件语法、取消结果、可见性过滤、参数化命令规则、诊断码、目录拆分与计划同步 |

## 1 目标与范围

本设计决定：

- `ICommandRegistry`、`CommandDescriptor`、`CommandResult` 的命令模型；
- `IActionConditionStateService` 与编译后的 `IActionConditionExpression`；
- 命令注册表、动作条件服务的模块归属与依赖；
- 命令与菜单、快捷键、命令面板、Undo/Redo、自动化/CLI 的关系。

不包含：快捷键键表/热键适配、壳/Feature 菜单迁移、命令面板 UI、Undo/Redo 历史表实现、运行期插件启停。

## 2 决策摘要

| 编号 | 决策 |
| :--- | :--- |
| D1 | 命令核心契约与动作条件契约都放 `ImageLyre.Contracts`，分开 `Commands/`、`ActionConditions/`、`Input/`，UI 无关 |
| D2 | 命令是通用动作身份；任何 Feature/Module 可注册，可以没有菜单、没有快捷键；菜单/快捷键/命令面板/自动化只是消费者 |
| D3 | 基础契约不引 `System.Reactive`；对外只暴露 BCL `IObservable<T>` 与 ImageLyre 自有载荷；实现可用 Rx，但不得把 `Subject` 暴露给消费者 |
| D4 | `CommandDescriptor.DisplayName` 为回退/诊断文本；`Surfaces` 含 `User` 时必须提供 `TitleKey`，由 UI 消费者用 `ILocalizationService` 渲染时解析；`Automation` 命令可省略 |
| D5 | 第一期 `When` 只支持布尔条件表达式：条件键、`true`/`false`、`!`、`&&`、`||`、括号；数值/字符串比较与字面量后续扩展 |
| D6 | 动作条件服务同时负责状态与编译/求值；命令模块缓存编译句柄，按引用键集过滤条件变化；命令注册表不拥有条件状态 |
| D7 | `ICommandRegistry` 不保存 Undo/Redo 历史；历史条目自闭环（状态/逆向动作/标签），`CommandId` 仅为来源元数据，命令后续注销不使历史失效 |
| D8 | `IMenuRegistry` 按 `ADR-0010` 保持宿主基础设施 IoC 例外；命令注册表不依赖菜单 |
| D9 | 保留 `ICommandRegistry` 命名；它是模块服务实例，不是静态全局对象 |
| D10 | 用 `CommandSurface` 标记（Flags：`User`/`Automation`）区分消费面；`GetAllCommands(surface)` / `GetAvailableCommands(surface)` 带 surface 过滤；`RequiresParameter` 命令不进入可用目录，命令面板默认不列 |
| D11 | 注册句柄绑定注册时的描述符/代际；注销只移除仍匹配条目；重复 ID/非法描述符由注册方启动失败并回滚 |
| D12 | 条件服务与命令服务各有一个**串行 drainer**：锁内改状态并入队，单一 drainer 在锁外按序分发、异常隔离、回调不并发；`When` 编译句柄在一次状态快照上求值 |
| D13 | 命令 ID 宿主用 `lyre.<domain>.<action>`，插件建议 `lyre.<plugin-id去lyre前缀>.<action>`；条件键宿主保留 `lyre.*`，插件建议 `plugin.<plugin-id>.*`；第一期不做写入 ACL |
| D14 | 命令注册表不保存参数化命令参数；`RequiresParameter` 命令不进入默认可用目录，消费者必须用具体参数查询 `CanExecute` |
| D15 | 事件语法固定：注册/注销各发一次 `Registered`/`Unregistered`；可用集合真实变化时发 `AvailabilityChanged`；注册/注销引起的变化固定先发前者、再发后者；条件变化只发 `AvailabilityChanged` |
| D16 | 提供方停止语义固定：`After` 只约束启动；服务停止后写入忽略、快照仍可读、流不 `OnError`、不再推送，订阅释放幂等；提供商先停于消费者时消费者仍可安全退订 |
| D17 | 关键诊断走 `Cangming.Logs` 模块日志与固定诊断码，不用“如果实现有日志出口”的条件句；运行期缺键/非 bool 按命令+键去重 |
| D18 | `IActionConditionStateService`/`IActionConditionExpression` 放 `ImageLyre.Contracts/ActionConditions`；命令与动作条件各自为独立 Module |

## 3 契约与归属

### 3.1 基础 Contracts（UI 无关）

```text
ImageLyre.Contracts/Commands/
    ICommandRegistry.cs
    CommandDescriptor.cs
    CommandResult.cs
    CommandRegistryChange.cs
    CommandSurface.cs

ImageLyre.Contracts/ActionConditions/
    IActionConditionStateService.cs
    IActionConditionExpression.cs
    ActionConditionChanged.cs

ImageLyre.Contracts/Input/
    KeyCombination.cs
    KeyCode.cs
    ModifierKeys.cs
```

- 不引 Avalonia/AtomUI、`Cangming.*`、`System.Reactive`；`IObservable<T>` 为 BCL；
- 键数据是纯数据，供 `DefaultShortcut` 使用；`KeyChord`、`IKeybindingMap`、`IHotkeyManager` 后续仍在 `ImageLyre.Shell.Contracts/Keybinding`；
- 条件契约独立 `ActionConditions` 命名空间，不塞在 `Commands` 下；命令模块与后续键表/菜单消费者都引用它；
- 字段扩展遵守 `ImageLyre.Contracts` 的“只增不改”：新增可选 init 成员；新增 required/改语义另立 ADR。

### 3.2 ActionConditionChanged

```csharp
public enum ActionConditionChangeKind { Set, Removed }
public readonly record struct ActionConditionChanged(
    string Key,
    object? Value,
    ActionConditionChangeKind Kind);
```

`Set` 与 `Removed` 明确区分；`Value` 用于过滤/诊断，权威值以 `GetActionCondition` 为准。

## 4 命令模型

### 4.1 CommandDescriptor

```csharp
[Flags]
public enum CommandSurface
{
    None = 0,
    User = 1,
    Automation = 2,
    All = User | Automation,
}

public sealed record CommandDescriptor
{
    public required string CommandId { get; init; }
    public required string DisplayName { get; init; }      // 回退/诊断，非本地化
    public string? TitleKey { get; init; }                 // Surfaces 含 User 时必填
    public CommandSurface Surfaces { get; init; } = CommandSurface.All;
    public bool RequiresParameter { get; init; }
    public string? Category { get; init; }                 // 回退文本
    public string? CategoryKey { get; init; }
    public string? Description { get; init; }
    public string? DescriptionKey { get; init; }
    public IReadOnlyList<string>? Keywords { get; init; }
    public string? IconGlyph { get; init; }
    public KeyCombination? DefaultShortcut { get; init; }
    public string? When { get; init; }
    public required Func<object?, CancellationToken, Task<CommandResult>> ExecuteAsync { get; init; }
    public Func<object?, bool>? CanExecutePredicate { get; init; }
}
```

- `CommandId` 全局唯一；宿主/插件命名见 D13；
- `Surfaces` 表示可被哪些消费面看到：`User` 是菜单/工具栏/命令面板/本地 UI；`Automation` 是 CLI/Agent/自动化/脚本；`All` 默认两者；
- `Surfaces` 含 `User` 的命令必须有 `TitleKey`，由 UI 消费者渲染时解析；缺 `TitleKey` 注册失败；无 `TitleKey` 的命令只能 `Automation`；
- `DisplayName` 必填、只作回退/诊断；菜单/命令面板/描述按 `TitleKey`/`DescriptionKey` 解析，缺键回退 `DisplayName`，不展示裸键；
- 同一动作的菜单 `TitleKey` 与命令 `TitleKey` 复用同一键；
- `RequiresParameter` 的命令不进 `GetAvailableCommands`；命令面板默认不列（留给上下文菜单/CLI/未来参数面板）；
- `Keywords` 供命令搜索/旧菜单名搜索；`CategoryKey`/`DescriptionKey` 供本地化；`DefaultShortcut` 只是数据，不是执行入口；
- 命令注册失败（重复 ID、非法 TitleKey、非法 When）抛异常，由插件 `OnStartAsync` 回滚。

### 4.2 CommandResult

```csharp
public sealed record CommandResult
{
    public bool IsSuccess { get; init; }
    public bool IsCanceled { get; init; }
    public object? ReturnValue { get; init; }
    public string? ErrorMessage { get; init; }
    public static CommandResult Success(object? returnValue = null) => ...;
    public static CommandResult Failed(string errorMessage) => ...;
    public static CommandResult Canceled(string? message = null) => ...;
}
```

- 调用方 `cancellationToken` 已取消 → 重抛 `OperationCanceledException`；
- 执行体内部取消/超时 → `Canceled`（`IsSuccess=false, IsCanceled=true`），调用方适合静默或轻提示，不按错误弹窗；失败走 `Failed`，UI 负责错误反馈；
- 执行体异常包装 `Failed`，异常详情/堆栈只进日志，不把异常对象放进结果；失败消息是执行时刻的当前语言文本，不要求失败后随语言切换重算；
- 失败反馈出口由 UI/通知层负责（现状日志/状态栏，P2 通知服务落地后接通知中心），命令注册表不弹 UI。

### 4.3 命令目录不是历史

- 注册表不保存 undo 栈、参数、快照或命令实例；
- 历史条目自闭环：包含本次操作状态/逆向动作/显示标签；`CommandId` 只作来源元数据；命令注销/插件卸载不使历史失效或静默清空；
- 可撤销规则：改变结果的动作必须由文档/编辑器提供撤销；视图缩放/选择/显隐类动作不入历史；注册表不强制，但集成时按此验收；
- 当前无文档模型，本期不引入 `IUndoRedoCommands`、不注册 `lyre.edit.undo/redo`；未来撤销菜单标题与可用性来自历史与文档能力，不来自命令 `DisplayName`。

## 5 注册表语义

### 5.1 注册、注销与句柄

- `RegisterCommand`：描述符非空、ID 非空、TitleKey/Surfaces/When 规则成立；ID 已存在抛 `InvalidOperationException`，不覆盖；
- 句柄保存注册时的描述符引用/代际；`Dispose` 只在当前条目仍是该注册时移除；旧句柄迟到释放不得删新注册；重复注销幂等；
- 注册/注销在锁内改字典并入队，分派由 drainer 在锁外执行；
- 注销正在执行的命令不取消已开始的执行；执行体在开始时持有快照；插件在 `OnStopAsync` 自己取消/等待本插件在飞命令后再释放服务；
- `OnStartAsync` 失败必须回滚本次已注册句柄，插件启动失败、不留僵尸命令；注册失败写固定诊断码日志（见 §5.5）；
- `OnStopAsync` 不自动触发 `OnDispose`（DESIGN-0005）；命令句柄释放必须在 `OnStopAsync`。

### 5.2 查询与可用性

- `GetCommand(id)`：返回注册时不可变描述符；
- `GetAllCommands(CommandSurface surface = CommandSurface.User)`：返回 `Surfaces` 与 `surface` 有交集的全部描述符（含不可用、含参数化命令）；`surface=All` 返回全部；
- `GetAvailableCommands(CommandSurface surface = CommandSurface.User)`：返回 `Surfaces` 匹配、`RequiresParameter=false` 且 `CanExecute(id, null)=true` 的命令，按 `CommandId` 排序；
- 命令面板使用 `GetAllCommands(User)` 后**必须过滤 `RequiresParameter=false`**；有参命令不出现在无参面板；Agent/CLI 使用 `surface=Automation` 可看到 `Automation` 命令；菜单/工具栏只看 `User`；
- `CanExecute(id, parameter)`：不存在 false；When 不可用/谓词 false/谓词异常 false；谓词/When 不持锁求值；
- `CanExecutePredicate` 必须廉价、纯、无副作用、可重入；任意外部状态不自动通知，动态可用性由动作条件驱动；命令面板若按真实参数判定，必须调用 `CanExecute(id, parameter)`；
- 查询不保证 predicate 外部状态实时；消费者在注册/条件变化/自身业务状态变化时刷新。

### 5.3 事件语法

```csharp
public enum CommandChangeKind { Registered, Unregistered, AvailabilityChanged }
public readonly record struct CommandRegistryChange(CommandChangeKind Kind, string? CommandId);
IObservable<CommandRegistryChange> AvailableCommandsChanged { get; }
```

- 成功注册：先发一次 `Registered(CommandId)`；若**全 surface 可用集合**（`CommandSurface.All` 的 `GetAvailableCommands` 有效结果）真实变化，再发一次 `AvailabilityChanged(null)`；
- 成功注销：先发一次 `Unregistered(CommandId)`；若可用集合真实变化，再发一次 `AvailabilityChanged(null)`；
- 动作条件变化：不发 Registered/Unregistered；只在与变化键相关的命令重算后、有效可用集合真实变化时发 `AvailabilityChanged(null)`；连续条件变化在命令模块队列中可合并为一次；
- `AvailabilityChanged` 的 `CommandId` 为 null（批量）；消费者重查 `GetAllCommands`/`GetAvailableCommands`/`CanExecute`；消费者若需要全部命令（含不可用/自动化）必须同时订阅 `Registered/Unregistered`；
- 命令模块内部按 `When` 引用键集过滤重算；无用键变化不重算；可用集合无变化不发；
- 分发期间嵌套变化入队，不递归；跨流嵌套（条件分发到命令分发）按各服务 drainer 串行。

### 5.4 串行分派与并发

- 条件服务与命令服务各有一个**单一 drainer**（实现层共享 helper）：锁内只改状态并入队；一个 drainer 在锁外按入队顺序逐个调用观察者；
- 观察者回调永不并发；单个观察者异常捕获并记日志，不影响其他观察者，不让流 `OnError`；观察者快照在分发开始取得；分发中新增订阅下一次生效，分发中退订可能仍收到当前快照的一条，之后不再收到；
- 写操作返回不等待观察者（通知异步排队）；快照读取是同步权威；消费者不得把“写入后立刻收到事件”作为契约；
- drainer 的线程由实现固定/记录；UI 消费者自行调度到 UI 线程；基础契约不承诺 UI 线程；
- **不同写者**的变更按入队顺序串行；`When` 编译句柄在一次状态快照上求值（`TryCompileCondition` 返回 `IActionConditionExpression`，`Evaluate` 锁内取全部引用键快照并在锁外计算），不会出现半更新组合；
- 不持锁调用 `When`、谓词、`Equals` 或观察者；`SetActionCondition` 的值比较对简单值在锁内/外安全实现，不调用用户代码；
- 命令模块自身使用独立 drainer，保证 `Registered/Unregistered/AvailabilityChanged` 顺序；不得用裸 `Subject` 作为对消费者的流实现。

### 5.5 诊断

- 模块日志使用 `Cangming.Logs.LogHub`；固定码：
  - `LYRE-CMD-001` 重复 CommandId；
  - `LYRE-CMD-002` 非法 TitleKey/Surfaces；
  - `LYRE-CMD-003` When 编译失败；
  - `LYRE-CMD-004` 运行期缺失/非 bool 条件（同一 CommandId+Key 只记一次）；
  - `LYRE-COND-001` 条件表达式语法错误（若由条件服务编译暴露）；
- 注册失败由插件 OnStart 捕获并触发回滚，日志带 CommandId/表达式；运行期类型/缺键不抛，只让命令不可用并记一次；
- 条件表达式求值错误在注册期（`TryCompileCondition`）暴露，不在每次查询重复记；`EvaluateCondition` 便捷入口的同理错误由调用方处理；
- 不新增治理 sink；后续若需要结构化治理，另立设计。

## 6 动作条件服务与 When

### 6.0 设计目标

`IActionConditionStateService` 是应用级、运行时的动作条件表，供命令、菜单、工具栏、快捷键、界面显隐共用；不是设置、习惯、历史或事件总线。

1. 统一条件源；写者与消费者解耦；
2. 快照 + hot 变更流；等值不推、Remove 推 Removed；
3. 状态与表达式求值同源，避免各消费者各写一套；
4. 无 UI 依赖、线程安全、不抛业务异常；应用级“当前激活”作用域；多窗口独立 scope 不在本期；
5. 不持久化、不保存文档/历史、不承担权限判断；大对象/敏感信息/高频遥测不放这里。

### 6.1 接口

```csharp
public interface IActionConditionExpression
{
    IReadOnlySet<string> ReferencedKeys { get; }
    bool Evaluate(); // 在一次状态快照上求值
}

public interface IActionConditionStateService
{
    void SetActionCondition(string key, object? value);
    object? GetActionCondition(string key);
    void RemoveActionCondition(string key);
    IObservable<ActionConditionChanged> ActionConditionChanged { get; }

    bool TryCompileCondition(string expression, out IActionConditionExpression? compiled, out string? error);
    bool EvaluateCondition(string expression); // 便捷入口；不承诺缓存
}
```

- key 为 dot 分层、非空；`SetActionCondition` 等值跳过；`RemoveActionCondition` 推 `Removed`；
- `TryCompileCondition` 返回不可变编译句柄；语法错误返回 null + error；`compiled.ReferencedKeys` 供键索引；`Evaluate()` 在一次快照上求值；
- `EvaluateCondition` 用于一次性消费者；命令模块使用编译句柄并缓存；
- 值模型：`When` 只解释 bool；非 bool/缺键按 false，运行期诊断去重由命令模块/消费者负责；字符串/数值模型后续另定；
- 流 hot、无回放；同步/异步与 drainer 语义见 §5.4；快照权威；
- 键命名：宿主 `lyre.*`、条件建议 `editor.*`/`document.*`/`selection.*`/`user.*`/`shell.*`；插件建议 `plugin.<plugin-id>.*`；第一期不做写入 ACL，冲突 last-writer-wins，文档/日志说明；后续需要 ACL 另立设计。

### 6.2 When 表达式（第一期）

```text
expr := or
or   := and ("||" and)*
and  := unary ("&&" unary)*
unary:= "!" unary | primary
primary := "(" expr ")" | true | false | key
```

- 条件键只按 bool 解释：true 为真，false/null/缺键/非 bool 为假；
- 不支持字符串/数字字面量与 `==`/`!=`；后续在值类型模型确定后扩展，届时更新本设计；
- 语法错误在注册/编译时返回 error，命令注册失败；运行期缺键/非 bool 只让表达式为 false 并按 §5.5 记一次；
- 不支持属性访问、算术、函数、正则；不无限扩张；
- `When` 不执行命令、不改状态。

### 6.3 提供方停止语义

- `After` 只约束启动顺序，停止顺序不保证；服务可能在消费者之前停止。
- 停止后：`SetActionCondition`/`RemoveActionCondition` 忽略（不再更新/推送）；`GetActionCondition` 仍返回最后一次快照；编译句柄 `Evaluate` 在最后快照上安全返回；流不 `OnError`、不再推送；
- 已订阅的 `IDisposable` 在停止后仍可安全幂等释放；消费者不得假设停止后还能收到通知；
- 条件模块停止时停止 drainer；命令模块的 `OnStopAsync` 在提供方先停时仍可安全退订；宿主关停/管理器重启测试覆盖；
- 当前不做运行期单插件启停；此语义服务宿主关闭/管理器重启路径。

## 7 模块实现

### 7.1 ImageLyre.Module.ActionConditions

- 插件 Id：`lyre.module.actionconditions`；`BasePicoModule<IActionConditionStateService>`；
- 自有 `ActionConditionsModuleContext`（`BaseModuleContext`），无模块依赖；
- 实现状态字典、drainer、条件流、When 编译/求值（`IActionConditionExpression` 实现）；可内部使用 Rx，但对外只给 BCL `IObservable`，不得暴露 Subject；
- 不依赖 Avalonia/IoC；`Module` 返回单实例；`OnStopAsync` 停止 drainer/释放资源，按 §6.3；
- `TryCompileCondition` 语法错误返回 error；`EvaluateCondition` 与编译句柄共享同一求值器。

### 7.2 ImageLyre.Module.Commands

- 插件 Id：`lyre.module.commands`；`BasePicoModule<ICommandRegistry>`；
- `DeclareDependencies`：`Require<IActionConditionStateService>()` + `After<IActionConditionStateService>()`；
- context 以 `Lazy<IActionConditionStateService>` 暴露；构造/注入不求值；
- `OnStartAsync` 订阅 `ActionConditionChanged`，`OnStopAsync` 退订；实现命令字典、注册代际、编译 When/键索引、可用性 diff、命令 drainer；
- 不能照抄 cangming 的裸 `Subject` 与锁内谓词；可按 cangming 语义但用共享 drainer/helper；
- 不依赖菜单/壳/Avalonia/IoC；可在无 UI 宿主运行。

### 7.3 壳与 Feature

- 壳/Feature `Require<ICommandRegistry>()` + `Use` 消费；需要直接读条件/求值的消费者再 `Require<IActionConditionStateService>()`；
- `IMenuRegistry` 按 `ADR-0010` 保持宿主 IoC 例外；菜单命令化是后续 T02b；
- 命令注册/注销由提供插件在 `OnStartAsync`/`OnStopAsync` 管理，失败回滚；注册表不持有 Feature context；
- 注册命令的插件在 `OnStopAsync` 取消/等待本插件在飞命令后再释放服务；命令模块停止时退订条件流，不替插件取消命令。

## 8 集成边界（本设计不改代码，但规则先定）

### 8.1 菜单/工具栏/快捷键/命令面板

- 统一动作身份 `CommandId`；菜单、右键、工具栏、快捷键、命令面板、CLI/Agent 执行同一命令；
- 菜单项同时有 `Invoke` 与 `CommandId` 时，迁移期以 `CommandId` 为权威；`Invoke` 仅过渡并记诊断；迁移完成后菜单不再直接调业务方法；
- 菜单/工具栏可用性由 `ICommandRegistry.CanExecute` 决定，并订阅注册/注销/可用性变化；菜单写死 `IsEnabled` 不能覆盖命令可用性；
- `Gesture` 只从 `IKeybindingMap` 取；`DefaultShortcut` 是唯一默认来源；键表上线后禁止手写 Gesture；
- 同一命令可出现在多个菜单项/工具栏/快捷键/命令面板；`IMenuRegistry` 当前全局 CommandId 唯一需改成按 `(MenuId, ItemId)` 唯一（推荐允许同命令多入口），集成 T02b 同步契约/实现/测试；
- 主题三选一选中态不由命令目录字段表达；由条件键/菜单状态表达，集成任务另定；
- UI 菜单/面板只取 `Surfaces` 含 `User` 的命令；CLI/Agent 取含 `Automation` 的命令；`RequiresParameter` 命令不入命令面板/无参可用列表；
- 调用方执行前重查 `CanExecute`；重复触发/单飞由命令实现负责；长任务用 P2 忙/后台任务；失败/取消反馈按 §4.2；
- 菜单/命令面板本地化键与命令 TitleKey 统一；语言切换时消费者按注册目录快照刷新。

### 8.2 Undo/Redo

- 注册表不持有历史；未来 `IUndoRedoCommands`/历史是文档能力；
- 历史条目自闭环：状态/逆向动作/显示标签；`CommandId` 只作来源元数据；命令后续注销/插件卸载不使历史失效或静默清空；
- 带 CommandId 的条目在创建时可解析到注册命令即可；无 CommandId 的文档内部条目允许存在，不作为全局命令；
- 可撤销规则：改变结果的动作必须由文档/编辑器提供撤销；视图类动作不入历史；注册表不强制；
- 动态撤销菜单标题/可用性来自历史/文档（如 UndoActionName），不来自命令 DisplayName；后续文档设计另立契约。

## 9 非目标与限制

- 不实现快捷键键表/热键适配、壳/Feature 菜单迁移、命令面板 UI；
- 不实现 Undo/Redo 历史、文档模型、`IUndoRedoCommands`；
- 不做命令权限/授权过滤；不做运行期插件启停；不做跨进程/分布式命令；
- 不做 When 字符串/数值比较、属性访问、函数；不做参数化命令的发现参数面板；
- 不把 `IActionConditionStateService` 做成设置/习惯/事件总线；不做多窗口独立 scope；
- 不修改 `ADR-0010`/`DESIGN-0005` 的宿主 IoC 例外清单。

## 10 测试与验收（后续实现）

- 契约：基础 Contracts 不引 Avalonia/AtomUI/System.Reactive/Cangming；条件契约独立命名空间；
- 注册表：重复 ID、非法 TitleKey/Surfaces、非法 When、句柄代际/旧句柄不误删、注销幂等、执行不存在/不可执行、异常包装、取消分类、注销中执行快照、Surfaces/RequiresParameter 过滤、GetAll/GetAvailable；
- 事件语法：注册可用的先 Registered 后 AvailabilityChanged；注册不可用只 Registered；注销；条件变化只 AvailabilityChanged；嵌套注册/条件变化无重复/无丢失；
- 并发：多写者入队顺序、单 drainer、回调不并发、异常隔离、分发中退订、慢订阅者不改变契约语义、When 原子快照、重现 diff 与快照一致；
- 模块：ActionConditions/Commands `Module`、Require/After、OnStop 退订、提供方先停/后停、停止后写/读/订阅安全；
- 插件生命周期：OnStart 失败回滚、OnStop 取消/等待在飞命令、句柄释放；
- 回调/谓词/Equals 不在锁内；基础契约无 Rx；实现不暴露 Subject；
- 回归：现有 15 套测试与 QA 不回退；壳/菜单/主题不改动。

## 11 最小用户场景（集成验收）

1. F1（关于）连按两次：单实例窗口激活，不重复打开；
2. Ctrl+,（首选项）连续触发：单实例/正确失败或取消反馈；
3. 首选项窗口打开时切换语言：菜单与命令显示不混用旧语言；
4. 插件停止/卸载后：命令从菜单/面板消失，已存在文档历史仍可撤销或按文档策略处理；
5. 快捷键冲突后：命令仍在命令面板可达并可触发；
6. 主题三选一：当前主题有选中态，快捷入口结果一致；
7. 命令执行失败/取消/长任务：用户看到可理解反馈；取消不按失败弹错；
8. 有参命令不出现在无参命令面板；自动化命令不出现在 UI，但 CLI/Agent 可发现；
9. 提供方先停/消费者后停：无异常、可安全退订。

## 12 扩展规则

- 契约 DTO 只新增可选 init 成员；新增 required/删改语义须新 ADR；
- 扩展 When 值类型/比较必须同时定义类型模型、错误/诊断规则并更新本设计；
- 若需要 scoped context、权限过滤、运行期停用清理，另立设计，不在本契约里悄悄扩展。
