# ImageLyre.Feature.CommandPalette

## 意义

本工程是命令面板 Feature：注册 `lyre.commands.palette` 与 `lyre.commands.recent` 两个 User 命令，执行时在 UI 线程打开或切换一个无模态、无边框的命令面板窗口，按当前语言标题、`DisplayName`、`Keywords`、分类、描述与 `CommandId` 搜索命令注册表的 User 面快照，显示键表里 Effective 状态的组合键，置灰当前不可用命令，并在成功执行后把命令 Id 记入最近记录。命令面板不建立第二套命令解析，也不拥有菜单入口与全局快捷键：Ctrl+K 与 Ctrl+9 来自命令 `DefaultShortcut` 的默认键，Shell 的 View 菜单项由 Shell 自己登记。

## 边界（不放什么）

- 不放菜单与快捷键分发：本工程不依赖 `IMenuRegistry`，不向菜单贡献，也不注册窗口级全局按键；Ctrl+K 与 Ctrl+9 只作为命令默认键数据存在，窗口内只处理模式切换用的 Ctrl+K 与 Ctrl+9。
- 不放其他 Feature 或 Module 实现：命令注册表、键表与习惯服务只通过 `Require`/`Optional` 模块契约取得，本地化服务只通过宿主 IoC 取得；本工程不引用 `ImageLyre.Module.*` 或 `ImageLyre.Feature.*`。
- 不实现壳内 overlay、Agent 分区、View 分区或 Tab 切区：本期是浮动窗口，失活即关闭；没有 Agent 服务时不伪造 Agent 分区。
- 不做菜单路径索引与全量跨语言标题搜索：搜索只解析当前语言标题、分类与描述，跨语言旧名由命令 `Keywords` 提供；菜单路径与未写入 `Keywords` 的旧语言标题不可搜。
- 不把最近记录写成首选项，也不在面板内显示执行失败弹窗：执行结果只记录日志，成功才更新最近；失败、取消、超时与异常都不新增通知界面。

## 契约与行为

- 命令注册：`OnStartAsync` 固定按“文案源 → `lyre.commands.palette` → `lyre.commands.recent`”登记，两个命令均为 `CommandSurface.User`，标题、分类、描述、`Keywords` 与默认键（`Ctrl+K`、`Ctrl+9`）完整；描述符的 `DisplayName` 只是回退标题，不充当本地化描述。第二个命令注册失败时释放第一个句柄并继续抛出，文案源没有移除接口，其残留属于既有缺口。
- 窗口：无模态、无边框 AtomUI `Window`，宽 560、最大高 480，拥有者居中，单实例；窗口失活自动关闭，Esc（搜索框非组合态或列表聚焦时）关闭，执行命令前先关闭窗口，关闭后把焦点归还打开前控件。再次执行命令时复用仍打开的窗口、切换普通或最近模式并清空查询。
- 搜索：`CommandPaletteSearch` 是内部纯逻辑，输入 `ICommandRegistry.GetAllCommands(CommandSurface.User)` 快照、最近 Id、查询、模式、本地化服务、手势映射与不可用命令集合；匹配当前语言标题、`DisplayName`、`Keywords`、分类、描述与 `CommandId`，查询去除首尾空白、不区分大小写、按空白分词且全部词命中，空查询匹配全部；不可用命令仍显示但置灰；最近 Id 对应的命令缺失时只过滤显示，不删除历史。普通模式空查询显示最近（非空时）与全部命令，非空查询同时过滤两区并隐藏空区；最近模式只显示最近分区；无结果与无最近都有本地化提示。
- 键盘与 IME：搜索框是 Avalonia `TextBox`，`CommandPaletteImeTracker` 包装其 `TextInputMethodClient`，拦截 `SetPreeditText` 跟踪 preedit 组合态；组合期间 Esc、Enter、上下键留给输入法，非组合态由搜索框直接处理 Esc、Enter、上下键；无法取得客户端或包装器失效时退化为 Tab 或鼠标把焦点移到结果列表，由列表处理上下键、Enter 与 Esc，且搜索框 Enter 不误执行。窗口级 Ctrl+K/Ctrl+9 在任意焦点下切换模式并清空查询。
- 手势：窗口只从可选 `IKeybindingService.FindByCommand` 取 `KeybindingStatus.Effective` 条目并显示 `KeyCombination.ToString()` 文本；键表服务缺席或条目非 Effective 时不显示手势，不展示任何裸键。
- 最近：可选 `IHabitService` 以 `HabitKey("recent", "commandpalette")`（TOML 表 `[commandpalette.recent]`）的 `string[]` 持久化；按 CommandId 去重、最多 10 条，成功执行后写入并在 UI 线程刷盘；服务缺席时只保留内存列表；读取、写入与刷盘失败只记日志、不阻塞面板且内存列表照常更新；服务/窗口停止后通过活动标记与 `Detach` 切断在途执行续体对习惯服务的访问。窗口打开时读取习惯值，关闭与 Feature 停止时刷盘。
- 刷新：窗口订阅命令注册表、可选键表与本地化变化，回调经 UI 线程重查快照并重绘；窗口关闭时退订全部订阅与本地化事件；Feature 停止与释放后不再创建新窗口。

