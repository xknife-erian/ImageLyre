# DESIGN-0006：命令注册表与动作条件

| 版本 | 日期 | 状态 | 作者 | 说明 |
| :--- | :--- | :--- | :--- | :--- |
| 0.1 | 2026-12-15 | 历史 | lukan | `PLAN-0008` P1 首项 `ICommandRegistry` 设计初稿 |
| 0.2 | 2026-12-15 | 历史 | lukan | 条件状态服务定名 `IActionConditionStateService`，模块定名 `ImageLyre.Module.ActionConditions` |
| 0.3 | 2026-12-15 | 历史 | lukan | 处置平台/运行时/产品三视角评审：基础层契约、When 布尔求值、分派隔离、键过滤、句柄代际、可见性/本地化、Undo 自闭环 |
| 0.4 | 2026-12-15 | 历史 | lukan | 第二轮处置：编译句柄与原子求值、单 drainer、提供方停止语义、事件语法、取消结果、CommandSurface/参数化命令、诊断码 |
| 0.5 | 2026-12-15 | 历史 | lukan | 第三轮处置：条件值域收窄为 bool；命令注册表停止语义；事件 diff 由 drainer 负责；队列合并/上限；取消/超时分离；移除本期参数化命令；Category/Description 回退与 TryGet 前置；CommandId 稳定性 |
| 0.6 | 2026-12-15 | 历史 | lukan | 第四轮处置：条件队列溢出 Resync；停止握手与 Evaluate 固定最后快照；ExecuteAsync 失败表；默认面改 User 并分类现有命令；同菜单 CommandId 唯一；撤销历史场景措辞收紧；不做运行时别名 |
| 0.7 | 2026-12-15 | 历史 | lukan | 第五轮处置：停止不等待任意回调、跨流用 stopped 检查；条件状态 present+bool 与合并最终态规则；Automation 显式 opt-in 与插件模板纪律；Undo 标签可刷新；条件键命名空间统一；PLAN T02b/摘要同步 |
| 0.8 | 2026-12-15 | 历史 | lukan | 第六轮处置：订阅方在途计数/资源释放协议；服务 OnStop 等待本服务回调；Resync 全量基线重建；跨流每流至多一个在途；TryGetActionCondition presence；三类 Surfaces 验收口径；模板三态示例 |
| 0.9 | 2026-12-15 | 历史 | lukan | 第七轮处置：stopped/in-flight 原子门；UI 异步续体生命周期；Resync 未发送前再次溢出的版本与基线合并；清除停止/参数化残留口径 |
| 0.10 | 2026-12-15 | 历史 | lukan | 第八轮处置：服务侧 drainer 原子门；UI 续体不计数、按令牌；OnStop 有界等待与管理器 15s 超时关系；超时资源延迟释放与 LYRE-STOP-001 |
| 0.11 | 2026-12-15 | 历史 | lukan | 第九轮处置：OnStop 按插件总预算而非每项等待；所有派生异步工作纳入 in-flight/令牌；明确 cangming 管理器强制超时/重建无 quiescence 为前置缺口，本期不启用运行期停用/重建 |
| 0.12 | 2026-12-15 | 历史 | lukan | 第十轮文字收口：通则写入 D16/§5.4/§6.3；总预算 deadline/CTS 传递到 §5.1/§5.4；管理器重启移出本期；登记 G-QUIESCE |
| 0.13 | 2026-12-15 | 历史 | lukan | 第十一轮处置：令牌仅限串行/租约；跨线程异步必须计数或租约；在飞命令纳入延迟释放；§10/§11 停止验收项补齐 |
| 0.14 | 2026-12-15 | 历史 | lukan | 第十二轮处置：补 §10 原子门/共享 deadline/LYRE-STOP-001/派生异步/长命令/G-QUIESCE 负向验收与 §11-9 场景 |
| 1.0 | 2026-12-15 | 已评审 | lukan | 三视角（平台架构/运行时可靠性/产品交互）十二轮评审全部接受；G-QUIESCE 作为运行期停用/重建前置缺口保留 |
| 1.1 | 2026-12-16 | 已评审 | lukan | 与 DESIGN-0007 1.1 同步键表契约命名：`IKeybindingMap` 改为 `IKeybindingService`；键表行为与边界以 DESIGN-0007 为准，其余口径不变 |
| 1.2 | 2026-12-16 | 已评审 | lukan | 承接 DESIGN-0007 1.1 D3：为工具/面板命令增加可选 `KeybindingScope DefaultShortcutScope`（默认 Global）；命令注册表只保存数据，不解释键表；默认快捷键仍只取 User 面命令；平台/可靠性轻量评审通过 |
| 1.3 | 2026-12-16 | 已评审 | lukan | 命名修订：基础键盘数据命名空间 `ImageLyre.Contracts.Input` 改为 `ImageLyre.Contracts.Keyboard`，目录 `Input/` 改为 `Keyboard/`；仅改命名空间与目录，类型名、语义、行为与验收标准不变 |
| 1.4 | 2026-12-17 | 已评审 | lukan | 登记 `lyre.plugins.refresh` 的显式破坏性退役：`PLAN-0014`/`DESIGN-0010` 以「扩展→插件…」宿主级 `lyre.plugins.center` 取代旧桌面插件面板入口；命令 Id 稳定规则不变，退役也必须显式登记 |

