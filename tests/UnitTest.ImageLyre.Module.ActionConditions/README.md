# UnitTest.ImageLyre.Module.ActionConditions

`IActionConditionStateService` 契约与 `ImageLyre.Module.ActionConditions` 服务插件的单元测试工程：状态三态、事件种类与合并、`When` 语法的编译与求值、引用键集、有界队列与 `Resync` 基线、单一 drainer 的并发与异常隔离、停止原子门、共享截止时间与资源延迟释放，以及模块声明与生命周期。

## 意义

动作条件服务是命令可用性与界面显隐的共同数据源，事件的合并与 `Resync` 基线决定了消费者看到的状态是否与快照一致，停止协议决定了插件卸载时回调与资源的释放边界。本工程把这些协议钉成断言，避免后续命令模块或壳接入时把 `Set(false)` 与 `Removed` 混同、把队列溢出静默丢事件、或在停止时越过 `stopped` 门继续回调。

## 边界（不放什么）

- 不放命令注册表测试：`ICommandRegistry`、可用性 diff、句柄代际与 `LYRE-CMD-*` 属于后续 `UnitTest.ImageLyre.Module.Commands`，本工程只验证动作条件服务与模块本身。
- 不放真实宿主扫描：不启动 App、不跑 Bootstrap、不初始化 `LogHub` 真实实现；模块声明用特性与类型断言，宿主输出由计划收口任务验证。
- 不放真实时间等待：并发与阻塞用 `TaskCompletionSource` 与屏障驱动，停止截止时间通过内部 `CancellationToken` 与上下文预算注入，不写 `Thread.Sleep`、`Task.Delay` 或 `DateTime.Now`。
- 不放 UI 与 IoC：不引用 Avalonia、AtomUI、菜单、本地化或治理服务；测试只使用内部构造与 `InternalsVisibleTo` 接缝。

## 测试口径

严格先红后绿：先建模块、上下文与服务的骨架并写用例，运行看真实失败，再实现到目标测试类全绿。交付前做改坏验证：临时把队列合并、停止门与 `When` 求值中的判断改坏，确认对应断言变红后还原，并按 `git diff --check` 与状态核对干净。

## 依赖方向

引用被测工程 `ImageLyre.Module.ActionConditions`（进而传递拿到 `ImageLyre.Contracts`、`Cangming.PicoPlugins` 与 `Cangming.Logs`），以及 `xunit.v3`、`xunit.runner.visualstudio`、`Microsoft.NET.Test.Sdk` 与 `FluentAssertions`。不引用 App、Bootstrap、Commands 工程或任何其他插件工程；被 `src/ImageLyre.slnx` 的 `/Tests/` 引用。

## 怎么跑

构建走 `dotnet build src/ImageLyre.slnx`；跑测试直接执行产出的测试程序集，单跑一个类用 MTP 的过滤参数：

```powershell
dotnet tests\UnitTest.ImageLyre.Module.ActionConditions\bin\Debug\net10.0\UnitTest.ImageLyre.Module.ActionConditions.dll
dotnet tests\UnitTest.ImageLyre.Module.ActionConditions\bin\Debug\net10.0\UnitTest.ImageLyre.Module.ActionConditions.dll --filter-class *DefaultActionConditionStateServiceTests
```

`dotnet test` 在本机沙箱里会因为 MTP 的命名管道被拒而握手失败，这不是测试本身的问题。

## 边界变化时改哪份文档

先改 `docs/design/lukan/DESIGN-0006-命令注册表与动作条件.md` §5.4、§6、§7.1、§10 与 `docs/plans/lukan/PLAN-0010-命令注册表与动作条件实施.md` 的 T02，再改 `ImageLyre.Module.ActionConditions/README.md` 与本病程的「测试口径」和用例；契约行为变化必须同步改 `ImageLyre.Contracts/ActionConditions`，不在实现里私自扩语义。
