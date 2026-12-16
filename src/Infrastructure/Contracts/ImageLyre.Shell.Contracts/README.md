# ImageLyre.Shell.Contracts

## 意义

本工程承载**与界面有关的标识、菜单、主题与键表契约**：壳贡献的四个一级槽位名（`toolbar`、`viewport`、`panel`、`statusbar`）、主窗体标记接口，`Menus/` 下的菜单注册契约，`Theming/` 下的主题服务契约与画布 ARGB 常量，以及 `Keybinding/` 下的键表与键盘分发契约。Feature 需要知道"往哪个槽位挂内容"或命令快捷键如何查询与分发时引用这里，从而不必引用壳插件工程；壳实现换掉（换布局、换 UI 路线）时，槽位名、标记接口、菜单、主题与键表契约保持不变。它只放纯字符串、纯记录、枚举、异常与接口，不放控件、不放 AtomUI Token、不放机制类型。

`Menus/` 的菜单项以 `CommandId` 为唯一动作身份，不保存动作回调与手势文本；顶层菜单 Id 全局唯一，同一菜单内 `ItemId` 与 `CommandId` 各自唯一、跨菜单允许同一 `CommandId`，注册表不依赖也不校验命令是否存在。菜单标题、可用性、手势与点击分别由本地化服务、`ICommandRegistry`、`IKeybindingService` 与壳窗口解析。

## 边界（不放什么）

- 不放 Avalonia 与 AtomUI 类型：本工程连 `Control` 都不出现，槽位名是纯字符串，窗口标记是空接口，`LyreCanvasPalette` 只给 `uint` ARGB，实现约束写在注释里；
- 不放机制包：不引用 `Cangming.PicoPlugins`、`Cangming.Toolkit`，附着物词汇（`DockPaneAttachment` 一类带 `Control` 的类型）落在 `ImageLyre.Shell.Attachments`；
- 不放槽位拓扑与布局：一级槽位名只表达"区域角色"，不表达左右上下；位置属于壳的布局代码；
- 不放界面行为：菜单骨架、状态栏分段、语言切换入口都属于壳插件，本工程只提供它们引用的名字；`statusbar` 槽位只给插件贡献读数片段，M1 的五段占位留在壳里；
- 不放主题实现、主题 XML 或 TOML 存储：`IThemeService` 只定契约，`AtomThemeService`、`TomlThemePreferenceStore` 与 `Themes/*.theme.xml` 都在 `ImageLyre.Shell.Theme`。
- 不放键表实现、用户覆盖存储与按键事件适配：`IKeybindingService` 与 `IKeyboardShortcutDispatcher` 只定契约，实现分别在 `ImageLyre.Module.Keybindings` 与 `ImageLyre.Module.KeybindingDispatch`，Avalonia 键事件转换在 `ImageLyre.Module.Shell`；键表契约不引用 Avalonia、AtomUI、`System.Reactive` 或 `Cangming.*`。

## 依赖方向

单向依赖 `ImageLyre.Contracts`；被 `ImageLyre.App`、壳插件 `ImageLyre.Module.Shell` 与各表达插件引用。反向引用一律禁止：不得引用任何插件工程，也不得让契约按某个壳实现的方便定制。主题契约与画布常量的边界以 `DESIGN-0003` §6.1 为准，键表与分发契约以 `DESIGN-0007` §3.2、§4、§5 为准，命令默认快捷键范围的增量字段以 `DESIGN-0006` 1.2 为准。

## 边界变化时改哪份文档

先改 `docs/design/lukan/DESIGN-0001-M1-插件骨架.md` §4.2、§5.1、§5.2 与本文件，再改壳插件与引用方；新增一级槽位属于设计变更，必须在设计里先写清区域、承载类型、容量与顺序，再动代码。菜单契约变化先改 `docs/design/lukan/DESIGN-0008-菜单与入口CommandId迁移.md`，键表与分发契约变化先改 `docs/design/lukan/DESIGN-0007-快捷键与键表系统.md` §3.2、§4、§5 与本文件，再改对应模块与引用方；命令默认快捷键范围的变化先改 `docs/design/lukan/DESIGN-0006-命令注册表与动作条件.md`。若变化涉及"界面契约是否允许引用 Avalonia"，先按 `docs/adr/lukan/ADR-0001-插件机制架构基线.md` §2.4 与 §5.4 判定，不允许在实现里顺手开口子。

## 怎么跑

构建走 `dotnet build src/ImageLyre.slnx`；菜单契约测试直接执行：

```powershell
dotnet tests\UnitTest.ImageLyre.Shell.Menus\bin\Debug\net10.0\UnitTest.ImageLyre.Shell.Menus.dll
```