## 1 目标与范围

本设计决定：`ICommandRegistry`/`CommandDescriptor`/`CommandResult` 的命令模型；`IActionConditionStateService` 与编译后的 `IActionConditionExpression`；命令注册表、动作条件服务的模块归属与依赖；命令与菜单、快捷键、命令面板、Undo/Redo、自动化/CLI 的关系。

不包含：快捷键键表/热键适配、壳/Feature 菜单迁移、命令面板 UI、Undo/Redo 历史、参数化命令的公开发现、运行期插件启停。

## 2 决策摘要

| 编号 | 决策 |
| :--- | :--- |
| D1 | 命令与动作条件核心契约都放 `ImageLyre.Contracts`，分开 `Commands/`、`ActionConditions/`、`Keyboard/`，UI 无关 |
| D2 | 命令是通用动作身份；任何 Feature/Module 可注册，可以没有菜单、没有快捷键；菜单/快捷键/命令面板/自动化只是消费者 |
| D3 | 基础契约不引 `System.Reactive`；对外只暴露 BCL `IObservable<T>` 与 ImageLyre 自有载荷；实现可用 Rx，但不得暴露 `Subject` |
| D4 | `DisplayName` 为回退/诊断；`Surfaces` 默认 `User`，自动化必须显式 opt-in；含 `User` 时必须有 `TitleKey`；Category/Description 键规则见 §4.1 |
| D5 | 第一期 `When` 只支持布尔条件表达式：条件键、`true`/`false`、`!`、`&&`、`||`、括号；不做字符串/数值比较与字面量 |
| D6 | 动作条件服务只存 bool 状态并编译/求值 When；命令模块缓存编译句柄，按引用键集过滤条件变化 |
| D7 | `ICommandRegistry` 不保存 Undo/Redo 历史；历史条目自闭环，`CommandId` 仅为来源元数据，命令注销不使历史失效；历史标签保存本地化键+参数或可刷新提供方，不存不可刷新文本快照 |
| D8 | `IMenuRegistry` 按 `ADR-0010` 保持宿主基础设施 IoC 例外；命令注册表不依赖菜单 |
| D9 | 保留 `ICommandRegistry` 命名；它是模块服务实例，不是静态全局对象 |
| D10 | `CommandSurface` Flags (`User`/`Automation`/`All`) 区分消费面；默认 `User`；`GetAllCommands(surface)`/`GetAvailableCommands(surface)` 带过滤；本期只注册无参可发现命令 |
| D11 | 注册句柄绑定注册时描述符/代际；注销只移除仍匹配条目；重复 ID/非法描述符由注册方启动失败并回滚 |
| D12 | 条件服务与命令服务各有一个串行 drainer；锁内改状态/版本并入队，唯一 drainer 在锁外按序计算 diff 并分发、隔离异常；写操作不等观察者 |
| D13 | 命令 ID 是稳定公共身份：现有官方 ID 原样保留；新插件按模板命名；本期不做运行期别名/迁移窗口；改名需保留旧 ID 或明确破坏性变更 |
| D14 | 本期公共可发现命令必须能无参执行；参数化命令的元数据/发现/跨进程参数模型不在本期，不注册公共参数化命令 |
| D15 | 事件语法：注册/注销事件必发；可用性 diff 由 drainer 相对上一次已分发快照计算；注册/注销后如集合变化再发 AvailabilityChanged；条件变化只发 AvailabilityChanged |
| D16 | 停止语义对两个服务对称：drainer 在调用观察者前在同一门内检查 stopped 并登记 active，OnStop 同门置 stopped，等待本服务 active 归零（含已登记未进入的回调）；订阅方入口同锁检查 stopped 并登记 in-flight，OnStop 同锁退订后等待 in-flight 归零才释放资源；派生异步工作必须二选一：与 OnStop/Dispose 串行（同一 UI Dispatcher 或持同一租约）时用 stopped/disposed 令牌，跨线程工作必须计入 in-flight 或持锁内租约/引用计数；OnStop 采用每插件总预算（默认 5s，覆盖所有 active/in-flight/命令等待，不是每项各 5s），超时记 LYRE-STOP-001、资源延迟到计数归零再释放；错误/强制管理器超时与重建不在本期契约保证内（G-QUIESCE 见 §9）；之后写入/注册/注销/句柄释放安全 no-op，查询返回最后快照，流不 OnError 且不再推送，未派发事件丢弃；回调不得阻塞，OnStop 不得从回调内调用；After 只约束启动 |
| D17 | 诊断走 `Cangming.Logs` 固定码；运行期缺失键按 CommandId+Key 去重；语法错误在注册/编译期暴露；超时/强制停止记 `LYRE-STOP-001` |
| D18 | 命令与动作条件各自独立 Module；动作条件契约独立命名空间；UI 本地化解析需能区分缺键（T02b 补 TryGet/helper） |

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

