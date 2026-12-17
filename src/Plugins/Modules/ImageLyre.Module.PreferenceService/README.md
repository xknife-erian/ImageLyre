# ImageLyre.Module.PreferenceService

## 意义

本工程是首选项服务插件：以 `BasePicoModule<IPreferencesService>` 的 `Module` 属性（首次取用时创建并缓存 `DefaultPreferencesService`）产出服务，把插件的默认首选项清单、`%APPDATA%/ImageLyre/app-preferences.toml` 里的分组表与内存映射三者对齐，并向消费方提供 `IPreferencesService`、`IPaletteOrientedPreferencesService` 与 `IPreferenceModifier` 三个契约面。首选项因此不是宿主的基础设施，而是可被扫描、可被替换的一个插件：任何插件都能通过 `IPreferenceManifest` 贡献自己的默认值，服务的实现也可以在不动启动链的前提下换掉。

## 边界（不放什么）

- 不放首选项界面：窗口、左树右编辑区、保存按钮与各类编辑器属于后续的界面插件，本工程只产出契约实例与选项板元数据。
- 不放主题键：`theme.*` 仍归 `ImageLyre.Shell.Theme` 的首帧 TOML，本服务不拥有也不迁移它；主题偏好的迁移是后续任务。
- 不放密码与凭据：`app-preferences.toml` 是明文文件，`PasswordControlPreferencePaletteParams` 只作为界面形状占位，真正的密码走凭据服务。
- 不放用户习惯：`IHabitService` 是独立插件，窗口几何、面板宽度与 MRU 都不进本文件。
- 不放宿主编排：不解析命令行、不读环境变量决定路径、不创建插件管理器、不注册日志实现，这些分别属于 App 启动链与组合根。
- 不放 UI 与主题包：不引用 Avalonia、AtomUI，也不出现任何控件类型。
- 不覆盖 `Build(params object[])`：生产没有按参数产出不同服务实例的产品需求，路径由 `PreferencesServiceModuleContext` 注入；T05 已移除 `Build(args)` 测试通道。

## 契约与行为（照搬自上游）

本工程按「先搬后修」移植 `Rays.Module.PreferenceService` 的行为，下列口径与上游一致，改动前先看 `docs/plans/lukan/PLAN-0007-首选项插件移植.md` §5：

- 文件形状是分组 TOML：键的分组名逐层对应表，键名对应表内的项；服务在注册默认记录后会**清空整张表并用内存映射重建**，因此文件里未被任何清单声明的键会被丢弃。
- 构造时若文件存在就整份反序列化，解析失败直接抛 `TomlException`，既不归档损坏文件也不回落默认值；若文件读取或创建因 `IOException`/`UnauthorizedAccessException` 失败，则记录错误并以空 TOML 表继续，内存首选项仍可注册与读写，后续保存沿用失败只记日志的路径。
- 写入是「改写表 → 立即落盘 → 触发 `PreferenceUpdated`」三步；`MultiModifyPreference` 逐项调用单值写入，因此批量保存会多次落盘。
- 落盘先写同目录临时文件 `<文件名>.tmp-<guid>`，再 `File.Move(overwrite: true)` 原子替换，遇 `IOException` 或 `UnauthorizedAccessException` 重试三次；三次都失败只记错误日志，内存值保留而文件保持旧内容。
- 值转换由 `ObjectTomlConverter` 负责：基础类型直存，枚举存字符串，字典与自定义对象存表，集合存数组；读取时按默认值的运行时类型反解。
- 未知类型的值在解析期抛 `PreferenceConversionException`（本工程的 `InvalidOperationException` 子类），已保存值转换失败则记警告并回落默认值。

默认文件是 `DefaultPreferenceInfo.DEFAULT_FILE_NAME` 即 `app-preferences.toml`，默认目录是 `%APPDATA%/ImageLyre`。上游为兼容旧产品名还存过一份 `Mercury-PreferencesService.toml` 并在启动时复制通用文件，本仓没有历史包袱，这段逻辑不移植；真要迁移旧机器的数据，后续任务按「读旧文件 → 走 `MultiModifyPreference` 写入新文件 → 旧文件改名留档」的顺序单独做，不在构造期顺手复制。

## 已知问题（先照搬，待后续任务修）

1. `RebuildTomlTable` 清空未声明键，插件被卸载后它写入的偏好随之丢失。
2. `BaseModulePreference.CreateRecord` 的 `forceResetToDefaultValue` 参数没有传到记录上，重置标记恒为 `false`。
3. `GetPreferenceValue<T>` 在缺键或转换失败时抛异常，没有「读不到就给默认值」的宽松入口。
4. 构造时遇到损坏 TOML 直接抛，既不归档损坏文件也不回落默认值，文件留在原处反复失败。
5. `MultiModifyPreference` 逐项写盘，界面一次保存会多次落盘。
6. `SpeedPreferencePaletteParams` 的最小值、最大值与小数位只进构造函数，没有落到属性上。
7. 上游的 `PasswordControlPreferencePaletteParams` 会把密码明文写进 TOML；本仓保留类型并注明走凭据服务，编辑器不实现。

