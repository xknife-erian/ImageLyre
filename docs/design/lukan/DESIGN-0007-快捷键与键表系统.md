# DESIGN-0007：快捷键与键表系统

| 版本 | 日期 | 状态 | 作者 | 说明 |
| :--- | :--- | :--- | :--- | :--- |
| 0.1 | 2026-12-16 | 待评审 | lukan | 承接 `2026-12-16-快捷键与键表系统分析`；在 ImageLyre 先重新设计键表/分发契约，cangming 的 `IKeybindingMap` 仅作参考；第一期只做命令级单段组合键、冲突确定性、输入焦点门、应用内分发与专用覆盖存储 |

## 1 目标与范围

本设计把分析中“Photoshop 级快捷键系统”的结论落成 ImageLyre 的第一期核心链路：以 `ICommandRegistry` 为唯一命令目录，键表从命令的 `DefaultShortcut` 装载默认值，允许用户覆盖或显式解绑，检测默认冲突，输出确定性的可用/冲突状态；应用内按键由分发器按输入焦点与命令可用性执行命令；用户覆盖由键表模块持久化，并在服务生命周期内订阅命令目录变化。

本期不实现：快捷键编辑器 UI、命名快捷键集合与导入/导出、多段 `KeyChord` 序列、工具/面板/任务空间的上下文多绑定、系统级全局热键、撤销/重做或默认集合迁移。

本设计不引用 cangming `IKeybindingMap` 作为实现依赖；两者同名概念仅共享命令目录与快捷键概念，最终由实现完成后由作者升级回 cangming。

## 2 决策摘要

| 编号 | 决策 |
| :--- | :--- |
| D1 | 第一期以 `KeyCombination` 单段组合键为执行单位；不引入 `KeyChord` 多段序列，也不做 leader 状态机 |
| D2 | 键表以 `CommandId` 为身份；默认值来自 `CommandDescriptor.DefaultShortcut`，用户只存覆盖和解绑，不存默认值 |
| D3 | 第一期不引入 cangming `IHotkeyManager`/`IGlobalHotkeyManager`；命令快捷键由独立分发器统一处理，系统级热键另立任务 |
| D4 | 键表契约与分发契约均无 Avalonia/AtomUI/Rx 依赖；键表放 `ImageLyre.Contracts/Keybindings`，分发与输入上下文放 `ImageLyre.Shell.Contracts/Keybinding` |
| D5 | 键表服务与分发器各自为 Module：`ImageLyre.Module.Keybindings` 提供绑定目录，`ImageLyre.Module.KeybindingDispatch` 提供应用内分发 |
| D6 | 第一期只支持全局命令；文本输入、IME 组合、模态窗口、命令面板通过输入上下文抑制全局快捷键；工具/面板/任务空间范围留给后续设计 |
| D7 | 同一组合键只允许一个生效绑定；默认绑定冲突进入诊断并使该组合键不可执行，用户设置冲突确定性抛 `KeybindingConflictException`，不静默覆盖 |
| D8 | 绑定状态分默认、用户绑定、用户解绑三类；显式解绑与恢复默认分离，支持恢复默认和删除快捷键的语义 |
| D9 | 用户覆盖使用键表模块自己的版本化存储（首选 `shortcuts.toml`，内部 `IKeybindingStore`）；不按命令写 `IPreferencesService` 动态键 |
| D10 | `IKeybindingMap` 不保存 `When`；上下文可用性由 `ICommandRegistry.CanExecute` 统一判断，分发器在按键时重新查询，不缓存命令可用性 |
| D11 | 键表变化通过 BCL `IObservable<KeybindingChange>` 通知；热流不回放、异常隔离、不承诺 UI 线程；消费者按快照重查 |
| D12 | 冲突编辑的 Accept/Undo/Go To Conflict、集合与导入导出属于后续编辑器设计；本期只提供可判定的冲突信息与安全原子操作 |
| D13 | 本期仍不使用 `KeyChord`、`Before<T>`、全局热键、binding-level `When` 或 Photoshop 式多上下文绑定；这些都需要独立需求和验收 |

## 3 现有约束与参考

### 3.1 命令目录已经提供的事实

- `ICommandRegistry` 提供命令注册/注销、`CommandDescriptor.DefaultShortcut`、`CanExecute`、`ExecuteAsync` 与 `AvailableCommandsChanged`；
- `CommandDescriptor.DefaultShortcut` 是单个 `KeyCombination?`；第一期不改变这个字段的类型和含义；
- 命令的 `When` 与 `CanExecutePredicate` 已经由命令注册表和动作条件服务共同求值；键表不再复制一份 `When`，避免同一可用性有两个事实源。