ImageLyre.Contracts/Keyboard/
    KeyCombination.cs
    KeyCode.cs
    ModifierKeys.cs
    KeybindingScope.cs
```

- 不引 Avalonia/AtomUI、`Cangming.*`、`System.Reactive`；`IObservable<T>` 为 BCL；
- 条件契约独立 `ActionConditions` 命名空间；键表契约 `IKeybindingService`（`DESIGN-0007`）与 `IHotkeyManager` 后续在 Shell Contracts，`KeyChord` 不在第一期；
- DTO 只新增可选 init 成员；新增 required/改语义须新 ADR。

### 3.2 ActionConditionChanged

```csharp
public enum ActionConditionChangeKind { Set, Removed, Resync }
public readonly record struct ActionConditionChanged(
    string Key,
    bool Value,
    ActionConditionChangeKind Kind);
```

`Set false` 与 `Removed` 区分；值为 bool，避免自定义对象/Equals 进入锁与表达式。`Resync` 表示队列溢出后的全量重同步：Key 为空字符串、Value=false，消费者必须重新读取快照并重算全部相关命令。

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
    public CommandSurface Surfaces { get; init; } = CommandSurface.User;
    public string? Category { get; init; }                 // 回退文本
    public string? CategoryKey { get; init; }
    public string? Description { get; init; }
    public string? DescriptionKey { get; init; }
    public IReadOnlyList<string>? Keywords { get; init; }
    public string? IconGlyph { get; init; }
    public KeyCombination? DefaultShortcut { get; init; }
    public KeybindingScope DefaultShortcutScope { get; init; } = KeybindingScope.Global;
    public string? When { get; init; }
    public required Func<object?, CancellationToken, Task<CommandResult>> ExecuteAsync { get; init; }
    public Func<object?, bool>? CanExecutePredicate { get; init; }
}
```

- `CommandId` 是稳定公共身份：现有官方 ID `lyre.help.about`、`lyre.tools.preferences`、`lyre.theme.light/dark/system` 与 `lyre.plugins.center` 保持稳定，不因插件命名/升级改名；`lyre.plugins.refresh` 已按 `DESIGN-0010`/`PLAN-0014` 显式退役，不提供运行期别名或迁移窗口；新插件命令建议 `lyre.<plugin-id去lyre前缀>.<action>`；插件改名需保留旧 ID 或作为破坏性变更声明；
- `TitleKey`：`Surfaces` 含 `User` 必填，注册时拒绝缺失；`DisplayName` 只作回退/诊断；
- `Category`/`Description`：`Surfaces` 含 `User` 且填写了这些文本时，必须同时提供 `CategoryKey`/`DescriptionKey`；解析链 `CategoryKey → Category → 省略`、`DescriptionKey → Description → 省略`、`TitleKey → DisplayName`；**不用 DisplayName 充当描述**；
- `Keywords` 供搜索/旧菜单名；`DefaultShortcut` 与 `DefaultShortcutScope` 只是数据，命令注册表不解释、不冲突检测；键表只读取 `Surfaces` 含 `User` 的命令作为默认来源，`Automation`-only 命令的默认值不进入用户键盘表；
- `DefaultShortcutScope` 是键表范围的声明，默认 `Global`；工具/面板命令可声明 `Canvas`/`Panel`，但目前不因声明自动注册快捷键；该字段是键表契约的前置增量，键表行为与冲突规则以 `DESIGN-0007` 1.1 为准；
- 本期不注册需要非 null 参数的公共命令；`ExecuteAsync` 的 `parameter` 保留为未来契约，公共可发现命令必须能以 null 执行；
- 非法描述符/重复 ID/非法 When 抛异常，由插件 `OnStartAsync` 回滚。

### 4.2 CommandResult

```csharp
public sealed record CommandResult
{
    public bool IsSuccess { get; init; }
    public bool IsCanceled { get; init; }
    public bool IsTimedOut { get; init; }
    public object? ReturnValue { get; init; }
    public string? ErrorMessage { get; init; }
    public static CommandResult Success(object? returnValue = null) => ...;
    public static CommandResult Failed(string errorMessage) => ...;
    public static CommandResult Canceled(string? message = null) => ...;
    public static CommandResult TimedOut(string message) => ...;
}
```

- 调用方 `cancellationToken` 取消 → 重抛 `OperationCanceledException`；
- 用户发起的取消（如对话框取消） → `Canceled`（不按错误弹窗）；
- 内部超时 → `TimedOut`（按失败反馈展示原因与重试提示，不静默）；
- 其他内部取消/失败 → `Failed`；异常详情只进日志；
- 失败/超时消息是执行时刻当前语言文本，不要求失败后随语言切换重算；反馈出口由 UI/通知层负责。

### 4.3 命令目录不是历史

