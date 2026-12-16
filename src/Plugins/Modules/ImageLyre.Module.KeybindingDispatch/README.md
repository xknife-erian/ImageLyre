# ImageLyre.Module.KeybindingDispatch

## 意义

本工程是快捷键分发插件：以 `BasePicoModule<IKeyboardShortcutDispatcher>` 的 `Module` 属性产出单一分发器实例，按 `DESIGN-0007` §5 把一次按键拆成同步 `Resolve` 与异步 `ExecuteAsync`，在同步阶段完成窗口失活、文本输入/IME、焦点范围查找、默认冲突与 `ICommandRegistry.CanExecute` 判断，在命令可执行时返回 `Ready` 并允许 Shell 立即设置按键已处理，再由 `ExecuteAsync` 异步调用命令并把停止、注销竞态、异常与调用方取消映射为分发结果；菜单、工具栏与命令面板如何显示快捷键由键表消费者负责，本模块不监听键盘事件、不读取存储、不展示状态。

## 边界（不放什么）

- 不放键表状态：默认、预设、用户覆盖、解绑、冲突记录与 `shortcuts.toml` 存储属于 `ImageLyre.Module.Keybindings`；本模块只经 `IKeybindingService.FindEffectiveByShortcut` 查询生效条目，经 `GetConflicts` 读取默认冲突快照，不修改键表，也不缓存可用性或绑定结果。
- 不放 Shell 输入适配：Avalonia `KeyDown` 转换、焦点控件到 `KeybindingScope` 的映射、`IsActive` 与 IME 状态的采集属于 `ImageLyre.Module.Shell`；本模块只接收平台适配层生成的 `KeybindingInputContext`，不定义 UI 事件、不查控件树。
- 不放命令执行策略：不合并或忽略重复按键、不决定单飞、不取消或等待命令、不直接调用 Feature，不向命令传递自动重复来源标记；重复执行、单飞与长任务遵循 `DESIGN-0006` 的命令实现责任。
- 不放 UI 与反馈：不引用 Avalonia、AtomUI、`System.Reactive` 或 `Cangming.*` 键表/热键实现（仅使用插件框架基类），不渲染冲突、只读降级或不可用状态，不实现命令面板 UI 与全局热键。
- 不放存储与事件：没有自己的 `IObservable` 或订阅，不读写 `%APPDATA%`，不定义 `IHotkeyManager`、`IGlobalHotkeyManager`、多段 `KeyChord` 或快捷键编辑器。
- 不覆盖 `Build(params object[])`：测试通过内部构造注入上下文与模块管理器，分发器实现由 `InternalsVisibleTo` 暴露。

## 契约与行为

- 同步解析：`Resolve` 依次执行输入门、查询与可用性检查；`WindowActive=false` 直接返回 `Suppressed`、`Handled=false`；`FocusScope=TextInput` 或 `IsImeComposing=true` 时抑制文本与编辑类无命令修饰键（可打印字符含 Shift 变体、Space、Enter、Backspace、Delete、方向键、Home/End/PageUp/PageDown），F1–F12 与带 Control/Alt/Windows 的组合仍按正常规则分发，`TextInput` 范围显式绑定优先于默认抑制。
- 范围与冲突：经 `IKeybindingService.FindEffectiveByShortcut(shortcut, FocusScope)` 查找唯一生效条目；无条目返回 `NoBinding`，同范围默认冲突返回 `Ambiguous` 并由 `Conflict` 携带完整冲突记录；命中后调用 `CanExecute(commandId, null)`，不可用返回 `CommandUnavailable` 且不回退其他范围，可执行返回 `Ready`。只有 `Ready` 时 `Handled=true`；Canvas/Panel 的 Global 回退与 Modal/CommandPalette 的不回退由键表查询按契约执行，分发器不自行二次查找。
- 异步执行：`ExecuteAsync` 只执行 `Ready` 的解析，调用 `ICommandRegistry.ExecuteAsync(commandId, null, cancellationToken)`；非 `Ready` 与停止后的调用不执行命令并返回 `CommandUnavailable`，成功返回 `Executed` 与命令 `CommandResult`，命令结果中的失败/取消/超时分类原样由该结果承载；命令停止或注销竞态（`InvalidOperationException`/`ArgumentException`）映射为 `CommandUnavailable`，其他非取消异常映射为 `ExecutionFailed`，调用方令牌取消映射为 `Canceled`，异常不抛给键盘事件。
- 生命周期：`Resolve` 在分发器停止后返回 `NotHandled` 且不消费按键；`ExecuteAsync` 在停止后不开始新执行；已经开始的执行按 `DESIGN-0006` D16 协作式停止语义继续到完成，不取消调用方令牌也不等待其结束；模块 `OnStopAsync` 幂等，`OnDispose` 兜底停止。
- 日志与诊断：本模块不产生新的诊断码，键表冲突与存储诊断由 `ImageLyre.Module.Keybindings` 通过 `LYRE-KEY-*` 记录；分发失败通过结果分类交给调用方，不把日志当作产品级反馈。

## 依赖方向

