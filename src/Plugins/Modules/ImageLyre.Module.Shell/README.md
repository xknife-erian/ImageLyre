# ImageLyre.Module.Shell

## 意义

M1 的壳插件：以 `BasePicoModule<IWorkbenchShell>` 的 `Module` 属性（单实例 `Lazy` 缓存 `ShellWindow`）产出主窗体，并在窗口构造期向 `IAttachmentRegistry` 贡献 `lyre.shell.toolbar`、`lyre.shell.viewport`、`lyre.shell.panel`、`lyre.shell.statusbar` 四个一级槽位。它把主窗体骨架、菜单栏、工具栏与辅助面板容器、视口空态、状态栏五段占位与状态栏读数槽位收在一个 UI 型 Module 里，App 只负责取壳挂窗与关停转发，不写布局代码；这样换壳实现时只换这个插件，启动链与 Feature 都不动。壳必需依赖 `ICommandRegistry`，在启动期注册 `lyre.theme.light`/`dark`/`system` 与 `lyre.plugins.center` 四个 User 命令并登记只带 CommandId 的「视图」菜单项（含 `lyre.commands.palette` 命令面板入口，命令本身属于命令面板 Feature）及「扩展」顶层菜单/「插件…」叶子，窗口菜单经 `ICommandRegistry.GetCommand`/`CanExecute`/`ExecuteAsync` 决定可见性、启用状态与点击执行；插件中心内容提供者缺失或显示前抛异常时由宿主在同一入口走兜底诊断内容。壳还经可选的模块依赖 `IHabitService` 记住主窗体的 `Width`/`Height`/`Left`/`Top`，经可选 `IKeybindingService` 从 `FindByCommand` 的 Effective 条目显示菜单手势，经可选 `IKeyboardShortcutDispatcher` 把未处理的 `KeyDown` 交给 `ShellKeybindingAdapter` 与 `ShellKeyboardShortcutHandler` 转换并调用同步 `Resolve`，解析出 `Ready` 后立即标记事件已处理并异步启动 `ExecuteAsync`。菜单与文案刷新订阅菜单、命令、键表与语言变化，合并为一次 UI 线程投递，顶层菜单打开期间延后重建。

## 边界（不放什么）

- 不放 App 编排：不创建桌面生命周期、不注册本地化服务、不驱动 Bootstrap、不执行 `RegisterFeatureAttachments`，这些属于 `ImageLyre.App` 与 T12；壳只回答“窗口长什么样、槽位在哪里”。
- 不放 Feature 内容：工具栏、辅助面板与状态栏中段的真实附着物由 Feature 贡献，壳只提供容器、空态和排序渲染；面板空态“尚无测量”与视口空态“无图像”是壳的静态内容，状态栏五段是 M1 的规格占位。
- 不放真实菜单动作：菜单条保留壳自有的「文件」与命令化的「视图」；「视图」下浅色/深色/跟随系统三项只保存 `lyre.theme.*` 命令 Id，执行体调用 `IThemeService`；命令面板项只保存 `lyre.commands.palette`，壳不实现命令面板、不注册或持有该命令，Ctrl+K 键表冲突或键表服务缺席时仍保留菜单入口；其余顶层菜单与菜单项由 Feature 贡献为 `MenuItemDefinition`，壳不保存或调用任何 Feature 回调。菜单项命令缺失或不含 `User` 消费面时隐藏并记 `LYRE-MENU-001`/`002`，标题无法解析时隐藏并记 `LYRE-MENU-003`，点击执行异常记 `LYRE-MENU-004`；壳不硬编码任何插件菜单或快捷键。
- 不放 Bootstrap 与插件扫描：不解析启动参数、不初始化日志、不调用 `PicoPluginSystem`，这些在 `ImageLyre.Bootstrap` 与 App 入口。
- 壳文案资源化：实现 `ILocalizationSource`，提供 `lyre.shell.*` 的 zh-CN/en-US 文案；菜单、状态栏、视口/面板空态、窗口标题与语言菜单项经 `ILocalizationService.TryGet`/`Get` 取文本，菜单项标题优先取自身 `TitleKey`，缺失时经 `CommandDisplayText.TryResolveTitle` 回退命令标题，仍不可用则隐藏而不展示裸键；语言切换经合并刷新重建菜单并刷新壳自有文本。M1 只有中英两套，更多语言归后续任务。
- 不放产品能力：没有图像、ROI、测量、文档、设置代码，视口只是槽位容器。
- 不放窗口状态与其它习惯：只存 Normal 状态的四个几何值，不存 `WindowState`（最大化时跳过记录），也不存面板宽度与 MRU；这些留给后续任务，`// ponytail:` 已在 `WindowGeometry.Capture` 标注。
- 不放周期写盘：只在 `Closing` 时记录并 `Flush` 一次，拖动与缩放期间不写习惯文件；几何合法性（最小尺寸、有限数、与工作区相交至少 96px）由 `WindowGeometry` 判断，工作区取不到时只做尺寸校验。
- 不覆盖 `Build(params object[])`：壳没有按参数产出不同窗体的产品需求，普通服务入口只走 `Module` 属性；窗口由基类默认 `Build()` 的 `Lazy` 首次求值触发。
- 不放快捷键策略：壳只做 Avalonia 键盘事件到逻辑 `KeyCombination` 与 `KeybindingInputContext` 的转换、焦点控件到 `FocusScope` 的分类以及分发器调用，不判断具体是哪条快捷键，不写 F1、Ctrl+K 或 About 逻辑；菜单手势只从 `IKeybindingService` 的 Effective 条目格式化读取，不硬编码也不从命令默认键推断。命令面板 Feature/搜索/`Ctrl+K`、工具栏命令化与三态命令面模板已由 `PLAN-0013` T02/T01/T04 完成，命令失败与不可用的用户可见反馈由后续反馈能力承接。
- 不放尚未存在的范围消费者：Canvas 内联文本、Panel 与 Modal 的上下文只在 `ShellKeybindingAdapter.CreateContext` 保留显式范围覆盖入口；命令面板是独立无模态浮动窗口，不经过该范围入口，壳不提供壳内 overlay 槽位。
- 不声称已支持真实 IME 与全部平台输入：`IsImeComposing` 在 `ShellKeyboardShortcutHandler` 保留 `Func<bool>` 接缝，当前 `ShellWindow` 传入缺省策略并保持 `false`，因为 Avalonia/AtomUI 当前没有稳定的输入法组合状态查询接口；AltGr 产生字符与非 QWERTY 布局的完整平台处理也不在本次壳适配内，见「已知缺口」。`KeyCode.NumPadEnter` 也无法从 Avalonia `Key.Enter` 区分，未映射到独立小键盘回车。

