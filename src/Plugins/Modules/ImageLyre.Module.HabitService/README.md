# ImageLyre.Module.HabitService

## 意义

本工程是用户习惯服务插件：以 `BasePicoModule<IHabitService>` 的 `Module` 属性（首次取用时创建并缓存 `DefaultHabitService`）产出服务，把软件自动产生的隐式状态（窗口几何、面板宽度、MRU 等）在内存里聚合并按需落到 `%LOCALAPPDATA%/ImageLyre/habits.toml`。习惯是可丢弃的隐式状态，没有清单、没有默认记录、没有更新事件，因此它不进首选项服务，也不走 `IPreferenceManifest`；它是一个独立 Pico 模块，任何插件通过 `IHabitService` 契约读写，契约可以整体换掉实现。

## 边界（不放什么）

- 不放壳接线：窗口几何、面板宽度与 MRU 的读写时机属于壳/界面任务，本工程只交付服务与持久化；生命周期由模块的 `OnStopAsync` 与 `OnDispose` 触发刷盘。
- 不放首选项：习惯不做默认值、不做选项板、不发事件、不读 `app-preferences.toml`；本工程不引用首选项服务插件，也不引用首选项命名空间，键使用 `ImageLyre.Contracts` 的 `Habits/HabitKey`。
- 不放迁移：不识别旧版本键名，不做逐键迁移；文件损坏时改名留档后从空状态开始，因为习惯丢了只是回到默认行为。
- 不放密码与凭据：习惯文件是明文 TOML，不记录任何凭据。
- 不放 UI 与主题：不引用 Avalonia、AtomUI，也不出现任何控件类型。
- 不放宿主编排：不解析命令行、不读环境变量决定路径、不注册日志实现。
- 不覆盖 `Build(params object[])`：生产没有按参数产出不同服务实例的产品需求，路径由 `HabitServiceModuleContext` 注入；T06 已移除 `Build(args)` 测试通道。

## 契约与行为

- 文件：默认 `%LOCALAPPDATA%/ImageLyre/habits.toml`，与首选项的 `%APPDATA%/ImageLyre/app-preferences.toml` 分离；目录与文件名由上下文注入，便于测试导向临时目录。构造时读取文件，文件缺失视为空且不创建文件。
- 分组：键用 `HabitKey`（`ImageLyre.Contracts.Habits`，与首选项键同形但互相独立），`GroupNames` 逐层对应 TOML 表、`Key` 对应表内项；键与分组名大小写原样保留。
- 读：`GetValue<T>` 与 `TryGetValue<T>` 只读内存；缺键或类型不符返回默认值/`false`。类型按 TOML 存储形态精确匹配，整数不跨类转浮点，溢出视为不符。
- 写：`RecordValue<T>` 只改内存并标脏，不触碰磁盘；支持 bool、整数（sbyte/byte/short/ushort/int/uint/long，`ulong` 不支持）、float/double/decimal、string、枚举（存成员名）与 `string[]`（存 TOML 数组）；其余类型抛 `NotSupportedException`。
- 刷盘：`Flush` 只在有未刷盘改动时写同目录临时文件 `<文件名>.tmp-<guid>`，再 `File.Move(overwrite: true)` 原子替换；读写失败只记错误日志、不抛、内存值保留且保持待刷盘，下一次 `Flush` 重试。没有改动时 `Flush` 不创建也不改写文件。
- 重置：`Reset` 清空内存并原子写一个空文件（固定写空文件而不是删除文件），失败同样只记日志。
- 损坏：构造时解析失败（非法 TOML）把文件改名为 `<文件名>.corrupt-<时间戳>` 留档后从空状态开始，不抛异常；改名失败也只记日志，不影响读取默认值。
- 未知键：文件里本服务读不认识的键在写入时原样保留，不做清理。
- 插件：`[Plugin(id: "lyre.module.habits", name: "用户习惯服务")]`，`BasePicoModule<IHabitService>`，`Module` 首次求值时创建服务；`OnStopAsync` 调 `Flush`，`OnDispose` 兜底调 `Flush`，未取用服务时不创建文件。

// ponytail: 同步 Flush、无事件、无迁移、无逐键类型校验都是本任务的最小约定；出现后台刷盘、版本迁移或壳的失活触发需求时，先改契约与本文档再改实现。

## 依赖方向

