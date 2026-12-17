# ImageLyre.Governance

## 意义

G2 的只读治理实现：把 cangming 插件的运行状态、声明依赖、启动顺序与 Bootstrap 采集到的失败原因整理成一份不可变 `PluginSnapshot`，供桌面壳、Feature 与无界面 CLI 共用。它判断「装了什么、谁提供哪个契约、依赖有多深、哪里与发行清单不一致」，但不启用、不禁用、不安装、不卸载任何插件。`ReleaseManifestReader` 启动路径只接受 `lyre.release-manifest/v2`；`PluginProtectionPolicy` 与 `ReadOnlyPluginOperationAvailability` 分别给出 protected/critical 与 R0 管理操作不可用投影。

插件中心当前在 `Feature.Plugins` 的 `PluginCenterModel`/窗口内消费快照与读取 `ISelfCheckDiagnostics`、`ISlotDiagnostics`；`GovernancePanelModelBuilder` 是 G2 停靠面板时期的旧投影，仍保留在本工程并由测试覆盖，后续清理另立任务。

## 边界（不放什么）

- 不放 UI：不引用 Avalonia、AtomUI、SkiaSharp 或槽位词汇，插件中心窗口归 `ImageLyre.Feature.Plugins`。
- 不放插件实现：只读 `IPluginManager` 与 `IPluginDependencyProvider`/`IPluginStartupOrderProvider`，不引用任何插件工程。
- 不放运行期治理动作：本工程只产出快照、依赖树、分级、诊断与受限状态；启用、禁用、安装与升级留给 G3/G4。
- 不放日志文本解析：失败原因来自 `IGovernanceDiagnosticSink`；构造失败名册的 `BrokenPlugin.Info` 反射兜底只用于恢复真实 Id 与名称。

## 依赖方向

引用 `ImageLyre.Contracts`（治理 DTO、`IGovernanceDiagnosticSink`）与 `Cangming.PicoPlugins`（`IPluginManager`、插件状态、依赖与启动顺序声明、`IModuleBuilder<>`）。不引用契约以外的共享库、UI、槽位或任何插件工程。由 App 创建并注册，壳、Feature 与 CLI 经 IoC 解析同一实例。

## 边界变化时改哪份文档

先改 `docs/design/lukan/DESIGN-0001-M1-插件骨架.md` §5.8–§5.11 与 `docs/plans/lukan/PLAN-0002-G2-只读治理.md` 的 T01–T11，再改本文件、`ImageLyre.Contracts/Governance` 与本工程的测试；清单路径或 schema 变化同步改 T04 的实现与 App 的 Content 条目。
