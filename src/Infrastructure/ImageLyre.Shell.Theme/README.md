# ImageLyre.Shell.Theme

把 Lyre Lab 主题从设计取值变成可编译进应用的 AtomUI 主题定义，并在首个可见帧之前把主题选择交给桌面宿主。

## 意义

主题不是一组可覆盖的画刷，而是一份编译配置：`Themes/Lyre.theme.xml` 声明主题身份、所属设计语言与 Token 取值，构建期由 AtomUI 的生成器完成 Reader、XSD 与注册表校验并生成类型化主题程序，运行时不解析 XML。本工程是这份配置的唯一落点，也是主题 Id 常量与首帧 `ThemeSelection` 的唯一来源，因此 App 只需调用一次目录入口，后续 T02 增补 Token 不必改动启动链。

同时，本工程承担一个在其他工程都放不下的组合：它既要被 App 与后续 Feature 通过契约解析，又要直接引用 Avalonia 与 AtomUI。契约层按 `DESIGN-0001` §5 第 4 条不引 UI，App 按 `DESIGN-0002` 的方向保持轻薄，所以主题实现落在 `src/Infrastructure/` 下的独立工程里；如果将来桌面宿主工程落地并允许承载主题实现，按 `git mv` 迁入并登记，不另起第二套。

## 边界

- 只放 `Themes/*.theme.xml`、主题 Id 与显示名常量、`ThemeSelection` 构造、编译主题包的注册入口，以及首帧提交时间戳的 stderr 记录。
- 不放 `IThemeService`、`AtomThemeService`、偏好存储与运行时切换：这些属于 T04/T05，目录层先只提供首帧所需的选择。
- 不放壳控件的 Token 覆盖与颜色全映射：T01 只写种子、字号、圆角、线宽、投影、光晕与暗色最小几组表面/文字，T02/T03 在同一文件里按 `DESIGN-0003` §5 增补。
- 不放 `LyreCanvasPalette` 与 `surface.canvas`：画布常量与视口底色属于 T02/T03 的视口接入，不在主题文件里开第二个真源。
- 不放窗口、控件、视图模型或应用启动逻辑；不引用 `ImageLyre.App`、`ImageLyre.Bootstrap` 或任何插件工程。

## 依赖方向

- 引用 `ImageLyre.Shell.Contracts`：主题服务契约将落在该工程的 `Theming/` 目录，本工程是它的实现侧，依赖方向固定为「实现 → 契约」，不许反向。
- 引用 `Avalonia`、`AtomUI.Desktop.Controls`、`AtomUI.DesignLanguages.AntDesign`、`AtomUI.Desktop.Controls.Themes.AntDesign`：主题定义编译与 `ThemeSelection.Of<AntDesignLanguage>()` 需要设计语言类型与桌面控件契约，版本统一由根 `Directory.Packages.props` 的 UI 路线锁定。
- 被 `ImageLyre.App` 引用：`Program.RunDesktop` 在 `UseAtomUI` 回调里注册主题包并调用 `WithInitialTheme`，`App` 后续从容器解析主题服务时同样经本工程。

## 后续任务

- T02 在本工程的 `Themes/Lyre.theme.xml` 写入 `DESIGN-0003` §5.1–§5.3 的 Token 行，`canvas.ink/edge` 进独立的 `LyreCanvasPalette`，`surface.canvas` 留给视口。
- T03 为窗口标题栏、菜单、页签、分栏、按钮、复选框、工具提示、列表与树补 `Controls[…]`，差异逐条登记到 `DESIGN-0003` §7。
- T04 在 `ImageLyre.Shell.Contracts/Theming` 落 `IThemeService` 等契约，并在本工程实现 `AtomThemeService` 与 `FileThemePreferenceStore`；T05 把契约注册进 App 容器并接「视图 → 主题」。
- T01 的 `LYRE_THEME_APPEARANCE` 环境变量覆盖只服务首帧验收，T04 的偏好文件落地后由偏好取代，不得在 T05 之后继续作为产品开关。

## 边界变化

主题文件能改什么、主题目录如何注册、首帧入口放在哪里，均以 `docs/design/lukan/DESIGN-0003-主题体系.md` §4.6、§6.1、§6.2 为准；任务拆分与验收看 `docs/plans/lukan/PLAN-0003-主题体系实施.md`。需要给本工程新增依赖、迁入服务实现或改变首帧入口时，先改这两份文档再动本文件，不允许在实现里顺手扩边界。
