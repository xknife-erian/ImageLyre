# DESIGN-0007：快捷键与键表系统

| 版本 | 日期 | 状态 | 作者 | 说明 |
| :--- | :--- | :--- | :--- | :--- |
| 0.1 | 2026-12-16 | 历史 | lukan | 初稿：单段组合键、默认+用户覆盖/解绑、默认冲突诊断、输入门、专用存储；未采用 cangming `IHotkeyManager` |
| 0.2 | 2026-12-16 | 历史 | lukan | 五视角首轮评审处置：同步解析/异步执行拆分；焦点与输入门分层；绑定 scope、工具/面板扩展、预设与 ImageJ 承载；冲突状态/原子替换/整组重置；存储失败保护与生命周期；平台与结构化持久化 |
| 0.3 | 2026-12-16 | 待评审 | lukan | 二轮评审处置：删除未定义的 `OptionalPrimaryModifier`；文本输入按文本键/功能键分类；补 Canvas 内联文本编辑；存储只读状态/异常与恢复路径；scope 候选不回退；菜单显示规则与反馈依赖；ImageJ 映射/对照表绑定独立任务；明确每命令单绑定限制 |
| 0.4 | 2026-12-16 | 历史 | lukan | 三轮评审处置：只读降级不加载任何用户覆盖、整份语义无效文件不部分加载；补 `WindowActive=false` 的 Suppressed 规则与测试 |
| 1.0 | 2026-12-16 | 历史 | lukan | 0.4 经键表平台架构、运行时可靠性、交互/可访问性、ImageJ 高级用户、Photoshop 高级用户五视角全部接受后定稿；内容与 0.4 一致 |
| 1.1 | 2026-12-16 | 已评审定稿 | lukan | 轻量命名修订：Lyre 键表契约 `IKeybindingMap` 定名 `IKeybindingService`；命名复核通过，`ShadowedByCommandId`、`KeybindingStoreReadOnlyException`、`FindEffectiveByShortcut` 统一；行为与边界不变，cangming 参考名保留 |
| 1.2 | 2026-12-16 | 已评审 | lukan | 命名修订：基础键盘数据命名空间 `ImageLyre.Contracts.Input` 改为 `ImageLyre.Contracts.Keyboard`，目录 `Input/` 改为 `Keyboard/`；仅改命名空间与目录，类型名、语义、行为与验收标准不变 |

## 1 目标与范围

本设计把分析中“Photoshop 级快捷键系统”的结论落成 ImageLyre 的第一期核心链路：以 `ICommandRegistry` 为唯一命令目录，键表从当前预设的命令默认值装载，允许用户覆盖或显式解绑，检测并解释冲突，按键经输入门和命令可用性检查后执行；用户覆盖由键表模块持久化，并订阅命令目录变化。

本期不实现：快捷键编辑器 UI、用户自定义命名集合、导入/导出、HTML Summary、多段 `KeyChord` 序列、系统级全局热键。**工具/面板/模态/命令面板的 scope、绑定模型和冲突规则必须在契约中定型，避免后续工具系统落地时破坏性改契约**；工具系统本身与快捷键编辑器仍可后置。本期每命令在每个 scope 只允许一条绑定，多快捷键/别名与 ImageJ `&` 多物理键语义是已知限制，见 D19。

本设计不引用 cangming `IKeybindingMap` 作为实现依赖；ImageLyre 先完成自建契约与实现，之后由作者按差异清单升级回 cangming。

## 2 决策摘要