- 注册表不保存 undo 栈、参数、快照、命令实例；
- 历史条目自闭环：状态/逆向动作/标签；`CommandId` 只作来源元数据；命令注销/插件卸载不使历史失效或静默清空；标签保存本地化键+参数或可在渲染时按当前语言解析的提供方，不存不可刷新文本快照；语言切换时撤销/重做菜单刷新；
- 可撤销规则：改变结果的动作必须由文档/编辑器提供撤销；视图类动作不入历史；注册表不强制；
- 当前无文档模型，本期不引入 `IUndoRedoCommands`、不注册 `lyre.edit.undo/redo`；未来动态标题/可用性来自历史/文档，不来自命令 DisplayName。

## 5 注册表语义

### 5.1 注册、注销与句柄

- 注册：描述符规则成立后加锁写字典、版本递增、入队；ID 已存在抛 `InvalidOperationException`；
- 句柄保存注册时描述符/代际；Dispose 仅在当前条目仍是该注册时移除；旧句柄迟到释放不删新注册；重复注销幂等；
- 注销不取消已开始的执行（执行持有快照）；插件在 `OnStopAsync` 自行取消/等待在飞命令；
- 插件 OnStart 失败回滚已注册句柄；注册失败写诊断码；
- **停止语义**：命令注册表 OnStop 在同一门内置 stopped，阻止新回调/新派发；drainer 调用观察者前在同门检查 stopped 并登记 active（已登记未进入也算），OnStop 等待 active 归零后停 drainer、丢弃未派发队列；订阅方（菜单/面板）在其 OnStop 中同锁置自身 stopped/退订，再等待已进入的处理器返回后才释放处理器引用资源；等待受插件 OnStop 的同一 deadline/CTS 约束（见 §6.3）；之后 Register/Unregister/句柄 Dispose 安全 no-op，Get/CanExecute/查询返回最后快照，ExecuteAsync 新调用抛 InvalidOperationException（已开始执行继续），AvailableCommandsChanged 不再推送、不 OnError；回调不得阻塞等待 UI/Dispatcher/其他插件的同步调用，UI 调度必须异步；OnStop 不得从回调内调用；After 只约束启动；
- OnStop 不自动触发 OnDispose；命令句柄释放必须在 OnStop。

### 5.2 查询与可用性

- `GetAllCommands(CommandSurface surface = CommandSurface.User)`：返回 `Surfaces` 与 surface 有交集的全部描述符（含不可用）；`surface=All` 返回全部；
- `GetAvailableCommands(CommandSurface surface = CommandSurface.User)`：返回 `Surfaces` 匹配且 `CanExecute(id, null)` 为 true 的命令，按 CommandId 排序；
- 命令面板/菜单只取 `User`；CLI/Agent 取 `Automation`；本期没有公共参数化命令，所有可发现命令均以 null 参数可执行；
- `CanExecute(id, parameter)`：不存在 false；When 不可用/谓词 false/predicate 抛异常 false；谓词/When 不持锁；predicate 必须廉价/纯/可重入；
- `ExecuteAsync(commandId, parameter, ct)` 失败表：服务已停止 → `InvalidOperationException`；commandId 为 null/空/不存在 → `ArgumentException(paramName: commandId)`；调用方 token 已取消 → 重抛 `OperationCanceledException`；`CanExecute(id, parameter)=false` → `InvalidOperationException`；进入执行体前再查一次可用性（false 同上抛）；执行体开始后的注销/条件变化不取消本次执行；执行体异常 → `Failed`；内部超时 → `TimedOut`；调用方 token 取消引起的 OCE → 重抛；调用方 UI 捕获不可执行异常后刷新命令状态；
- 任意外部状态不自动通知；动态可用性由动作条件驱动；面板若按真实参数判定（未来），必须用 `CanExecute(id, parameter)`。

### 5.3 事件语法与 diff

```csharp
public enum CommandChangeKind { Registered, Unregistered, AvailabilityChanged }
public readonly record struct CommandRegistryChange(CommandChangeKind Kind, string? CommandId);
IObservable<CommandRegistryChange> AvailableCommandsChanged { get; }
```

- 注册：写线程更新状态/版本并入队 `RegisterIntent`；命令 drainer 处理该意图时先发 `Registered(id)`；如当前全 surface 可用集合相对**上一次已分发快照**变化，再发一次 `AvailabilityChanged(null)`；
- 注销：同理先 `Unregistered(id)`，再如集合变化发 `AvailabilityChanged(null)`；
- 动作条件变化：条件服务发变更；命令模块把条件意图入队，drainer 只重算引用键命中的命令，可用集合相对上次快照变化才发 `AvailabilityChanged(null)`；条件意图可合并为一次；收到 `Resync` 时重算全部引用键/命令；
- `Registered/Unregistered` 不合并、每次操作各一次；`AvailabilityChanged` 是批量（CommandId=null）；消费者按快照查询；
- diff 的计算只在 drainer（锁外）进行，使用版本化状态；写线程不做 When/谓词求值，不持锁；测试用屏障覆盖并发写者与最终快照一致；
- 分发期间的新变化入队；命令 drainer 串行处理；停止时未派发事件丢弃（§5.1/D16）；
- 订阅器同时订阅条件流与命令流时可能跨流并发（两服务不同 drainer），消费者需自行同步/调度 UI；每条流内回调不并发（§5.4）。

