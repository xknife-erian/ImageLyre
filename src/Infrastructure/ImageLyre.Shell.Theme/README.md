# ImageLyre.Shell.Theme

把 Lyre Lab 主题从设计取值变成可编译进应用的 AtomUI 主题定义，并在首个可见帧之前把主题选择交给桌面宿主。

## 意义

主题不是一组可覆盖的画刷，而是一份编译配置：`Themes/Lyre.theme.xml` 声明主题身份、所属设计语言与 Token 取值，构建期由 AtomUI 的生成器完成 Reader、XSD 与注册表校验并生成类型化主题程序，运行时不解析 XML。本工程是这份配置的唯一落点，也是主题 Id 常量与首帧 `ThemeSelection` 的唯一来源，因此 App 只需调用一次目录入口，后续 T02/T03 增补 Token 不必改动启动链。

同时，本工程承担一个在其他工程都放不下的组合：它既要被 App 与后续 Feature 通过契约解析，又要直接引用 Avalonia 与 AtomUI。契约层按 `DESIGN-0001` §5 第 4 条不引 UI，App 按 `DESIGN-0002` 的方向保持轻薄，所以主题实现落在 `src/Infrastructure/` 下的独立工程里；如果将来桌面宿主工程落地并允许承载主题实现，按 `git mv` 迁入并登记，不另起第二套。

## 边界

- 只放 `Themes/*.theme.xml`、`Preferences/` 下的主题偏好状态与 TOML 存储、`Services/` 下的 `AtomThemeService`/`IThemeApplyPort`、主题 Id 与显示名常量、`ThemeSelection` 构造、编译主题包的注册入口，以及首帧提交时间戳的 stderr 记录。
- 放全部颜色、字号与形状 Token，但只写 `DESIGN-0003` §5 映射表内的取值；控件级覆盖只到 T02 表内点名的 `Card.RestingShadows` 与 `ToolTip.ToolTipShadows`，其余壳控件外观属于 T03。
- `AtomThemeService` 只持有契约、偏好存储与内部端口，不引用 AtomUI/Avalonia；真实 AtomUI 适配器、App 接线与壳「视图 → 主题」属于 T05b，全局首选项服务另立任务。
- `canvas.ink/edge` 与 `surface.canvas` 的 ARGB 常量已移到 `ImageLyre.Shell.Contracts/Theming/LyreCanvasPalette`，本工程不再导出画布调色板，避免壳插件为常量反向引用主题实现。
- 不放窗口、控件、视图模型或应用启动逻辑；不引用 `ImageLyre.App`、`ImageLyre.Bootstrap` 或任何插件工程。

## 依赖方向

- 引用 `ImageLyre.Shell.Contracts`：主题服务契约将落在该工程的 `Theming/` 目录，本工程是它的实现侧，依赖方向固定为「实现 → 契约」，不许反向。
- 引用 `Avalonia`、`AtomUI.Desktop.Controls`、`AtomUI.DesignLanguages.AntDesign`、`AtomUI.Desktop.Controls.Themes.AntDesign`：主题定义编译与 `ThemeSelection.Of<AntDesignLanguage>()` 需要设计语言类型与桌面控件契约，版本统一由根 `Directory.Packages.props` 的 UI 路线锁定。
- 被 `ImageLyre.App` 引用：`Program.RunDesktop` 在 `UseAtomUI` 回调里注册主题包并调用 `WithInitialTheme`，`App` 后续从容器解析主题服务时同样经本工程。

## 后续任务