### 3.2 cangming 参考实现的边界

cangming `IKeybindingMap` 的默认 + 用户覆盖 + 冲突检测数据流可以借鉴，但 `InMemoryKeybindingMap` 不能直接实现本设计：默认冲突未检查、`KeybindingEntry.When` 未参与解析、`FindByChord` 只取首条、用户覆盖会丢默认条件、没有输入焦点/文本/IME/模态策略、没有应用内分发器，也不能用命令级动态偏好键直接持久化。

`KeyChord` 的多段序列是一种更接近 VS Code 的能力，但 Photoshop 官方编辑器没有以 leader 序列为核心；图像处理软件的任务编排也不要求它，故第一期只做单段，保留将来扩展为 `KeyChord` 的数据位置但不提前引入执行复杂度。

### 3.3 持久化约束

`PreferenceKey` 的键名和分组名都不允许 `.`，而 `CommandId` 可以包含点分层；`DefaultPreferencesService` 生产路径的 `CanAddPreferencesAtRuntime` 为 `false`，运行期未登记键写入会抛异常。因此 `shortcuts.<CommandId>` 不能按“一条命令一个 preference key”实现；D9 采用独立版本化存储，若作者坚持放入 Preference 文件，则只能采用单一隐藏的 `shortcuts` 表/字符串并承担弱类型与后续迁移成本。

## 4 契约与类型

### 4.1 `ImageLyre.Contracts/Keybindings`

```text
ImageLyre.Contracts/Keybindings/
    IKeybindingMap.cs
    KeybindingEntry.cs
    KeybindingOrigin.cs
    KeybindingConflict.cs
    KeybindingConflictException.cs
    KeybindingChange.cs
```

```csharp
public enum KeybindingOrigin
{
    Default,     // 命令描述的 DefaultShortcut
    UserBound,   // 用户覆盖为某个组合键
    UserUnbound, // 用户显式解绑（默认不得回填）
}

public sealed record KeybindingEntry
{
    public required string CommandId { get; init; }
    public KeyCombination? Shortcut { get; init; }
    public KeybindingOrigin Origin { get; init; }
}

public sealed record KeybindingConflict
{
    public required KeyCombination Shortcut { get; init; }
    public required IReadOnlyList<string> CommandIds { get; init; }
}

public interface IKeybindingMap
{
    IReadOnlyList<KeybindingEntry> GetAll();
    KeybindingEntry? FindByCommand(string commandId);
    KeybindingEntry? FindByShortcut(KeyCombination shortcut);
    IReadOnlyList<KeybindingConflict> GetConflicts();

    void SetUserKeybinding(string commandId, KeyCombination shortcut);
    void UnbindUserKeybinding(string commandId);
    void ResetUserKeybinding(string commandId);

    IObservable<KeybindingChange> KeybindingsChanged { get; }
}
```

- `GetAll` 返回已注册命令的当前有效条目；`UserUnbound` 条目包含在结果中但 `Shortcut=null`；无默认且无覆盖的命令不凭空产生条目，编辑器可从命令注册表获取全集；
- `FindByShortcut` 只返回唯一有效的用户/默认绑定；若该组合键处于默认冲突中，返回 `null`，冲突由 `GetConflicts` 解释；
- `SetUserKeybinding` 只接受已注册命令；目标组合键被其他命令的生效绑定占用时抛 `KeybindingConflictException`，不修改任何条目；同一命令改绑自己的快捷键允许；
- `UnbindUserKeybinding` 写入用户解绑状态，默认值不得覆盖它；`ResetUserKeybinding` 删除覆盖，恢复命令默认；
- 默认绑定变化、命令注册/注销或覆盖变化后发出 `KeybindingsChanged`；冲突状态从快照重查，不通过事件增量猜；
- 一期不提供 `LoadDefaults` 公共入口：默认值由键表模块从命令注册表装载，避免调用方与命令描述符生成两套默认值。

### 4.2 `ImageLyre.Shell.Contracts/Keybinding`

```text
ImageLyre.Shell.Contracts/Keybinding/
    IKeyboardShortcutDispatcher.cs
    KeybindingInputContext.cs
    KeybindingInputMode.cs
    KeybindingDispatchResult.cs
    KeybindingDispatchStatus.cs
```

