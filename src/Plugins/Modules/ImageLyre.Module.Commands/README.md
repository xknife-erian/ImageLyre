# ImageLyre.Module.Commands

## 意义

本工程是命令注册表插件：以 `BasePicoModule<ICommandRegistry>` 的 `Module` 属性产出单一服务实例，保存命令描述符与注册代际，按动作条件编译句柄缓存 `When` 的引用键集合，用单一 drainer 在锁外按序计算可用性 diff 并分发 `CommandRegistryChange`，并在停止时执行原子门与有界等待。菜单、工具栏、快捷键、命令面板与自动化入口共用同一份命令目录，因此本模块只负责注册、查询、可用性、执行失败分类与事件语法，不替消费者决定菜单位置、快捷键绑定或本地化展示。

## 边界（不放什么）

- 不放动作条件状态：条件字典、`When` 解析与条件队列属于 `ImageLyre.Module.ActionConditions`，本工程只经 `IActionConditionStateService` 契约编译表达式、读取缺失键与订阅变更，不引用其实现工程。
- 不放 UI 与宿主服务：不引用 Avalonia、AtomUI，不实现 `ISupportUsingIoC` 或 `ISupportUsingPlugin`，不读菜单、主题、本地化或治理服务。
- 不放命令执行体资源：注册表只持有描述符快照，不保存命令实例、Undo/Redo 历史与参数；不取消也不等待已经开始的执行，注册命令的插件在自身 `OnStopAsync` 中取消或等待在飞命令。
- 不放参数化命令发现与快捷键键表：本期只注册无参可发现命令，`DefaultShortcut` 只保存为数据，`KeyCombination` 不解析、不冲突校验。
- 不放 Rx 公共面：契约与实现都不引用 `System.Reactive`，对外只暴露 BCL `IObservable<T>`，不暴露任何 `Subject`。
- 不放第二套事件语义：不提供回放、不跨进程同步、不做命令别名或迁移窗口；`Registered`/`Unregistered` 按操作各发一次，可用性变化只在集合相对上一次已分发快照变化时补发 `AvailabilityChanged(null)`。
- 不覆盖 `Build(params object[])`：测试通过内部构造注入上下文、停止预算与日志接缝，不把测试依赖带进生产签名。

## 契约与行为

