# UnitTest.ImageLyre.Module.Keybindings

`IKeybindingService` 契约与 `ImageLyre.Module.Keybindings` 服务插件的单元测试工程：插件声明、依赖与启动顺序、上下文与路径、生命周期与启动回滚；默认装载与 `CommandSurface.User` 过滤；`GetAll`/`FindByCommand`/`FindEffectiveByShortcut` 的 scope 优先级与回退、默认冲突；用户设置/解绑/恢复默认/整组重置/原子替换、预设隔离、`Shadowed`、孤儿覆盖与默认重载保留；`shortcuts.toml` 结构化往返、原子写、损坏/未知版本/语义/读取失败只读降级与备份、跨重启只读与恢复、写失败回滚；事件种类与顺序、异常隔离、热流无回放、回调不并发、停止等待在途提交与回调、停止后查询与写入无操作；以及真实命令注册表接入。

## 意义

键表是菜单、命令面板与快捷键显示的唯一状态来源，用户覆盖、预设切换、默认重载与存储只读降级决定了按键能否执行以及消费者看到的手势快照是否与文件一致。本工程把这些语义钉成断言，避免后续分发器与菜单接入时把默认冲突当成可执行、把损坏文件当成空覆盖写回、或在停止后继续派发事件或接受写入。

## 边界（不放什么）

- 不放按键分发与输入门：`IKeyboardShortcutDispatcher`、`Resolve`/`ExecuteAsync`、焦点与文本输入规则属于 `UnitTest.ImageLyre.Module.KeybindingDispatch`，本工程只验证键表服务返回的条目与冲突数据。
- 不放真实用户目录与真实宿主：所有存储路径在测试专用临时目录，不读写 `%APPDATA%`；不启动 App、不跑 Bootstrap、不依赖 `LogHub` 真实日志实现，模块生命周期用注入上下文与测试模块管理器验证。
- 不放 UI 与本地化：不引用 Avalonia、AtomUI、菜单或本地化服务；预设标题只断言稳定资源键，不解析显示文本。
- 不放真实时间等待：停止超时用零预算与上下文预算注入，并发用 `TaskCompletionSource`、通道与 `Task.Run` 驱动，不写 `Thread.Sleep`、`DateTime.Now` 或无种子随机。
- 不放测试专用注入通道：不通过 `Build(args)` 注入测试依赖，测试接缝只走内部构造与 `InternalsVisibleTo`。

## 测试口径

- 严格先红后绿：契约与模块测试先写失败用例并运行确认失败原因是功能缺失，再实现；交付前做改坏验证，分别把 scope 回退条件、用户冲突检查、存储版本校验与 `ReplaceUserKeybinding` 的占用者解绑改坏，确认对应用例变红后再还原。
- 断言以完整对象、精确枚举与具体命令 Id 为准，异常断言同时检查类型、参数名、诊断属性与消息要点；覆盖正反用例与写失败/只读/停止等失败路径。
- 并发与事件用 `TaskCompletionSource` 与通道等待确定性信号，超时只作挂起兜底；每条测试独立可单跑，共享状态只存在于每条测试自建的夹具中。
- 事件断言在订阅后先消费先前操作产生的事件，再等待本次操作的事件，避免订阅竞态把旧事件当成新事件；事件不并发与顺序通过阻塞回调与最大并发计数验证。

## 依赖方向

引用被测工程 `ImageLyre.Module.Keybindings` 取得键表服务与内部测试接缝；引用 `ImageLyre.Module.Commands` 与 `ImageLyre.Module.ActionConditions` 仅用于真实命令注册表与动作条件服务接入测试；引用 `xunit.v3`、`xunit.runner.visualstudio`、`Microsoft.NET.Test.Sdk` 与 `FluentAssertions`。不引用 App、Bootstrap、Shell 或任何 UI 工程；被 `src/ImageLyre.slnx` 的 `/Tests/` 引用。

## 怎么跑

构建走 `dotnet build src/ImageLyre.slnx`；跑测试直接执行产出的测试程序集，单跑一个类用 xUnit v3 的过滤参数：

```powershell
dotnet tests\UnitTest.ImageLyre.Module.Keybindings\bin\Debug\net10.0\UnitTest.ImageLyre.Module.Keybindings.dll
dotnet tests\UnitTest.ImageLyre.Module.Keybindings\bin\Debug\net10.0\UnitTest.ImageLyre.Module.Keybindings.dll -class *KeybindingOverrideTests
```

`dotnet test` 在本机沙箱里会因为 MTP 的命名管道被拒而握手失败，这不是测试本身的问题。

## 边界变化时改哪份文档

先改 `docs/design/lukan/DESIGN-0007-快捷键与键表系统.md` §4、§6、§7 与 `docs/plans/lukan/PLAN-0011-键表与快捷键系统实施.md` 的 `T02`，再改 `ImageLyre.Module.Keybindings` 的 README 与本病程的「测试口径」和用例；契约行为变化必须同步改 `ImageLyre.Shell.Contracts/Keybinding` 与 `ImageLyre.Contracts/Keyboard`，不在实现里私自扩语义。
