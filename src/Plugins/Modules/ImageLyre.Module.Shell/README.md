# ImageLyre.Module.Shell

## 意义

M1 的壳插件：以 `BasePicoModule<IWorkbenchShell>` 的 `Module` 属性（单实例 `Lazy` 缓存 `ShellWindow`）产出主窗体，并在窗口构造期向 `IAttachmentRegistry` 贡献 `lyre.shell.toolbar`、`lyre.shell.viewport`、`lyre.shell.panel`、`lyre.shell.statusbar` 四个一级槽位。它把主窗体骨架、菜单栏、工具栏与辅助面板容器、视口空态、状态栏五段占位与状态栏读数槽位收在一个 UI 型 Module 里，App 只负责取壳挂窗与关停转发，不写布局代码；这样换壳实现时只换这个插件，启动链与 Feature 都不动。壳还经可选的模块依赖 `IHabitService` 记住主窗体的 `Width`/`Height`/`Left`/`Top`：构造时恢复合法记录，关闭时记录 Normal 状态几何并刷盘，习惯服务缺席时保持 1280×800 居中且不报错；主题菜单的「视图 → 浅色/深色/跟随系统」与标题/菜单文案由壳注册并随宿主服务刷新。

## 边界（不放什么）

- 不放 App 编排：不创建桌面生命周期、不注册本地化服务、不驱动 Bootstrap、不执行 `RegisterFeatureAttachments`，这些属于 `ImageLyre.App` 与 T12；壳只回答“窗口长什么样、槽位在哪里”。
- 不放 Feature 内容：工具栏、辅助面板与状态栏中段的真实附着物由 Feature 贡献，壳只提供容器、空态和排序渲染；面板空态“尚无测量”与视口空态“无图像”是壳的静态内容，状态栏五段是 M1 的规格占位。
- 不放真实菜单：菜单条保留「文件」与壳自有的「视图」；「视图」下浅色/深色/跟随系统三项调用 `IThemeService`，其余顶层菜单与菜单项由命令注册表平台插件与各 Feature 贡献（G2）。M1 不在壳里预置八个顶层，也不硬编码插件菜单。
- 不放 Bootstrap 与插件扫描：不解析启动参数、不初始化日志、不调用 `PicoPluginSystem`，这些在 `ImageLyre.Bootstrap` 与 App 入口。
- 壳文案资源化：实现 `ILocalizationSource`，提供 `lyre.shell.*` 的 zh-CN/en-US 文案；菜单、状态栏、视口/面板空态、窗口标题与语言菜单项都经 `ILocalizationService.Get` 取文本，语言切换只刷新已有控件的文本，不重建窗口。M1 只有中英两套，更多语言归后续任务。
- 不放产品能力：没有图像、ROI、测量、文档、设置代码，视口只是槽位容器。
- 不放窗口状态与其它习惯：只存 Normal 状态的四个几何值，不存 `WindowState`（最大化时跳过记录），也不存面板宽度与 MRU；这些留给后续任务，`// ponytail:` 已在 `WindowGeometry.Capture` 标注。
- 不放周期写盘：只在 `Closing` 时记录并 `Flush` 一次，拖动与缩放期间不写习惯文件；几何合法性（最小尺寸、有限数、与工作区相交至少 96px）由 `WindowGeometry` 判断，工作区取不到时只做尺寸校验。
- 不覆盖 `Build(params object[])`：壳没有按参数产出不同窗体的产品需求，普通服务入口只走 `Module` 属性；窗口由基类默认 `Build()` 的 `Lazy` 首次求值触发。

## 依赖方向

模块契约声明以 `ShellModule.DeclareDependencies` 为准（当前只有 `IHabitService` 的 `Optional`），取用入口是 `ShellModuleContext`；宿主基础设施 `ILocalizationService`、`IMenuRegistry`、`IThemeService` 经 `ISupportUsingIoC` 由 context 的强类型属性解析，槽位管理器走 `ISupportSlotManager`，二者都不写进依赖声明。本工程只编译引用契约、附着词汇与机制/界面包，不引用任何其他插件或 Feature 工程；工程级引用清单见 `ImageLyre.Module.Shell.csproj`。

## 边界变化时改哪份文档

先改 `docs/design/lukan/DESIGN-0005-插件形态与依赖约定.md` §2.3、§3.2、§4 与 `docs/plans/lukan/PLAN-0009-插件形态统一.md` 的 T04，再改本文件、`ShellModule`/`ShellModuleContext`/`ShellWindow` 与测试；壳契约或槽位名变化先改 `ImageLyre.Shell.Contracts`，`DockPaneAttachment` 变化先改 `ImageLyre.Shell.Attachments`；主题边界变化先改 `DESIGN-0003` 与 `verify-theme.ps1` 的主题守卫。T15 把文案资源化时改 `DESIGN-0001` §5.6 与本节；T12 调整取壳顺序时改 §3.3、§3.5 与本文件的边界说明。