- 注册校验：`RegisterCommand` 在锁外校验描述符，`CommandId` 与 `DisplayName` 必须非空白、`Surfaces` 取 `User`/`Automation`/`All`、含 `User` 时 `TitleKey` 必填且填写 `Category`/`Description` 时必须同时提供对应键、`ExecuteAsync` 不得为 `null`；随后向动作条件服务编译 `When` 并缓存引用键，编译失败抛 `ArgumentException` 并记 `LYRE-CMD-003`。字段非法记 `LYRE-CMD-002`，重复 `CommandId` 记 `LYRE-CMD-001` 并抛 `InvalidOperationException`；任何失败都不写入字典或入队。
- 注册句柄：句柄绑定注册时的条目引用（代际），`Dispose` 只在当前字典仍保存该条目时移除并排入 `Unregistered`，重复释放幂等；旧句柄迟到释放不会删除同一 Id 的新注册。
- 注销：`UnregisterCommand` 对 `null` 抛 `ArgumentNullException`、对空白抛 `ArgumentException`，参数名为 `commandId`；未注册或重复注销静默返回；正在执行的命令持有描述符快照，注销不取消本次执行。
- 查询：`GetCommand` 不触发可用性求值；`GetAllCommands(surface)` 返回与 `surface` 位与非零的描述符只读快照；`GetAvailableCommands(surface)` 以 `null` 参数调用 `CanExecute` 并只返回可执行项，按 `CommandId` 升序排列；`surface` 默认 `User`，`All` 返回全部。
- `CanExecute`：`null`/空白/未注册返回 `false`；在锁外求值 `When` 与 `CanExecutePredicate`，谓词抛异常按不可执行处理；`When` 引用而缺失的条件键经 `TryGetActionCondition` 判断并按 `CommandId` 加键去重记录 `LYRE-CMD-004`，缺失键按 `false` 参与求值且不影响 `missing || true` 等表达式的结果。
- 执行失败表：按「服务已停止 → Id 为 `null`/空白/不存在 → 调用方令牌已取消 → `CanExecute` 为 `false` → 进入执行体前再查一次可用性」顺序判定；停止与不可执行抛 `InvalidOperationException`，Id 问题抛参数名为 `commandId` 的 `ArgumentException`，调用方取消重抛 `OperationCanceledException`；执行体抛出的调用方取消异常重抛，其他异常包装为 `CommandResult.Failed` 且异常详情只进日志；执行体返回的 `TimedOut` 与 `Canceled` 原样透传。
- 事件语法：注册/注销先在 drainer 上发出 `Registered`/`Unregistered`，随后在全部消费面的可用命令集合相对上一次已分发快照变化时补发一次 `AvailabilityChanged(null)`；动作条件变化只发 `AvailabilityChanged`，条件意图在锁内合并，引用键未命中的命令不重算；收到 `Resync` 时重算全部命令；`Registered`/`Unregistered` 不合并、每次操作各一次。
- 并发与分发：写线程只在锁内更新字典、版本与意图队列，不求值 `When` 或谓词；单一后台 drainer 在锁外求值并计算 diff，同一条流内回调按序且不并发；分发前对订阅者取快照，分发中新增的订阅下一次生效，分发中退订的订阅当前一次事件可能仍被送达；观察者异常被捕获并记日志，不影响其他观察者，流不调用 `OnError`。
- 停止：`OnStopAsync` 用上下文停止预算（默认 5 秒）创建唯一 `CancellationTokenSource`，由注册表在同一把锁内置 `stopped`、丢弃未派发队列与条件意图，等待 drainer、active 回调与条件订阅 in-flight 归零；超时记 `LYRE-STOP-001` 且资源延迟到回调归零后释放。停止后 `RegisterCommand`、`UnregisterCommand` 与句柄 `Dispose` 安全无操作且先于参数校验，查询返回最后快照，`ExecuteAsync` 新调用抛 `InvalidOperationException`，已经开始的执行继续到完成，流不再推送且不调用 `OnError`。
- 条件订阅：模块 `OnStartAsync` 启动时通过 `ConditionSubscription` 订阅动作条件流，`OnStopAsync` 先在同门置停止并退订，再等待自身已进入的处理器返回；处理器入口在同一锁下检查停止并登记 in-flight，停止为真时直接返回且不访问注册表状态。
- 诊断码：`LYRE-CMD-001` 重复 Id、`LYRE-CMD-002` 非法字段、`LYRE-CMD-003` `When` 编译失败、`LYRE-CMD-004` 运行期缺失条件键、`LYRE-STOP-001` 停止等待超时/资源延迟释放；日志统一经 `Cangming.Logs.LogHub` 取得 `ILogger`。

## 依赖方向

引用 `ImageLyre.Contracts` 取得 `ICommandRegistry`、命令描述符与 `IActionConditionStateService` 契约；引用 `Cangming.PicoPlugins` 取得 `BasePicoModule`、`BaseModuleContext` 与 `[Plugin]`；引用 `Cangming.Logs` 取得 `LogHub`。`DeclareDependencies` 写 `Require<IActionConditionStateService>()` 与 `After<IActionConditionStateService>()`，上下文以 `Lazy<IActionConditionStateService>` 暴露条件服务且在构造与注入阶段不求值；本工程不引用 `ImageLyre.Module.ActionConditions`、其他插件工程、Avalonia、AtomUI 或 `System.Reactive`，只被 App 的通配工程引用发现，不被其他工程编译引用。

## 怎么跑

构建走 `dotnet build src/ImageLyre.slnx`；本工程没有入口，验证靠测试工程 `tests/UnitTest.ImageLyre.Module.Commands`：

```powershell
dotnet tests\UnitTest.ImageLyre.Module.Commands\bin\Debug\net10.0\UnitTest.ImageLyre.Module.Commands.dll
```

## 提供什么