| 编号 | 决策 |
| :--- | :--- |
| D1 | 第一期执行单位仍是单段 `KeyCombination`；`KeyChord` 多段序列不在本期，契约不声称已支持 |
| D2 | 键表以 `CommandId` 为身份；默认值来自当前预设下的 `CommandDescriptor.DefaultShortcut` 或内建预设施加，用户只存覆盖/解绑 |
| D3 | 键表契约与分发契约在 `ImageLyre.Shell.Contracts/Keybinding`；`KeyCombination`/`KeybindingScope` 在基础 `Keyboard`；`CommandDescriptor` 增加可选 `DefaultShortcutScope`（默认 Global，属于 T03 的增量契约） |
| D4 | 不引入 cangming `IHotkeyManager`/`IGlobalHotkeyManager` 作为命令快捷键入口；命令快捷键由 `IKeyboardShortcutDispatcher` 统一解析与执行 |
| D5 | 分发拆成同步 `Resolve` 与异步 `ExecuteAsync`：Shell 在按键同步路由阶段拿 `Handled`，命令结果不阻塞键盘事件 |
| D6 | 输入上下文由 `WindowActive`、`FocusScope`、`IsImeComposing` 等正交字段组成；焦点控件先处理按键，未处理才进入分发器；文本输入/IME 只抑制文本与编辑类无命令修饰键，功能键与带 Control/Alt/Windows 的命令仍可分发 |
| D7 | 绑定带 `KeybindingScope`：Global、Canvas、Panel、TextInput、Modal、CommandPalette；Canvas/Panel 只在本 scope 无绑定候选时回退 Global，本 scope 有绑定但命令不可用或冲突时不回退；Modal/CommandPalette 不回退 Global |
| D8 | 同一 Chord 同 scope 只允许一个生效绑定；默认冲突进入诊断且不可执行；用户设置冲突抛异常；提供原子 `ReplaceUserKeybinding`、`ResetAllUserKeybindings` 与预检/冲突信息，不静默覆盖 |
| D9 | 绑定状态区分 Default、UserBound、UserUnbound；默认被用户覆盖压制时显式记为 Shadowed；显式解绑与恢复默认分离 |
| D10 | 增加内建预设身份 `lyre.default`、`lyre.imagej` 与每预设用户覆盖；`lyre.imagej` 使用精确 `KeyCombination` 匹配；ImageJ 的可选 Ctrl、`&` 多键、宏/toolset 导入不在本期，完整兼容映射与 IX-13 对照表绑定 T03b 任务 |
| D11 | 命令面板打开/搜索、最近命令是正式命令/功能，不硬编码在 Shell；默认 `Ctrl+K` 由命令注册，ImageJ 预设可映射其兼容键；`Keywords` 支持旧菜单名搜索 |
| D12 | 用户覆盖使用键表模块自己的版本化 `shortcuts.toml` 与内部 `IKeybindingStore`；不按命令写 `IPreferencesService` 动态键，也不宣称可原样复用 `IPreferencesService` 存储 |
| D13 | 存储采用串行提交：校验、写盘成功后提交内存、锁外发事件；损坏/未知版本/读取失败保留原文件并进入只读降级，不允许下一次保存静默覆盖；写失败不改变内存、不发事件 |
| D14 | 键表与分发契约继承 DESIGN-0006 的线程/停止语义：任意线程可查询、写入受串行化；停止后不再写、不再分发；订阅与在途回调按停止预算等待；不解决 G-QUIESCE |
| D15 | 键表不保存 `When`，不复制命令可用性；分发器每次按键重新调用 `CanExecute`，KeybindingEntry 不缓存可用性 |
| D16 | 重复按键不统一忽略：操作系统重复事件按正常按键进入分发，命令自行处理重复/单飞/取消（遵循 DESIGN-0006）；本期不新增重复策略字段或重复来源标记，接受这一限制 |
| D17 | 多段序列、用户自定义集合、编辑器 UI、导入导出、HTML Summary、全局热键、Actions/宏快捷键另立任务；本期不预先引入其执行复杂度 |
| D18 | 键表事件为 BCL `IObservable<KeybindingChange>`，热流无回放，订阅异常隔离，不承诺 UI 线程；消费者按快照重查，不复用 cangming `Subject<Unit>` 形状 |
| D19 | 每命令每 scope 一条绑定是第一期契约边界；同一命令多快捷键、`&` 多物理键别名、主/副快捷键不进入本期，后续引入需以绑定标识/绑定列表演进并单独评审 |
| D20 | 存储暴露 `StoreStatus`（Writable/ReadOnly）与备份路径；只读状态下所有变更接口抛 `KeybindingStoreReadOnlyException`，查询使用内置默认且不加载任何用户覆盖；原文件保留，修复/移除文件后重启恢复，编辑器恢复入口后置 |
| D21 | 菜单/命令面板只展示 `Status=Effective` 的快捷键；`Unbound` 不显示，Shadowed/Conflict 不显示可执行手势；刷新由 `KeybindingsChanged`、预设切换和语言切换驱动；冲突/降级的产品反馈由 T02b 与反馈能力承接，T03 提供状态与诊断，不假装已有 UI |
| D22 | `lyre.imagej` 的映射是覆盖式默认：有 ImageJ 映射的命令用映射，无映射的命令回退 `CommandDescriptor.DefaultShortcut`，两者都没有则不绑定；映射与对照表在 T03b 补齐并绑定 IX-13 验收 |
| D23 | 存储文件存在解析、版本、语义或读取错误时整份用户覆盖不进入执行面；不部分加载、不挑选冲突覆盖，当前预设回到 `lyre.default`，进入只读状态并保留原文件 |
| D24 | `WindowActive=false` 时 `Resolve` 在输入门第一步返回 `Suppressed`、`Handled=false`，不消费按键，`ExecuteAsync` 不执行；窗口切换中的按键不得误触发命令 |

## 3 现有约束与契约归属

### 3.1 命令目录与输入数据

- `ICommandRegistry` 提供命令注册/注销、`CommandDescriptor.DefaultShortcut`、`CanExecute`、`ExecuteAsync`、`AvailableCommandsChanged`；
- `KeyCombination`、`KeyCode`、`ModifierKeys` 已在 `ImageLyre.Contracts/Keyboard`；本期增加 `KeybindingScope`（纯数据枚举，和键数据同属基础层）；
- `CommandDescriptor` 新增可选 `KeybindingScope DefaultShortcutScope { get; init; } = KeybindingScope.Global`，用于工具/面板命令声明默认绑定范围；该字段是 `DESIGN-0006` 的增量修订，T03 开工前先回写 0006 与实施计划；
- 键表默认值来源只取 `CommandSurface.User` 的命令；`Automation`-only 命令不因 `DefaultShortcut` 进入 UI 键盘表；
- 键表不复制 `When`；命令可用性由 `ICommandRegistry.CanExecute` 在分发时统一判断；因此 `ImageLyre.Module.Keybindings` 只依赖命令注册表，不依赖动作条件服务的键表副本。