## 提供什么

- `IWorkbenchShell` 实现：`ShellWindow` 主窗体，单实例由 `ShellModule.Module` 的 `Lazy` 缓存；窗口构造期贡献工具栏、视口、辅助面板与状态栏四个一级槽位，并渲染 `IMenuRegistry` 的菜单贡献。
- 宿主与模块依赖取用入口：`ShellModuleContext` 的 `Localization`、`Menus`、`ThemeService` 强类型属性，以及可选模块契约 `Habits`（`Lazy<IHabitService>?`）。
- 壳自有文案源 `ShellStringSource`（`lyre.shell.*`，中英两套）与 `ILocalizationSource` 注册；`IMenuRegistry` 上的「视图」顶层菜单及浅色/深色/跟随系统三个主题项。

## 宿主基础设施例外

- `ILocalizationService`：由 Program/CliHost 在 Host 前创建，壳在 `OnStartAsync` 注册文案源并在窗口构造与刷新时读取文案；经 `ISupportUsingIoC` 注入 `ShellModuleContext`。
- `IMenuRegistry`：由 DesktopStartup 与 CliHost（含 `--plugins`）注册，壳在 `OnStartAsync` 登记视图菜单与主题项；经 `ISupportUsingIoC` 注入 `ShellModuleContext`。
- `IThemeService`：仅桌面 UI 宿主注册，菜单点击时由 `ApplyThemeAsync` 经 `ShellModuleContext.ThemeService` 解析；无界面宿主缺少该服务时返回 `null` 并只记日志。
- `ISlotManager` 走独立的 `ISupportSlotManager` 机制，不列入 IoC 例外。

## 释放什么

- `OnStartAsync` 在主题菜单或文案源注册抛异常时释放本次已登记菜单句柄并向上抛出，由管理器把插件判为 Failed；文案源没有移除接口，属于已知缺口。
- `OnStopAsync` 释放「视图」菜单与三个主题项的注册句柄，并在 UI 线程调用 `ShellWindow.Dispose`：退订 `ILocalizationService.LanguageChanged` 与 `IMenuRegistry.Changed`，清空四个 `SlotPanel` 的 `SlotManager` 引用；不调用窗口 `Close`，不关闭宿主主窗体，可从非 UI 线程触发并通过 `Dispatcher.UIThread.InvokeAsync` 切回 UI 线程，重复调用幂等。
- `OnDispose` 只兜底释放菜单注册句柄，不触碰窗口、控件或 `Dispatcher`；窗口在 Stop 未执行时不会被 `OnDispose` 关闭，符合 `DESIGN-0005` §4 的主清理点约定。
- 已知缺口：`ILocalizationService` 没有移除来源的接口，停止后 `ShellStringSource` 仍由宿主追加持有；槽位附着不可撤销，`ShellWindow.Dispose` 只释放壳自己的槽位引用。

## 测试接缝

- `tests/UnitTest.ImageLyre.Module.Shell` 覆盖 `ShellModule` 的菜单注册/撤销、`OnStartAsync` 失败回滚、`OnDispose` 兜底与 `Stop×2`，以及 `ShellModuleContext.Habits` 未注入时抛出 `PluginIsNotLoadedYetException`；测试不触碰真实用户目录。
- `tests/UnitTest.ImageLyre.UI.Headless` 的 `ShellWindowHarness` 按宿主顺序注入 `IModulesManager`（可含 `IHabitService`）、`IIoCManager` 与 `ISlotManager`，覆盖多次取壳同实例、无/有 Habit 建窗、非 UI 线程求值失败、非 UI 线程 `Stop` 切回 UI 线程释放窗口与 `OnDispose` 不触碰 UI。
- 测试不创建真实偏好/习惯文件，也不做真实窗口截屏；HostPlan 与插件扫描仍由冒烟脚本覆盖。

## 已知缺口

- cangming v1 的槽位附着不可撤销，停止后槽位内容与捕获的访问器可能残留（`PLAN-0009` §2.3，G3/v2 另立）。
- `ILocalizationService` 只有 `AddSource`，停止后旧文案源仍被宿主持有，本插件无法移除。
- 停止路径不自动 `Dispose`，`OnStopAsync` 是主清理点；运行期插件启停与 `Stopped` 提供方语义不在本计划承诺内。
- 窗口几何保存仍依赖 `Closing` 事件，宿主停止顺序必须先关闭主窗体再停止 Host；主题菜单在 `--plugins` 中可注册但 CLI 不显示窗口。