- T03 已把壳的标题栏、菜单栏、工具条与状态栏绑到 `ColorBgLayout`，右侧面板绑 `ColorBgContainer`，图像视口按 `ActualThemeVariant` 取 `LyreCanvasPalette`（现位于 `Shell.Contracts/Theming`）的 `CanvasLight`/`CanvasDark`；分隔线用 `ColorBorderSecondary`/`ColorBorder`，工具条图标改用 `ColorText`，未新增 `ControlTheme`。菜单弹出层、对话框与工具提示的采样仍待后续壳控件接入。
- T04 已在 `ImageLyre.Shell.Contracts/Theming` 落 `IThemeService` 等契约，并在本工程实现主题专用的 `IThemePreferenceStore`/`TomlThemePreferenceStore`（`preferences.toml`，原子写、损坏留档、版本回落）。
- T05a 已实现 `AtomThemeService`：串行提交、最后一次意图获胜、`NoOp`/`Failed`/`Committed`、提交后持久化与 `Changed` 事件；真实 UI 应用经 `IThemeApplyPort` 注入，T05b 提供 AtomUI 适配器并接 App/菜单。
- T05b 已把 `preferences.toml` 接进启动链并删除 T01 的临时环境变量覆盖；`Program` 在 `WithInitialTheme` 前同步读偏好，`DesktopStartup` 注册 `IThemeService` 单例，`AtomUiThemeApplyPort` 在调用时取主题管理器，壳「视图」提供浅色/深色/跟随系统，`first.frame` 由壳窗口写一次。
- T05c 修正 `NoOp` 语义：端口返回 `NoOp` 但意图与 `Current` 不同时，仍更新选择、原子写偏好并触发一次 `Changed`，返回结果保持 `NoOp`；只有意图也相同才是真 `NoOp`。这条对齐 `DESIGN-0003` §6.3 的「Committed 或 NoOp 都写偏好」。

## 取值与字重

- 主题文件按 `DESIGN-0003` §5.1–§5.3 写入亮/暗两段；排除 `canvas.ink/edge`、`surface.canvas` 与暗色输入底（第一期输入底与面板同色）。
- `ColorLink` 取 `ColorText`，不取 `ColorPrimary`：链接靠下划线区分，避免一屏出现第二个强调色。
- **字重取 400（`FontWeightStrong=Normal`）**：T02 用 PrintWindow 对照 600 与 400，600 下中文（微软雅黑回退）明显变粗到接近 700，菜单、表头与按钮的汉字比拉丁更抢眼；按 `DESIGN-0003` §12 第 4 项「中文实际观感优先」，接受拉丁略轻，换取整屏汉字的正常字重。证据为 `artifacts/theme-t02/font/font-600-light.png` 与 `font-400-light.png`，偏差登记在此。
- 已知偏差：设计表 §5.2 把 `FontWeightStrong` 记为拉丁 600；本次选择 400 是 §12 第 4 项允许的二选一结果，不改变「中文只有 400」的硬约束，也不引入按字符分字重。
- 暗色 `ColorPrimary` 的落地差异：设计表把 `#D89A4A` 记在 `ColorPrimary` 种子上，AtomUI 6.3 的 Ant Design 暗色算法会由种子再推导一次，运行时解析值实测为 `#926B36`（亮色 `#B83A24` 正常）；2026-12-11 已拍板接受该推导值：`DESIGN-0003` 1.2 把暗色信号改为 `#926B36`，3.45:1 过非文本 3:1；若设计要求 6.81:1，另立非种子 alias 或控件覆盖，不在本期做隐藏种子映射。
- **Shadcn 对照（T02）**：在仓外 `%TEMP%` 探针里用 AtomUI 6.3.3 的 Shadcn 语言/取值包与 Ant Design 对比，二者对同一设计值都需覆盖 26 个全局 Token 行（51 条明暗失配），Shadcn 另多出 `PressMoves`、`RecipeVariants` 两个按钮行为开关失配；严格下划线两者都记 1 个 `ControlTheme`（按 `DESIGN-0003` §12 第 1 项让步为四面 1px 则都为 0）。结论是 Shadcn 未减少覆盖，维持 Ant Design，不引入第二种设计语言；证据在 `artifacts/theme-t02/shadcn/`（未入库）。

## 边界变化

主题文件能改什么、主题目录如何注册、首帧入口放在哪里，均以 `docs/design/lukan/DESIGN-0003-主题体系.md` §4.6、§6.1、§6.2 为准；任务拆分与验收看 `docs/plans/lukan/PLAN-0003-主题体系实施.md`。需要给本工程新增依赖、迁入服务实现或改变首帧入口时，先改这两份文档再动本文件，不允许在实现里顺手扩边界。