## 依赖方向

模块契约声明以 `ShellModule.DeclareDependencies` 为准：`Require<ICommandRegistry>` 与 `Require` 的 `After`，以及可选依赖 `Optional<IHabitService>`、`Optional<IKeyboardShortcutDispatcher>`、`Optional<IKeybindingService>` 与各自 `After`（只表达启动先后）；取用入口是 `ShellModuleContext`（`Commands` 为 `Lazy<ICommandRegistry>`，`Habits`、`ShortcutDispatcher`、`Keybindings` 为可空 `Lazy<T>`，必需走 `Use`、可选走 `UseOptional`，都不经 IoC）。宿主基础设施 `ILocalizationService`、`IMenuRegistry`、`IThemeService` 经 `ISupportUsingIoC` 由 context 的强类型属性解析，槽位管理器走 `ISupportSlotManager`，二者都不写进依赖声明。构造与注入阶段不求值模块契约，`ShellModule.OnStartAsync` 才取命令注册表登记主题命令，`ShellWindow` 构造时才取可选键表、分发器与习惯服务的延迟引用；键表或分发器缺席时菜单仍显示但无手势、窗口不订阅 `KeyDown`，没有键表插件的无界面与精简宿主照常启动。本工程只编译引用契约、附着词汇与机制/界面包，不引用任何其他插件或 Feature 工程；工程级引用清单见 `ImageLyre.Module.Shell.csproj`。

## 边界变化时改哪份文档

先改 `docs/design/lukan/DESIGN-0005-插件形态与依赖约定.md` §2.3、§3.2、§4 与 `docs/plans/lukan/PLAN-0009-插件形态统一.md` 的 T04，菜单执行/可用性/手势/刷新边界变化先改 `DESIGN-0008` 与 `PLAN-0012` T04，再改本文件、`ShellModule`/`ShellModuleContext`/`ShellWindow` 与测试；壳契约或槽位名变化先改 `ImageLyre.Shell.Contracts`，`DockPaneAttachment` 变化先改 `ImageLyre.Shell.Attachments`；主题边界变化先改 `DESIGN-0003` 与 `verify-theme.ps1` 的主题守卫。T15 把文案资源化时改 `DESIGN-0001` §5.6 与本节；T12 调整取壳顺序时改 §3.3、§3.5 与本文件的边界说明。

