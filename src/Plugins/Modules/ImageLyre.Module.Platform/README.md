# ImageLyre.Module.Platform

## 意义

M1 的平台能力插件：以 `BasePicoModule<IPlatformCapabilities>` 向宿主提供当前操作系统类别与八项平台能力矩阵，是 `ImageLyre.Module.Performance` 与 `ImageLyre.Feature.Plugins` 的依赖提供方。M1 只把 Windows 的实测结果写死为支持，其余平台按未知处理，避免把“未实测”伪装成“可用”。

## 边界（不放什么）

- 不放平台适配实现：只回答能力是否存在，不实现托盘、凭据、通知、文件关联、URL scheme、单实例、自更新或崩溃转储。
- 不放 UI：不引用 Avalonia、AtomUI 或 SkiaSharp，也不创建控件。
- 不放运行期探测：M1 读 `RuntimeInformation` 后固定矩阵，不监听系统变化；`CapabilityChanged` 返回永不触发的流。
- 不覆盖 public 生命周期方法：只覆盖 `OnStartAsync`，构造函数只装配上下文；无资源时不写空 `OnStopAsync`/`OnDispose`。

## 依赖方向

本模块无模块契约依赖（`DeclareDependencies` 为空），`Module` 返回只读字段 `_capabilities`，`PlatformModuleContext` 为空；不通过 IoC 或插件清单通道获取任何服务。本工程引用 `ImageLyre.Contracts`（`IPlatformCapabilities`、`OperatingSystemKind`、`PlatformCapability`）、`Cangming.PicoPlugins`（Module 基类与 `[Plugin]`）与 `Cangming.Logs`（启动日志），另直接引用 `System.Reactive` 7.0.0 提供 `Observable.Never`；不被其他工程编译引用，由插件扫描发现，被 `ImageLyre.Module.Performance` 与 `ImageLyre.Feature.Plugins` 按契约消费。

## 边界变化时改哪份文档

先改 `docs/design/lukan/DESIGN-0005-插件形态与依赖约定.md` §2.2/§2.4 与 `docs/plans/lukan/PLAN-0009-插件形态统一.md` 的 T07，再改 `docs/design/lukan/DESIGN-0001-M1-插件骨架.md` §3.1、§3.6、§5.4、§5.5 与 `docs/plans/lukan/PLAN-0001-M1-插件骨架实施.md` 的 T14，最后改本文件与 `ImageLyre.Contracts/Platform/IPlatformCapabilities.cs` 的 XML 注释；macOS/Linux 实测矩阵变化同步改 `Internal/PlatformCapabilities.cs` 的 ponytail 与本文件。

## 提供什么

- `IPlatformCapabilities` 服务实例：当前操作系统类别与八项平台能力矩阵，`Module` 返回构造期固定实例。
- 永不触发的 `CapabilityChanged` 变更流；M1 不做运行期探测，没有托盘、凭据或通知实现。
- 无配置、无持久化、无事件订阅、无后台任务；供 `ImageLyre.Module.Performance` 与 `ImageLyre.Feature.Plugins` 按契约消费。

## 宿主基础设施例外

- 无 `ISupportUsingIoC`、`ISupportUsingPlugin` 或其他宿主服务例外。
- 本模块是提供方，不消费任何模块契约；`IPlatformCapabilities` 由插件扫描发现并作为模块服务产出，不经 IoC 容器解析。
- `PlatformModuleContext` 保持空，不携带路径、服务或其他状态；槽位与本地化通道不适用于本模块。

## 释放什么

- 本模块不持有订阅、窗口、文件句柄、定时器或后台线程，没有需要释放的资源；因此不覆盖 `OnStopAsync`/`OnDispose`，也不写空方法。
- `PlatformCapabilities` 为构造期固定的只读矩阵，`CapabilityChanged` 没有订阅源；实例随模块释放，不由本模块显式 Dispose。
- 模块不修改宿主或系统设置，不产生需要回滚的外部副作用。

## 测试接缝

- `tests/UnitTest.ImageLyre.Capabilities` 的 `PlatformCapabilitiesTests` 覆盖 Windows 与非 Windows 的矩阵口径；本模块没有额外构造 seam，测试使用内部可见的 `PlatformCapabilities` 类型。
- 不构造完整插件宿主、不启动桌面、不访问用户目录；宿主注册与 CLI 平台命令由治理/冒烟脚本覆盖。
- 平台矩阵变化时同步更新 `OperatingSystemKind` 分支测试与 `DESIGN-0001` 的能力口径。

## 已知缺口

- 运行期能力变化不探测，`CapabilityChanged` 永不触发；M1 只接受固定矩阵，动态探测留给后续平台适配任务。
- 非 Windows 平台按 `Unknown` 与不可用处理，未做 macOS/Linux 实测；实际能力矩阵的差异化需要单独任务与真实环境验证。
- 运行期插件启停与 `Stopped` 提供方语义不在 `PLAN-0009` 承诺内，归 G3/v2。