引用 `ImageLyre.Contracts` 取得 `IHabitService` 与 `HabitKey`，引用 `Cangming.PicoPlugins` 取得 `BasePicoModule` 与 `[Plugin]`，引用 `Cangming.Logs` 取 `LogHub` 记录落盘失败与损坏留档，引用 `Tomlyn` 读写 TOML。路径配置与服务实例集中在 `HabitServiceModuleContext`，模块只做装配与生命周期管理；不引用 `ImageLyre.Module.PreferenceService`、首选项命名空间、Avalonia、AtomUI、`ImageLyre.Shell.Theme`、App 或任何其他插件工程，本工程只被 App 的通配工程引用发现，不被其他工程编译引用。

## 怎么跑

构建走 `dotnet build src/ImageLyre.slnx`；本工程没有入口，验证靠测试工程 `tests/UnitTest.ImageLyre.Module.HabitService`：

```powershell
dotnet tests\UnitTest.ImageLyre.Module.HabitService\bin\Debug\net10.0\UnitTest.ImageLyre.Module.HabitService.dll
```

## 提供什么

- `IHabitService` 服务实例：`HabitServiceModule.Module` 返回单实例，首次求值时按上下文目录与文件名创建 `DefaultHabitService` 并读入现有习惯文件，重复取用不重复创建。
- `HabitServiceModuleContext`：保存配置目录、文件名与服务实例；生产无参构造使用默认路径，测试通过内部构造注入临时路径。
- 不提供默认首选项清单、插件清单扫描或宿主基础设施访问；本模块不实现 `ISupportUsingPlugin` 或 `ISupportUsingIoC`，不依赖任何模块契约。

## 宿主基础设施例外

- 无 `ISupportUsingIoC` 或 `ISupportUsingPlugin` 宿主服务例外；本模块不使用宿主容器、不扫描插件清单，也不读写首选项服务。
- 路径配置与延迟服务是模块自身的生命周期状态，不进入宿主基础设施通道；习惯契约与其他插件之间只通过 `Require`/`Optional` 模块契约通信，壳通过 `IHabitService` 消费本服务。

## 释放什么

- `OnStopAsync` 对已创建的 `DefaultHabitService` 调用 `Flush`，只写出待刷盘的内存值；服务未创建时不创建文件、不报错，重复调用幂等。
- `OnDispose` 调用同一 `Flush` 作为兜底，不触碰界面、控件或 Dispatcher；服务实例由插件创建并随上下文释放，调用方不得在释放后继续写习惯。
- 本模块不注册事件、不占用槽位、没有本地化文案源需要移除；服务实例未创建时 `OnStopAsync`/`OnDispose` 均为空操作。

## 测试接缝

- 生产使用无参构造函数读取默认 `%LOCALAPPDATA%/ImageLyre/habits.toml`；测试通过内部构造函数接收 `HabitServiceModuleContext`（临时目录与可选文件名），并由 `InternalsVisibleTo` 访问，不访问真实用户目录。
- 保留默认目录/文件名的路径断言与原有 33 项等价断言，并新增上下文路径覆盖、`Module` 单实例、`OnStopAsync` 刷盘、`Stop×2` 幂等、启动/停止不提前创建服务、`OnDispose` 兜底与空路径/空上下文构造失败的用例。
- 测试只使用临时目录与手写上下文，不启动 App、不初始化日志实现、不跑 Bootstrap；壳窗口几何回退由 `UnitTest.ImageLyre.UI.Headless` 的 Habit 注入用例另行覆盖。

## 已知缺口

- 插件服务只在首次取用时创建，之后没有运行期重载或失活触发刷盘；运行期启停按 `PLAN-0009` 归入 G3/v2。
- `Flush` 是同步刷盘，失败只记日志、内存保留且下一次重试；没有后台刷盘与异步停止入口，`OnStopAsync`/`OnDispose` 都调用同一 `Flush`。
- 文件损坏时的留档与未知键保留口径沿用现有服务实现；更细的逐键类型迁移与版本迁移不在本任务范围。

## 边界变化时改哪份文档

先改 `docs/plans/lukan/PLAN-0007-首选项插件移植.md` 的 T05 与 §5，以及 `docs/design/lukan/DESIGN-0005-插件形态与依赖约定.md` §2.2/§4/§6 与 `PLAN-0009` 的 T06，再改 `ImageLyre.Contracts` 的 `Habits/IHabitService.cs` 与本文件；契约行为变化时同步改本文件的「契约与行为」一节与测试工程的 README。壳窗口接线与 MRU 使用方属于后续任务，不落回本工程。
