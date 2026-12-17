# ImageLyre.Feature.Plugins

## 意义

本工程保留为核心 Feature 的 `lyre.feature.plugins` 身份与最小插件壳，显示名为「插件中心」；T04 只完成旧停靠面板、旧顶层「插件」菜单、工具栏刷新、`lyre.plugins.refresh` 命令与旧附着物的退役，T05 将在此壳上注册 `IPluginCenterContentProvider` 并实现新的只读插件中心窗口。

## 边界（不放什么）

- 不保留旧停靠面板 `PluginsPanel`、旧菜单/命令、工具栏刷新按钮、状态栏片段或旧 `RefreshCommand` 包装。
- 本任务不创建插件中心窗口内容，不实现插件列表、诊断分组或自检报告；这些属于 T05。
- 不是插件管理服务：不安装、更新、卸载、启用、禁用或重启插件。
- 不引用任何 Module 或其它 Feature 工程；旧的多余引用在 T05 完成新内容时一并收敛。

## 依赖方向

本工程当前只依赖 `Cangming.PicoPlugins` 的 Feature 基类并保留 `lyre.feature.plugins` 声明；不解析宿主 IoC、不经模块依赖取用服务，也不注册任何菜单、命令或槽位附着物。T05 引入内容提供者时再按 `IPluginCenterHost` 的可选/延迟消费规则补齐依赖声明与引用。

## 边界变化时改哪份文档

先改 `docs/design/lukan/DESIGN-0010-插件中心与自检.md` §2/§4/§6 与 `PLAN-0014` 的 T04/T05，再改本文件与本工程测试。T04 旧 UI 退役口径已在本文件登记；T05 接管窗口与内容提供者时继续更新本文件。

## 提供什么

- `[Plugin(id: "lyre.feature.plugins", name: "插件中心")]` 的核心 Feature 身份与最小可启动壳。
- 不再提供旧菜单、命令、工具栏、停靠面板或旧 `lyre.plugins.refresh` 描述符。

## 宿主基础设施例外

- 当前不消费宿主基础设施，也不实现 `ISupportUsingIoC`；旧治理、本地化与菜单 IoC 解析已随退役移除。T05 的 `IPluginCenterHost` 作为可选/延迟服务接入时再登记门禁白名单。

## 释放什么

- 当前没有命令、菜单、订阅、附件或窗口句柄需要释放；停止与释放只由基类完成。T05 接入内容提供者后必须在其 `OnStopAsync`/`OnDispose` 撤销注册并关闭窗口。

## 测试接缝

- `tests/UnitTest.ImageLyre.Feature.Plugins` 守住插件身份、最小启动与停止、旧菜单/命令/工具栏/面板不再出现，以及旧 `PluginsPanel`/`RefreshCommand` 类型已删除。测试不构造真实窗口，不再覆盖旧面板三页签。

## 怎么跑

构建走 `dotnet build src/ImageLyre.slnx`；测试直接执行：

```powershell
dotnet tests\UnitTest.ImageLyre.Feature.Plugins\bin\Debug\net10.0\UnitTest.ImageLyre.Feature.Plugins.dll
```

## 已知缺口

- 插件中心窗口与内容提供者尚未接入，`lyre.plugins.center` 入口当前在桌面宿主走兜底诊断窗口；由 T05 接管。
- 旧 `PluginsPanel` 与旧三页签治理视图已删除，相关测试已迁移为退役与最小壳断言；T05 的新窗口测试将另行补充。