### 3.2 归属与模块

```text
ImageLyre.Contracts/Keyboard/KeybindingScope.cs
ImageLyre.Contracts/Commands/CommandDescriptor.cs（增量字段）

ImageLyre.Shell.Contracts/Keybinding/
    IKeybindingService.cs
    KeybindingEntry.cs
    KeybindingOrigin.cs
    KeybindingStatus.cs
    KeybindingPreset.cs
    KeybindingConflict.cs
    KeybindingConflictException.cs
    KeybindingReplacement.cs
    KeybindingChange.cs
    KeybindingStoreStatus.cs
    KeybindingStoreReadOnlyException.cs
    KeybindingStoreException.cs
    IKeyboardShortcutDispatcher.cs
    KeybindingInputContext.cs
    KeybindingResolution.cs
    KeybindingResolutionStatus.cs
    KeybindingDispatchResult.cs
    KeybindingDispatchStatus.cs
```

- 键表/分发契约放 `ImageLyre.Shell.Contracts` 与 `DESIGN-0006`/`PLAN-0008` 的归属一致；基础层只保留与命令描述符共用的 `KeybindingScope` 键数据；
- `ImageLyre.Module.Keybindings` 提供 `IKeybindingService`；`ImageLyre.Module.KeybindingDispatch` 提供 `IKeyboardShortcutDispatcher`；一契约一模块，均无 Avalonia 引用；
- `IKeybindingService` 需要 `ICommandRegistry` 装载默认值和观察注册/注销；`IKeyboardShortcutDispatcher` 需要 `IKeybindingService` 与 `ICommandRegistry`；模块用 `Require + After` 声明，context 以 `Lazy` 暴露；
- 不使用 cangming `IHotkeyManager` 作为入口；`IGlobalHotkeyManager` 与系统级热键另行设计。Shell 窗口只做输入事件转换、调用同步解析并启动异步执行；
- 本期不采用 `ILocalizationService` 作为键表依赖；快捷键显示文本/本地化由菜单/设置 UI 在消费侧解析 `KeyCombination`（显示格式与存储分离）。

### 3.3 与 cangming 的差异

Lyre 的键表与 cangming `IKeybindingMap` 不是直接替换关系：本期新增 scope、预设、用户解绑、冲突状态、原子替换、整组重置、专用存储与两阶段分发；cangming 后续升级需按差异清单重新设计或适配，不能把 `InMemoryKeybindingMap` 直接搬回。`KeyChord` 本期不进入 Lyre 键表，cangming 如保留多段 `KeyChord` 应作为独立版本差异评估。

## 4 键表契约

### 4.1 类型

```csharp
public enum KeybindingScope
{
    Global,          // 应用级菜单、命令面板打开等
    Canvas,          // 图像画布与工具动作；单键工具快捷键通常在此
    Panel,           // 当前面板/结果表等面板命令
    TextInput,       // 显式允许在文本输入中使用的单键/弱修饰键绑定
    Modal,           // 模态窗口自有范围
    CommandPalette,  // 命令面板自有范围
}

public enum KeybindingOrigin { Default, UserBound, UserUnbound }
public enum KeybindingStatus { Effective, Unbound, Shadowed, Conflict }

public sealed record KeybindingEntry
{
    public required string CommandId { get; init; }
    public KeyCombination? Shortcut { get; init; }
    public KeybindingScope Scope { get; init; }
    public KeybindingOrigin Origin { get; init; }
    public KeybindingStatus Status { get; init; }
    public string? ShadowedByCommandId { get; init; } // Shadowed 时指向用户绑定命令
}

public sealed record KeybindingPreset(
    string Id,
    string TitleKey,
    bool IsBuiltIn);

public sealed record KeybindingConflict(
    KeyCombination Shortcut,
    KeybindingScope Scope,
    IReadOnlyList<string> CommandIds);

public sealed record KeybindingReplacement(
    string CommandId,
    KeyCombination Shortcut,
    IReadOnlyList<string> ReplacedCommandIds);

public sealed class KeybindingConflictException : Exception
{
    public required KeybindingConflict Conflict { get; init; }
}

public enum KeybindingStoreState { Writable, ReadOnly }

public sealed record KeybindingStoreStatus(
    KeybindingStoreState State,
    string? DiagnosticCode,
    string? BackupPath);

public sealed class KeybindingStoreException : Exception
{
    public string? DiagnosticCode { get; init; }
}

public sealed class KeybindingStoreReadOnlyException : Exception
{
    public string? DiagnosticCode { get; init; }
}

public enum KeybindingChangeKind
{
    PresetChanged,
    DefaultsReloaded,
    UserBindingChanged,
    UserBindingRemoved,
    BindingReset,
    AllUserBindingsReset,
}

public readonly record struct KeybindingChange(
    KeybindingChangeKind Kind,
    string? CommandId,
    string? PresetId);
```

