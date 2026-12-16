# ImageLyre.Module.Keybindings

## 意义

本工程是快捷键键表插件：以 `BasePicoModule<IKeybindingService>` 的 `Module` 属性产出单一服务实例，按当前预设从命令目录装载默认绑定，维护按预设隔离的用户覆盖与显式解绑，派生 `Effective`/`Unbound`/`Shadowed`/`Conflict` 状态与默认冲突，经内部 `IKeybindingStore` 把用户层写入 `%APPDATA%/ImageLyre/shortcuts.toml`，并在停止时按上下文预算等待在途提交与事件回调。菜单、命令面板与后续快捷键编辑器从 `IKeybindingService` 读取状态，按键解析由 `ImageLyre.Module.KeybindingDispatch` 承担，本模块不监听键盘、不渲染菜单、不执行命令。

## 边界（不放什么）

- 不放按键解析与分发：输入门、scope 回退的实际分发执行与 `ICommandRegistry.CanExecute` 检查属于 `ImageLyre.Module.KeybindingDispatch`；本模块只提供 `FindEffectiveByShortcut` 的键表查询与 `GetConflicts` 数据。
- 不放命令执行与可用性：不复制 `CommandDescriptor.When`，不缓存 `CanExecute`，不执行命令；默认值只从 `ICommandRegistry.GetAllCommands(CommandSurface.User)` 读取 `DefaultShortcut` 与 `DefaultShortcutScope`。
- 不放 UI、菜单与本地化：不引用 Avalonia、AtomUI、`System.Reactive`；不解析 `TitleKey` 显示文本，不在壳里硬编码菜单快捷键。
- 不放偏好动态键：不使用 `IPreferencesService`，不把键表覆盖写进 `app-preferences.toml`，也不定义偏好动态键条目。
- 不放 cangming 键表：不使用 `IHotkeyManager`、`IGlobalHotkeyManager` 或 `KeyChord` 多段序列，不把 `InMemoryKeybindingMap` 搬入实现。
- 不放编辑器与扩展集合：快捷键编辑器 UI、用户自定义命名集合、导入/导出、HTML Summary、每命令多绑定与 `IX-13` 全量映射不在本期；`lyre.imagej` 的生产映射表为空，只保留内部注入接缝。
- 不覆盖 `Build(params object[])`：测试通过内部构造注入上下文、存储、预设目录、日志与停止预算。

## 契约与行为