### 5.4 分发、并发与队列

- 条件服务与命令服务各有一个**单一 drainer**（实现层共享 helper）：锁内只改状态/版本并入队；drainer 锁外按序号处理；调用观察者前在同一门检查 stopped 并登记 active（已登记未进入也计入），OnStop 同门置 stopped 并等待 active 归零；观察者回调按序、同流不并发；写操作不等观察者；快照同步权威；服务 OnStop 等待 active 结束（订阅方另等待自身在途处理器）；
- 观察者异常捕获并记日志，不影响其他观察者，不 OnError；观察者快照；分发中新增订阅下一次生效，分发中退订时当前一次可能仍送达；订阅方处理器入口必须在同一锁/原子操作下检查 stopped 并登记 in-flight（stopped 为真直接返回且不访问资源）；订阅方 OnStop 在同一锁下置 stopped/退订，再等待 in-flight 归零才释放资源；服务 OnStop 等待本服务当前回调；所有等待受插件 OnStop 的同一 deadline/CTS 约束（见 §6.3）；
- 跨流不保证互斥：每条流内至多一个在途，同时订阅条件流与命令流的消费者最多有两个并发在途（每条流一个），必须自行串行化；订阅方等待两条流的在途处理器返回后再释放资源；**处理器派生的一切异步工作（Post/InvokeAsync、Task.Run、定时器、fire-and-forget async/Task）必须二选一：与 OnStop/Dispose 串行（同一 UI Dispatcher 或持同一租约）时用 stopped/disposed 令牌；跨线程工作必须计入订阅方 in-flight 直到完成，或持锁内租约/引用计数（释放方先置 stopped 再等租约归零），不得只靠布尔令牌；UI 续体属串行令牌、不计数**；窗口/页面 Dispose 按 OnStop 的停止顺序执行且不等待 UI 队列中的续体；不持锁调 When/谓词/Equals/观察者；
- 条件服务队列有界（默认 1024 个待派发 key），按 key 合并保留最新值（`Set/Removed` 以最后一次写入为准）；状态是 `(present, bool)`，等值按该二元组；`Set(false)` 作用于缺失键产生 `Set`（present 变 true），`Remove` 只对 present 键产生 `Removed`；合并后的最终态与上次已分发态相同则不补发，否则按最后一次写入的 Kind 发；溢出时不丢语义：清空待派发 key 并置 `Resync` 标志，drainer 下一批只发一个 `ActionConditionChanged("", false, Resync)`，记 `LYRE-COND-002`；`Resync` 是全量基线重建：在溢出版本 N 丢弃 ≤N 的待派发键，发 Resync 后把“上次已分发态”置为版本 N 的完整快照；>N 的写入仍按版本入队，在 Resync 后与新基线比较，不允许被 Resync 吞掉；若 Resync 尚未发送再次溢出（版本 M>N），不叠加 Resync：清空 ≤M 的待派发键、合并为一个待发 Resync、目标版本/最终基线推进到 M；Resync 已开始分发时，新溢出排队为下一次 Resync；消费者（命令模块）收到 Resync 后对全部引用键重算可用集合/diff；快照权威；命令模块条件意图可合并，注册/注销意图为低频、保留顺序；命令服务队列停止时丢弃未派发事件；
- `IActionConditionExpression.Evaluate` 在一次状态快照上读取全部引用键；bool 值无自定义 Equals；`&&/||` 可短路但无副作用，求值结果等于在全快照上的布尔结果；
- 条件值域第一期只有 bool；`SetActionCondition`/`GetActionCondition` 用 bool，缺键 Get 返回 false；内部状态以 `(present, bool)` 区分缺失与 present false（事件 Kind 可区分）；`When` 中 `!missing` 为 true（missing 按 false），但被引用而缺失的键按 CommandId+Key 记一次 `LYRE-CMD-004`；`missing || true` 仍为 true 且记缺失诊断；
- 诊断码：`LYRE-CMD-001` 重复 ID、`LYRE-CMD-002` 非法 TitleKey/Surfaces/Category/Description、`LYRE-CMD-003` When 编译失败、`LYRE-CMD-004` 运行期缺失键、`LYRE-COND-001` 条件编译错误、`LYRE-COND-002` 条件队列溢出、`LYRE-STOP-001` 停止等待超时/资源延迟释放；模块日志 `Cangming.Logs.LogHub`。

## 6 动作条件服务与 When

### 6.0 设计目标

应用级、运行时“动作条件表”，供命令/菜单/工具栏/快捷键/界面显隐共用；不是设置、习惯、历史或事件总线。统一条件源、写读解耦、快照+hot 流、布尔条件与编译句柄同源、无 UI 依赖、应用级当前激活作用域（多窗口 scope 后续）、不持久化/不存大对象/不承担权限。

### 6.1 接口