- `KeybindingEntry` 的 `Status`：`Effective` 为实际生效；`Unbound` 为用户显式解绑；`Shadowed` 表示默认绑定被其他命令的用户绑定压制，`ShadowedByCommandId` 指向压制者；`Conflict` 表示同 scope 的默认冲突，不参与执行；
- `KeybindingScope` 属于命令/绑定元数据，不属于用户可改字段；`CommandDescriptor.DefaultShortcutScope` 决定命令默认范围，用户覆盖沿用命令范围；
- `GetAll` 返回当前预设下所有有默认或用户覆盖的命令条目，包含 Shadowed/Conflict/Unbound；`FindByCommand` 返回对应条目；`FindEffectiveByShortcut` 只返回 Effective 条目，且在默认冲突/被压制等无法唯一执行时返回 `null`；
- 默认冲突的 `CommandIds` 包含同 scope 全部默认绑定命令；被用户绑定压制不是 `GetConflicts` 的冲突（由 `Status=Shadowed` 表达）；
- 每命令每 scope 只有一条绑定；`KeybindingEntry` 不引入绑定标识或列表，D19 的后续演进视为契约版本变更；
- `StoreStatus` 为 `ReadOnly` 时保存原文件位置、诊断码与可选备份路径；`BackupPath` 为空表示只读保护但无额外备份副本，原文件仍在原路径。

### 4.2 预设、默认与状态

- 内建预设 `lyre.default`：默认值来自命令默认描述符；`lyre.imagej`：ImageJ 兼容键位承载，使用精确 `KeyCombination` 匹配；
- `lyre.imagej` 的映射是覆盖式：有 ImageJ 映射的命令使用映射，无映射的命令回退 `CommandDescriptor.DefaultShortcut`，两者都没有则不绑定；映射缺失不导致预设不可用；
- 用户覆盖按预设隔离保存：在当前预设下设置/解绑只影响该预设的用户层；切换预设保留各预设的用户覆盖；`CurrentPresetId` 持久化；
- 当前预设的用户覆盖优先于预设默认；默认/预设值更新不清除用户覆盖；用户显式解绑保持解绑；
- 命令注销只移除该命令的默认/预设默认；持久化用户覆盖保留；命令重新注册后覆盖重新生效；孤儿覆盖不进入 `GetAll` 执行面，但保留在存储中并记录诊断，后续编辑器可清理；
- 默认绑定与用户绑定同 scope 相撞时，用户绑定有效，默认条目标 `Shadowed`，日志/诊断 `LYRE-KEY-003`；默认/默认同 scope 相撞时双方 `Conflict`，`GetConflicts` 返回，`FindEffectiveByShortcut` 不返回，日志 `LYRE-KEY-001`；
- `lyre.imagej` 的映射与 IX-13 对照表作为 T03b 任务完成；T03 核心只验证预设切换、每预设覆盖隔离与映射回退机制；StartupMacros/toolset、`&` 多物理键、可选 Ctrl 行为明确不在本期，迁移对照需列出差异；
- 预设映射变化和命令默认重载同样触发键表变化；已存在的用户覆盖不被预设变化清除。

### 4.3 接口

```csharp
public interface IKeybindingService
{
    IReadOnlyList<KeybindingEntry> GetAll();
    KeybindingEntry? FindByCommand(string commandId);
    KeybindingEntry? FindEffectiveByShortcut(KeyCombination shortcut, KeybindingScope focusScope = KeybindingScope.Global);
    IReadOnlyList<KeybindingConflict> GetConflicts();
    KeybindingStoreStatus StoreStatus { get; }

    IReadOnlyList<KeybindingPreset> GetPresets();
    string CurrentPresetId { get; }
    void SwitchPreset(string presetId);

    void SetUserKeybinding(string commandId, KeyCombination shortcut);
    void UnbindUserKeybinding(string commandId);
    void ResetUserKeybinding(string commandId);
    KeybindingReplacement ReplaceUserKeybinding(string commandId, KeyCombination shortcut);
    void ResetAllUserKeybindings();

    IObservable<KeybindingChange> KeybindingsChanged { get; }
}
```

- `SetUserKeybinding`：目标命令未知或非法抛 `ArgumentException`；目标组合键在当前预设同一 scope 被其他命令的生效绑定占用时抛 `KeybindingConflictException`，不修改任何条目；
- `ReplaceUserKeybinding`：原子地把目标命令设为该 Chord、把同 scope 内占用该 Chord 的其他生效命令写成用户解绑，返回被替换的命令 Id；写盘失败或参数非法时全部不生效；供后续编辑器的 Accept/Go To Conflict 使用，编辑器仍负责自己的 Undo/取消快照；
- `UnbindUserKeybinding` 写入 `UserUnbound`；`ResetUserKeybinding` 删除当前预设下该命令的用户覆盖并恢复默认；`ResetAllUserKeybindings` 清除当前预设全部用户覆盖；
- `SwitchPreset` 切换当前预设并持久化 `current_preset`；切换本身不修改用户覆盖；若切换导致默认冲突，按 D8 处理并记录诊断；
- `FindEffectiveByShortcut` 按 focusScope 解析：Canvas/Panel 先在本 scope 找候选，只有本 scope 没有绑定候选（无条目、无冲突）时才回退 Global；本 scope 存在绑定但命令后续不可用或存在冲突时不回退；Modal/CommandPalette 只找本 scope；TextInput 先找本 scope，再按输入规则处理 Global；解析失败/冲突/不可唯一时返回 null；
- 只读降级状态下 `SetUserKeybinding`、`UnbindUserKeybinding`、`ResetUserKeybinding`、`ReplaceUserKeybinding`、`ResetAllUserKeybindings`、`SwitchPreset` 均抛 `KeybindingStoreReadOnlyException`，不修改内存；查询使用内置默认预设且不加载任何用户覆盖，`StoreStatus.State=ReadOnly`；
- 写盘失败抛 `KeybindingStoreException`，不修改内存、不发事件；冲突检查失败抛 `KeybindingConflictException`，不做部分提交；
- 所有变更先完成校验与持久化，再提交内存并发出 `KeybindingsChanged`；默认重载、预设切换、用户设置、解绑、重置分别发出对应 `KeybindingChangeKind`；
- 事件流为 BCL `IObservable<KeybindingChange>`，热流无回放、无 UI 线程承诺、订阅异常隔离；`KeybindingChange` 至少携带 `Kind`、`CommandId`、`PresetId`；消费者按 `GetAll`/`GetConflicts`/`StoreStatus` 快照重查；
- 服务停止后，查询返回最后快照，写入/切换/重置安全无操作且不抛异常；已开始的存储提交在停止预算内等待，超时按 DESIGN-0006 停止语义处理；不再推送事件。