## 提供什么

- `ICommandRegistry` 上的 `lyre.commands.palette`（`Ctrl+K`）与 `lyre.commands.recent`（`Ctrl+9`）两个 User 命令；执行体只负责在 UI 线程打开或切换面板并返回真实 `CommandResult`（打开失败时返回 `Failed` 并记录，不向调用方抛异常）。
- `CommandPaletteWindow`：搜索框、最近与命令分区列表、手势、可用性置灰、空态提示与键盘交互；`CommandPaletteSearch`、`CommandPaletteRecentStore`、`CommandPaletteLifetime`、`CommandPaletteImeTracker` 与 `CommandPaletteMode` 是内部协作者。
- `ILocalizationSource` 实现：提供 `lyre.feature.commandpalette.*` 的中英两套文案与两个命令的中英文 `Keywords`。
- 命令面三态（User/Automation/All）的模板与注册/回滚骨架见 [插件命令三态模板](../../../../docs/guide/01-插件命令三态模板.md)。

## 宿主基础设施例外

- `ILocalizationService`：由 Program/CliHost 在 Host 前创建，Feature 通过 `ISupportUsingIoC` 注入 `CommandPaletteFeatureContext`，在 `OnStartAsync` 注册文案源并在窗口构造与刷新时读取文案；没有用 IoC 取任何模块契约。
- `ICommandRegistry`：模块契约，经 `Require<ICommandRegistry>`/`After<ICommandRegistry>` 与上下文的 `Lazy<ICommandRegistry>` 取得，不经容器解析。
- `IKeybindingService` 与 `IHabitService`：模块契约，经 `Optional<T>`/`After<T>` 与上下文的 `Lazy<T>?` 取得；提供者缺席时分别降级为不显示手势与只保留内存最近记录。

## 释放什么

- `OnStartAsync` 失败时按逆序释放已经取得的命令句柄并继续抛出；文案源没有移除接口，残留属于既有缺口。
- `OnStopAsync` 先取消活动标记，再在 UI 线程关闭已打开窗口并刷盘最近记录，然后切断习惯服务引用并释放两个命令句柄；重复调用幂等，非 UI 线程触发时通过 `Dispatcher.UIThread.InvokeAsync` 切回 UI 线程。
- `OnDispose` 只取消活动标记、切断习惯服务引用并释放命令句柄，不关闭窗口、不触碰控件或 `Dispatcher`（遵循 `DESIGN-0005` §4）；窗口关闭时退订命令、键表、本地化与搜索框事件并释放 IME 跟踪器。

## 测试接缝

- `tests/UnitTest.ImageLyre.Feature.CommandPalette` 覆盖依赖声明、命令描述符与默认键、中英文案完整性、启动失败回滚、窗口开关与单实例、属性、初始焦点、Ctrl+K/Ctrl+9 模式切换、失活关闭、Esc 焦点归还、搜索结果与模式矩阵、不可用命令、最近去重/上限/持久化/服务缺席/读写与刷盘失败/注销过滤、手势 Effective 与无服务、IME 组合与未知态退化、命令/键表/语言刷新、执行成功/失败/异常、Stop/Dispose 与非 UI 线程清理、在途执行续体；窗口测试复用 `UnitTest.ImageLyre.UI.Headless` 的 headless 会话，不启动真实插件宿主，不读写用户目录，不使用 sleep。
- 内部类型通过 `InternalsVisibleTo` 暴露给测试工程；拥有者来源与 IME 状态接缝可通过内部构造函数注入，生产使用无参构造与真实窗口跟踪。
- 真实中文 IME 组合确认列入人工冒烟（见下），不放进单元测试。

