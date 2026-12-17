# ImageLyre.Feature.About

「帮助 → 关于」功能插件：向菜单注册表贡献顶层「帮助」与「关于」项，并注册 `lyre.help.about` 命令，执行时打开只读的关于窗口。

## 意义

这是菜单贡献机制的第一个真实消费者：Feature 不引用壳插件、不创建菜单控件，只经 `IMenuRegistry` 登记菜单与 `CommandId`；壳按注册表渲染，因此“新增一个菜单功能”不需要改壳。它同时向工具条槽位贡献一个「关于」按钮，按钮经 `ImageLyre.Shell.Attachments` 的 `CommandRegistryICommand` 执行 `lyre.help.about`，与菜单共享同一命令身份、可用性查询与执行入口，并把关于窗口与工具栏适配器的生命周期纳入插件的停止/释放路径。

## 边界

- 只贡献菜单、工具条按钮与关于窗口；不写状态栏、不改壳的菜单结构。
- 关于窗口只读：产品、版本、运行时、操作系统、许可证与版权，没有配置项与交互。
- 不引用任何 Module 工程；`ILocalizationService` 与 `IMenuRegistry` 都由 `AboutFeatureContext` 从宿主容器解析，`ICommandRegistry` 是模块契约，经 `Require`/`After` 与上下文的 `Use` 取得。
- 工具栏不保留手写 `ICommand` 包装：按钮命令是 `CommandRegistryICommand`，由 Feature 在 `RegisterAttachments` 创建并持有，Feature 不捕获 context 到附着物；命令不可用时按钮禁用，停止或释放后适配器停止订阅、禁用并无操作。
- 文案在插件内部（中英两套），不集中到壳；语言切换由壳重建菜单、窗口自行刷新标签。
- 窗口由 Feature 在命令执行时创建，不缓存控件；停止时在 UI 线程关闭，`OnDispose` 不触碰窗口或 `Dispatcher`。

## 依赖方向

`DeclareDependencies` 声明 `Require<ICommandRegistry>()` 与 `After<ICommandRegistry>()`，启动期登记命令；宿主服务取用入口是 `AboutFeatureContext`（`Localization` 与 `Menus` 强类型属性），经 `ISupportUsingIoC` 注入，`Commands` 以 `Lazy<ICommandRegistry>` 经 `Use` 取得且不经 IoC 解析。本工程只编译引用 `ImageLyre.Contracts`（本地化、命令与按键契约）、`ImageLyre.Shell.Contracts`（菜单与槽位契约）、`ImageLyre.Shell.Attachments`（`CommandRegistryICommand` 工具栏命令桥）、cangming 机制包与 Avalonia/AtomUI；不引用任何其他插件或 Module 工程，被 `ImageLyre.App` 的通配工程引用带进输出目录，不被任何工程按名字引用。

## 边界变化时改哪份文档

先改 `docs/design/lukan/DESIGN-0005-插件形态与依赖约定.md` §2.1/§2.4/§4/§6、`docs/design/lukan/DESIGN-0006-命令注册表与动作条件.md` §7.3/§8.1、`docs/design/lukan/DESIGN-0009-工具栏命令化与命令面板.md` §3 与对应计划任务，再改本文件、`AboutFeature`/`AboutFeatureContext`/`AboutWindow` 与测试；新增关于项的信息（例如构建哈希、插件清单）先改本节与 `DESIGN-0001` 的菜单贡献说明；菜单主链的 `CommandId` 迁移与键表手势已由 `PLAN-0012` T02b 完成，工具栏命令化由 `PLAN-0013` T01 接入共享 `CommandRegistryICommand`，命令面板（T02b-P）与三态命令面模板（T02b-S）由 `PLAN-0013` T02/T04 完成；ImageJ 映射（T03b）仍属后续任务，本插件不因此自建第二套菜单或命令机制。

## 提供什么

- `IMenuRegistry` 上的「帮助」顶层菜单与「关于」菜单项（命令 Id `lyre.help.about`，快捷键 `F1`），点击经 `ICommandRegistry.ExecuteAsync` 执行命令。
- `ICommandRegistry` 上的 `lyre.help.about` 命令：`Surfaces=User`、`TitleKey=lyre.feature.about.menu.about`、`CategoryKey` 与 `DescriptionKey` 指向本插件文案键、`DefaultShortcut=F1`，执行体打开单实例关于窗口并返回 `CommandResult.Success`。
- `ShellSlots.Toolbar` 上的工具条按钮 `ToolbarButtonAttachment`，命令为 `CommandRegistryICommand`，绑定 `lyre.help.about`，与插件面板共用工具条槽位。
- `AboutWindow`：只读产品/版本/运行时/操作系统/许可证信息，订阅本地化事件并按语言刷新。
- `ILocalizationSource` 实现：提供 `lyre.feature.about.*` 的中英两套文案。
- 命令面三态（User/Automation/All）的模板与注册/回滚骨架见 [插件命令三态模板](../../../../docs/guide/01-插件命令三态模板.md)。