- 默认与预设：只装载 `CommandSurface.User` 命令；内建预设为 `lyre.default` 与 `lyre.imagej`。`lyre.imagej` 使用精确 `KeyCombination` 映射，有映射的命令用映射，无映射的命令回退 `CommandDescriptor.DefaultShortcut`，两者都没有则不绑定；生产映射表暂为空，`T03b` 补齐。
- 状态派生：每命令在每个 scope 只有一条绑定；用户覆盖与显式解绑优先于预设默认，用户绑定压制同 scope 同 Chord 的默认绑定并把默认条目标为 `Shadowed`（`ShadowedByCommandId` 指向压制者），默认之间的同 scope 同 Chord 相撞双方标为 `Conflict` 并进入 `GetConflicts`，两类情况都不进入 `FindEffectiveByShortcut`；每预设的用户覆盖相互隔离。
- 用户操作：`SetUserKeybinding` 冲突时抛 `KeybindingConflictException` 且不修改任何条目；`UnbindUserKeybinding` 写入 `UserUnbound`，`ResetUserKeybinding` 删除当前预设该命令覆盖并恢复默认，`ResetAllUserKeybindings` 清除当前预设全部用户覆盖，`ReplaceUserKeybinding` 原子设置目标并解绑同 scope 占用者；冲突、参数非法、写盘失败与只读拒绝都不产生部分提交。
- 存储：`shortcuts.toml` 使用 `version`、`current_preset` 与 `[[overrides]]` 数组；覆盖记录包含 `preset`、`command_id`、`status`（`Bound`/`Unbound`）、`scope`，`Bound` 记录再包含 `key` 与 `modifiers` 的枚举名数组，不使用 `KeyCombination.ToString`。写入先写同目录临时文件并 `Flush(true)`，再原子替换目标文件；变更串行提交，校验与写盘成功后提交内存，事件在锁外分发。
- 只读降级：文件解析、版本、语义校验或读取失败时保留原文件并尽量生成 `.backup-<guid>` 备份，整份用户覆盖不加载、不部分采用，当前预设回到 `lyre.default`，`StoreStatus.State=ReadOnly` 且 `DiagnosticCode=LYRE-KEY-005`；只读时全部 mutator 与 `SwitchPreset` 抛 `KeybindingStoreReadOnlyException`，查询只用内置默认，修复或移除原文件后重启恢复。
- 生命周期：`OnStartAsync` 先订阅 `ICommandRegistry.AvailableCommandsChanged`，再读取 User 命令快照并重建默认绑定；订阅与快照之间的注册事件按幂等重载补账。命令注册/注销触发默认重载并发出 `DefaultsReloaded`，命令注销只移除默认，持久化覆盖保留为孤儿（不进入 `GetAll`，记录 `LYRE-KEY-004`，重注册后重新生效）。
- 事件：`KeybindingsChanged` 为 BCL `IObservable<KeybindingChange>` 热流，无回放、不承诺 UI 线程、同流回调按序且不并发，观察者异常被捕获并隔离且不调用 `OnError`；写失败、冲突失败与只读拒绝不产生事件；停止后清空待派发事件并停止推送。
- 诊断码：`LYRE-KEY-001` 默认绑定冲突、`LYRE-KEY-002` 用户设置/替换冲突、`LYRE-KEY-003` 默认被用户绑定压制、`LYRE-KEY-004` 孤儿用户覆盖、`LYRE-KEY-005` 存储读取/解析/版本/语义失败进入只读、`LYRE-KEY-006` 存储写入失败、`LYRE-KEY-007` 预设不存在或切换失败、`LYRE-KEY-008` 存储中存在语义无效覆盖、`LYRE-STOP-001` 停止等待超时；模块与实现经 `Cangming.Logs.LogHub` 取得日志器，测试可注入记录型日志断言固定码。

## 依赖方向

引用 `ImageLyre.Contracts` 取得 `ICommandRegistry`、`CommandDescriptor`、`KeyCombination` 与 `KeybindingScope`；引用 `ImageLyre.Shell.Contracts` 取得 `IKeybindingService` 及其键表契约类型；引用 `Cangming.PicoPlugins` 取得 `BasePicoModule`、`BaseModuleContext` 与 `[Plugin]`；引用 `Cangming.Logs` 取得 `LogHub`；引用 `Tomlyn` 读写 `shortcuts.toml`。`DeclareDependencies` 只写 `Require<ICommandRegistry>()` 与 `After<ICommandRegistry>()`，上下文以 `Lazy<ICommandRegistry>` 暴露命令注册表且构造与注入阶段不求值；本工程不引用其他模块实现工程、Avalonia、AtomUI 或 `System.Reactive`，只被 App 的插件发现扫描加载，不被其他工程编译引用。

## 怎么跑

构建走 `dotnet build src/ImageLyre.slnx`；验证靠测试工程 `tests/UnitTest.ImageLyre.Module.Keybindings`：

```powershell
dotnet tests\UnitTest.ImageLyre.Module.Keybindings\bin\Debug\net10.0\UnitTest.ImageLyre.Module.Keybindings.dll
```

## 提供什么

- `IKeybindingService` 服务实例：`KeybindingsModule.Module` 返回单实例，首次取用时创建 `DefaultKeybindingService`，重复取用返回同一实例；`OnStartAsync` 启动订阅与默认装载，`OnStopAsync` 按上下文预算停止。
- `KeybindingsModuleContext`：保存配置目录、文件名、停止预算与可选存储、预设目录、日志接缝；生产无参构造使用 `%APPDATA%/ImageLyre/shortcuts.toml` 与 5 秒停止预算。
- 内部 `IKeybindingStore` 与 `FileKeybindingStore`：专用存储抽象与 TOML 实现，测试可注入替代实现或包装器。
- 内部 `KeybindingPresetCatalog`：内建预设身份与 `lyre.imagej` 映射注入点，当前生产映射为空。
- 不提供按键分发器、菜单显示、本地化文案、编辑器 UI、导入导出或 `ISupportUsingIoC`/`ISupportUsingPlugin`。

