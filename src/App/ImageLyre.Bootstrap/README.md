# ImageLyre.Bootstrap

## 意义

本工程承载“插件就绪之前”的启动链：在组合根尚未发布日志门面时兜底初始化、按宿主模式决定扫描期是否保留 Feature、登记两条插件程序集前缀、构建服务容器并把同一个日志工厂注册进去、调用 cangming 的 `PicoPluginSystem.Launch` 完成扫描与注册、解析 `IPluginManager`、通知容器已构建、启动全部插件并输出能力插件计数。这条链由 `HostPlan` 的 `plugins` 复合步骤执行，`BootstrapPlanRunner` 负责按扁平顺序执行、逐步骤写 `StartupReport` 并在硬失败时逆序回滚已完成的可回滚步骤；`ExitArbiter` 裁决进程关停的“开始一次、关停一次、可等待与超时”。它把这条链固定在一处，使桌面与无界面两种宿主共享同一份启动语义，而 `ImageLyre.App` 只处理入口分派、`ImageLyre.UI.Desktop` 处理轻量启动画面、主窗体挂载与桌面的关闭动作；若没有这一层，两种宿主就会各自复制一遍扫描、启动与关停顺序，任何一侧先改一步都会让插件清单在两边分叉。

## 日志

生产日志工厂由 `ImageLyre.App` 组合根创建并调用 `Cangming.Logs.NLog.DefaultLogging.Initialize` 装配；它负责按 application 名落 CSV、目录回退与进程生命周期。本工程的 `BootstrapHostBuilder.Build` **不拥有** 日志管线，只在 `LogHub` 尚未初始化时用传入工厂做兼容兜底，保证直接构建 Bootstrap 的测试与嵌入方仍有日志门面；生产路径不会覆盖组合根发布的 NLog 工厂。因此日志目录、失败回退与 stdout/stderr 分流规则看 `ImageLyre.App` 与 `ImageLyre.Welcome` 的 README。

## 边界（不放什么）

- 不放界面：不引用 Avalonia、AtomUI、SkiaSharp，不创建窗口、控件、槽位管理器或主窗体，这些属于 `ImageLyre.UI.Desktop` 与壳插件。
- 不放宿主分派：不解析启动参数、不判断桌面还是无界面、不初始化 Avalonia，`HostMode` 只是调用方传进来的输入。
- 不放业务服务：不创建 `LocalizationService`、不注册具体能力实现，宿主把需要共享的业务实例经 `BootstrapHostBuilder.Build` 的 `configure` 回调注册进容器；日志工厂是唯一例外，它是构建器的入参且插件管理器构造必需，由本工程注册。
- 不放插件：不按名字引用任何 `ImageLyre.Module.*` 或 `ImageLyre.Feature.*` 工程，扫描只按程序集文件名前缀发生。
- 不放桌面的关停顺序：`ExitArbiter` 只裁决开始/关停各一次、返回同一个任务与超时，先释放壳窗体再停宿主属于 Presentation 的关闭动作，不在本工程实现。
- 不放产品能力：M1 的 Bootstrap 里没有图像、ROI、测量、文档或设置代码，后续能力只能以插件形式接入。

## 准入状态

`BootstrapHostBuilder.Build` 在 `PicoPluginSystem.Launch` 之前按当前 `PicoPluginsOptions` 作用域创建并初始化 `FilePluginAdmissionPolicy`，把同一个实例写入 `PicoPluginSettings.Options.AdmissionPolicy` 与 `PicoPluginSettings.AdmissionPolicy`；因此用户禁用插件的状态可以跨重启保留，每次构建也不会复用上一作用域的内存策略。状态文件位于 `{UserDataRoot}/.cangming/plugin/state/imagelyre/{profile}/{hostBuild}/Cangming.PicoPlugins/v2/state.json`；没有状态文件时保持首次使用，纯启动不创建 `state/` 或 `installed/`，只由扫描缓存写入 `scan-cache/`。

