# ImageLyre.Feature.Preference

## 意义

本工程是首选项界面插件：在菜单注册表贡献「工具 → 首选项」，点击时打开一个套用 Lyre 主题的 AtomUI 窗口，左侧按首选项键的 `GroupNames` 生成分层树，右侧按 `PreferencePaletteParams` 的运行时类型渲染编辑器，底部「保存」把当前页交给 `IPreferencesService.MultiModifyPreference`。界面只读契约里的 `Preference` 实例并原地写 `CurrentValue`，不建第二套数据模型，因此首选项值只有一份，保存与别的插件读到的永远是同一个对象。

## 边界（不放什么）

- 不放首选项服务：TOML 读写、默认记录注册、`RebuildTomlTable` 与原子写都在 `ImageLyre.Module.PreferenceService`，本工程只消费 `IPreferencesService`。
- 不放主题：窗口、树与输入控件全走 AtomUI 主题与动态资源令牌，不写死颜色、不调用主题切换 API、不拥有 `theme.*` 键；主题 XML 与壳归 `ImageLyre.Shell.Theme` 与 `ImageLyre.Module.Shell`。
- 不放密码与速度编辑器：`PasswordControlPreferencePaletteParams` 与 `SpeedPreferencePaletteParams` 没有编辑器，窗口把它们降级成只读文本加类型名；密码不落 `app-preferences.toml`，需要密码的插件走凭据服务。
- 不放浏览对话框：`PathPreferencePaletteParams` 与 `FilePathPreferencePaletteParams` 第一版只用 `LineEdit` 手输路径，选目录/选文件由后续任务补。
- 不放插件编辑器扩展点：`ImageLyre.Shell.Contracts/Preferences` 的界面词汇与插件贡献编辑器留给 T04 后续，本工程先按固定映射渲染。
- 不放用户习惯、外观页与主题首帧：`IHabitService`、`IThemeService` 的外观页与启动主题是后续任务。
- 不放示例数据默认开：本工程实现 `IPreferenceManifest` 只为 T03 验收提供可演示的编辑器，默认返回空字典，仅在 `LYRE_PREFERENCES_DEMO=1` 时返回「示例」与「示例/子分组」下的记录；产品默认启动仍是空树并显示空态提示。

## 契约与行为

- 树：`PreferenceTreeBuilder` 吃 `GetAllPaletteOrientedPreferences()` 的结果，按 `PreferenceKey.GroupNames` 建节点；无分组的偏好归到一个 `GroupNames` 为空、显示名取本地化「通用」的根节点，且排在最前；兄弟节点按键段序号排序，同组偏好按 `PreferencePaletteLayoutParams.Order` 升序、同 `Order` 再按键的展平文本排序（非 layout 选项板按 `Order` 0 参与）；选中节点只取分组路径严格相等的偏好，不把子分组的项混进来。
- 编辑器：`PreferenceEditorKindResolver` 把选项板参数映射成 Bool/Numeric/Text/Path/FilePath/Candidate 六种编辑器，其余（`DefaultPreferencePaletteParams`、裸 `PreferencePaletteLayoutParams`、密码、速度、未知子类）一律 `ReadOnly`；未知类型只读显示类型名，不抛异常。
- 保存：`PreferenceEditSession` 持有当前页的偏好引用，`Save()` 直接调用 `MultiModifyPreference`，服务抛异常或返回 `false` 时返回 `Failed` 并保留编辑值，异常记在 `LastError`；同一页重复保存会再次调用服务，同值短路由服务侧负责（`DefaultPreferencesService` 写出与表里相同的值时直接返回）。
- 文案：密钥统一 `lyre.feature.preference.*`，中英两套由 `ILocalizationSource` 提供，语言切换只改已有控件的文本与标题，不重建窗口；默认没有清单时树为空并显示本地化空态提示，不抛异常。

## 依赖方向

引用 `ImageLyre.Contracts`（首选项契约与本地化契约）、`ImageLyre.Shell.Contracts`（菜单注册表）、`Avalonia`、`AtomUI.Desktop.Controls`、`Cangming.PicoPlugins`、`Cangming.PicoPlugins.Avalonias` 与 `Cangming.Logs`。不引用 `ImageLyre.Module.PreferenceService`、App、Bootstrap、壳插件、主题工程或任何其他插件；不被其他工程编译引用，只被 App 的通配工程引用发现。

## 示例清单与已知问题

- 示例清单（`LYRE_PREFERENCES_DEMO=1`）覆盖 Bool、Numeric、String、Path、FilePath、Candidate 与一条 Speed 只读降级项，分组为「示例」与「示例/子分组」；它是 T03/T04 的验收 fixture，真实插件清单落地后删除。
  <!-- ponytail: 示例清单只服务验收；PLAN-0007 T06 E 的示例 manifest 由真实插件取代后，连 `LYRE_PREFERENCES_DEMO` 开关与这一段一起删。 -->
- 首选项服务的已知问题（重建表清空未声明键、坏 TOML 直接抛等）照旧存在，本工程不修，见 `ImageLyre.Module.PreferenceService` 的 README。
- 路径编辑器不支持浏览、候选下拉第一版只支持 `SelectedValue` 语义的字符串值，见「边界」。

## 边界变化时改哪份文档

先改 `docs/plans/lukan/PLAN-0007-首选项插件移植.md` 的 T03/T04 与 §5，再改本文件；需要插件贡献编辑器时先在 `ImageLyre.Shell.Contracts` 加纯界面词汇并改 `ImageLyre.Feature.Preference` 的映射与测试工程。