## 宿主基础设施例外

- 无 `ISupportUsingIoC` 或 `ISupportUsingPlugin` 例外；本模块不使用宿主容器、不扫描插件清单。
- 模块对外只通过 `IKeybindingService` 契约供其他插件消费，消费者不引用本工程；命令目录通过 `Require<ICommandRegistry>()` 与 `After<ICommandRegistry>()` 声明。

## 释放什么

- `OnStopAsync` 经上下文停止预算创建唯一 `CancellationTokenSource`，在同一截止时间下停止键表：停止接受新写入与预设切换、清空待派发事件、退订命令目录变更流、等待在途存储提交、事件回调与默认重载结束，并等待事件 drainer 与重载线程退出；预算内完成时释放资源，超时只停止调度并记录 `LYRE-STOP-001`，资源延迟到计数归零后释放。
- 进行中的存储写入在停止后完成时会提交其内存结果，但不再派发事件；停止后的新调用安全无操作且不抛异常，查询返回最后快照。
- `OnDispose` 对已创建的服务调用非阻塞停止入口，只释放非 UI 资源；不等待阻塞回调，也不触碰界面、控件或 Dispatcher；服务未创建时停止与释放均为空操作。

## 测试接缝

- 生产使用无参构造函数与默认上下文；测试通过内部构造函数接收 `KeybindingsModuleContext`，可配置临时目录、文件名、停止预算、`IKeybindingStore`、`KeybindingPresetCatalog` 与 `ILogger`，并由 `InternalsVisibleTo` 访问内部服务、存储与预设类型。
- 测试用假命令注册表或真实 `CommandsModule` 驱动 `GetAllCommands(CommandSurface.User)` 与注册/注销事件；存储测试用临时目录与真实 `FileKeybindingStore` 验证结构化往返、原子替换、损坏/版本/语义/读取失败与备份，写失败与阻塞用包装存储注入。
- 事件、停止与并发测试用 `TaskCompletionSource`、通道与确定性屏障驱动，不使用 `Thread.Sleep`、真实 `%APPDATA%` 或 `Build(args)` 注入测试依赖；测试临时目录在清理时删除，不污染用户目录。

## 已知缺口

- `lyre.imagej` 的生产映射表为空，完整 ImageJ 高频映射、`IX-13` 对照表、可选 Ctrl 与 `&` 多物理键由 `T03b` 补齐；本模块只提供映射注入与回退机制，不声称已完成 ImageJ 兼容映射。
- 冲突、只读降级与不可用状态的用户可见反馈由 `PLAN-0008` 的 `T02b` 与反馈能力承接；本模块只提供状态、诊断码与查询数据，日志不是产品级反馈。
- 没有快捷键编辑器 UI、恢复/备份选择入口、导入导出、用户自定义集合、多段 `KeyChord`、多快捷键/别名、系统级全局热键或宏快捷键。
- 只读状态跨重启保持，恢复路径是用户修复或移除原文件后重启；本模块不自动重命名、删除或覆盖原文件，也不提供应用内修复入口。
- 运行期单个插件停用/重建依赖 cangming 管理器的 quiescence 前置条件，缺口登记为 `G-QUIESCE`（`DESIGN-0006` §9.1）；本模块只覆盖协作式宿主关停。
- 命令可用性在按键分发时实时查询，键表不缓存可用性；本期不向命令传递自动重复来源标记，重复按键由命令自行处理。

## 边界变化时改哪份文档

先改 `docs/design/lukan/DESIGN-0007-快捷键与键表系统.md` §4、§6、§7 与 `docs/plans/lukan/PLAN-0011-键表与快捷键系统实施.md` 的 `T02`，再改 `ImageLyre.Shell.Contracts/Keybinding` 契约、本文件与测试工程 README；存储 schema、预设目录、停止语义或诊断码变化必须同步对应设计与契约，不在实现里私自扩展语义。