```csharp
public enum KeybindingInputMode
{
    Normal,
    TextInput,
    ImeComposition,
    Modal,
    CommandPalette,
}

public readonly record struct KeybindingInputContext(
    bool WindowActive,
    KeybindingInputMode Mode,
    bool IsRepeat = false);

public enum KeybindingDispatchStatus
{
    NotHandled,
    Suppressed,
    NoBinding,
    Ambiguous,
    CommandUnavailable,
    RepeatIgnored,
    Executed,
    ExecutionFailed,
}

public readonly record struct KeybindingDispatchResult(
    bool Handled,
    KeybindingDispatchStatus Status,
    string? CommandId,
    CommandResult? Result);

public interface IKeyboardShortcutDispatcher
{
    Task<KeybindingDispatchResult> DispatchAsync(
        KeyCombination shortcut,
        KeybindingInputContext context,
        CancellationToken cancellationToken = default);
}
```

- 分发器不依赖 Avalonia；Shell/窗口适配器负责把实际键盘事件转换为 `KeyCombination` 与 `KeybindingInputContext`；
- 分发器只通过 `IKeybindingMap` 查绑定、通过 `ICommandRegistry.CanExecute/ExecuteAsync` 检查与执行，不直接调用 Feature 方法；
- `WindowActive=false`、`TextInput`、`ImeComposition`、`Modal`、`CommandPalette` 返回 `Handled=false`（`Suppressed`），让文本框、输入法、模态窗口与命令面板保留原始键盘处理权；
- `Normal` 下没有绑定时 `NoBinding`/`Handled=false`；存在绑定但默认冲突时 `Ambiguous`/`Handled=true` 但不执行；命令不可用时 `CommandUnavailable`/`Handled=true`；重复按键 `RepeatIgnored`/`Handled=true` 不重复执行；
- `Executed` 由 `ExecuteAsync` 返回后产生，`Result` 保留成功、失败、取消或超时结果；`ExecuteAsync` 的注册表级异常（停止、竞态不可用）捕获为 `ExecutionFailed`/`CommandUnavailable` 并记录日志，不向键盘事件抛出；
- 分发器本身不维护快捷键的默认、覆盖或持久化，不缓存 `CanExecute` 结果；每次按键都按最新的命令目录与动作条件求值。

## 5 结构与流程

### 5.1 模块与依赖

```mermaid
flowchart LR
    CMD[ImageLyre.Module.Commands<br/>ICommandRegistry] --> KEY[ImageLyre.Module.Keybindings<br/>IKeybindingMap]
    KEY --> DSP[ImageLyre.Module.KeybindingDispatch<br/>IKeyboardShortcutDispatcher]
    CMD --> DSP
    DSP --> SHELL[Shell/窗口输入适配器]
    KEY --> STORE[专用快捷键覆盖存储]
```

- `ImageLyre.Module.Keybindings` 插件 Id `lyre.module.keybindings`，`BasePicoModule<IKeybindingMap>`；`Require<ICommandRegistry>()` + `After<ICommandRegistry>()`；订阅命令注册表的注册/注销事件，装载默认值，不直接依赖菜单/壳/Avalonia；
- `ImageLyre.Module.KeybindingDispatch` 插件 Id `lyre.module.keybindingdispatch`，`BasePicoModule<IKeyboardShortcutDispatcher>`；`Require<IKeybindingMap>()`、`Require<ICommandRegistry>()` 及对应的 `After`；
- 两个模块均使用自有 context，依赖以 `Lazy` 暴露；不通过 IoC 取键表/分发服务；
- Shell/窗口适配器是消费方，不新增第三个快捷键总控模块；它只负责把 Avalonia 的键盘事件转换为契约参数并调用分发器，把 `Handled` 反馈给事件路由；
- 键表模块停止时停止监听命令目录、关闭存储；分发模块停止时不再执行按键；Shell 停止后不再调用分发器。停止顺序与 `G-QUIESCE` 仍受 cangming 生命周期前提约束。

### 5.2 默认值装载与覆盖

- 启动后从 `ICommandRegistry.GetAllCommands(CommandSurface.All)` 收集 `DefaultShortcut`，生成默认条目；用户覆盖按 `CommandId` 叠加，默认值变化不会清除覆盖；
- 命令注册时加载其默认；命令注销时移除其默认，但保留持久化用户覆盖；命令重新出现时覆盖重新生效；孤立覆盖只留在存储中，不参与执行；
- 默认绑定冲突不使命令注册失败，不静默选一个：`GetConflicts` 列出该 `KeyCombination` 的全部冲突 `CommandId`；`FindByShortcut` 返回 `null`；分发器返回 `Ambiguous`；命令仍由命令面板/菜单访问；
- 用户设置与现有生效绑定冲突时抛异常；UI 编辑器的 Accept/撤销/Go To Conflict 属于后续设计，本期不提供静默覆盖或自动解除他人绑定；
- 用户显式解绑与恢复默认分离：前者写入 `UserUnbound`，后者删除用户覆盖；若默认绑定变化，`UserUnbound` 仍保持解绑；
- 用户覆盖优先于默认；若新注册的默认恰好落在用户已占用的组合键上，用户绑定保持有效，默认不生效并记录诊断，不改变用户配置。

