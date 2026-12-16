# UnitTest.ImageLyre.Module.Commands

`ICommandRegistry` 契约、`CommandDisplayText` 命令展示回退与 `ImageLyre.Module.Commands` 服务插件的单元测试工程：注册字段校验与诊断码、句柄代际与注销幂等、查询与消费面过滤、`CanExecute` 与缺失键诊断、可用性事件语法与 diff、条件意图合并与 `Resync`、并发写者与快照一致、分发中嵌套、执行失败表、停止原子门与共享截止时间、订阅退订等待自身 in-flight、标题/分类/描述按资源键与回退文本解析且不返回裸键，以及模块声明与生命周期。

## 意义

命令注册表是菜单、工具栏、快捷键、命令面板与自动化入口的共同目录，可用性 diff 的事件语法、句柄代际与停止门决定了命令切换、插件回滚与宿主关停时消费者看到的状态是否与快照一致。本工程把这些协议钉成断言，避免后续 About 等真实消费者接入时把旧句柄误删新注册、把停止后的写入变成异常、或在回调与订阅处理器仍在飞时释放资源。

## 边界（不放什么）

- 不放动作条件服务内部测试：条件字典、`When` 语法、条件队列与条件停止协议属于 `UnitTest.ImageLyre.Module.ActionConditions`，本工程只通过 `ActionConditionsModule` 的公开服务与测试替身验证命令模块对契约的使用。
- 不放真实宿主扫描：不启动 App、不跑 Bootstrap、不初始化 `LogHub` 真实实现；模块声明用特性与类型断言，宿主输出由计划收口任务验证。
- 不放真实时间等待：并发与阻塞用 `TaskCompletionSource` 与屏障驱动，停止截止时间通过内部 `CancellationToken` 与上下文预算注入，不写 `Thread.Sleep`、`Task.Delay` 或 `DateTime.Now`。
- 不放 UI 与 IoC：不引用 Avalonia、AtomUI、菜单、本地化实现或治理服务；命令展示回退用例使用测试内假 `ILocalizationService`，其余测试只使用内部构造、真实 `InjectAsync` 与 `InternalsVisibleTo` 接缝。

## 测试口径

严格先红后绿：按注册与句柄、查询与可用性、事件与条件 diff、执行失败表、停止与订阅、模块生命周期的顺序先写失败测试，运行看真实失败，再实现到对应测试类全绿。交付前做改坏验证：临时把可用性 diff、句柄代际判断与停止门中的判断改坏，确认对应断言变红后还原，并按 `git diff --check` 与状态核对干净。

## 依赖方向

引用被测工程 `ImageLyre.Module.Commands`（进而传递拿到 `ImageLyre.Contracts`、`Cangming.PicoPlugins` 与 `Cangming.Logs`）、`ImageLyre.Module.ActionConditions`（仅用于经公开模块构造真实条件服务）、`xunit.v3`、`xunit.runner.visualstudio`、`Microsoft.NET.Test.Sdk` 与 `FluentAssertions`。不引用 App、Bootstrap 或任何其他插件工程；被 `src/ImageLyre.slnx` 的 `/Tests/` 引用。

## 怎么跑

构建走 `dotnet build src/ImageLyre.slnx`；跑测试直接执行产出的测试程序集，单跑一个类用 MTP 的过滤参数：

```powershell
dotnet tests\UnitTest.ImageLyre.Module.Commands\bin\Debug\net10.0\UnitTest.ImageLyre.Module.Commands.dll
dotnet tests\UnitTest.ImageLyre.Module.Commands\bin\Debug\net10.0\UnitTest.ImageLyre.Module.Commands.dll --filter-class *DefaultCommandRegistryTests
```

`dotnet test` 在本机沙箱里会因为 MTP 的命名管道被拒而握手失败，这不是测试本身的问题。

## 边界变化时改哪份文档

先改 `docs/design/lukan/DESIGN-0006-命令注册表与动作条件.md` §4、§5、§7.2、§10 与 `docs/plans/lukan/PLAN-0010-命令注册表与动作条件实施.md` 的 T03，再改 `ImageLyre.Module.Commands/README.md` 与本病程的「测试口径」和用例；契约行为变化必须同步改 `ImageLyre.Contracts/Commands`，不在实现里私自扩语义。
