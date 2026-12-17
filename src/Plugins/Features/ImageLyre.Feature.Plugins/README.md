# ImageLyre.Feature.Plugins

## 意义

本工程是 `lyre.feature.plugins` 内置核心 Feature，显示名为「插件中心」；它在宿主提供 `IPluginCenterHost` 时注册 `IPluginCenterContentProvider`，打开只读的插件/诊断模态窗口。窗口统一承载插件列表、健康概览、依赖、槽位基础表、启动与日志以及脱敏报告，旧停靠面板、旧「插件」菜单、工具栏刷新、`lyre.plugins.refresh` 命令与旧附着物已退役。

## 边界（不放什么）

- 不拥有“扩展→插件…”菜单或 `lyre.plugins.center` 命令，它们由 Shell 注册；本 Feature 只提供内容提供者，CLI/`--plugins` 无 `IPluginCenterHost` 时启动成功但不注册 provider。
- 不调用插件管理、安装、更新、卸载或生命周期服务；窗口无停用/卸载/更新按钮，R0 只读，`Origin` 不作安装来源，不伪造来源、权限、签名或许可字段。
- 不直接引用 Bootstrap、App、UI.Desktop 实现，不读取 `ISlotManager`；治理、保护策略、操作可用性、本地化按宿主契约消费，自检/槽位/入口按可选服务延迟解析，性能监控为可选模块依赖。
- 不复制 T02 的脱敏、行/字节/总大小上限与原子写规则；报告统一经 `SelfCheckReportFormatter`。
- 不实现 R1/R2/R3 安装、市场、运行期启停或签名模型。

## 依赖方向

引用 `ImageLyre.Contracts`、`ImageLyre.Shell.Contracts`、`ImageLyre.Governance` 与 Avalonia/AtomUI 控件包；通过 `ISupportUsingIoC` 消费 `IPluginCenterHost`、`ILocalizationService`、`IPluginGovernance`、`IPluginProtectionPolicy`、`IPluginOperationAvailability`、可选 `ISelfCheckDiagnostics`/`ISlotDiagnostics`，通过模块可选依赖消费 `IPerformanceMonitor`；不引用任何 Module 或其他 Feature 工程，不引用 Performance/Platform 插件实现。`IPluginCenterHost` 与自检/槽位服务缺失时分别降级为不注册 provider 或页面“不可用”。

## 提供什么

- `PluginsFeature`：实现 `IPluginCenterContentProvider`，启动时注册/停止/释放时撤销，窗口单实例生命周期与 UI 线程关闭。
- `PluginCenterWindow`：左侧“插件/诊断”导航，诊断含概览/自检、依赖、槽位、启动与日志；首屏健康结论与旧运行五项（OS/内存/运行时长来自宿主自检，线程/CPU 来自可选性能监控并标注来源与不可用原因）。
- `PluginCenterModel`：用户层插件行（名称/版本/状态/失败原因/内置核心标记）、诊断详情（Id/类型/程序集/依赖数/分级/契约/关键性/保护状态/操作原因）、健康结论、依赖树与槽位类别投影。
- `PluginCenterReportService`：摘要默认不含日志正文；支持包显式勾选日志尾、行/字节/总大小上限、预览、脱敏与原子写，不导出完整命令行参数。
- `PluginsStringSource`：中英文键完整，语言切换重建标题/导航/表头/按钮；主题使用 AtomUI 窗口与现有主题控件。

## 宿主基础设施例外

- 宿主服务经强类型 `PluginsFeatureContext` 解析；`ILocalizationService` 是强类型 `Resolve<ILocalizationService>` 调用点，其余服务走 `Resolve(Type)` 的可选/延迟解析，关闭/停止不反噬启动。
- 该新实现与 IoC 调用需在 `scripts/qa/verify-plugins-rules.json` 登记（T04 曾移除旧 Feature.Plugins 条目）；T05 按任务边界不改脚本，由 T06 复核登记并重跑门禁。

## 释放什么

- 停止时释放 `RegisterContentProvider` 句柄、在 UI 线程关闭窗口；窗口关闭时取消所有在途读取并退订治理、语言与槽位 `Changed`。
- `OnDispose` 只撤销内容提供者，不触碰控件或窗口；重复停止/释放幂等。
- 窗口刷新合并单待处理/单次投递；静态治理快照与实时自检/性能读数分离，手动刷新或事件才重读，关闭后的读取续体不触碰窗口。

## 测试接缝

- `tests/UnitTest.ImageLyre.Feature.Plugins` 覆盖提供者注册/撤销、CLI 无 host 启动、插件用户/诊断分层、空态与无管理按钮、健康结论、报告摘要/日志选择/上限/导出、中英文完整性、无拥有者窗口打开/单实例/关闭/停止、语言切换、旧运行五项与 Performance 缺失、槽位表与 `Changed` 合并。
- headless 窗口测试通过 `HeadlessUiTestBase` 串行执行；测试替身只实现宿主契约，不使用真实插件管理器、插件安装服务或 Bootstrap/App。

## 怎么跑

构建走 `dotnet build src/ImageLyre.slnx`；测试直接执行：

```powershell
dotnet tests\UnitTest.ImageLyre.Feature.Plugins\bin\Debug\net10.0\UnitTest.ImageLyre.Feature.Plugins.dll
```

## 已知缺口

- 报告导出固定写到用户文档的 `ImageLyre` 目录，尚无文件选择器；预览框显示脱敏 JSON，导出按钮复用最近一次预览。
- 自检服务当前没有 `Changed` 事件，窗口无法订阅自检变化；自检与日志在打开和手动/合并刷新时读取。
- 概览的 Performance 数据来自可选 `IPerformanceMonitor` 快照；未实现周期采样，只有显式刷新时更新。
- `verify-plugins` 的新 IoC 登记留待 T06 与门禁脚本同步；T05 不修改脚本。

## 边界变化时改哪份文档

先改 `docs/design/lukan/DESIGN-0010-插件中心与自检.md` §2/§4/§6 与 `PLAN-0014` 的 T05/T06，再改本文件与本工程测试；旧 UI 退役口径已在 T04 与 README 登记。
