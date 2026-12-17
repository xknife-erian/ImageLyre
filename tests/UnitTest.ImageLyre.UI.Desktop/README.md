# UnitTest.ImageLyre.UI.Desktop

## 意义

本工程是第 8 套测试，守住 `ImageLyre.UI.Desktop` 的桌面 Presentation 契约：`PresentationPlan` 的组序与步骤顺序、轻量启动画面到主窗体的装配顺序、槽位诊断适配器的只读投影，以及 T04 插件中心宿主的提供者顺序与兜底入口。它把“桌面启动到底按什么顺序发生”与“v1 槽位怎样变成 Lyre 侧四列表”变成可断言的数据，而不是只能靠启动日志与人工点窗口确认。当前 `Startup/PresentationPlanTests.cs` 断言 `splash`/`composition`/`show` 三组的固定组序、组容量与扁平后的 Step Id 序列；`Diagnostics/SlotDiagnosticsAdapterTests.cs` 覆盖四列投影、附件类别映射、接入前后时序、无槽位/无附件/错误降级、事件失效合并、`Changed` 订阅/退订与 Detach/Dispose 后静默、事件风暴后的采集正确性与后台异步取消；`Startup/SlotDiagnosticsAttachTests.cs` 覆盖创建槽位步骤 attach；`PluginCenter/PluginCenterHostTests.cs` 覆盖提供者后进先出、撤销与兜底；`DesktopStopPlan` 的关壳/停宿主由 `smoke-m1.ps1` 的退出路径与失败注入实跑覆盖，不在本工程启动真实窗口。

## 边界（不放什么）

- 不放真实窗口：不启动 Avalonia 桌面会话、不创建真实插件中心/兜底窗口、不读真实插件产物，桌面行为由 `scripts/qa/smoke-m1.ps1` 覆盖；宿主入口测试使用注入的兜底动作验证顺序与错误路径。
- 不放 Bootstrap 内部测试：Host 构建、插件启动与 `ExitArbiter` 在 `tests/UnitTest.ImageLyre.Bootstrap`，本工程只测 Presentation 侧。
- 不放 App 入口测试：参数解析与桌面/CLI 分派属于 `tests/UnitTest.ImageLyre.App`。

## 依赖方向

引用 `ImageLyre.UI.Desktop`（经它取桌面诊断适配器与 `ImageLyre.Contracts.Diagnostics` 投影）、`ImageLyre.Shell.Attachments`（真实 `DockPaneAttachment` 夹具）、`Cangming.PicoPlugins.Avalonias`（真实工具栏/状态栏/内容附件夹具）、`xunit.v3`、`xunit.runner.visualstudio`、`Microsoft.NET.Test.Sdk` 与 `FluentAssertions`；不引用 `ImageLyre.App`、不引用任何 Feature 或 Module 工程。`PresentationPlan` 与各 Step 是 Presentation 的内部类型，测试经工程里的 `InternalsVisibleTo` 访问，不为了测试把它们改成公开契约；槽位消费者只用 `ISlotDiagnostics` 与 `SlotTableSnapshot`，只有适配器接入路径使用 v1 槽位管理器。被 `src/ImageLyre.slnx` 引用。

## 怎么跑

构建走 `dotnet build src/ImageLyre.slnx`；跑测试直接执行产出的测试程序集：

```powershell
dotnet tests\UnitTest.ImageLyre.UI.Desktop\bin\Debug\net10.0\UnitTest.ImageLyre.UI.Desktop.dll
```

`dotnet test` 在本机沙箱里会因为 MTP 的命名管道被拒而以握手失败退出，这不是测试本身的问题；runner 已由根 `global.json` 指定为 Microsoft.Testing.Platform。

## 边界变化时改哪份文档

先改 `docs/design/lukan/DESIGN-0002-启动宿主与编排模式.md` §7.5、§10.2 与 `docs/plans/lukan/PLAN-0002-启动宿主与编排模式实施.md` 的 T05–T07、T10 及本文件；桌面行为口径变化同时改 `docs/design/lukan/DESIGN-0001-M1-插件骨架.md` §7 与 `scripts/qa/smoke-m1.ps1` 的断言。
