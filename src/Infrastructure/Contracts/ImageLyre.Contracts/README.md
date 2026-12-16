# ImageLyre.Contracts

## 意义

本工程承载**与界面无关**的插件契约：服务接口、命令与结果的 DTO、状态流。它是插件之间唯一的公共面，也是 CLI 宿主与后台批处理不必触碰 UI 程序集的原因——凡是能用 `ILocalizationService` 这样不含界面类型的方式表达的能力，都归这里。M1 阶段自有的两个本地化接口之外，另**抄录**了 `IPlatformCapabilities` 与 `IPerformanceMonitor` 两个架构级契约（`Platform/` 与 `Diagnostics/` 目录）：上游 cangming 的契约库尚不成熟，引用依赖会让本仓无法就地改签名，因此复制进来按本产品口径裁剪与演进；`Governance/` 目录承载 G2 的只读治理快照、依赖节点、诊断与受限状态，消费方同时包含桌面壳、Feature 与无界面 CLI，因此不能放进只服务壳的 `ImageLyre.Shell.Contracts`；`Preferences/` 目录承载首选项契约（`IPreferencesService`、`IPreferenceModifier`、`IPaletteOrientedPreferencesService`、`IPreferenceManifest`、`PreferencePaletteParams` 族等），按「先搬后修」自上游 `Rays.Core.Preferences` 抄录并去掉 `IService`、静态保存模式等宿主耦合；`Habits/` 目录承载用户习惯契约（`IHabitService` 与独立的 `HabitKey`，与 `PreferenceKey` 同形但不共享类型），数据独立落在 `%LOCALAPPDATA%/ImageLyre/habits.toml`，由 `ImageLyre.Module.HabitService` 实现；域模型留在 `ImageLyre.Domains`。

`Commands/` 承载命令模型、注册表契约与命令展示回退（`ICommandRegistry`、`CommandDescriptor`、`CommandResult`、`CommandRegistryChange`、`CommandSurface`、`CommandDisplayText`），`ActionConditions/` 承载布尔动作条件服务、编译表达式与变更载荷（`IActionConditionStateService`、`IActionConditionExpression`、`ActionConditionChanged`），`Keyboard/` 只承载纯键数据（`KeyCombination`、`KeyCode`、`ModifierKeys`）。三组契约均为 UI 无关，不引 Avalonia、AtomUI、`System.Reactive` 或 `Cangming.*`，按 `DESIGN-0006` §3 归属本工程，统一供壳、CLI/Agent 与命令/动作条件模块消费：命令是通用动作身份，UI、命令面板与自动化入口只是同一命令的消费者。`CommandDisplayText` 不改动命令描述符，也不返回裸资源键：标题、分类与描述分别按 `TitleKey → DisplayName`、`CategoryKey → Category`、`DescriptionKey → Description` 回退，键缺失或文案为空白时继续尝试非本地化文本，两者都不可用时返回 `false` 并输出空串。本地化契约的 `Get` 与 `TryGet` 共用同一解析路径与诊断口径：当前语言命中不记诊断；当前语言缺失时无论 `zh-CN` 回退是否命中都记录一次缺翻译诊断；两者都缺失时 `TryGet` 返回 `false` 且输出空串，`Get` 返回键名作为失败标记。

## 边界（不放什么）

