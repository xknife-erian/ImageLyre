# ImageLyre.Module.ActionConditions

## 意义

本工程是动作条件服务插件：以 `BasePicoModule<IActionConditionStateService>` 的 `Module` 属性产出单一服务实例，保存应用级布尔条件表，解析并编译第一期 `When` 布尔表达式，用单一 drainer 在锁外按序推送 `ActionConditionChanged`，并在停止时执行有界等待与资源延迟释放。命令、菜单、工具栏、快捷键与界面显隐共用同一份条件快照，因此本模块只负责状态、表达式与事件，不替消费者决定条件键的命名空间归属或可用性语义。

## 边界（不放什么）

- 不放命令注册表：命令字典、注册代际、可用性 diff 与 `LYRE-CMD-*` 诊断属于 `ImageLyre.Module.Commands`，本工程不引用它，也不消费 `ICommandRegistry`。
- 不放 UI 与宿主服务：不引用 Avalonia、AtomUI，不实现 `ISupportUsingIoC` 或 `ISupportUsingPlugin`，不读菜单、主题、本地化或治理服务。
- 不放持久化与 ACL：条件表只在内存中存活，不写文件；第一期不实现写入前缀拦截，越界写入按 last-writer-wins 处理。
- 不放 Rx 公共面：契约与实现都不引用 `System.Reactive`，对外只暴露 BCL `IObservable<T>`，不暴露任何 `Subject`。
- 不放第二套事件语义：不记录条件历史、不提供回放、不做多窗口 scope、不做跨进程同步。
- 不支持字符串、数值、比较、属性访问、函数或正则；新增值类型须先改 `DESIGN-0006` §6.2/§12 并重新评审。
- 不覆盖 `Build(params object[])`：测试通过内部构造注入上下文、队列容量、停止预算与日志接缝，不把测试依赖带进生产签名。

## 契约与行为

- 状态：内部按 `(present, bool)` 保存；`GetActionCondition` 对缺失键返回 `false`，`TryGetActionCondition` 只在 present 时返回 `true`；`SetActionCondition(key, false)` 作用于缺失键会把键变为 present 并产生 `Set false` 事件，`RemoveActionCondition` 只对 present 键产生 `Removed` 事件。
- 等值与版本：present 且值相同的 `Set`、缺失键的 `Remove` 不改变状态、不递增版本、不入队；状态变化在锁内更新字典与版本并合并到待派发表，写操作不等待观察者。
- 队列：待派发键按 key 合并，保留最后一次写入的 Kind；队列容量默认 `1024` 个待派发键，合并已有键不占新容量；新键使待派发数超过容量时清空待派发表并登记 `Resync`，同时记录 `LYRE-COND-002`。
- 溢出与基线：`Resync` 在下一批只发一条 `ActionConditionChanged("", false, Resync)`，发送前把上次已分发快照置为溢出版本的完整快照；溢出版本之后的写入继续入队并在 `Resync` 之后与新基线比较。连续溢出未发送时合并为一次 `Resync` 并把目标基线推进到最新版本；`Resync` 已开始分发时的新溢出排队为下一次 `Resync`。
- 分发：单一后台 drainer 按写入版本顺序处理待派发键；只有最终态与上次已分发态不同的键才发事件，Kind 取最后一次写入；调用观察者前在同一把锁内检查 `stopped` 并登记 active，`OnStop` 在同一把锁内置 `stopped` 并等待 active 归零。
- 观察者：分发前对订阅者取快照，同一事件内按订阅顺序串行调用；分发中新增的订阅对下一次事件生效，分发中退订的订阅当前一次事件可能仍被送达；观察者异常被捕获并记日志，不影响其他观察者，流不调用 `OnError`。
- `When` 表达式：第一期只支持条件键、`true`/`false`、`!`、`&&`、`||` 与括号，按 `||` 最低、`&&` 次之、`!` 最高的优先级求值；条件键为点分层标识符；缺失键按 `false` 参与运算，`!missing` 为 `true`；语法错误与空表达式返回 `false` 并带错误说明，同时记录 `LYRE-COND-001`。
- 编译句柄：`ReferencedKeys` 返回不可变引用键集；每次 `Evaluate` 在同一把锁下读取全部引用键后脱离锁求值；句柄不复用状态，状态变化影响下一次求值；服务停止后句柄固定在最后快照上求值，`TryCompileCondition` 与 `EvaluateCondition` 返回 `false`，其中 `TryCompileCondition` 的 `error` 固定为 `service stopped`。
- 停止：`OnStopAsync` 用上下文停止预算（默认 5 秒）创建唯一 `CancellationTokenSource`，调用服务 `StopAsync` 设置 `stopped`、丢弃未派发事件并等待 drainer 与当前回调结束；截止时间内未完成时记录 `LYRE-STOP-001`，保持停止调度但不释放仍被回调访问的资源，回调归零后再释放；`OnStopAsync` 重复调用幂等。
- 生命周期：`OnStartAsync` 只记录就绪日志，不求值服务；`Module` 首次取用时创建服务并复用同一实例；`OnDispose` 以非阻塞方式兜底停止服务，不等待阻塞回调，也不触碰界面、控件或 Dispatcher。
- 诊断码：`LYRE-COND-001` 条件编译错误、`LYRE-COND-002` 条件队列溢出、`LYRE-STOP-001` 停止等待超时/资源延迟释放；日志统一经 `Cangming.Logs.LogHub` 取得 `ILogger`。

