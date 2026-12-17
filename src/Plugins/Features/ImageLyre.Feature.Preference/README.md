# ImageLyre.Feature.Preference

## 意义

本工程是首选项界面插件：注册 `lyre.tools.preferences` 命令并在菜单注册表贡献「工具 → 首选项」，菜单点击经命令注册表执行后打开一个套用 Lyre 主题的 AtomUI 窗口，左侧按首选项键的 `GroupNames` 生成分层树，右侧按 `PreferencePaletteParams` 的运行时类型渲染编辑器，底部「保存」把当前页交给 `IPreferencesService.MultiModifyPreference`。界面只读契约里的 `Preference` 实例并原地写 `CurrentValue`，不建第二套数据模型，因此首选项值只有一份，保存与别的插件读到的永远是同一个对象。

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
- 保存：`PreferenceEditSession` 通过 `Lazy<IPreferencesService>` 访问器持有服务，不长期缓存 `Use.Value`；`Save()` 直接调用 `MultiModifyPreference`，服务抛异常或返回 `false` 时返回 `Failed` 并保留编辑值，异常记在 `LastError`；同一页重复保存会再次调用服务，同值短路由服务侧负责（`DefaultPreferencesService` 写出与表里相同的值时直接返回）。
- 文案：密钥统一 `lyre.feature.preference.*`，中英两套由 `ILocalizationSource` 提供，语言切换只改已有控件的文本与标题，不重建窗口；默认没有清单时树为空并显示本地化空态提示，不抛异常。

## 依赖方向

模块依赖声明以 `PreferenceFeature.DeclareDependencies` 为准（`Require<IPreferencesService>` 只表达提供方必须存在与启动失败判据，不保证启动先后；`Require<ICommandRegistry>` 与 `After<ICommandRegistry>` 表达启动期要经命令注册表注册 `lyre.tools.preferences`；本 Feature 启动期登记命令与菜单，打开窗口时才经 `PreferenceFeatureContext.Preferences` 的 `Lazy` 求值）；宿主服务与模块契约取用入口是 `PreferenceFeatureContext`（`Localization`、`Menus`、`Preferences` 与 `Commands`）。本工程只编译引用 `ImageLyre.Contracts`（首选项、命令、按键与本地化契约）、`ImageLyre.Shell.Contracts`（菜单注册表）、`Avalonia`、`AtomUI.Desktop.Controls`、`Cangming.PicoPlugins`、`Cangming.PicoPlugins.Avalonias` 与 `Cangming.Logs`；不引用 `ImageLyre.Module.PreferenceService`、App、Bootstrap、壳插件、主题工程或任何其他插件，不被其他工程编译引用，只被 App 的通配工程引用发现。

## 示例清单与已知问题

- 示例清单（`LYRE_PREFERENCES_DEMO=1`）覆盖 Bool、Numeric、String、Path、FilePath、Candidate 与一条 Speed 只读降级项，分组为「示例」与「示例/子分组」；它是 T03/T04 的验收 fixture，真实插件清单落地后删除。
  <!-- ponytail: 示例清单只服务验收；PLAN-0007 T06 E 的示例 manifest 由真实插件取代后，连 `LYRE_PREFERENCES_DEMO` 开关与这一段一起删。 -->
- 首选项服务的已知问题（重建表清空未声明键、坏 TOML 直接抛等）照旧存在，本工程不修，见 `ImageLyre.Module.PreferenceService` 的 README。
- 路径编辑器不支持浏览、候选下拉第一版只支持 `SelectedValue` 语义的字符串值，见「边界」。

## 提供什么

- `IMenuRegistry` 上的「工具」顶层菜单与只带 `CommandId` 的「首选项」菜单项（`lyre.tools.preferences`），菜单点击经 `ICommandRegistry.ExecuteAsync` 进入执行体。
- `ICommandRegistry` 上的 `lyre.tools.preferences` 命令：`Surfaces=User`、`TitleKey=lyre.feature.preference.menu.preferences`、`DefaultShortcut=Ctrl+,`（结构化 `KeyCombination(KeyCode.Comma, ModifierKeys.Control)`），执行体打开首选项窗口并返回 `CommandResult.Success`。
- `PreferenceWindow`：按分组树与选项板参数渲染编辑器，保存时经 `PreferenceEditSession` 调用 `IPreferencesService.MultiModifyPreference`；窗口与保存会话只持有 `Lazy<IPreferencesService>` 访问器。
- `ILocalizationSource` 实现：提供 `lyre.feature.preference.*` 的中英两套文案。
- `IPreferenceManifest` 实现：示例开关打开时提供验收示例记录，真实清单由各插件声明。
- 命令面三态（User/Automation/All）的模板与注册/回滚骨架见 [插件命令三态模板](../../../../docs/guide/01-插件命令三态模板.md)。