## 真实中文 IME 人工冒烟登记

T05 桌面冒烟未执行中文 IME 组合确认：当前自动化会话无法安全驱动微软拼音的 preedit 事件，`CommandPaletteImeTests` 只用注入的组合状态接缝覆盖 preedit 跟踪与组合态按键分流，真实中文 IME 仍需人工验证。人工步骤：在 Windows 桌面启动 ImageLyre，切换微软拼音输入法，打开命令面板并在搜索框输入中文拼音；确认组合期间 Esc、Enter 与上下键不关闭窗口、不执行命令、不移动列表选择，候选确认后 preedit 清空、非组合态 Enter 执行选中命令并关闭窗口、Esc 关闭并归还焦点。本项保持未验证，不记为通过。

## 依赖方向

模块依赖声明以 `CommandPaletteFeature.DeclareDependencies` 为准：`Require<ICommandRegistry>` 表达命令注册表必须存在与启动先后，`Optional<IKeybindingService>` 与 `Optional<IHabitService>` 表达提供者缺席时降级，`After<T>` 只约束提供者存在时的启动先后；宿主服务与模块契约取用入口是 `CommandPaletteFeatureContext`（`Localization`、`Commands`、`Keybindings` 与 `Habits`）。本工程只编译引用 `ImageLyre.Contracts`、`ImageLyre.Shell.Contracts`、`Avalonia`、`AtomUI.Desktop.Controls`、`Cangming.PicoPlugins`、`Cangming.PicoPlugins.Avalonias` 与 `Cangming.Logs`；不引用 `ImageLyre.Module.*`、`ImageLyre.Feature.*`、App、Bootstrap、壳插件或主题工程，不被其他工程编译引用，只被 App 的通配工程引用发现。

## 怎么跑

构建走 `dotnet build src/ImageLyre.slnx`；测试直接执行产出的程序集：

```powershell
dotnet tests\UnitTest.ImageLyre.Feature.CommandPalette\bin\Debug\net10.0\UnitTest.ImageLyre.Feature.CommandPalette.dll
```

## 桌面冒烟（T05）

T05 在真实桌面 `--dev` 下复核：Ctrl+K 打开命令面板窗口；搜索 `about` 过滤到「关于」并显示 `F1`，同一查询不显示「首选项」；Enter 经命令注册表打开「关于 ImageLyre」并关闭面板；Esc 与窗口失活均关闭面板；View 菜单有「命令面板」入口并可打开；工具栏「关于」按钮打开关于窗口、「刷新插件状态」按钮可点击；切换 English 后菜单为 File/View/Tools/Plugins/Help、窗口标题为 ImageLyre Workbench。自动化会话中 Esc 关闭后的操作系统前台被宿主窗口占用，应用内焦点归还由 headless 测试覆盖，不作为真实窗口结论；中文 IME 人工冒烟未执行。

## 已知缺口

- 命令面板是**无模态浮动窗口而非壳内 overlay**，失活关闭降低主窗在面板可见时触发全局快捷键的可能性，但不符合外观稿的完整浮层体验；需要独立 Shell overlay 设计。
- 没有 Agent/View/Tab 分区；没有 Agent 服务时不伪造分区，完整四分区属于后续 UI 迭代。
- 搜索只覆盖当前语言字段与命令 `Keywords`，不索引菜单路径与未写入 `Keywords` 的全量跨语言标题；外观稿的旧菜单名可搜依赖各命令提供 `Keywords`。
- IME 跟踪依赖 Avalonia `TextInputMethodClient` 包装，若实际平台不发出客户端请求或 preedit 事件，面板退化为 Tab/鼠标进列表，不能保证在搜索框直接按 Enter 执行；真实中文 IME 需人工冒烟确认。
- `ILocalizationService` 只有 `AddSource`，停止后旧文案源仍被宿主持有；窗口式浮层与运行期插件启停限制不在本工程内解决。

## 边界变化时改哪份文档

先改 `docs/design/lukan/DESIGN-0009-工具栏命令化与命令面板.md` §4、`docs/plans/lukan/PLAN-0013-工具栏命令面板与三态模板实施.md` T02 与 `docs/design/lukan/DESIGN-0005-插件形态与依赖约定.md` §2.1/§3/§4/§6，再改本文件与对应测试工程；新增壳内 overlay 槽位时同步修改 Shell 设计与槽位契约，不由本 Feature 私自强加。