## 依赖方向

引用 `ImageLyre.Contracts` 取得 `IActionConditionStateService`、`IActionConditionExpression` 与 `ActionConditionChanged`；引用 `Cangming.PicoPlugins` 取得 `BasePicoModule`、`BaseModuleContext` 与 `[Plugin]`；引用 `Cangming.Logs` 取得 `LogHub`。模块不声明任何模块契约依赖，`ActionConditionsModuleContext` 只持有队列容量、停止预算与服务实例；本工程不引用 `ImageLyre.Module.Commands`、其他插件工程、Avalonia、AtomUI 或 `System.Reactive`，只被 App 的通配工程引用发现，不被其他工程编译引用。

## 怎么跑

构建走 `dotnet build src/ImageLyre.slnx`；本工程没有入口，验证靠测试工程 `tests/UnitTest.ImageLyre.Module.ActionConditions`：

```powershell
dotnet tests\UnitTest.ImageLyre.Module.ActionConditions\bin\Debug\net10.0\UnitTest.ImageLyre.Module.ActionConditions.dll
```

## 提供什么

- `IActionConditionStateService` 服务实例：`ActionConditionsModule.Module` 返回单实例，首次求用时创建 `DefaultActionConditionStateService` 并启动 drainer，重复取用返回同一实例。
- `ActionConditionsModuleContext`：保存待派发队列容量、停止预算与服务实例；生产无参构造使用默认值，测试通过内部构造注入较短预算或较小容量。
- 条件流与编译句柄：`ActionConditionChanged` 为 hot、无回放的 BCL `IObservable<ActionConditionChanged>`；`TryCompileCondition` 产出实现 `IActionConditionExpression` 的内部句柄，调用方不持有需要释放的资源。
- 不提供命令注册、菜单/快捷键可用性、条件键 ACL、持久化或 `ISupportUsingIoC`/`ISupportUsingPlugin`。

## 宿主基础设施例外

- 无 `ISupportUsingIoC` 或 `ISupportUsingPlugin` 例外；本模块不使用宿主容器、不扫描插件清单、不读写菜单、主题、本地化或治理服务。
- 模块对外只通过 `IActionConditionStateService` 契约供其他插件以 `Require`/`Optional` 消费，消费者不引用本工程。

## 释放什么

- `OnStopAsync` 经上下文停止预算创建唯一 `CancellationTokenSource`，让服务停止接收新写入、丢弃未派发事件并等待 drainer 与当前回调；预算内完成时释放订阅表与事件流资源，超时只停止调度并记录 `LYRE-STOP-001`，资源延迟到 active 回调归零后释放。
- `OnDispose` 对已创建的服务调用非阻塞停止，只释放非 UI 资源；已创建的回调句柄与订阅由服务在停止后统一丢弃，不等待阻塞回调，也不触碰界面、控件或 Dispatcher。
- 服务未创建时 `OnStopAsync` 与 `OnDispose` 均为空操作，不会为了停止而创建服务。

## 测试接缝

- 生产使用无参构造函数与默认上下文；测试通过内部构造函数接收 `ActionConditionsModuleContext`（队列容量、停止预算），并由 `InternalsVisibleTo` 访问内部服务与服务上下文。
- `DefaultActionConditionStateService` 的内部构造函数接收队列容量与可选 `ILogger`，测试用记录型日志断言 `LYRE-COND-001`、`LYRE-COND-002` 与 `LYRE-STOP-001`，不依赖真实日志实现或 `LogHub` 初始化。
- 服务内部暴露 `StopAsync(CancellationToken)` 作为共享截止时间的等待 API，以及 `WhenResourcesReleased` 任务供测试确认延迟释放；并发与阻塞用 `TaskCompletionSource` 与屏障驱动，不使用 `Thread.Sleep`。
- 模块契约测试直接走 `StartServiceAsync`/`StopServiceAsync`/`Dispose` 与 `Build().Value`；宿主真实扫描与 `--plugins` 输出另在 `PLAN-0010` T05 验证。

## 已知缺口

- 运行期单个插件停用/重建依赖 cangming 管理器的 quiescence 前置条件，本期只覆盖协作式宿主关停，缺口登记为 `G-QUIESCE`（`DESIGN-0006` §9.1）。
- 条件键前缀 ACL、多窗口 scope、持久化与缺失键运行期诊断（`LYRE-CMD-004`）不在本模块；缺失键诊断由后续命令模块用 `TryGetActionCondition` 完成。
- 未引入 `TimeProvider` 或假定时器，截止时间通过调用方传入的 `CancellationToken` 与上下文预算注入；需要更细的虚拟时钟测试时再在内部构造增加接缝。

## 边界变化时改哪份文档

先改 `docs/design/lukan/DESIGN-0006-命令注册表与动作条件.md` §5.4、§6 与 §7.1 以及 `docs/plans/lukan/PLAN-0010-命令注册表与动作条件实施.md` 的 T02，再改 `ImageLyre.Contracts/ActionConditions` 的契约与本文件；消费者或命令模块接入时同步改 `DESIGN-0006` §7.2 与测试工程 README，不在本工程内私自扩展契约或事件语义。
