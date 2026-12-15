# ImageLyre.Module.Performance

## 意义

M1 的性能监控插件：以 `BasePicoModule<IPerformanceMonitor>` 向宿主提供工作集、托管堆、线程数、CPU 与运行时长的按需快照。它声明 `Require<IPlatformCapabilities>` 与 `After<IPlatformCapabilities>`，因为采样口径最终以平台能力为准；快照中的单位与数值口径由契约固定。

## 边界（不放什么）

- 不放后台采样线程：`GetPerformanceSnapshot` 按需计算，`SnapshotUpdated` 返回永不触发的流。
- 不把平台能力缓存进构造函数：服务只通过 `Func<IPlatformCapabilities>` 在采样时取用上下文 `Lazy<IPlatformCapabilities>.Value`，构造函数与模块取用阶段零依赖求值。
- 不放 UI：不引用 Avalonia、AtomUI 或 SkiaSharp。
- 不覆盖 public 生命周期方法：只覆盖 `OnStartAsync` 与 `DeclareDependencies`；无资源，不写空 `OnStopAsync`/`OnDispose`。

## 依赖方向

模块依赖声明以 `PerformanceModule.DeclareDependencies` 为准：`Require<IPlatformCapabilities>` 保证提供方必须存在，`After<IPlatformCapabilities>` 只表达启动先后；平台能力经 `PerformanceModuleContext.Capabilities` 的 `Lazy<IPlatformCapabilities>` 取得。本工程引用 `ImageLyre.Contracts`（`IPerformanceMonitor`、`PerformanceSnapshot`、`IPlatformCapabilities`）、`Cangming.PicoPlugins`（Module 基类与依赖声明）与 `Cangming.Logs`（启动日志），另直接引用 `System.Reactive` 7.0.0；不被其他工程编译引用，由插件扫描发现，被 `ImageLyre.Feature.Plugins` 按契约可选消费。

## 边界变化时改哪份文档

先改 `docs/design/lukan/DESIGN-0005-插件形态与依赖约定.md` §2.2/§2.4 与 `docs/plans/lukan/PLAN-0009-插件形态统一.md` 的 T07，再改 `docs/design/lukan/DESIGN-0001-M1-插件骨架.md` §3.1、§3.6、§5.4、§5.5 与 `docs/plans/lukan/PLAN-0001-M1-插件骨架实施.md` 的 T14，最后改本文件与 `ImageLyre.Contracts/Diagnostics/IPerformanceMonitor.cs` 的 XML 注释；采样口径或 CPU 算法变化同步改 `Internal/PerformanceMonitor.cs` 的注释与 `UnitTest.ImageLyre.Capabilities`。

## 提供什么

- `IPerformanceMonitor` 服务实例：`PerformanceModule.Module` 按需创建并缓存单个 `PerformanceMonitor`，提供工作集、托管堆、线程数、CPU 百分比与运行时长快照。
- 平台能力依赖：`PerformanceModuleContext.Capabilities` 返回 `Lazy<IPlatformCapabilities>`，`PerformanceMonitor` 在采样时通过访问器读取，不在构造或注入阶段求值。
- 不提供配置、持久化、事件源或后台采样；`SnapshotUpdated` 返回永不触发的流。

## 宿主基础设施例外

- 无 `ISupportUsingIoC` 或 `ISupportUsingPlugin` 宿主服务例外；本模块只通过模块契约 `IPlatformCapabilities` 获取平台能力，不解析容器服务。
- `IPlatformCapabilities` 走 `Require` 与 `Lazy` 访问器，不通过 IoC；`After` 只约束启动顺序，不作为存在性保证。
- 本模块没有自定义宿主服务属性，`PerformanceModuleContext` 仅承载上述模块契约访问器。

## 释放什么

- 本模块没有事件订阅、窗口、文件句柄或后台线程；不创建需要释放的资源，因此不覆盖 `OnStopAsync`/`OnDispose`，不为了门禁写空方法。
- `PerformanceMonitor` 按需创建并被 `Module` 缓存，随模块实例释放；`SnapshotUpdated` 没有订阅源，不存在需要退订的订阅。
- 平台能力 `Lazy` 的求值失败由 `PerformanceMonitor` 的采样路径处理为缺省读数，不把失败缓存到模块字段。

## 测试接缝

- `tests/UnitTest.ImageLyre.Capabilities` 覆盖 `PlatformCapabilities`、`PerformanceMonitor` 的采样口径与构造函数零求值，以及 `PerformanceModuleContext.Capabilities` 的 `Lazy<IPlatformCapabilities>` 形态和模块的 `Require`/`After` 依赖声明。
- 测试使用内部可见的 `PerformanceMonitor`/`PlatformCapabilities` 与真实 `PerformanceMonitor` 构造函数，不创建真实插件宿主、不访问用户目录。
- 采样指标随运行环境波动，测试只断言 UTC 时间、正数范围与 CPU 区间等契约口径；治理面板与冒烟脚本覆盖真实启动链。

## 已知缺口

- CPU 百分比需要两次采样差值，首次调用按契约返回 0；没有后台线程或历史采样缓存。
- `PerformanceMonitor` 依赖的系统指标读取失败时以 0 表示，不区分平台不支持与读取失败；该口径由现有契约行为固定。
- 运行期插件启停与提供者停止后的消费者语义不在 `PLAN-0009` 承诺内，归 G3/v2。