任务书把第 7 条里的类型写作 `PasswordPreferencePaletteParams`，上游实际名为 `PasswordControlPreferencePaletteParams`，本仓按「照搬」原则保留上游名，界面任务落地时再决定是否改名。

## 依赖方向

引用 `ImageLyre.Contracts` 取得 `Preferences/` 下的全部契约，引用 `Cangming.PicoPlugins` 取得 `BasePicoModule`、`IPluginManager` 与 `[Plugin]`，引用 `Cangming.Logs` 取 `LogHub` 记录落盘失败与已保存值转换失败，引用 `Tomlyn` 读写 TOML。路径、插件管理器延迟引用与服务实例集中在 `PreferencesServiceModuleContext`，模块只做装配与生命周期管理；不引用 Avalonia、AtomUI、`ImageLyre.Shell.Theme`、App 或任何其他插件工程，本工程只被 App 的通配工程引用发现，不被其他工程编译引用。

## 怎么跑

构建走 `dotnet build src/ImageLyre.slnx`；本工程没有入口，验证靠测试工程 `tests/UnitTest.ImageLyre.Module.PreferenceService`：

```powershell
dotnet tests\UnitTest.ImageLyre.Module.PreferenceService\bin\Debug\net10.0\UnitTest.ImageLyre.Module.PreferenceService.dll
```

## 提供什么

- `IPreferencesService` 服务实例：`PreferencesServiceModule.Module` 返回单实例，首次求值时从 `IPluginManager.Plugins` 扫描 `IPreferenceManifest` 契约成员，注册默认记录后创建或读取 `app-preferences.toml`。
- `PreferencesServiceModuleContext`：保存插件管理器延迟引用、配置目录、文件名与服务实例；生产无参构造使用默认路径，测试通过内部构造注入临时路径。
- `ILocalizationService`、`IMenuRegistry` 等宿主基础设施不适用于本模块；本模块不实现 `ISupportUsingIoC`，不依赖任何模块契约。

## 宿主基础设施例外

- 无 `ISupportUsingIoC` 宿主服务例外；本模块只使用 `ISupportUsingPlugin`，在服务首次创建时读取 `IPluginManager.Plugins` 中的 `IPreferenceManifest` 契约成员，用于注册默认记录。
- 该扫描点不在 `Require`/`Optional` 依赖图内，属于契约级跨插件数据依赖，按 `verify-plugins-rules.json` 的 `pluginScans` 登记；只读取清单契约成员，不读取实现类型的其他成员。
- 服务实例创建推迟到第一次取用，因为插件清单必须在插件启动后完整；延迟创建与服务实例缓存属于模块生命周期，不引入额外宿主服务。

## 释放什么

- `OnStopAsync` 对已创建的 `DefaultPreferencesService` 调用 `Dispose`，写入当前内存表作为最后一次落盘；服务未创建时不创建文件、不报错，重复调用幂等。
- `OnDispose` 调用同一落盘入口作为兜底，不触碰界面、控件或 Dispatcher；服务实例由插件创建并释放，调用方不得在释放后继续依赖其读取结果。
- 路径配置、插件管理器引用和服务实例随上下文释放；本模块不注册事件、不占用槽位、没有本地化文案源需要移除。

## 测试接缝

- 生产使用无参构造函数读取默认 `%APPDATA%/ImageLyre/app-preferences.toml`；测试通过内部构造函数接收 `PreferencesServiceModuleContext`（临时目录与可选文件名），并由 `InternalsVisibleTo` 访问，不访问真实用户目录。
- 保留默认目录/文件名的路径断言与原有 30 项等价断言，并新增未注入求值、上下文路径覆盖、`Module` 单实例、`OnStopAsync` 落盘、`Stop×2` 幂等、初始化失败不缓存异常、`OnDispose` 兜底与启动阶段不提前创建服务的用例。
- 测试只使用手写 `IPluginManager` 桩与临时目录；不启动 App、不初始化日志实现、不跑 Bootstrap。

## 已知缺口

- 插件清单只在服务首次创建时扫描一次，之后插件启停或清单变化不会重新注册默认记录；运行期插件启停按 `PLAN-0009` 归入 G3/v2。
- `DefaultPreferencesService` 只有 `Dispose` 落盘入口，没有独立 `Flush`；`OnStopAsync` 与 `OnDispose` 都调用 `Dispose`，重复落盘是当前最小实现。
- 首选项契约的行为已知问题（重建表清空未声明键、损坏 TOML 直接抛、逐项写盘等）仍见上节「已知问题」，本任务只收敛插件形态，不改变这些行为。

## 边界变化时改哪份文档

先改 `docs/plans/lukan/PLAN-0007-首选项插件移植.md` 的 T02 与 §5 已知问题，以及 `docs/design/lukan/DESIGN-0005-插件形态与依赖约定.md` §2.2/§4/§6 与 `PLAN-0009` 的 T05，再改 `ImageLyre.Contracts` 的 `Preferences/` 与它的 README；契约行为变化时同步改本文件的「契约与行为」一节与测试工程的 README。新增编辑器、窗口或习惯服务属于后续任务，不落回本工程。