## 宿主基础设施例外

- `ILocalizationService`：由 Program/CliHost 在 Host 前创建，Feature 通过 `ISupportUsingIoC` 注入 `AboutFeatureContext`，在 `OnStartAsync` 注册文案源并在窗口构造与刷新时读取文案。
- `IMenuRegistry`：由 DesktopStartup 与 CliHost（含 `--plugins`）注册，Feature 通过 `ISupportUsingIoC` 注入 `AboutFeatureContext`，登记帮助菜单与关于项；没有用 IoC 取任何模块契约。
- `ICommandRegistry`：模块契约，经 `Require`/`After` 声明与 `AboutFeatureContext.Commands` 的 `Lazy` 取得，不经容器解析；槽位附着走 `RegisterAttachments` 的 `IAttachmentRegistry` 参数，不进入 IoC 例外。

## 释放什么

- `OnStartAsync` 按“文案源 → 命令 → 菜单 → 菜单项”注册，任一步失败时按逆序释放已登记的命令句柄与菜单句柄并向上抛出，由管理器把插件判为 Failed；文案源没有移除接口，属于已知缺口。
- `OnStopAsync` 先释放工具栏命令适配器，再释放 `lyre.help.about` 命令注册句柄、撤销「帮助」菜单与「关于」菜单项句柄，并在 UI 线程关闭已打开的 `AboutWindow`；非 UI 线程触发时通过 `Dispatcher.UIThread.InvokeAsync` 切回 UI 线程，只在自有窗口上调用 `Close`，不操作或关闭宿主主窗体。
- `OnDispose` 释放工具栏命令适配器并释放命令句柄与菜单句柄，不关闭窗口、不触碰控件或 `Dispatcher`；重复释放幂等，命令注册表已停止时句柄释放为安全无操作；`AboutWindow` 关闭时退订本地化事件。工具条附着物没有移除 API，停止后仍可能持有已释放的适配器引用，此时按钮只能禁用或空操作（见已知缺口）。

## 测试接缝

- `tests/UnitTest.ImageLyre.Feature.About` 覆盖菜单注册/停止撤销、菜单项只声明 `CommandId` 且无动作回调、命令注册/描述符口径/注销、菜单与工具条入口经命令注册表执行、工具栏使用 `CommandRegistryICommand` 且命令注销后禁用、停止后点击空操作、无手写 `ShowAboutCommand` 类型、注册顺序与失败逆序回滚、单实例开窗、中英文案完整性、`OnStopAsync` 在 UI 线程关闭窗口、非 UI 线程触发停止仍切 UI 线程、`OnDispose` 不触碰 UI；测试用 `FakeModulesManager` 与模块构建器桩提供记录调用的假命令注册表，headless 会话复用 `UnitTest.ImageLyre.UI.Headless` 的夹具，不启动真实插件宿主，不读写用户目录。
- 测试通过内部 `AboutWindow` 与 `_window` 反射观察真实窗口生命周期；失败用例先红后绿，交付前做改坏验证。
- 不覆盖菜单渲染、点击手势与桌面主窗体创建，这些由 headless 壳测试与冒烟脚本覆盖。

## 怎么跑

构建走 `dotnet build src/ImageLyre.slnx`；测试直接执行产出的程序集：

```powershell
dotnet tests\UnitTest.ImageLyre.Feature.About\bin\Debug\net10.0\UnitTest.ImageLyre.Feature.About.dll
```

## 已知缺口

- `ILocalizationService` 只有 `AddSource`，停止后旧文案源仍被宿主持有，本 Feature 无法移除。
- 工具条槽位附着物（`IAttachmentRegistry`）没有移除接口，停止后按钮可能残留；这是 cangming v1 的已知缺口，归 G3/v2。
- 命令执行体沿用菜单点击与工具条按钮在 UI 线程调用的现状，命令注册表本身不保证执行线程；命令面板等新入口接入前需按 `DESIGN-0006` 的 UI 线程规则调度。
- 运行期插件启停与 `Stopped` 提供方语义不在 `PLAN-0009` 承诺内；本 Feature 不做窗口缓存或运行期重载。
- 本插件不提供命令面板与三态模板；命令面板由 `ImageLyre.Feature.CommandPalette` 承担，三态模板由 `docs/guide/01-插件命令三态模板.md` 承担。
- 窗口只支持单一实例；打开窗口期间再次点击菜单会激活既有窗口，停止后不会再创建新窗口的逻辑由宿主生命周期保证。