## 5 分发契约与输入门

### 5.1 类型

```csharp
public readonly record struct KeybindingInputContext(
    bool WindowActive,
    KeybindingScope FocusScope,
    bool IsImeComposing);

public enum KeybindingResolutionStatus
{
    NotHandled,
    Suppressed,
    NoBinding,
    Ambiguous,
    CommandUnavailable,
    Ready,
}

public readonly record struct KeybindingResolution(
    bool Handled,
    KeybindingResolutionStatus Status,
    string? CommandId,
    KeybindingScope? Scope,
    KeybindingConflict? Conflict);

public enum KeybindingDispatchStatus
{
    Executed,
    CommandUnavailable,
    ExecutionFailed,
    Canceled,
}

public readonly record struct KeybindingDispatchResult(
    KeybindingDispatchStatus Status,
    string? CommandId,
    CommandResult? Result);

public interface IKeyboardShortcutDispatcher
{
    KeybindingResolution Resolve(
        KeyCombination shortcut,
        KeybindingInputContext context);

    Task<KeybindingDispatchResult> ExecuteAsync(
        KeybindingResolution resolution,
        CancellationToken cancellationToken = default);
}
```

### 5.2 同步解析、异步执行

- `Resolve` 在 KeyDown 路由中同步完成：输入门、scope 查找、`ICommandRegistry.CanExecute` 检查；`Handled=true` 只在 `Status=Ready` 时成立，Shell 可以立即设置 `e.Handled`，不需要等命令执行完成；
- `ExecuteAsync` 只在 `Ready` 的 resolution 上调用，执行 `ICommandRegistry.ExecuteAsync`；Shell 在设置 `Handled` 后异步发起执行，`KeybindingDispatchResult` 通过命令/通知反馈消费，不阻塞键盘事件路由；
- `CommandUnavailable` 表示解析时 `CanExecute=false`；`Ambiguous` 表示默认冲突；两者 `Handled=false`，事件交给焦点控件或继续传播，同时保留冲突状态供菜单/诊断/后续编辑器使用；
- `NotHandled`/`NoBinding`/`Suppressed` 均不消费；`Ready` 才消费并执行；`ExecuteAsync` 遇到命令停止、注销竞态或返回异常，映射为 `CommandUnavailable`/`ExecutionFailed`，不把异常抛给键盘事件；`OperationCanceledException` 在调用方令牌取消时映射为 `Canceled`；
- 分发器不缓存 `CanExecute`、不合并重复命令、不决定单飞；长任务、重复执行、取消和单实例行为遵循 `DESIGN-0006` 的命令实现责任；本期不向命令传递自动重复来源标记，命令需依靠自身状态/节流/`CanExecute` 处理；
- 分发器无状态持久化，只依赖 `IKeybindingService`、`ICommandRegistry` 与传入上下文；可由 Shell 多线程调用，但同一窗口事件由 UI 线程串行调用。

### 5.3 焦点与输入规则

```mermaid
flowchart TD
    A[Focused control KeyDown] --> B{Control handled?}
    B -- 是 --> C[交给控件处理]
    B -- 否 --> D[Shell 生成 InputContext 调 Resolve]
    D --> E{WindowActive / scope / IME}
    E -- Suppressed --> F[不消费, 留给控件/系统]
    E -- 可解析 --> G[FindEffectiveByShortcut]
    G --> H{CanExecute}
    H -- 否 --> I[CommandUnavailable, 不消费]
    H -- 是 --> J[Ready, Shell 设置 Handled 并异步 ExecuteAsync]
    J --> K[命令结果进入反馈/诊断]
```