```csharp
public interface IActionConditionExpression
{
    IReadOnlySet<string> ReferencedKeys { get; }
    bool Evaluate(); // 在一次状态快照上求值
}

public interface IActionConditionStateService
{
    void SetActionCondition(string key, bool value);
    bool GetActionCondition(string key);
    bool TryGetActionCondition(string key, out bool value); // present=false 返回 false；present true/value false 返回 true
    void RemoveActionCondition(string key);
    IObservable<ActionConditionChanged> ActionConditionChanged { get; }

    bool TryCompileCondition(string expression, out IActionConditionExpression? compiled, out string? error);
    bool EvaluateCondition(string expression); // 便捷入口；不承诺缓存
}
```

- key 非空 dot 分层；等值跳过；Remove 推 Removed；缺键 Get 返回 false；TryGetActionCondition 区分缺失与 present false；`When` 缺键按 false；命令模块用 TryGet 判断缺失并做 CMD-004 去重；
- 编译句柄返回引用键集与原子 Evaluate；命令模块注册时编译并缓存；`EvaluateCondition` 一次性入口；服务停止后已有编译句柄的 Evaluate 固定返回最后快照；`TryCompileCondition`/`EvaluateCondition` 在停止后返回 false（error="service stopped"），不抛；
- 流 hot 无回放；队列/合并/有界/统计/停止语义见 §5.3/§5.4/§6.3；
- 条件键命名空间：宿主保留 `editor.*`/`document.*`/`selection.*`/`user.*`/`shell.*`；插件只能写 `plugin.<plugin-id>.*`；宿主对所有其他前缀保留、插件不得写；第一期不实现写入 ACL，越界写不拦截、冲突 last-writer-wins，但按插件模板/评审约定处理；命令 ID 的 `lyre.*` 与条件键无关。

### 6.2 When 表达式（第一期）

```text
expr := or
or   := and ("||" and)*
and  := unary ("&&" unary)*
unary:= "!" unary | primary
primary := "(" expr ")" | true | false | key
```

- 条件键按 bool 解释；缺失/未设置键取 false；`!missing` 为 true（同时记缺失诊断）；`&&/||` 无副作用，短路与否不改变结果；
- 不支持字符串/数值字面量与比较、属性访问、算术、函数、正则；后续扩展需新 ADR/设计；
- 语法错误在注册/编译时返回 error，命令注册失败；运行期缺失键按 §5.4 去重诊断；
- When 不执行命令、不改状态。

### 6.3 提供方停止语义

- 条件服务与命令服务都按 D16：停止时同门置 stopped 阻止新回调开始、等待 active 归零，之后写/注册/注销/句柄释放安全 no-op，查询最后快照，流不 OnError 且不再推送，队列未派发事件丢弃；跨流订阅方在其 OnStop 同一锁置 stopped/退订并等待自己的在途处理器返回后才释放资源；每条流至多一个在途、跨流可各有一个；处理器派生的一切异步工作必须按 §5.4：串行线程可用 stopped/disposed 令牌，跨线程必须计入 in-flight 或租约/引用计数；在飞命令也要计入延迟释放；
- 停止等待有界：**一次插件 OnStop 使用单一总预算（默认 5s，覆盖所有服务 active/订阅 in-flight/在飞命令等待/清理）**，不是每项各等 5s；插件 OnStop 创建唯一 deadline/CancellationTokenSource，服务/订阅/helper 的等待 API 都必须接收该 deadline 或剩余时间，所有等待共享它；预算小于管理器默认 15s，宿主/管理器注入更短停止超时时须同步缩短或校验；超时记 `LYRE-STOP-001`，置 stopped 并停止调度，**不释放仍被 active/in-flight/在飞命令访问的资源**，资源延迟到 active/in-flight/在飞命令全部归零再释放；总预算只决定 OnStop 何时返回，不决定资源何时释放；回调/命令超时是契约违反；
- 本期不启用运行期单个插件停用/重建：cangming 当前管理器在停止超时后仍置 Stopped、重建时先建新实例再无任条件 Dispose 旧实例，不满足上述 quiescence 前提；需要在实施前修管理器（等待/拒绝旧实例释放）或由插件实现延迟释放，登记为 G-QUIESCE；宿主关停仅按协作式停止处理，强制管理器超时/Dispose 不在本期保证内；
- After 只约束启动，停止顺序不保证；Commands 在 ActionConditions 先停时仍可安全退订；提供方先停于 Feature 时 Feature 后释放命令句柄安全；
- 服务停止后已有编译句柄的 `Evaluate` 固定在最后快照上求值；`TryCompileCondition`/`EvaluateCondition` 停止后返回 false（service stopped）；消费者不得假设还能收到通知；
- 仅协作式宿主关停覆盖此路径；管理器重启/重建会触发旧实例 Dispose，不在本期；运行期单插件启停不在本期。

## 7 模块实现

### 7.1 ImageLyre.Module.ActionConditions

