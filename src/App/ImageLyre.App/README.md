# ImageLyre.App

## 意义

本工程是进程入口与分派点：解析启动参数、把控制台固定为 UTF-8，然后按命令分派。正常桌面入口是独立的 `ImageLyre.Welcome.exe`，它以 `--session` 拉起本工程；直接启动 App 必须显式 `--dev`，无参数会以退出码 2 拒绝。桌面分支创建 `LocalizationService`、注册 `AppStringSource`、创建 NLog 工厂（application=`ImageLyre`），再启动 AtomUI 桌面生命周期，把 `IClassicDesktopStyleApplicationLifetime`、本地化服务与日志工厂一并交给 `ImageLyre.UI.Desktop` 的 `DesktopStartup`；CLI 分支用 NLog（application=`ImageLyre.Cli`）初始化文件管线，把参数交给 `Cli/CliHost.cs` 执行 `--version`、`--plugins`、`--help` 或拒绝无效参数，期间不构造 `AppBuilder`、不触碰任何 Avalonia 类型。把两条分支的判定收在入口一处，是为了让同一份产物既能带界面启动，也能在没有桌面环境时被 CLI 调用，而不出现“先初始化 UI 再想办法把它关掉”的半桌面状态。

## 日志

桌面与 CLI 分别使用 `ImageLyre`、`ImageLyre.Cli` 两个 application 落盘，默认目录为 `%LocalAppData%\<application>\logs`；`LYRE_LOG_DIR` 可显式覆盖一个目录（测试与可移植部署）。日志文件由 `Cangming.Logs.NLog.DefaultLogging` 装配：CSV 四列、异步写入、启动时清理总量，路径与失败回退由基座负责。桌面与 CLI 的 Host 启动命令仍把同一批事件镜像到 stderr，保证现场诊断与冒烟文本；CLI 的 stdout 始终只有命令结果。

日志失败不阻断启动：工厂创建、目录解析或 NLog 装配失败只向 stderr 写一行诊断，必要时退回空日志工厂；`--version` 的 stdout 仍只有版本行。欢迎器的日志是独立的 `ImageLyre.Welcome` 目录，见 Welcome README；本工程不引 Welcome。

启动诊断：桌面与 CLI 组合根把 `DefaultLogging.Initialize` 返回的实际日志目录与回退原因放入 `SelfCheckDiagnosticsOptions`，由 `HostDiagnosticsRegistration` 注册共享保护/自检服务；启动成功或失败时由 `AppBootstrapService` 原子写 `%LOCALAPPDATA%\ImageLyre\startup-last.json`（`lyre.startup/v1`），失败面读取同一载荷。`--dev` 失败时 `DesktopStartup` 把实际日志目录/回退原因传给启动画面，Welcome 会话则通过 `LOGDIR` 行与载荷读取；本工程不自己重算默认日志目录。

## 边界（不放什么）

- 不放桌面编排：轻量启动画面、Generic Host 启动、槽位管理器、取壳、Feature 附着、主窗体显示、关停收口与冒烟回调都在 `ImageLyre.UI.Desktop`；本工程的 `App` 只判断生命周期类型并转交 `DesktopStartup.RunAsync`，`OnFrameworkInitializationCompleted` 内不出现任何启动项或顺序。
- 不放插件扫描与启动：扫描前缀、容器构建、`PicoPluginSystem.Launch`、插件启动与关停都在 `ImageLyre.Bootstrap`；`CliHost` 通过 `BootstrapHostBuilder.Build` 构建 `IHost` 并在 `--plugins` 结束后停止、释放宿主，不复制 Bootstrap 的顺序。桌面分支不直接调用 Bootstrap。
- 不按名字登记插件：插件只经 `ImageLyre.App.csproj` 的通配 `ProjectReference` 被发现，新增插件不改本工程文件；按名字的插件引用一律禁止，验收 E 检查按名引用数为 0。
- 不放本地化实现与资源聚合：`LocalizationService` 在 `ImageLyre.Localization`，启动画面文案源与资源键在 `ImageLyre.UI.Desktop.Localization`；本工程只创建服务实例并把它交给 Presentation。
- 不放第四条命令与业务命令：`Cli/CliHost.cs` 只有 `--version`、`--plugins`、`--help` 三条命令，业务命令按 `ADR-0001` §2.5 归 G2；CLI 文本是机器可读接口，不经过 `ILocalizationService`，也不做本地化。
- 不放产品能力与主界面布局：没有图像、ROI、测量、文档、设置代码，也没有菜单、状态栏、面板容器；主题首帧选择由 `Program` 在 `AppBuilder` 前同步读 `preferences.toml` 并交给 `WithInitialTheme`，App 不实现主题服务、切换菜单或偏好存储。
- 不保留旧的编排门闩：`CompositionGate` 与 `BootstrapHost` 已随 T08/T09 删除，关停语义由 Bootstrap 的 `ExitArbiter` 与 Presentation 的 `DesktopStopPlan` 承接；App 内不再有生产死代码。