- **焦点控件先处理**：Shell/UI 适配器必须先让文本框、按钮、列表、组合框等焦点控件处理键盘事件；只有控件未处理的事件才进入分发器。这样文本编辑、按钮空格/Enter、列表方向键、剪贴板文本编辑不会被全局单键抢占；
- **窗口失活**：`WindowActive=false` 时 `Resolve` 在输入门第一步返回 `Suppressed`、`Handled=false`，不消费按键，`ExecuteAsync` 不执行；窗口切换中的按键不得误触发命令；
- **文本输入**：`FocusScope=TextInput` 或 `IsImeComposing=true` 时，分发器抑制文本与编辑类的无命令修饰键：可打印字符（字母、数字、标点及其 Shift 变体）、Space、Enter、Backspace、Delete、方向键、Home/End/PageUp/PageDown；`F1`–`F12` 等功能键不被抑制，带 Control/Alt/Windows 的应用命令（`Ctrl+S`、`Ctrl+O`、`Ctrl+K` 等）在控件未处理后仍可分发；`TextInput` scope 的显式绑定优先于默认抑制；`AltGr` 产生字符时由平台适配层按文本输入处理；
- **画布内联文本**：画布上的文本工具、ROI 标签、图上就地输入或数值编辑进入活动状态时，画布编辑器/Shell 必须把 `FocusScope` 设为 `TextInput`（可同时置 `IsImeComposing`）；退出内联编辑后恢复 `Canvas`。该状态由拥有文本编辑器的 UI 适配器维护，不能只靠焦点元素类型推断；
- **Canvas/Panel**：先查找本 scope 绑定，本 scope 没有绑定候选时才回退 Global；本 scope 有绑定但 `CanExecute=false` 或处于默认冲突时，不继续回退 Global；Canvas 上单键工具快捷键通过 Canvas scope 表达；Panel 上的单键绑定只在其 scope 生效；同一个 Chord 可在 Canvas 与 Global 各有不同命令，Canvas 绑定优先；
- **Modal/CommandPalette**：只查找本 scope，不回退 Global；模态窗口或命令面板自己负责其内部键；全局打开命令面板的命令在进入面板前以 Global 分发；面板打开后由 CommandPalette scope/面板自身处理导航与关闭；
- **重复按键**：不统一忽略；重复 key 事件按普通解析规则执行，命令自行处理单飞、节流或连续操作（例如缩放、撤销、切片）；不引入 `RepeatIgnored`，也不向命令传递自动重复来源标记（D16）；
- **不可用/冲突**：`CommandUnavailable`/`Ambiguous` 不消费按键；Shell 可以展示状态/诊断；T03 至少提供可查询冲突、`StoreStatus` 与诊断码，产品级非模态反馈由 T02b/反馈能力承接，不能把日志当作完整用户反馈；
- **命令面板/搜索/最近命令**：打开/切换命令面板、最近命令是正式命令或由命令面板 Feature 注册的动作，默认键由命令注册表/键表给出，不在 Shell 硬编码；搜索匹配 `CommandDescriptor.Keywords`，用于旧菜单名；ImageJ 预设可为其提供兼容键。

### 5.4 消费方展示与刷新

- 菜单、工具条和命令面板只根据 `Status=Effective` 的条目显示快捷键手势；`GetAll` 中 `Unbound` 不显示快捷键，`Shadowed` 和 `Conflict` 不显示可执行手势；后续编辑器可以显示冲突/压制标记，但消费方不得直接把 `Shortcut` 当作生效手势；
- 菜单/命令面板的快捷键显示必须来自 `IKeybindingService`；`Gesture` 的刷新由 `KeybindingsChanged`、预设切换和语言切换驱动；菜单构建不能硬编码或缓存旧手势；
- 冲突、只读降级与不可用状态的用户可见反馈属于菜单/反馈消费方；T02b 必须承接菜单/命令面板显示规则，T03 提供数据与诊断；若 T02b 暂未交付，相关可见反馈登记为正式依赖而不是默认满足；
- 命令面板打开/搜索、最近命令的默认键与 ImageJ 兼容键同样是正式绑定，参与冲突检测；Shell 不保留“永远有效”的硬编码例外；
- 快捷键显示文本由 UI 根据平台与语言格式化，键表不存显示字符串。

### 5.5 平台与持久化语义

- `KeyCombination` 采用逻辑 `KeyCode` + `ModifierKeys`；平台适配层负责把 macOS Command 映射为 `Control`、Option 映射为 `Alt`，Windows/Super 映射为 `Windows`；修改 `ModifierKeys` 注释中互相矛盾的映射说明，形成唯一平台表。AltGr 产生字符时按文本输入处理，不当作应用快捷键；
- 数字小键盘使用独立 `KeyCode.NumPad*`，不与主键盘数字合并；大小写由 Shift/`KeyCode` 组合表达，不依赖字符大小写；非 QWERTY 布局由平台适配层解析为 KeyCode，需在验收中覆盖中文 IME、非 QWERTY、AltGr 与数字小键盘；
- 存储/解析不使用 `KeyCombination.ToString`（其对 `+`、`NumPadAdd` 等有歧义）；`shortcuts.toml` 使用结构化字段（键枚举名、修饰键枚举名、scope、preset），显示文本由 UI 按平台/语言格式化；
- 快捷键显示格式与存储分离；菜单、命令面板与快捷键编辑器显示平台化符号（Ctrl/Cmd 等）时由 UI 层处理，键表不保存本地化字符串。

## 6 存储、生命周期与失败处理

### 6.1 专用存储