- 插件 Id `lyre.module.actionconditions`；`BasePicoModule<IActionConditionStateService>`；自有 `ActionConditionsModuleContext`，无模块依赖；
- 状态字典、drainer、条件流、When 编译/求值；可内部用 Rx 但不暴露 Subject；不依赖 Avalonia/IoC；
- `Module` 单实例；`OnStopAsync` 停 drainer、丢弃未派发事件、按 §6.3；不依赖菜单；
- 条件值域 bool；非 bool 不可表达，避免自定义对象/Equals。

### 7.2 ImageLyre.Module.Commands

- 插件 Id `lyre.module.commands`；`BasePicoModule<ICommandRegistry>`；
- `DeclareDependencies`：`Require<IActionConditionStateService>()` + `After<IActionConditionStateService>()`；
- context `Lazy<IActionConditionStateService>`；构造/注入不求值；
- `OnStartAsync` 订阅条件流，`OnStopAsync` 退订；实现命令字典、注册代际、编译句柄缓存、键索引、版本化状态、命令 drainer、diff/事件语法、停止语义；
- 按本设计规范实现；不得照抄 cangming 的裸 Subject、锁内谓词或按 ID 无身份注销；不依赖壳/菜单/Avalonia/IoC。

### 7.3 壳与 Feature

- 壳/Feature `Require<ICommandRegistry>()` + `Use`；需要直接条件/求值再 `Require<IActionConditionStateService>()`；
- `IMenuRegistry` 按 ADR-0010 保持宿主 IoC 例外；菜单命令化为后续 T02b；
- 命令插件 OnStart 失败回滚、OnStop 取消/等待在飞命令并释放句柄；注册表不持有 Feature context；
- UI 命令展示需要可判定缺键的本地化解析：T02b 在 `ILocalizationService` 补 `TryGet` 或提供同等 helper（当前 `Get` 缺键返回键名，不得直接展示）；在此之前缺键回退规则由 helper 保证。

## 8 集成边界（本设计不改代码，但规则先定）

### 8.1 菜单/工具栏/快捷键/命令面板

- 统一 CommandId；菜单、右键、工具栏、快捷键、命令面板、CLI/Agent 执行同一命令；
- 迁移期菜单同时有 Invoke 与 CommandId 时命令优先，Invoke 只过渡并记诊断；迁移后不再直接调业务；
- 菜单/工具栏可用性由 `ICommandRegistry.CanExecute` 决定，订阅命令/条件变化；菜单写死 IsEnabled 不覆盖；
- Gesture 只从 `IKeybindingService` 取；DefaultShortcut 是唯一默认来源；键表上线后禁止手写 Gesture；
- 同一命令可跨菜单/工具栏/快捷键/命令面板多入口；`IMenuRegistry` 当前全局 CommandId 唯一需改为：同一菜单内 `(MenuId, ItemId)` 唯一且 `(MenuId, CommandId)` 唯一，跨菜单允许同 CommandId；T02b 同步契约/实现/测试；
- 主题三选一选中态由条件键/菜单状态表达，集成另定；
- UI 面只取 Surfaces 含 User；CLI/Agent 取 Automation；本期无公共参数化命令；未来重新引入时先定义可判定的参数元数据与面板过滤规则；
- 执行前重查 CanExecute；重复触发/单飞由命令实现负责；长任务用 P2；失败/取消/超时反馈按 §4.2；
- 命令 TitleKey/CategoryKey/DescriptionKey 与菜单键复用；语言切换时消费者按当前语言解析/刷新；缺键需 TryGet/helper 识别，不能展示裸键；撤销/重做菜单标签同样随 LanguageChanged 刷新；
- 自动化可见性是显式 opt-in，分三档：`User` 仅 UI；`Automation` 仅 CLI/Agent；`User|Automation`（All）三处可见；插件模板/README 必须给出三态示例并列出命令面分类；现有 About/Preferences/Plugins/Theme 均只声明 `User`；验收按「All 三处可见、Automation 仅 CLI/Agent、User 仅 UI」执行；

### 8.2 Undo/Redo

- 注册表不持有历史；未来 IUndoRedoCommands/历史是文档能力；
- 历史条目自闭环（状态/逆向动作/标签）；CommandId 只作来源元数据；命令注销/插件卸载不使历史失效或静默清空；标签保存本地化键+参数或可刷新提供方，不存不可刷新文本快照；撤销/重做菜单随 LanguageChanged 刷新；
- 带 CommandId 条目在创建时可解析到注册命令即可；无 CommandId 的文档内部条目允许；
- 可撤销规则：改变结果的动作必须由文档/编辑器提供撤销；视图类动作不入历史；注册表不强制；
- 动态撤销菜单标题/可用性来自历史/文档；后续文档设计另立契约。

## 9 非目标与限制

- 不实现快捷键键表/热键适配、壳/Feature 菜单迁移、命令面板 UI；
- 不启用运行期单个插件停用/重建；cangming 管理器强制超时/重建的 quiescence 缺口见 G-QUIESCE；
- 不实现 Undo/Redo 历史、文档模型、IUndoRedoCommands；
- 不做命令权限/授权过滤；不做运行期插件启停；不做跨进程/分布式命令；
- 不做 When 字符串/数值比较、属性访问、函数；不做参数化命令的公开发现/参数模型；
- 不把 IActionConditionStateService 做成设置/习惯/事件总线；不做多窗口独立 scope；
- 不修改 ADR-0010/DESIGN-0005 的宿主 IoC 例外清单。

