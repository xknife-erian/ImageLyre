# UnitTest.ImageLyre.Module.HabitService

`IHabitService` 契约与 `ImageLyre.Module.HabitService` 服务插件的单元测试工程：默认值、内存标记与显式刷盘、TOML 往返、分组路径、损坏留档、重置、未知键保留、原子写失败，以及 T06 的上下文路径、`Module` 单实例、`OnStopAsync` 刷盘与 `OnDispose` 兜底。

## 意义

习惯是软件自动产生的隐式状态，丢了只是回到默认行为，因此它的持久化口径与首选项刻意不同：读缺文件不抛、写失败不抛、文件损坏改名留档后从空状态开始；但写盘仍必须是原子的，且记录与刷盘必须分开，否则窗口拖动会变成逐次写盘。本工程把这些口径钉成断言，避免后续壳接线时把「记录只改内存」「损坏不阻塞启动」这类约定悄悄改掉。

## 边界（不放什么）

- 不放壳接线测试：窗口几何、面板宽度与 MRU 的读写时机属于壳/后续任务，本工程只测服务本身与插件装载。
- 不放真实应用数据目录：所有用例把路径注入临时目录，不读写 `%LOCALAPPDATA%/ImageLyre`；默认路径只断言常量拼接结果。
- 不放首选项服务：习惯服务的 TOML 读写独立实现，测试不引用 `ImageLyre.Module.PreferenceService`。
- 不放进程级启动：不启动 App、不初始化日志实现、不跑 Bootstrap。

## 测试口径

严格先红后绿：先建服务与模块骨架（方法体 `throw new NotImplementedException()`）与用例，运行看真实红，再实现到绿；T06 的 `OnStopAsync` 刷盘与上下文路径用例先红后绿。交付前做改坏验证（把 `Flush` 改成不落盘、把损坏留档去掉、把 `Record` 改成每次写盘、去掉服务缓存或去掉 `OnStop` 刷盘，各预期用例必须变红，恢复后绿）。

## 依赖方向

引用被测工程 `ImageLyre.Module.HabitService`（进而传递拿到 `ImageLyre.Contracts` 与 `Tomlyn`），以及 `xunit.v3`、`xunit.runner.visualstudio`、`Microsoft.NET.Test.Sdk` 与 `FluentAssertions`。不引用 App、Bootstrap、首选项工程或任何其他插件工程；被 `src/ImageLyre.slnx` 的 `/Tests/` 引用。

## 怎么跑

构建走 `dotnet build src/ImageLyre.slnx`；跑测试直接执行产出的测试程序集，单跑一个类用 MTP 的过滤参数：

```powershell
dotnet tests\UnitTest.ImageLyre.Module.HabitService\bin\Debug\net10.0\UnitTest.ImageLyre.Module.HabitService.dll
dotnet tests\UnitTest.ImageLyre.Module.HabitService\bin\Debug\net10.0\UnitTest.ImageLyre.Module.HabitService.dll --filter-class *DefaultHabitServiceTests
```

`dotnet test` 在本机沙箱里会因为 MTP 的命名管道被拒而握手失败，这不是测试本身的问题。

## 边界变化时改哪份文档

先改 `docs/plans/lukan/PLAN-0007-首选项插件移植.md` 的 T05、`docs/design/lukan/DESIGN-0005-插件形态与依赖约定.md` §2.2/§4/§6 与 `ImageLyre.Module.HabitService/README.md` 的「契约与行为」，再改用例；新增值类型、迁移或壳接线时同步扩本工程。