## 提供什么

- `IWorkbenchShell` 实现：`ShellWindow` 主窗体，单实例由 `ShellModule.Module` 的 `Lazy` 缓存；窗口构造期贡献工具栏、视口、辅助面板与状态栏四个一级槽位，并渲染 `IMenuRegistry` 的菜单贡献。
- 宿主与模块依赖取用入口：`ShellModuleContext` 的 `Localization`、`Menus`、`ThemeService` 强类型属性，必需模块契约 `Commands`（`Lazy<ICommandRegistry>`）以及可选模块契约 `Habits`、`ShortcutDispatcher`、`Keybindings`。
- 壳自有文案源 `ShellStringSource`（`lyre.shell.*`，中英两套）与 `ILocalizationSource` 注册；`IMenuRegistry` 上的「视图」顶层菜单、浅色/深色/跟随系统三个 CommandId 主题菜单项与命令面板 CommandId 菜单项，以及「扩展」顶层菜单与「插件…」叶子；三个主题命令与宿主级 `lyre.plugins.center` 对应 User 命令描述符。
- 菜单渲染与刷新：`ShellMenuProjector` 把菜单、命令、键表与本地化快照投影为可见菜单模型并记录 `LYRE-MENU-001`/`002`/`003`，`ShellGestureFormatter` 格式化 Effective 手势，`ShellMenuCommandInvoker` 执行点击并记录 `LYRE-MENU-004`，`ShellMenuRefreshScheduler` 合并事件并把结构重建延后到打开的顶层菜单关闭之后。
- 输入适配：`ShellKeybindingAdapter` 把 Avalonia `Key`/`KeyModifiers` 映射为逻辑 `KeyCombination`（macOS 的 Meta/Command 映射为 Control，Windows/Linux 的 Meta 映射为 Windows），把可编辑文本与数值控件（Avalonia `TextBox`、`NumericUpDown`、`AutoCompleteBox` 与 AtomUI `AbstractTextInput`、`NumericUpDown`）映射为 `TextInput`，其余映射为 `Global`；`ShellKeyboardShortcutHandler` 生成输入上下文、隔离解析与执行异常并记录非 `Executed` 的分发结果。

## 宿主基础设施例外

- `ILocalizationService`：由 Program/CliHost 在 Host 前创建，壳在 `OnStartAsync` 注册文案源并在窗口构造与刷新时读取文案；经 `ISupportUsingIoC` 注入 `ShellModuleContext`。
- `IMenuRegistry`：由 DesktopStartup 与 CliHost（含 `--plugins`）注册，壳在 `OnStartAsync` 登记视图菜单与主题项；经 `ISupportUsingIoC` 注入 `ShellModuleContext`。
- `IThemeService`：仅桌面 UI 宿主注册，主题命令执行体经 `ShellModuleContext.ThemeService` 解析；无界面宿主缺少该服务时返回 `null` 并返回失败结果、只记日志。
- `ISlotManager` 走独立的 `ISupportSlotManager` 机制，不列入 IoC 例外。

## 释放什么

- `OnStartAsync` 在文案源、主题命令或菜单注册抛异常时按逆序释放本次已登记菜单与命令句柄并向上抛出，由管理器把插件判为 Failed；文案源没有移除接口，属于已知缺口。
- `OnStopAsync` 释放「视图」菜单、三个主题项、三个主题命令、「扩展」菜单与「插件…」项以及 `lyre.plugins.center` 命令的注册句柄，并在 UI 线程调用 `ShellWindow.Dispose`：停止菜单刷新调度器，退订 `KeyDown`、`ILocalizationService.LanguageChanged`、`IMenuRegistry.Changed`、命令注册表与键表服务的变更订阅，停止快捷键处理器并清空四个 `SlotPanel` 的 `SlotManager` 引用；不调用窗口 `Close`，不关闭宿主主窗体，可从非 UI 线程触发并通过 `Dispatcher.UIThread.InvokeAsync` 切回 UI 线程，重复调用幂等。停止不等待已开始的 `ExecuteAsync`，分发器的停止由它自己的模块负责。
- `OnDispose` 兜底释放命令与菜单注册句柄，不触碰窗口、控件或 `Dispatcher`；窗口在 Stop 未执行时不会被 `OnDispose` 关闭，符合 `DESIGN-0005` §4 的主清理点约定。
- 已知缺口：`ILocalizationService` 没有移除来源的接口，停止后 `ShellStringSource` 仍由宿主追加持有；槽位附着不可撤销，`ShellWindow.Dispose` 只释放壳自己的槽位引用。