### 9.1 前置缺口 G-QUIESCE

cangming `DefaultPluginManager` 当前在停止超时后继续把插件置 Stopped，重启/重建先创建新实例再无条件 Dispose 旧实例；这与本设计的协作式停止协议不兼容。本期不启用运行期单插件停用/重建，仅做协作式宿主关停；实现运行期停用/重建前必须先满足：管理器等待/确认旧实例 active/in-flight/在飞命令归零，或在超时后拒绝 Dispose 并交由延迟释放；该前置项纳入实施计划与 G3/v2 之外的单独任务。

## 10 测试与验收

- 契约：基础 Contracts 不引 Avalonia/AtomUI/System.Reactive/Cangming；条件契约独立命名空间；
- 注册表：重复 ID、非法 TitleKey/Surfaces/Category/Description、非法 When、句柄代际/旧句柄不误删、注销幂等、执行不存在/不可执行、异常包装、取消/超时分类、注销中执行快照、Surface 过滤、GetAll/GetAvailable；
- 事件：注册可用/不可用、注销、条件变化、Registered→AvailabilityChanged、条件变化只 AvailabilityChanged、并发写者 diff 与快照一致、无重复/丢失；
- 并发：条件服务/命令服务各 drainer、同流不并发、跨流消费者自行同步/每流一个在途、观察者异常隔离、分发中退订、When 原子快照、队列按 key 合并/有界/溢出 Resync 后基线重建、连续溢出合并、停止丢弃未派发；
- 提供方停止：Commands 先于 Feature 停止、ActionConditions 先于 Commands 停止、停止后写/注册/查询/Execute/句柄释放/退订安全；
- 停止网关：阻塞观察者/订阅处理器与并发 OnStop 的 stopped/active/in-flight 原子门（已登记未进入也计入）；OnStop 返回后不再开始新回调；资源在阻塞回调完成前不释放；
- 停止预算：一次插件 OnStop 内多个服务/订阅/命令等待共享同一 deadline/CTS，互不各自计时；5s 超时产生 LYRE-STOP-001，资源保持到 active/in-flight/在飞命令全部归零；
- 派生异步：Task.Run/定时器/租约在停止后不访问资源，跨线程必须计数/租约，UI 续体按令牌；长命令超过 5s 预算、OnStop 返回后命令才完成时资源未释放；
- G-QUIESCE 负向验收：本期不测管理器重启/重建，不得把它当作已保证路径；
- 模块：ActionConditions/Commands Module/Require/After、OnStop 退订、真实启动解析、无非默认 IoC；
- 插件生命周期：OnStart 失败回滚、OnStop 取消/等待在飞命令、句柄释放；
- 本地化：TitleKey/Surfaces/Category/Description 回退链、缺键 TryGet/helper、语言切换场景；
- 回归：现有 15 套测试与 QA 不回退；壳/菜单/主题不改动。

## 11 最小用户场景（集成验收）

1. F1（关于）连按两次：单实例窗口激活；
2. Ctrl+,（首选项）连续触发：单实例/正确失败或取消反馈；
3. 首选项窗口打开时切换语言：菜单与命令不混用旧语言；
4. 插件停止/卸载后：命令从菜单/面板消失，文档历史仍可撤销（不能按「文档策略」清空来绕过）；
5. 快捷键冲突后：命令仍在命令面板可达；
6. 主题三选一：当前主题有选中态，快捷入口结果一致；
7. 命令失败/取消/超时/长任务：取消不按失败弹错，超时按失败反馈；有进度/取消；
8. 三档面验收：User 仅 UI，Automation 仅 CLI/Agent，All 在菜单/面板/Agent 均可见；新装插件模板/README 有 User/Automation/All 三态示例；本期无公共参数化命令；
9. 提供方先停/消费者后停：无异常、可安全退订；本服务等待当前回调，订阅方等待自己的在途处理器后才释放资源；每条流至多一个在途，跨流两条可并行；阻塞回调/长命令超过 5s 预算时 OnStop 后资源保持到 active/in-flight/在飞命令归零；后台任务与定时器按 in-flight/租约；LYRE-STOP-001 可见；一个插件内多个等待共享同一 deadline；原子门竞争无回调越过停止；G-QUIESCE 管理器重启/重建不在本期验收；
10. 语言切换后命令分类/描述/标题与撤销/重做标签不出现裸键或旧语言，缺键按规则回退。

## 12 扩展规则

- 契约 DTO 只新增可选 init 成员；新增 required/删改语义须新 ADR；
- 扩展 When 值类型/比较必须同时定义类型模型、错误/诊断规则并更新本设计；
- 若需要 scoped context、权限过滤、运行期停用清理、参数化命令，另立设计，不在本契约里悄悄扩展。
