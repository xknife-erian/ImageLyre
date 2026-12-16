# UnitTest.ImageLyre.Module.KeybindingDispatch

`IKeyboardShortcutDispatcher` 契约与 `ImageLyre.Module.KeybindingDispatch` 分发插件的单元测试工程：插件声明、依赖与启动顺序、上下文与 `Lazy` 依赖、生命周期与启动回滚；同步 `Resolve` 的窗口失活、文本输入/IME 抑制与放行、`TextInput` 显式绑定优先、Canvas/Panel 本范围优先与无候选回退、Modal/CommandPalette 不回退、默认冲突携带 `Conflict`、命令不可用/冲突不消费、`Handled` 只在 `Ready`、不缓存 `CanExecute` 与同步不等待长命令；异步 `ExecuteAsync` 的成功/命令失败结果/非取消异常/调用方取消/自身停止/注册表停止或注销竞态映射、非 `Ready` 不执行、重复按键交给命令；以及模块依赖声明、构造与注入不求值、停止后 `NotHandled` 与无 UI/IoC/其他模块实现引用。

## 意义

分发器决定一次按键是交给焦点控件还是被快捷键消费，也决定命令是否在按键同步路由阶段被启动、取消与失败如何反馈给 Shell；把输入门、范围回退边界、冲突不消费与执行结果映射钉成断言，避免后续 Shell 接线时在文本输入中抢走字符、把不可用或冲突的命令当成可执行，或把命令异常抛进键盘事件。

## 边界（不放什么）

- 不放键表服务行为：默认、预设、用户覆盖、冲突生成与存储属于 `UnitTest.ImageLyre.Module.Keybindings`；本工程用符合契约的手写 Fake 提供 `FindEffectiveByShortcut` 与 `GetConflicts` 结果，不引用 `ImageLyre.Module.Keybindings` 的内部实现或其他模块实现。
- 不放真实 UI 与 Shell：不引用 Avalonia、AtomUI 或 Shell 工程，不启动窗口、不转换真实键盘事件、不依赖焦点控件；`KeybindingInputContext` 直接构造。
- 不放真实时间与用户目录：长命令与取消用 `TaskCompletionSource` 和取消令牌驱动，不写 `Thread.Sleep`、`DateTime.Now` 或无种子随机，不读写 `%APPDATA%`。
- 不放测试专用注入通道：不通过 `Build(args)` 注入依赖，测试接缝只走内部构造与 `InternalsVisibleTo`。
- 不放分发器职责之外的策略：不验证重复合并、单飞、命令取消或键表写入，本工程断言分发器不越界执行这些行为。

## 测试口径

- 严格先红后绿：先写失败用例并运行确认失败原因是功能缺失，再实现同步解析、异步执行与模块生命周期；交付前做改坏验证，分别把窗口失活判断、TextInput 文本键判断、显式范围优先、冲突匹配、`CanExecute` 不可用分支与 `ExecuteAsync` 异常/取消映射改坏，确认对应用例变红后再还原。
- 断言以完整 `KeybindingResolution`/`KeybindingDispatchResult`、精确状态枚举、具体命令 Id 与冲突对象为准，并同时断言 `Handled`、命令调用次数与是否调用执行入口。
- 替身只替代契约协作者：Fake `IKeybindingService` 按契约实现范围查找与冲突快照，Fake `ICommandRegistry` 记录 `CanExecute` 与 `ExecuteAsync` 调用并按测试配置返回、抛异常或阻塞；被测分发器始终使用真实内部实现。
- 并发与取消用 `TaskCompletionSource` 与取消令牌驱动，`WaitAsync` 的超时只作挂起兜底；每条测试独立可单跑，共享状态只存在于每条测试自建的夹具中。

## 依赖方向

引用被测工程 `ImageLyre.Module.KeybindingDispatch` 取得分发器、模块与内部测试接缝，并传递取得 `ImageLyre.Contracts` 与 `ImageLyre.Shell.Contracts` 契约；引用 `xunit.v3`、`xunit.runner.visualstudio`、`Microsoft.NET.Test.Sdk` 与 `FluentAssertions`。不引用 App、Bootstrap、Shell、Keybindings 或其他模块实现工程；被 `src/ImageLyre.slnx` 的 `/Tests/` 引用。

## 怎么跑

构建走 `dotnet build src/ImageLyre.slnx`；跑测试直接执行产出的测试程序集，单跑一个类用 xUnit v3 的过滤参数：

```powershell
dotnet tests\UnitTest.ImageLyre.Module.KeybindingDispatch\bin\Debug\net10.0\UnitTest.ImageLyre.Module.KeybindingDispatch.dll
dotnet tests\UnitTest.ImageLyre.Module.KeybindingDispatch\bin\Debug\net10.0\UnitTest.ImageLyre.Module.KeybindingDispatch.dll -class *KeyboardShortcutDispatcherResolveTests
```

`dotnet test` 在本机沙箱里会因为 MTP 的命名管道被拒而握手失败，这不是测试本身的问题。

## 边界变化时改哪份文档

先改 `docs/design/lukan/DESIGN-0007-快捷键与键表系统.md` §5、§6、§7 与 `docs/plans/lukan/PLAN-0011-键表与快捷键系统实施.md` 的 `T03`，再改 `ImageLyre.Module.KeybindingDispatch` 的 README 与本病程的「测试口径」和用例；契约行为变化必须同步改 `ImageLyre.Shell.Contracts/Keybinding` 与 `ImageLyre.Contracts/Keyboard`，不在实现里私自扩语义。