引用 `ImageLyre.Contracts` 取得 `ICommandRegistry`、`CommandResult`、`KeyCombination`、`KeyCode` 与 `ModifierKeys`；引用 `ImageLyre.Shell.Contracts` 取得 `IKeyboardShortcutDispatcher`、`IKeybindingService`、`KeybindingInputContext`、`KeybindingResolution` 等分发与键表契约；引用 `Cangming.PicoPlugins` 取得 `BasePicoModule`、`BaseModuleContext` 与 `[Plugin]`。`DeclareDependencies` 只写 `Require<IKeybindingService>()`、`Require<ICommandRegistry>()` 与对应 `After`，上下文以 `Lazy<T>` 暴露两个依赖且构造与注入阶段不求值；本工程不引用其他模块实现工程、Avalonia、AtomUI、`System.Reactive` 或 Cangming 键表/热键实现，只被 App 的插件发现扫描加载，不被其他工程编译引用。

## 怎么跑

构建走 `dotnet build src/ImageLyre.slnx`；验证靠测试工程 `tests/UnitTest.ImageLyre.Module.KeybindingDispatch`：

```powershell
dotnet tests\UnitTest.ImageLyre.Module.KeybindingDispatch\bin\Debug\net10.0\UnitTest.ImageLyre.Module.KeybindingDispatch.dll
```

## 提供什么

- `IKeyboardShortcutDispatcher` 服务实例：`KeybindingDispatchModule.Module` 返回单实例，首次取用时创建 `DefaultKeyboardShortcutDispatcher`，重复取用返回同一实例；`OnStartAsync` 创建并启动分发器，`OnStopAsync` 停止分发器。
- `KeybindingDispatchModuleContext`：保存两个延迟依赖与分发器实例；生产无参构造不读取依赖，测试通过内部构造与模块管理器注入契约替身。
- 内部 `DefaultKeyboardShortcutDispatcher`：同步解析、文本键分类、冲突映射与异步执行实现，测试可经 `InternalsVisibleTo` 直接构造。
- 不提供键表服务、存储、命令注册表、Menu、本地化文案、Shell 输入事件或 `ISupportUsingIoC`/`ISupportUsingPlugin`。

## 宿主基础设施例外

- 无 `ISupportUsingIoC` 或 `ISupportUsingPlugin` 例外；本模块不使用宿主容器、不扫描插件清单。
- 模块对外只通过 `IKeyboardShortcutDispatcher` 契约供其他插件消费，消费者不引用本工程；依赖通过 `Require<IKeybindingService>()`、`Require<ICommandRegistry>()` 与对应 `After` 声明。

## 释放什么

- `OnStopAsync` 置分发器停止门：之后的 `Resolve` 返回 `NotHandled`，`ExecuteAsync` 对已后到的调用返回 `CommandUnavailable` 且不开始新的命令执行，重复停止幂等。
- 本模块无存储、无订阅、无自有 UI 资源，不等待在途命令；已经开始的命令执行继续持有其注册表快照到完成，命令提供方在自身 `OnStopAsync` 中负责取消或等待在飞命令。
- `OnDispose` 对已创建的分发器调用停止门；服务未创建时停止与释放均为空操作，也不为了停止而创建服务。

## 测试接缝

- 生产使用无参构造函数与默认上下文；测试通过内部构造函数接收 `KeybindingDispatchModuleContext`，可经模块管理器注入手写 `IKeybindingService`/`ICommandRegistry` 替身，并由 `InternalsVisibleTo` 访问内部 `DefaultKeyboardShortcutDispatcher` 与上下文。
- 解析测试直接构造分发器与契约替身，逐条配置查找结果、冲突、`CanExecute` 与执行入口；命令取消与长命令用 `TaskCompletionSource` 与取消令牌驱动，不使用 `Thread.Sleep`、真实时间、真实 `%APPDATA%` 或 `Build(args)`。
- 模块测试用延迟求值的假模块管理器验证构造与注入不求值依赖、启动/停止幂等、停止后 `NotHandled`、启动失败回滚与形态边界。

## 已知缺口

- Shell 的键盘事件转换、焦点控件到范围映射、Canvas 内联文本切换与真实 F1 触发由 `T04` 实现；本模块不验证真实窗口按键。
- 文本输入/IME 的抑制规则由分发器按键类别执行，但稳定获取 `IsImeComposing` 属于平台适配层，平台限制由 `T04` 登记。
- 冲突、只读降级与不可用状态的用户可见反馈由 `T02b` 与反馈能力承接；本模块只返回状态与冲突记录。
- 没有命令面板 UI、快捷键编辑器、多段 `KeyChord`、自动重复来源标记、单飞策略、系统级全局热键或宏快捷键。
- 运行期单个插件停用/重建依赖 cangming 管理器的 quiescence 前置条件，缺口登记为 `G-QUIESCE`（`DESIGN-0006` §9.1）；本模块只覆盖协作式宿主关停。

## 边界变化时改哪份文档

先改 `docs/design/lukan/DESIGN-0007-快捷键与键表系统.md` §5、§6、§7 与 `docs/plans/lukan/PLAN-0011-键表与快捷键系统实施.md` 的 `T03`，再改 `ImageLyre.Shell.Contracts/Keybinding` 分发契约、本文件与测试工程 README；输入门分类、范围回退、冲突映射或执行结果分类变化必须同步契约与测试，不在实现里私自扩语义。