- 不放 UI 类型：不引用 Avalonia、AtomUI、SkiaSharp，也不出现 `Control`、`Window`、主题令牌；
- 不放实现：本工程只声明契约，`LocalizationService` 这类实现落在 `src/Infrastructure/`；
- 不放机制包类型：不引用 `Cangming.PicoPlugins` 与 `Cangming.Toolkit`，附着物词汇在 `ImageLyre.Shell.Attachments`；
- 不放会变的数据模型：领域对象在 `ImageLyre.Domains`，本工程的契约只增不改；
- 不放首选项实现与首选项界面：`Preferences/` 只声明服务接口、默认记录、来源与选项板元数据，`DefaultPreferencesService` 与 TOML 读写落在 `src/Plugins/Modules/ImageLyre.Module.PreferenceService`，窗口与编辑器留给后续的界面插件；选项板参数只描述「用什么控件、标题是什么、边界是多少」，不含控件类型，也不含密码——明文 TOML 不存密码，密码走凭据服务；
- 不放习惯实现与持久化：`Habits/` 只声明 `IHabitService`，`DefaultHabitService` 与 `habits.toml` 读写落在 `src/Plugins/Modules/ImageLyre.Module.HabitService`；习惯不设默认记录、不发事件、不做逐键迁移，损坏文件由实现改名留档后从空状态开始；
- 不放治理实现：`Governance/` 只声明不可变 DTO、接口与诊断码，`PluginGovernance`、诊断 sink 实现与清单读取器落在 `src/Infrastructure/ImageLyre.Governance`；治理快照的集合只读，读取允许任意线程，消费方不得原地修改；
- 不放命令与动作条件实现：`Commands/`、`ActionConditions/` 只声明契约，条件状态字典、`When` 编译与求值、串行 drainer、命令注册表、诊断与停止协议落在 `ImageLyre.Module.ActionConditions` 与 `ImageLyre.Module.Commands`；命令注册表不保存 Undo/Redo 历史，也不依赖菜单；
- 不放键表与热键实现：`Keyboard/` 只放键数据（`KeyCombination`、`KeyCode`、`ModifierKeys`、`KeybindingScope`），不执行快捷键、不监听按键；`IKeybindingService` 与 `IKeyboardShortcutDispatcher` 归 `ImageLyre.Shell.Contracts`，`IHotkeyManager` 与 `KeyChord` 不在第一期，见 `DESIGN-0007`；
- 不引 `System.Reactive`：命令与动作条件对外只暴露 BCL `IObservable<T>` 与 ImageLyre 自有载荷，基础契约不出现 Rx 类型；实现层若内部使用 Rx，也不得把 `Subject` 暴露到公共面；
- 不自造一次性契约：早先的 `ImageLyre.Contracts.Demo`（`IClock`、`IGreeter`）已取消——那种接口在 M1 结束后没人维护，还要在验收里专门删除，等于用一个必然废弃的接口去验证一个长期机制；现在这两个契约是长期能力，会随产品一起长；
- 不引用 cangming 的契约包：契约以源码抄录而不是包引用，因为抄录后本仓要能不断优化升级，包引用会把契约的演进权交回上游；`Cangming.Shell`、`Cangming.Platform` 的实现包更一律不进。

## 依赖方向

单向依赖 `ImageLyre.Domains`；被 `ImageLyre.Shell.Contracts`、`ImageLyre.Localization`、`ImageLyre.Bootstrap`、`ImageLyre.Governance`、壳插件与各能力/表达插件引用。反向引用一律禁止：插件不得让契约反过来依赖自己，契约也不得为任何单个插件的方便而定制。治理契约的消费方包含无界面 CLI，因此它不能依赖 `ImageLyre.Shell.Contracts`，后者也不得反向吸收治理 DTO。抄录来源与裁剪理由记录在设计 §5.4 与两个契约文件的 XML 注释里，向上游提升不由本仓负责。

命令、动作条件与键数据契约同样只依赖 `ImageLyre.Domains`，供壳、无界面 CLI 与两个提供模块（`ImageLyre.Module.Commands`、`ImageLyre.Module.ActionConditions`）引用，提供模块与消费者不得让本工程反向依赖壳、菜单、Avalonia 或 Cangming。

## 边界变化时改哪份文档

先改 `docs/design/lukan/DESIGN-0001-M1-插件骨架.md` §3.1、§5.6 与本文件，再同批改实现方与调用方；契约的破坏性变化须按 `docs/adr/lukan/ADR-0001-插件机制架构基线.md` §1.6 另开 ADR 并在新旧文件中互相登记，不允许在实现里顺手改签名。

命令、动作条件与键数据契约的归属和边界变化时，先改 `docs/design/lukan/DESIGN-0006-命令注册表与动作条件.md` §3、§4、§6 与本文件，再同批改两个提供模块与消费方；契约 DTO 只允许新增可选 init 成员，新增 required 成员或改动语义须按该设计 §12 另开 ADR。本地化回退、`TryGet` 诊断与命令展示文本口径变化时，先改 `docs/design/lukan/DESIGN-0008-菜单与入口CommandId迁移.md` 相关章节与本文件，再同批改实现、消费方与测试。

## 怎么跑

构建走 `dotnet build src/ImageLyre.slnx`；本地化契约测试与命令展示回退测试直接执行：

```powershell
dotnet tests\UnitTest.ImageLyre.Localization\bin\Debug\net10.0\UnitTest.ImageLyre.Localization.dll
dotnet tests\UnitTest.ImageLyre.Module.Commands\bin\Debug\net10.0\UnitTest.ImageLyre.Module.Commands.dll
```