### 5.3 输入上下文与分发

```mermaid
sequenceDiagram
    participant UI as Shell/窗口
    participant GATE as 输入门
    participant DSP as IKeyboardShortcutDispatcher
    participant MAP as IKeybindingMap
    participant CMD as ICommandRegistry
    UI->>GATE: KeyDown 事件
    GATE->>DSP: KeyCombination + InputContext
    DSP->>MAP: FindByShortcut
    DSP->>CMD: CanExecute
    DSP->>CMD: ExecuteAsync
    DSP-->>UI: KeybindingDispatchResult
```

- Shell 在按键事件进入命令分发前设置文本输入/IME/模态/命令面板模式；命令面板、对话框和文本框自身的按键仍由它们处理，分发器不抢占；
- 输入门不通过 `ActionConditions` 写死“当前是否是文本框”这类 UI 细节；`ActionConditions` 只表达命令的业务可用性，例如 `document.isDirty`、`selection.hasItems`、`editor.hasFocus`；
- 应用内快捷键只在主窗口激活时生效；失活窗口、重复按键、文本输入和 IME 组合均不触发命令执行；
- `CanExecute` 在查询时实时求值；键表不复制 `When`，也不把可用性缓存进 `KeybindingEntry`；
- 分发器不使用轮询或后台定时器；按键到执行是一次同步解析加命令异步执行，UI 事件不因命令长任务而阻塞线程；
- `KeybindingDispatchResult` 的 `Handled` 决定是否调用方标记事件已处理：冲突、不可用、重复按键消费按键但不执行；`Suppressed/NoBinding` 不消费，把事件留给控件。

### 5.4 持久化与存储

- 建议采用专用版本化存储 `shortcuts.toml`（键表模块内部 `IKeybindingStore`），路径与现有用户数据目录一致，测试通过上下文注入临时路径；
- 存储只保存用户覆盖与用户解绑，不保存默认值、命令描述符或可用性；默认值以命令注册表为唯一来源；
- 格式至少包含版本与按命令的覆盖记录，使用 TOML 数组/引号键避免命令 Id 中的点与 TOML 层级冲突；具体字段名由实现计划确定；
- 加载失败、文件损坏或未知版本时记录诊断并使用默认值，不阻塞应用启动；写入采用同目录临时文件加原子替换，写入失败不改变内存状态、不发出变更事件；
- 本期不做命名快捷键集合、导入/导出、HTML Summary；这些是后续编辑器/集合设计，不与本设计的单用户覆盖混为一谈；
- 不采用 `IPreferencesService` 按命令写动态键；若将来要放入 preference 文件，需先解决动态键/类型与集合结构，不静默改成字符串 blob。

### 5.5 事件与线程

- `KeybindingsChanged` 是 BCL `IObservable<KeybindingChange>` 热流、无回放；`KeybindingChange` 至少区分默认重载、用户绑定、用户解绑、恢复默认；
- 变更事件不承诺 UI 线程，Shell/编辑器消费者自行调度；订阅方异常隔离，不调用 `OnError`，不向写入方抛回；
- 查询方法返回快照；消费者收到事件后重新查 `GetAll`/`GetConflicts`，不从事件序列推导完整状态；
- 命令注册表的注册/注销事件与键表变化保持因果关系：命令默认装载完成后再发布对应键表变化；分发器按键时按最新快照查询，不依赖事件到达时序。

## 6 冲突与生命周期规则

1. **默认冲突**：多个命令的 `DefaultShortcut` 相同；不判插件失败，不静默选一个；`GetConflicts` 报告所有相关命令，`FindByShortcut=null`，分发器 `Ambiguous`；用户可通过覆盖解决，命令面板仍可达；
2. **用户冲突**：用户设置到已占用组合键时 `SetUserKeybinding` 抛出带冲突命令信息的异常，键表不变；编辑器若需要“替换旧占用”必须作为后续原子编辑流程单独设计；
3. **命令注销**：移除默认绑定，保留持久化覆盖；已生效的键表变化触发通知；命令重新注册时覆盖重新应用；
4. **默认变更**：用户覆盖保持；若默认冲突出现，按默认冲突规则处理；
5. **命令不可用**：键表仍可有绑定；分发时 `CanExecute=false` 返回 `CommandUnavailable` 并消费按键；不把键表项删除；
6. **应用停止**：键表停止监听命令目录和存储；分发器停止执行；不取消命令已经开始的执行（命令生命周期由插件负责）；不把系统级全局热键纳入本契约。