## 宿主基础设施例外

- `ILocalizationService`：由 Program/CliHost 在 Host 前创建，Feature 通过 `ISupportUsingIoC` 注入 `PreferenceFeatureContext`，在 `OnStartAsync` 注册文案源并在窗口构造与刷新时读取文案。
- `IMenuRegistry`：由 DesktopStartup 与 CliHost（含 `--plugins`）注册，Feature 通过 `ISupportUsingIoC` 注入 `PreferenceFeatureContext`，登记「工具」菜单与首选项项；没有用 IoC 取任何模块契约。
- 首选项服务是模块契约，走 `Require<IPreferencesService>` 与 context 的 `Lazy<IPreferencesService>` 取得，不通过 IoC 容器获取；`Require` 不保证启动先后，本 Feature 不依赖 `After<IPreferencesService>`。
- `ICommandRegistry` 是模块契约，经 `Require`/`After` 声明与 `PreferenceFeatureContext.Commands` 的 `Lazy` 取得，不经容器解析。

## 释放什么

- `OnStartAsync` 按“文案源 → 命令 → 菜单 → 菜单项”注册，任一步失败时按逆序释放已登记的命令句柄与菜单句柄并向上抛出，由管理器把插件判为 Failed；文案源没有移除接口，属于已知缺口。
- `OnStopAsync` 释放 `lyre.tools.preferences` 命令句柄、撤销「工具」菜单与首选项菜单项句柄，并在 UI 线程关闭已打开的 `PreferenceWindow`；非 UI 线程触发时通过 `Dispatcher.UIThread.InvokeAsync` 切回 UI 线程，不关闭宿主主窗体。
- `OnDispose` 释放命令与菜单句柄，不关闭窗口、不触碰控件或 `Dispatcher`；窗口关闭时退订本地化事件。工具条/槽位附着物不在本 Feature 注册，窗口实例关闭后由 Avalonia 回收。

## 测试接缝

- `tests/UnitTest.ImageLyre.Feature.Preference` 覆盖菜单注册/停止撤销、双语完整性、`Require<IPreferencesService>` 与 `Require<ICommandRegistry>`/`After<ICommandRegistry>` 依赖声明、`lyre.tools.preferences` 命令描述符与 `Ctrl+,` 默认键、经命令注册表执行、`OnStartAsync` 失败回滚、`OnStopAsync` 在 UI 线程关闭窗口、非 UI 线程触发停止仍切 UI 线程、`OnDispose` 不触碰 UI、`PreferenceFeatureContext.Preferences`/`Commands` 的 Lazy 形态与窗口/会话访问器形态；headless 会话复用 `UnitTest.ImageLyre.UI.Headless` 的夹具，不启动真实插件宿主，不读写用户目录。
- 保存会话、树构建与编辑器映射继续由原有纯逻辑测试覆盖；窗口生命周期测试通过内部窗口类型与 `_window` 反射观察真实行为。
- 不覆盖真实首选项文件读写与插件扫描，这些由 `ImageLyre.Module.PreferenceService` 的测试与桌面冒烟覆盖。

## 怎么跑

构建走 `dotnet build src/ImageLyre.slnx`；测试直接执行产出的程序集：

```powershell
dotnet tests\UnitTest.ImageLyre.Feature.Preference\bin\Debug\net10.0\UnitTest.ImageLyre.Feature.Preference.dll
```

## 已知缺口

- `ILocalizationService` 只有 `AddSource`，停止后旧文案源仍被宿主持有，本 Feature 无法移除。
- `IPreferencesService` 的行为已知问题（重建表清空未声明键、损坏 TOML 直接抛、逐项写盘等）由服务插件负责，本 Feature 不修；示例清单与 `LYRE_PREFERENCES_DEMO` 开关仍保留到真实插件清单落地。
- 运行期插件启停与 `Stopped` 提供方语义不在 `PLAN-0009` 承诺内；窗口缓存只在实例内单例，停止后不创建新窗口的逻辑由宿主生命周期保证。
- 无槽位附着物，因此槽位不可撤销缺口不适用于本 Feature；窗口关闭后的服务释放仍由服务插件生命周期决定。

## 边界变化时改哪份文档

先改 `docs/plans/lukan/PLAN-0007-首选项插件移植.md` 的 T03/T04 与 §5，以及 `docs/design/lukan/DESIGN-0005-插件形态与依赖约定.md` §2.1/§2.4/§4/§6 与 `PLAN-0009` 的 T07，再改本文件；需要插件贡献编辑器时先在 `ImageLyre.Shell.Contracts` 加纯界面词汇并改 `ImageLyre.Feature.Preference` 的映射与测试工程。