- 路径采用与首选项一致的 `%APPDATA%/ImageLyre/shortcuts.toml`；模块通过内部 `IKeybindingStore` 与可注入路径测试；
- 存储 schema 至少包含版本、`current_preset`、按预设的覆盖数组（命令 Id、键、修饰键、scope、状态 Bound/Unbound）；不保存默认值、显示文本、命令描述符或可用性；
- 加载前已完成语义校验：重复记录、同 scope 同一 Chord 的用户覆盖冲突、非法键组合均视为整份文件语义无效；整份文件不加载用户覆盖，不部分采用有效记录，按 6.2 进入只读降级；
- 变更串行：校验、生成新快照、写临时文件并 `Flush(true)`、原子替换、提交内存、锁外发事件；同一时刻只有一个提交者；
- 写失败抛 `KeybindingStoreException`，内存/事件不变；并发写者按提交队列排序；停止时拒绝新写，等待当前提交并在总预算内 flush，超时按 DESIGN-0006 D16 的停止语义处理；
- 本期不做用户自定义命名集合、导入导出与 HTML Summary；`lyre.imagej` 的内容是内建预设表，完整映射与对照表由 T03b 维护。

### 6.2 加载失败、只读状态与备份

- 文件缺失按空覆盖、当前预设置默认处理；解析错误、未知版本、语义冲突或读取失败时，**不得把原文件当成默认状态并在下一次保存中覆盖**；
- 失败分支保持原路径原文件不变，进入只读状态：`StoreStatus.State=ReadOnly`，`DiagnosticCode` 记录 `LYRE-KEY-005`，能生成备份时把备份路径放入 `BackupPath`；不能生成备份仍保持原文件只读，未知版本必须先升级，旧程序不得写回；当前预设回到 `lyre.default`，不加载任何用户覆盖；
- 只读状态跨重启保持：原文件仍在，下一次启动仍以只读方式加载并报告 `StoreStatus`；用户修复/移除文件后重启可恢复；T03 不自动重命名、删除或覆盖原文件；
- 只读状态下所有变更接口抛 `KeybindingStoreReadOnlyException`；`ResetAllUserKeybindings` 也不例外，显式备份恢复/编辑器的清除入口后置；
- 写入临时文件/备份/替换失败保留原文件；启动不得因快捷键存储失败阻断整个应用，其他功能默认可用；
- 编辑器后续提供恢复/备份选择与重置入口；T03 的恢复路径是用户修复/移除原文件后重启，UI 需展示 `StoreStatus` 与备份路径；T02b/后续编辑器负责用户可见提示。

### 6.3 启动与停止

- 键表模块 `OnStart`：先订阅 `ICommandRegistry.AvailableCommandsChanged`，再取 `GetAllCommands(CommandSurface.User)` 快照装载默认，最后按命令 Id 对账；快照与订阅之间的注册事件按幂等方式补账，避免默认丢失；
- 命令默认变化由注册/注销事件触发重载；用户覆盖与孤儿覆盖保留；默认冲突重算并广播；
- `OnStop`：退订命令注册表，停止接受键表变更，等待在途存储提交与在途回调，事件不再推送；停止预算和延迟释放遵循 DESIGN-0006 D16；`G-QUIESCE` 的强制超时/重建仍是前置缺口；
- `ImageLyre.Module.KeybindingDispatch` 无存储、无订阅；停止后 `Resolve` 返回 `NotHandled`，不再执行新命令；Shell 停止后不再调用分发器。

### 6.4 诊断码

模块日志使用 `Cangming.Logs.LogHub`，固定码如下：

- `LYRE-KEY-001` 默认绑定同 scope 冲突；
- `LYRE-KEY-002` 用户设置/替换冲突；
- `LYRE-KEY-003` 默认被用户绑定压制（Shadowed）；
- `LYRE-KEY-004` 孤儿用户覆盖（命令注销后保留）；
- `LYRE-KEY-005` 存储读取/解析/版本/语义校验失败并进入只读降级；
- `LYRE-KEY-006` 存储写入失败；
- `LYRE-KEY-007` 预设不存在或切换失败；
- `LYRE-KEY-008` 存储中存在语义无效的覆盖（重复/冲突/非法 KeyCombination）。

## 7 测试与验收