- `ICommandRegistry` 服务实例：`CommandsModule.Module` 返回单实例，首次取用时创建 `DefaultCommandRegistry`，重复取用返回同一实例。
- `CommandsModuleContext`：保存停止预算与服务实例，并以 `Lazy<IActionConditionStateService>` 暴露动作条件依赖；生产无参构造使用 5 秒停止预算，测试通过内部构造注入较短预算或假依赖注入夹具。
- 命令变更流：`AvailableCommandsChanged` 为 hot、无回放的 BCL `IObservable<CommandRegistryChange>`，事件由单一 drainer 串行分发。
- 不提供菜单、快捷键、命令面板、本地化解析、Undo/Redo 历史或 `ISupportUsingIoC`/`ISupportUsingPlugin`。

## 宿主基础设施例外

- 无 `ISupportUsingIoC` 或 `ISupportUsingPlugin` 例外；本模块不使用宿主容器、不扫描插件清单、不读写菜单、主题、本地化或治理服务。
- 模块对外只通过 `ICommandRegistry` 契约供其他插件以 `Require`/`Optional` 消费，消费者不引用本工程。

## 释放什么

- `OnStopAsync` 经上下文停止预算创建唯一 `CancellationTokenSource`，在同一截止时间下停止条件订阅、停止注册表 drainer 并等待 active 回调与条件订阅 in-flight 归零；预算内完成时释放订阅表、意图队列与条件订阅资源，超时只停止调度并记录 `LYRE-STOP-001`，资源延迟到回调与订阅处理器归零后释放。
- 注册句柄由注册方在自身 `OnStopAsync` 中释放；注册表停止后句柄释放为安全无操作；注册表不自动释放命令句柄，也不取消或等待在飞命令。
- `OnDispose` 对已创建的注册表调用非阻塞停止，只释放非 UI 资源；不等待阻塞回调，也不触碰界面、控件或 Dispatcher；服务未创建时停止与释放均为空操作。

## 测试接缝

- 生产使用无参构造函数与默认上下文；测试通过内部构造函数接收 `CommandsModuleContext`（停止预算），通过真实 `InjectAsync` 注入测试模块管理器提供条件服务，并由 `InternalsVisibleTo` 访问内部注册表与条件订阅。
- `DefaultCommandRegistry` 的内部构造函数接收 `Lazy<IActionConditionStateService>`（或直接的服务实例）与可选 `ILogger`，测试用记录型日志断言 `LYRE-CMD-001` 到 `004` 与 `LYRE-STOP-001`，不依赖真实日志实现或 `LogHub` 初始化。
- 注册表内部暴露 `Start()`、`StopAsync(CancellationToken)` 作为订阅与共享截止时间的等待 API，以及 `WhenResourcesReleased` 任务供测试确认延迟释放；条件变化用真实 `ActionConditionsModule` 或 `OnConditionChanged` 内部入口确定性驱动，并发与阻塞用 `TaskCompletionSource` 与屏障驱动，不使用 `Thread.Sleep`。
- 模块契约测试直接走 `InjectAsync`/`StartServiceAsync`/`StopServiceAsync`/`Dispose` 与 `Build().Value`；宿主真实扫描与 `--plugins` 输出另在 `PLAN-0010` T05 验证。

## 已知缺口

- 运行期单个插件停用/重建依赖 cangming 管理器的 quiescence 前置条件，本期只覆盖协作式宿主关停，缺口登记为 `G-QUIESCE`（`DESIGN-0006` §9.1）。
- 执行体的内部超时由命令实现通过 `CommandResult.TimedOut` 表达，注册表不提供超时参数与计时器；长任务、单飞与取消由命令实现负责。
- 本地化键解析与缺键回退由消费者与 `PLAN-0008` T02b 的本地化 helper 保证，本模块不解析 `TitleKey`/`CategoryKey`/`DescriptionKey`。
- 未引入 `TimeProvider` 或假定时器，截止时间通过调用方传入的 `CancellationToken` 与上下文预算注入；需要更细的虚拟时钟测试时再在内部构造增加接缝。

## 边界变化时改哪份文档

先改 `docs/design/lukan/DESIGN-0006-命令注册表与动作条件.md` §4、§5、§7.2 与 §10 以及 `docs/plans/lukan/PLAN-0010-命令注册表与动作条件实施.md` 的 T03，再改 `ImageLyre.Contracts/Commands` 的契约与本文件；消费方接入时同步改 `DESIGN-0006` §7.3 与测试工程 README，不在本工程内私自扩展契约或事件语义。