## 7 备选方案与取舍

| 方案 | 结论 | 理由 |
| :--- | :--- | :--- |
| 直接复制 cangming `InMemoryKeybindingMap` | 不采用 | 缺少默认冲突、上下文、分发器、焦点门与无覆盖状态；只能作为参考 |
| 使用 `KeyChord` 多段序列作为第一期 | 不采用 | 需要前缀状态机与超时提示；图像分析任务没有先看到消费者，PS 的官方模型也不以 leader 序列为中心 |
| 键表项自带 `When` | 不采用（第一期） | 命令已有 `When`/`CanExecute`；重复条件会形成两个事实源；焦点/输入细节由分发器门处理 |
| 同一组合键按上下文多绑定 | 暂不做 | 需要工具/面板/编辑器范围定义；当前没有真实工具消费者，先以输入门和命令可用性闭合 |
| 使用 `IHotkeyManager` 作为命令快捷键入口 | 不采用 | 它只注册组合键→回调，不能表达命令身份、覆盖、冲突和上下文；命令快捷键需要统一分发器 |
| 使用 `IPreferencesService` 的每命令 `shortcuts.<CommandId>` | 不采用 | `PreferenceKey` 禁止点号、生产服务不允许运行期新增键；动态命令集合无法逐条声明 |
| 编辑器、集合、导入导出一并进入 T03 | 不采用 | 核心契约/存储/分发不完成时先做 UI 会把键表语义固化在界面流程里；拆出后续任务更可验收 |
| 不做覆盖存储，只在内存中保存 | 不采用 | 重启后用户配置丢失；与可恢复的用户体验冲突 |

## 8 对 PLAN-0008 的影响与实施分期

- 原 T03 的 `IKeybindingMap` 以 cangming 为参考，并包含 `IHotkeyManager` 与 Preference 覆盖；本设计改为 **ImageLyre 自有键表契约 + 分发契约 + 专用存储**，不采用 cangming `IHotkeyManager` 作为命令快捷键入口；实现计划需在评审通过后重写 T03 的范围和验收；
- 建议实现拆成三张串行卡：
  1. 键表契约、`ImageLyre.Module.Keybindings`、默认装载、覆盖/解绑、冲突、持久化与测试；
  2. 分发契约、`ImageLyre.Module.KeybindingDispatch`、输入上下文/焦点门、命令执行与测试；
  3. Shell 窗口适配器接入、菜单 Gesture 读取与 T02b 的菜单迁移衔接；菜单迁移仍由 T02b 单独承担；
- 编辑器、集合/导入导出、多段序列、工具/面板范围、全局热键另立设计/任务，不在本设计的验收中；
- 如果作者选择把覆盖放进 Preference 文件，必须先确定单一隐藏表结构与迁移方案；不能把本设计的专用存储偷偷改成 per-command preference key。

## 9 待评审问题

1. 第一期是否确认只支持单段 `KeyCombination`，把多段 `KeyChord` 推迟；这会让 `KeybindingEntry` 不包含 cangming `KeyChord`。
2. 是否确认不引入 `IHotkeyManager`/`IGlobalHotkeyManager`，以 `IKeyboardShortcutDispatcher` 为命令快捷键唯一分发面。
3. 用户覆盖存储是否采用专用 `shortcuts.toml`；若坚持 Preference，是否接受单一隐藏 `shortcuts` 表/字符串及其迁移成本。
4. 默认冲突时“不执行、保留诊断、命令面板可达”的策略是否接受；还是要求把冲突当作插件启动失败。
5. 用户冲突是否只提供确定性异常和冲突查询，Accept/撤销/Go To Conflict 留给后续编辑器；是否要求在 T03 就提供原子 `Replace` API。
6. 文本输入、IME、模态窗口、命令面板统一抑制全局快捷键的规则是否接受；是否需要某些“始终允许”的例外（如全局命令面板打开键）。
7. 是否确认第一期不做工具/面板/任务空间范围与同 Chord 多绑定；后续由编辑器和工具系统设计评估。
8. 是否同意第一期把存储、分发和 Shell 接入拆成三张串行卡，不在同一任务里交付编辑器 UI。
