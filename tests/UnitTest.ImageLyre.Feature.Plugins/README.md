# UnitTest.ImageLyre.Feature.Plugins

## 意义

`ImageLyre.Feature.Plugins` 的单元测试工程，覆盖 T05 插件中心 Feature 的内容提供者注册/撤销、无 host 的 CLI 启动、插件页用户层与诊断详情分层、空态与无管理按钮、健康结论、依赖投影、槽位基础表与 `Changed` 合并、报告摘要/日志尾选择/上限/导出、中英文完整性，以及 headless 窗口打开、单实例、关闭、停止、语言切换和旧运行五项。

## 边界（不放什么）

- 不放旧 `PluginsPanel` 三页签、旧 `lyre.plugins.refresh`、旧菜单/命令/工具栏/停靠面板测试；这些行为已在 T04 退役。
- 不放真实插件管理、安装、停用/卸载/更新按钮或市场行为；R0 插件中心只读。
- 不放 Bootstrap/App/UI.Desktop 的宿主服务注册与启动失败面；那些属于 `UnitTest.ImageLyre.Bootstrap`、`App` 与 `UI.Desktop`。
- 不启动真实桌面进程；窗口用 headless 会话和契约替身验证，真实冒烟留给 T06。

## 依赖方向

引用 `ImageLyre.Feature.Plugins`、`ImageLyre.Shell.Contracts`、`ImageLyre.Governance`、`ImageLyre.Localization`、`UnitTest.ImageLyre.UI.Headless`、xUnit v3、FluentAssertions 与测试 SDK；不引用 App、Bootstrap、其他 Feature 或 Module 实现。测试替身直接实现 `IPluginGovernance`、`IPluginProtectionPolicy`、`IPluginOperationAvailability`、`ISelfCheckDiagnostics`、`ISlotDiagnostics`、`IPluginCenterHost` 与可选性能模块构建器。

## 怎么跑

构建走 `dotnet build src/ImageLyre.slnx`；测试直接执行：

```powershell
dotnet tests\UnitTest.ImageLyre.Feature.Plugins\bin\Debug\net10.0\UnitTest.ImageLyre.Feature.Plugins.dll
```

## 测试接缝

- `PluginsFeatureTests`：提供者生命周期、CLI 无 host、用户/诊断分层、健康结论、报告服务、文案完整性、窗口生命周期、语言切换、旧运行五项与槽位事件合并。
- `TestDoubles`：治理/保护/操作/自检/槽位/宿主/性能的最小契约替身；测试不共享可变状态，临时导出目录按用例创建并清理。

## 边界变化时改哪份文档

先改 `docs/design/lukan/DESIGN-0010-插件中心与自检.md` §2/§6 与 `PLAN-0014` T05/T06，再改本文件与生产 README；旧 UI 退役测试迁移记录在 T04 与生产 README。
