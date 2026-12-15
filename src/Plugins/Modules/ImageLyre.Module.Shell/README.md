# ImageLyre.Module.Shell

## 意义

M1 的壳插件：以 `BasePicoModule<IWorkbenchShell>` 的 `Build()` 产出 `ShellWindow`，并在窗口构造期向 `IAttachmentRegistry` 贡献 `lyre.shell.toolbar`、`lyre.shell.viewport`、`lyre.shell.panel`、`lyre.shell.statusbar` 四个一级槽位。它把主窗体骨架、菜单栏、工具栏与辅助面板容器、视口空态、状态栏五段占位与状态栏读数槽位收在一个 UI 型 Module 里，App 只负责取壳挂窗与关停转发，不写布局代码；这样换壳实现时只换这个插件，启动链与 Feature 都不动。壳还经可选的模块依赖 `IHabitService` 记住主窗体的 `Width`/`Height`/`Left`/`Top`：构造时恢复合法记录，关闭时记录 Normal 状态几何并刷盘，习惯服务缺席时保持 1280×800 居中且不报错。

## 边界（不放什么）

- 不放 App 编排：不创建桌面生命周期、不注册本地化服务、不驱动 Bootstrap、不执行 `RegisterFeatureAttachments`，这些属于 `ImageLyre.App` 与 T12；壳只回答“窗口长什么样、槽位在哪里”。
- 不放 Feature 内容：工具栏、辅助面板与状态栏中段的真实附着物由 Feature 贡献，壳只提供容器、空态和排序渲染；面板空态“尚无测量”与视口空态“无图像”是壳的静态内容，状态栏五段是 M1 的规格占位。
- 不放真实菜单：菜单条保留「文件」与壳自有的「视图」；「视图」下浅色/深色/跟随系统三项调用 `IThemeService`，其余顶层菜单与菜单项由命令注册表平台插件与各 Feature 贡献（G2）。M1 不在壳里预置八个顶层，也不硬编码插件菜单。
- 不放 Bootstrap 与插件扫描：不解析启动参数、不初始化日志、不调用 `PicoPluginSystem`，这些在 `ImageLyre.Bootstrap` 与 App 入口。
- 壳文案资源化：实现 `ILocalizationSource`，提供 `lyre.shell.*` 的 zh-CN/en-US 文案；菜单、状态栏、视口/面板空态、窗口标题与语言菜单项都经 `ILocalizationService.Get` 取文本，语言切换只刷新已有控件的文本，不重建窗口。M1 只有中英两套，更多语言归后续任务。
- 不放产品能力：没有图像、ROI、测量、文档、设置代码，视口只是槽位容器。
- 不放窗口状态与其它习惯：只存 Normal 状态的四个几何值，不存 `WindowState`（最大化时跳过记录），也不存面板宽度与 MRU；这些留给后续任务，`// ponytail:` 已在 `WindowGeometry.Capture` 标注。
- 不放周期写盘：只在 `Closing` 时记录并 `Flush` 一次，拖动与缩放期间不写习惯文件；几何合法性（最小尺寸、有限数、与工作区相交至少 96px）由 `WindowGeometry` 判断，工作区取不到时只做尺寸校验。

## 依赖方向

引用 `ImageLyre.Shell.Contracts` 取得 `ShellSlots` 与 `IWorkbenchShell`，引用 `ImageLyre.Shell.Attachments` 取得 `DockPaneAttachment`，引用 `ImageLyre.Contracts` 取得 `ILocalizationService` 并维持契约方向，引用其中的 `Habits/IHabitService` 作为窗口几何的可选模块依赖（`DeclareDependencies` 里 `Optional`，提供者为 `ImageLyre.Module.HabitService` 插件；不编译引用该插件）；机制侧直接使用 `Cangming.PicoPlugins`（Module、上下文、槽位契约）、`Cangming.PicoPlugins.Avalonias`（`SlotPanel`）、`Cangming.Logs`（槽位注入日志）与 `Cangming.Toolkit`（面板附着物排序），界面侧使用 `Avalonia` 与 `AtomUI.Desktop.Controls`。不引用 `ImageLyre.App`、`ImageLyre.Bootstrap`、任何其他插件工程或 Feature 工程；本工程只被 App 的通配工程引用发现，不被其他插件编译引用。

## 边界变化时改哪份文档

先改 `docs/design/lukan/DESIGN-0001-M1-插件骨架.md` §3.4（主窗体由壳插件承载）、§3.5（槽位先于附着）、§3.6（上下文）、§4.2–§4.4（槽位表与非槽位区域）、§5.1–§5.3（壳契约与附着物）及本文件；槽位名或 `IWorkbenchShell` 变化先改 `ImageLyre.Shell.Contracts`，`DockPaneAttachment` 变化先改 `ImageLyre.Shell.Attachments`。T15 把文案资源化时改 §5.6 与本节；T12 调整取壳顺序时改 §3.3、§3.5 与本文件的边界说明。