## 调试启动

`Properties/launchSettings.json` 把每种启动形态各设一个调试档案，`dotnet run --project src/App/ImageLyre.App --launch-profile <名称>` 或 Visual Studio 的启动下拉框都能选到；档案只服务本机调试，不参与发布产物。正常桌面入口是 App 输出目录里的 `ImageLyre.Welcome.exe`；直接启动 App 必须显式 `--dev`，无参数会以退出码 2 拒绝。

| 档案 | 等价启动参数 | 观察点 |
| :--- | :--- | :--- |
| `ImageLyre（桌面）` | `--dev` | 进程内启动画面，壳创建后关闭；失败时同一画面显示原因与退出 |
| `ImageLyre 调试直连（无启动画面）` | `--dev` | 开发者直连模式，行为同上 |
| `ImageLyre 无参数（退出码 2）` | 无参数 | stderr 提示必须由 Welcome 带 `--session` 或使用 `--dev`，退出码 2 |
| `ImageLyre --version` | `--version` | stdout 一行版本，退出码 0 |
| `ImageLyre --plugins` | `--plugins` | stdout 插件清单与汇总行，Bootstrap 日志写文件并镜像到 stderr |
| `ImageLyre --help` | `--help` | 用法与退出码约定，退出码 0 |
| `ImageLyre 未知参数（退出码 2）` | `--bogus` | stderr 回显参数原文，退出码 2 |
| `ImageLyre 桌面冒烟（自动关闭）` | `--dev` 与环境变量 `LYRE_SMOKE_CLOSE_MS=1500` | 窗口 1.5 秒后自关，退出码 0 |

`LYRE_SMOKE_CLOSE_MS` 与 `LYRE_SMOKE_GOVERNANCE` 由 `ImageLyre.UI.Desktop` 的 `DesktopSmokeHooks` 读取，挂在 `PresentationPlan` 之外，只在取值为约定值时生效。菜单展开与中英切换已由 `tests/UnitTest.ImageLyre.UI.Headless` 的 headless 测试覆盖，不再保留对应的桌面冒烟钩子。

## 依赖方向

引用 `Avalonia`、`Avalonia.Desktop` 与 `AtomUI.Desktop.Controls` 承载桌面生命周期、`UseAtomUI` 与平台探测；引用 `ImageLyre.UI.Desktop` 取得 `DesktopEntry`、`DesktopStartup` 与启动画面文案源；引用 `ImageLyre.Bootstrap` 供 CLI 兼容入口使用；引用 `ImageLyre.Localization` 取得 `LocalizationService`；引用 `ImageLyre.Contracts` 取得 `ILocalizationService`。CLI 清单读取直接使用 `Cangming.PicoPlugins` 的 `IPluginManager`、`PluginInfo` 与 `IPicoFeatures`。日志直接引用 `Cangming.Logs.NLog`、`NLog` 与 `NLog.Extensions.Logging`：组合根负责文件管线和 stderr 镜像，`Microsoft.Extensions.Logging.Abstractions` 提供 `ILoggerFactory` 契约。本工程不再引用 `ImageLyre.Shell.Contracts` 与 `ImageLyre.Shell.Menus`：取壳与菜单注册表都随桌面编排移入 Presentation。不按名字引用任何插件工程，也不为 `ImageLyre.Shell.Attachments`、路线包等插件依赖做编译引用：插件主程序集经 `ImageLyre.App.csproj` 里唯一一条指向 `src/Plugins/**/*.csproj` 的通配 `ProjectReference` 进入构建顺序与输出目录，插件自己的依赖由 `src/Plugins/Directory.Build.props` 的 `CopyLocalLockFileAssemblies` 与仓库根 `PluginOutputMerge.targets` 归并进来（测试工程导入同一份目标）。按名字的 `ImageLyre.Module.*`、`ImageLyre.Feature.*` 插件引用一律禁止。本工程是进程入口，不被其他工程引用。

## 边界变化时改哪份文档

先改 `docs/design/lukan/DESIGN-0001-M1-插件骨架.md` §3.1 的 `ImageLyre.App` 行、§3.3 的编排骨架与 CLI 分支、§3.7 的产物复制机制、§4.4 的启动画面与欢迎界面、§5.6 的本地化契约，再改 `docs/design/lukan/DESIGN-0002-启动宿主与编排模式.md` §7.4、§7.5 与 `docs/adr/lukan/ADR-0003-启动宿主与Presentation分层.md`，最后改本文件。宿主分派规则、CLI 命令集合与退出码、App 与 Presentation 的职责分界变化都要回写上述章节；若变化触及“App 不构建主窗体、不贡献槽位”的分界，先按 `docs/adr/lukan/ADR-0001-插件机制架构基线.md` §2.4 与 §2.5 修订架构基线再动代码；任务范围变化同步改 `docs/plans/lukan/PLAN-0002-启动宿主与编排模式实施.md` 的 T05–T08 与 `PLAN-0001` 的对应任务。