## 测试接缝

- `tests/UnitTest.ImageLyre.Module.Shell` 覆盖 `ShellModule` 的主题命令注册/执行/回滚与菜单撤销、`lyre.plugins.center` 命令与「扩展→插件…」菜单、命令面板菜单项与主题命令 Keywords、`OnStartAsync` 失败回滚、`OnDispose` 兜底与 `Stop×2`，`ShellModuleContext` 的能力与未注入异常，依赖声明与启动顺序，按键/修饰键映射、焦点控件分类与输入上下文，菜单投影的标题回退/命令过滤/手势状态/空菜单隐藏与诊断码，点击经命令注册表、刷新调度器合并与打开延后、语言刷新、供应商先停与释放退订，以及通过 Avalonia headless 会话对真实 `ShellWindow` 验证菜单渲染、命令面板菜单项的缺失/非 User 隐藏与键表服务缺席/冲突点击、可用性刷新、手势、语言切换与释放路径；测试不触碰真实用户目录。
- `tests/UnitTest.ImageLyre.UI.Headless` 的 `ShellWindowHarness` 按宿主顺序注入 `IModulesManager`（提供命令注册表与可选的 `IHabitService`）、`IIoCManager` 与 `ISlotManager`，覆盖多次取壳同实例、无/有 Habit 建窗、非 UI 线程求值失败、非 UI 线程 `Stop` 切回 UI 线程释放窗口与 `OnDispose` 不触碰 UI。
- 测试不创建真实偏好/习惯文件，也不做真实窗口截屏；HostPlan 与插件扫描仍由冒烟脚本覆盖。

## 已知缺口

- cangming v1 的槽位附着不可撤销，停止后槽位内容与捕获的访问器可能残留（`PLAN-0009` §2.3，G3/v2 另立）。
- `ILocalizationService` 只有 `AddSource`，停止后旧文案源仍被宿主持有，本插件无法移除。
- 停止路径不自动 `Dispose`，`OnStopAsync` 是主清理点；运行期插件启停与 `Stopped` 提供方语义不在本计划承诺内。
- 窗口几何保存仍依赖 `Closing` 事件，宿主停止顺序必须先关闭主窗体再停止 Host；主题菜单在 `--plugins` 中可注册但 CLI 不显示窗口。
- IME 组合状态没有稳定的 Avalonia/AtomUI 查询接口，当前 `ShellWindow` 以缺省策略传入 `false`；该值不代表已支持真实中文 IME，必须按计划安排真实中文 IME 冒烟后替换接缝实现。
- Canvas 内联文本、Panel 与 Modal 尚无消费者；命令面板是独立无模态浮动窗口，不经过 `ShellKeybindingAdapter` 的范围覆盖入口。`CreateContext` 的范围覆盖入口、非 QWERTY 布局与 AltGr 产生字符的平台语义、小键盘回车与 Avalonia 主回车无法区分，这些均未在真实窗口中验收。
- 菜单命令失败、不可用与键表冲突的可见反馈尚未实现，当前只记录日志与 `CommandResult`；T02b-T 的工具栏命令化、T02b-P 的命令面板与 `Ctrl+K`、T02b-S 的三态命令面模板已由 `PLAN-0013` 完成，但壳仍不把日志当作产品级反馈，命令面板也不是壳内 overlay。
- 命令注册表或键表服务先停时壳只能使用最后快照；运行期插件停用/重建与 `G-QUIESCE` 仍是后续风险，本任务不新增运行期重建。
- 桌面宿主必须实际装载 `ImageLyre.Module.Keybindings` 与 `ImageLyre.Module.KeybindingDispatch` 才能让 F1 经键表执行 `lyre.help.about`；壳的可选依赖只保证缺省宿主可启动，不保证 F1 有响应。菜单手势已从键表读取，但 ImageJ 全量映射（T03b）仍不在本期。
- 顶层菜单标题解析失败或过滤后没有可见项时只以普通警告日志隐藏，不使用固定诊断码；`DESIGN-0008` D11 当前只定义了 `LYRE-MENU-001`–`004`。
- 菜单手势当前按 `KeyCombination` 的通用 `Ctrl/Alt/Shift/Win` 文本显示，平台本地化手势文本留待后续任务。

## 怎么跑

构建走 `dotnet build src/ImageLyre.slnx`；测试直接执行产出的程序集：

```powershell
dotnet tests\UnitTest.ImageLyre.Module.Shell\bin\Debug\net10.0\UnitTest.ImageLyre.Module.Shell.dll
```
