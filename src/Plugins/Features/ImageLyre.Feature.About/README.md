# ImageLyre.Feature.About

「帮助 → 关于」功能插件：向菜单注册表贡献顶层「帮助」与「关于」项，点击时打开只读的关于窗口。

## 意义

这是菜单贡献机制的第一个真实消费者：Feature 不引用壳插件、不创建菜单控件，只经 `IMenuRegistry` 登记菜单与动作；壳按注册表渲染，因此“新增一个菜单功能”不需要改壳。它同时向工具条槽位贡献一个「关于」按钮，并把关于窗口的生命周期纳入插件的停止/释放路径。

## 边界

- 只贡献菜单、工具条按钮与关于窗口；不写状态栏、不改壳的菜单结构。
- 关于窗口只读：产品、版本、运行时、操作系统、许可证与版权，没有配置项与交互。
- 不引用任何 Module 工程；`ILocalizationService` 与 `IMenuRegistry` 都由 `AboutFeatureContext` 从宿主容器解析。
- 文案在插件内部（中英两套），不集中到壳；语言切换由壳重建菜单、窗口自行刷新标签。
- 窗口由 Feature 在菜单点击时创建，不缓存控件；停止时在 UI 线程关闭，`OnDispose` 不触碰窗口或 `Dispatcher`。

## 依赖方向

`DeclareDependencies` 保持为空，不消费任何模块契约；宿主服务取用入口是 `AboutFeatureContext`（`Localization` 与 `Menus` 强类型属性），经 `ISupportUsingIoC` 注入。本工程只编译引用 `ImageLyre.Contracts`（本地化）、`ImageLyre.Shell.Contracts`（菜单与槽位契约）、cangming 机制包与 Avalonia/AtomUI；不引用任何其他插件或 Module 工程，被 `ImageLyre.App` 的通配工程引用带进输出目录，不被任何工程按名字引用。

## 边界变化时改哪份文档

先改 `docs/design/lukan/DESIGN-0005-插件形态与依赖约定.md` §2.1/§2.4/§4/§6 与 `docs/plans/lukan/PLAN-0009-插件形态统一.md` 的 T07，再改本文件、`AboutFeature`/`AboutFeatureContext`/`AboutWindow` 与测试；新增关于项的信息（例如构建哈希、插件清单）先改本节与 `DESIGN-0001` 的菜单贡献说明；若需要命令 Id、快捷键或可用条件，等 G2 的命令注册表落地后再扩，不在本插件里自建第二套菜单机制。

## 提供什么

- `IMenuRegistry` 上的「帮助」顶层菜单与「关于」菜单项（命令 Id `lyre.help.about`，快捷键 `F1`），点击调用 `ShowAboutAsync`。
- `ShellSlots.Toolbar` 上的工具条按钮 `ToolbarButtonAttachment`，与插件面板共用工具条槽位。
- `AboutWindow`：只读产品/版本/运行时/操作系统/许可证信息，订阅本地化事件并按语言刷新。
- `ILocalizationSource` 实现：提供 `lyre.feature.about.*` 的中英两套文案。

## 宿主基础设施例外

- `ILocalizationService`：由 Program/CliHost 在 Host 前创建，Feature 通过 `ISupportUsingIoC` 注入 `AboutFeatureContext`，在 `OnStartAsync` 注册文案源并在窗口构造与刷新时读取文案。
- `IMenuRegistry`：由 DesktopStartup 与 CliHost（含 `--plugins`）注册，Feature 通过 `ISupportUsingIoC` 注入 `AboutFeatureContext`，登记帮助菜单与关于项；没有用 IoC 取任何模块契约。
- 本 Feature 不消费模块契约，`DeclareDependencies` 为空；槽位附着走 `RegisterAttachments` 的 `IAttachmentRegistry` 参数，不进入 IoC 例外。

## 释放什么

- `OnStartAsync` 注册菜单或文案源失败时释放本次已登记菜单句柄并向上抛出，由管理器把插件判为 Failed；文案源没有移除接口，属于已知缺口。
- `OnStopAsync` 撤销「帮助」菜单与「关于」菜单项句柄，并在 UI 线程关闭已打开的 `AboutWindow`；非 UI 线程触发时通过 `Dispatcher.UIThread.InvokeAsync` 切回 UI 线程，只在自有窗口上调用 `Close`，不操作或关闭宿主主窗体。
- `OnDispose` 只撤销菜单句柄，不关闭窗口、不触碰控件或 `Dispatcher`；`AboutWindow` 关闭时退订本地化事件。工具条附着物没有移除 API，停止后可能残留（见已知缺口）。

## 测试接缝

- `tests/UnitTest.ImageLyre.Feature.About` 覆盖菜单注册/停止撤销、中英文案完整性、`OnStartAsync` 失败回滚、`OnStopAsync` 在 UI 线程关闭窗口、非 UI 线程触发停止仍切 UI 线程、`OnDispose` 不触碰 UI；headless 会话复用 `UnitTest.ImageLyre.UI.Headless` 的夹具，不启动真实插件宿主，不读写用户目录。
- 测试通过内部 `AboutWindow` 与 `_window` 反射观察真实窗口生命周期；失败用例先红后绿，交付前做改坏验证。
- 不覆盖菜单渲染、点击手势与桌面主窗体创建，这些由 headless 壳测试与冒烟脚本覆盖。

## 已知缺口

- `ILocalizationService` 只有 `AddSource`，停止后旧文案源仍被宿主持有，本 Feature 无法移除。
- 工具条槽位附着物（`IAttachmentRegistry`）没有移除接口，停止后按钮可能残留；这是 cangming v1 的已知缺口，归 G3/v2。
- 运行期插件启停与 `Stopped` 提供方语义不在 `PLAN-0009` 承诺内；本 Feature 不做窗口缓存或运行期重载。
- 窗口只支持单一实例；打开窗口期间再次点击菜单会激活既有窗口，停止后不会再创建新窗口的逻辑由宿主生命周期保证。
