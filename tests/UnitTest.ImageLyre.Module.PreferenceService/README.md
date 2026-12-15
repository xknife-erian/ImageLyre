# UnitTest.ImageLyre.Module.PreferenceService

`ImageLyre.Contracts/Preferences` 契约与 `ImageLyre.Module.PreferenceService` 服务插件的单元测试工程。它守住三件事：首选项值在「默认记录 → TOML 文件 → 内存映射」之间往返后仍是同一个值，服务在缺键、重复键、损坏文件与批量写入这些边界上的行为与移植前一致，以及 T05 的 `Module` 单实例、上下文路径、`OnStopAsync` 落盘与 `OnDispose` 兜底。

## 意义

首选项是唯一一份被所有插件写入、又被界面读取的持久数据，它的读写路径一旦漂移，症状会出现在别人的模块里。本工程因此把默认值、往返、重复键、损坏文件、未知键清理、选项板筛选、原子写与模块装载/停止路径都钉成可复跑的断言，其中若干条锁定的是**已经知道的缺陷**（见下节「特征化用例」），目的是让后续修复必须显式改动断言，而不是悄悄改变行为。

## 边界（不放什么）

- 不放界面测试：不构造窗口、编辑器或任何 Avalonia 控件，首选项窗口与编辑器属于后续的界面插件。
- 不放真实应用数据目录：所有用例把路径注入临时目录，不读写 `%APPDATA%/ImageLyre`；默认路径只断言常量拼接结果。
- 不放插件管理器的真实实现：模块装载路径用手写的 `IPluginManager` 测试桩，插件扫描本身由机制包的测试覆盖。
- 不放进程级启动：不启动 App、不初始化日志实现、不跑 Bootstrap。

## 测试口径

服务实现沿用「特征化测试」：它是从上游移植的既有实现，用例先按契约与上游行为写定，再让实现转绿；T05 的插件形态与生命周期改动（`Module`、上下文路径、`OnStopAsync` 落盘、失败不缓存、`OnDispose` 兜底）按先红后绿执行。对每一条断言做过改坏验证（把实现里的对应判断改坏，用例必须变红），报告里列出破坏点。

标了「已知问题」的用例锁定当前不理想但被有意保留的行为：

- 注册默认记录时重建 TOML 表会清空未被声明的键；
- 构造时遇到损坏 TOML 直接抛 `TomlException`，不留档也不回落；
- `BaseModulePreference.CreateRecord` 的 `forceResetToDefaultValue` 参数不生效。

修这些问题时同时改用例与 `ImageLyre.Module.PreferenceService` 的 README，不要只改一边。

## 依赖方向

引用被测工程 `ImageLyre.Module.PreferenceService`（进而传递拿到 `ImageLyre.Contracts` 与 `Tomlyn`），以及 `xunit.v3`、`xunit.runner.visualstudio`、`Microsoft.NET.Test.Sdk` 与 `FluentAssertions`。不引用 App、Bootstrap、主题或任何其他插件工程；被 `src/ImageLyre.slnx` 的 `/Tests/` 引用。

## 怎么跑

构建走 `dotnet build src/ImageLyre.slnx`；跑测试直接执行产出的测试程序集：

```powershell
dotnet tests\UnitTest.ImageLyre.Module.PreferenceService\bin\Debug\net10.0\UnitTest.ImageLyre.Module.PreferenceService.dll
```

`dotnet test` 在本机沙箱里会因为 MTP 的命名管道被拒而握手失败，这不是测试本身的问题。

## 边界变化时改哪份文档

契约或服务行为变化时先改 `docs/plans/lukan/PLAN-0007-首选项插件移植.md` §5、`docs/design/lukan/DESIGN-0005-插件形态与依赖约定.md` §2.2/§4/§6、`ImageLyre.Module.PreferenceService/README.md` 的「契约与行为」与「已知问题」，再改本文件与用例；新增编辑器或界面任务不落回本工程。
