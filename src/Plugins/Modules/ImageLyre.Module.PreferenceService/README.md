# ImageLyre.Module.PreferenceService

## 意义

本工程是首选项服务插件：以 `BasePicoModule<IPreferencesService>` 的 `Build()` 产出 `DefaultPreferencesService`，把插件的默认首选项清单、`%APPDATA%/ImageLyre/app-preferences.toml` 里的分组表与内存映射三者对齐，并向消费方提供 `IPreferencesService`、`IPaletteOrientedPreferencesService` 与 `IPreferenceModifier` 三个契约面。首选项因此不是宿主的基础设施，而是可被扫描、可被替换的一个插件：任何插件都能通过 `IPreferenceManifest` 贡献自己的默认值，服务的实现也可以在不动启动链的前提下换掉。

## 边界（不放什么）

- 不放首选项界面：窗口、左树右编辑区、保存按钮与各类编辑器属于后续的界面插件，本工程只产出契约实例与选项板元数据。
- 不放主题键：`theme.*` 仍归 `ImageLyre.Shell.Theme` 的首帧 TOML，本服务不拥有也不迁移它；主题偏好的迁移是后续任务。
- 不放密码与凭据：`app-preferences.toml` 是明文文件，`PasswordControlPreferencePaletteParams` 只作为界面形状占位，真正的密码走凭据服务。
- 不放用户习惯：`IHabitService` 是独立插件，窗口几何、面板宽度与 MRU 都不进本文件。
- 不放宿主编排：不解析命令行、不读环境变量决定路径、不创建插件管理器、不注册日志实现，这些分别属于 App 启动链与组合根。
- 不放 UI 与主题包：不引用 Avalonia、AtomUI，也不出现任何控件类型。

## 契约与行为（照搬自上游）

本工程按「先搬后修」移植 `Rays.Module.PreferenceService` 的行为，下列口径与上游一致，改动前先看 `docs/plans/lukan/PLAN-0007-首选项插件移植.md` §5：

- 文件形状是分组 TOML：键的分组名逐层对应表，键名对应表内的项；服务在注册默认记录后会**清空整张表并用内存映射重建**，因此文件里未被任何清单声明的键会被丢弃。
- 构造时若文件存在就整份反序列化，解析失败直接抛 `TomlException`，既不归档损坏文件也不回落默认值。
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

引用 `ImageLyre.Contracts` 取得 `Preferences/` 下的全部契约，引用 `Cangming.PicoPlugins` 取得 `BasePicoModule`、`IPluginManager` 与 `[Plugin]`，引用 `Cangming.Logs` 取 `LogHub` 记录落盘失败与已保存值转换失败，引用 `Tomlyn` 读写 TOML。不引用 Avalonia、AtomUI、`ImageLyre.Shell.Theme`、App 或任何其他插件工程；本工程只被 App 的通配工程引用发现，不被其他工程编译引用。

## 怎么跑

构建走 `dotnet build src/ImageLyre.slnx`；本工程没有入口，验证靠测试工程 `tests/UnitTest.ImageLyre.Module.PreferenceService`：

```powershell
dotnet tests\UnitTest.ImageLyre.Module.PreferenceService\bin\Debug\net10.0\UnitTest.ImageLyre.Module.PreferenceService.dll
```

## 边界变化时改哪份文档

先改 `docs/plans/lukan/PLAN-0007-首选项插件移植.md` 的 T02 与 §5 已知问题，再改 `ImageLyre.Contracts` 的 `Preferences/` 与它的 README；契约行为变化时同步改本文件的「契约与行为」一节与测试工程的 README。新增编辑器、窗口或习惯服务属于 T03–T05，不落回本工程。