- 契约：基础层不引 Avalonia/AtomUI/System.Reactive/Cangming；键表/分发契约不依赖 UI 框架；`KeybindingScope`/`KeyCombination` 可独立构建；
- 输入路由：控件先处理；`WindowActive=false` 返回 `Suppressed` 且不消费/不执行；TextInput/IME 抑制文本与编辑类无修饰键但允许 `F1`–`F12` 与 `Ctrl+K`/`Ctrl+S`；Canvas 内联文本切换 TextInput、退出恢复 Canvas；Canvas/Panel 本 scope 优先、无候选才回退；本 scope 有绑定但不可用/冲突时不回退；Modal/CommandPalette 不回退；Global 单键不抢文本；焦点归还；
- 默认/覆盖：默认装载、用户绑定、用户解绑、恢复默认、整组重置、预设切换、默认变更、命令注销/重注册、孤儿覆盖、默认冲突、默认被用户压制、用户冲突异常；
- 冲突：`GetConflicts` 与 `Entry.Status` 一致，`FindEffectiveByShortcut` 对冲突/压制的结果，`ReplaceUserKeybinding` 原子替换与写失败回滚，`KeybindingConflict` 携带完整信息；
- 分发：`Resolve` 同步返回、`Handled` 时序、长任务不阻塞 Shell、命令不可用时 `Handled=false`、`ExecuteAsync` 停止/注销竞态/取消/失败映射、重复按键交给命令且不新增重复标记；
- 存储：临时路径注入、损坏/未知版本/语义冲突/只读状态（跨重启保持）、`StoreStatus`/`BackupPath`、只读状态下不加载任何用户覆盖且当前预设回到 `lyre.default`、部分有效记录不进入内存、各 mutator 抛 `KeybindingStoreReadOnlyException`、原子写、写失败注入、并发写者、启动订阅与快照竞态、停止 flush/预算、`shortcuts.toml` 结构化往返、修复原文件后重启恢复；
- 平台：Ctrl/Cmd/Option/AltGr、数字小键盘、Shift/大小写、非 QWERTY、中文 IME；
- 事件：同流不并发、顺序、异常隔离、无回放、订阅停止后的在途行为、无 UI 线程保证；
- 预设：`lyre.default`/`lyre.imagej` 切换、每预设覆盖隔离、ImageJ 映射覆盖/回退、映射缺失/无默认时的无绑定、命令面板快捷键不在 Shell 硬编码；T03b 的 IX-13 高频繁映射与对照表另有验收；
- 显示：菜单/命令面板只展示 `Effective`，`Unbound` 不显示，`Shadowed`/`Conflict` 不显示可执行手势；显示随 `KeybindingsChanged`/预设切换/语言切换刷新；
- 规范：模块 `Require + After`、context `Lazy`、no IoC/Plugin 默认通道、`OnStop` 清理、`G-QUIESCE` 不作为本期已保证路径。

## 8 对 PLAN-0008 的修订与实施建议

- 原 PLAN-0008 T03 的 `IKeybindingMap` 直接参考 cangming、使用 `IHotkeyManager` 和 `shortcuts.*` 偏好键的写法，需要按本设计重写；在作者批准本设计后更新 `PLAN-0008` 的 T03/T02b/相关 D 项，不把旧口径留在计划里；
- 需把 `CommandDescriptor.DefaultShortcutScope` 作为 `DESIGN-0006` 的增量变更先评审，避免 T03 在命令契约外私加字段；
- 建议实施拆成串行卡：
  1. `KeybindingScope`/键表契约、`ImageLyre.Module.Keybindings`（默认/预设/覆盖/解绑/冲突/替换/整组重置/存储/只读状态）与测试；
  2. `IKeyboardShortcutDispatcher`、`ImageLyre.Module.KeybindingDispatch`、输入焦点规则与测试；
  3. Shell 输入适配器、菜单/命令面板快捷键显示与 T02b 衔接；菜单迁移仍由 T02b 单独负责；
  4. T03b：`lyre.imagej` 完整映射、IX-13 对照表与映射缺失差异清单；`lyre.imagej` 的精确匹配是本期边界；
- 冲突/只读/不可用的产品级非模态反馈由 T02b 或反馈能力承接，T03 只交付状态、诊断码和可查询数据；该依赖需在计划中显式登记，不能以“命令面板仍可达”替代用户可见反馈；
- 编辑器、用户自定义集合、导入导出、HTML Summary、多段 `KeyChord`、Actions/宏快捷键、全局热键另立设计/任务，不纳入本设计的验收；
- 回灌 cangming 需要在 Lyre 实现后按差异清单重新设计/适配，不能把本设计当作 cangming `IKeybindingMap` 的直接复制。

## 9 待评审问题

1. 单段 `KeyCombination` + scope 模型与每命令每 scope 单绑定限制是否接受；`CommandDescriptor.DefaultShortcutScope` 的增量契约是否接受。
2. 两阶段 `Resolve`/`ExecuteAsync` 及 `Handled` 只在 `Ready` 为真的语义是否接受。
3. 输入规则（控件先处理、TextInput/IME 抑制文本/编辑类按键但允许功能键与命令修饰键、Canvas 内联文本切换、Modal/Palette 不回退）是否接受。
4. `ReplaceUserKeybinding`/`ResetAllUserKeybindings` 的原子操作与错误语义是否足够支持后续编辑器；是否要求本期就提供事务/Undo 服务。
5. 专用 `shortcuts.toml`、只读状态/异常 API、原文件保留与“修复/移除后重启”恢复路径是否接受；Preference 替代方案是否需要评估。
6. 内建 `lyre.imagej` 采用精确匹配、覆盖/回退规则、完整映射与对照表交由 T03b 是否接受；是否要求 T03 就达到 IX-13 全量高频映射。
7. 菜单/命令面板只展示 `Effective` 的规则与 T02b 刷新/反馈依赖是否接受；是否要求 T03 就引入通知/状态栏反馈。
8. 重复按键交给命令、不传递自动重复标记这一限制是否接受；若要求精确区分，是否同意修改命令请求/描述符契约。
9. `lyre.imagej` 的 `&` 多物理键、可选 Ctrl、StartupMacros/toolset 导入明确后置是否接受；是否需要现在为每命令多绑定预留绑定标识/列表契约。