状态不可读时的行为由 `LYRE_PLUGIN_ADMISSION_FAILURE` 显式选择：缺省 `FailStartup`，可选 `DenyAll` 或 `AllowAll`；其他值直接抛出，不静默当作空集。`FailStartup` 在构建阶段失败，`DenyAll`/`AllowAll` 交由 cangming 的启动期准入机制继续。该策略只负责启动过滤与启用前置判断，不提供运行期禁用；运行期启停仍依赖 cangming 槽位撤销 v2（ADR-0012 §2.7）。

## Installing

`Installing/` 是 G4 的宿主接缝：`PluginInstallPaths` 只按 `.cangming-scope.json` 找当前 app/profile/hostBuild/library=`Cangming.PicoPlugins`/schema=`1` 的实际安装根；`PluginCompatibilityPolicy` 只读 zip 根部 `plugin.json` 的 `v/id/version` 与 `lyre.requiresHost`；`IPluginInstallService` 只调用 cangming `PluginPackageInstaller.Stage` 并读取公开目录投影。没有 `Activate/Commit/Rollback`，不读 `.records`/`.staging` 私有格式。

T08 已接线：`BootstrapHostBuilder.Build` 在 `Launch` 前写入 `LYRE_PLUGIN_INSTALL_ROOT`/`PicoPluginsOptions.InstallRoot`、设置 `PicoPluginSettings.PluginManifestFileName = "plugin.json"`，并以组合根注入的宿主版本或默认 `1.0.0.0` 注册 `IPluginInstallService`；HostPlan 的 `host-services` 组新增只读 `host.install.audit`，只调用 `InspectInstalled()` 写安装审计日志，空根记录 `count=0`，失败不阻断启动。启动链不执行 Stage，安装仍只由显式调用触发；`SchemaOutdated` 是 `ImageLyre.Bootstrap.Installing` 日志事件，不进入治理诊断码表。

`plugin.json.version` 必须是四段（如 `1.0.0.0`）：cangming 0.1.12.1204 的 Stage 用 `Version.ToString(4)` 落安装键，三段会在 Stage 前以 `VersionNotFourPart` 拒绝；`lyre.requiresHost.min/max` 仍允许三段并在宿主侧规范化为四段比较。

## 依赖方向

引用 `Cangming.PicoPlugins`（`PicoPluginSystem`、`PicoPluginSettings`，`LogHub` 来自其传递依赖 `Cangming.Logs`）、`ImageLyre.Contracts`（供宿主在 `configure` 中注册契约实现）、`Microsoft.Extensions.DependencyInjection` 与 `Microsoft.Extensions.Logging.Abstractions`（直接使用 `IServiceCollection`、`ServiceProvider` 与 `ILoggerFactory`）。被 `ImageLyre.App` 引用；不被任何插件工程引用，也不引用任何插件工程或 UI 程序集。

## 边界变化时改哪份文档

先改 `docs/design/lukan/DESIGN-0001-M1-插件骨架.md` §3.1、§3.3、§3.7 与 §3.8 及本文件：`BootstrapHostBuilder.Build` 的签名或 HostPlan 步骤顺序变化必须同步回写 §3.3 的现行启动链，扫描前缀增删改 §3.7，失败与关停语义改 §3.8；`BootstrapPlanRunner`、`StartupReport` 与 `ExitArbiter` 的契约变化同时改 `docs/design/lukan/DESIGN-0002-启动宿主与编排模式.md` §7.4、§7.5、§10.2、§10.4 与 `docs/plans/lukan/PLAN-0002-启动宿主与编排模式实施.md` 的 T09/T10，以及 `docs/adr/lukan/ADR-0003-启动宿主与Presentation分层.md` §2 第 7、8 条；若改动使 Bootstrap 需要依赖 UI 或插件工程，先按 `docs/adr/lukan/ADR-0001-插件机制架构基线.md` §2.4 与 §2.5 修正架构基线，再动代码。宿主职责的挪动同时改 `ImageLyre.App` 与 `ImageLyre.UI.Desktop` 的 README。
