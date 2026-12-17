# DESIGN-0009：工具栏命令化、命令面板与三态模板

| 版本 | 日期 | 状态 | 作者 | 说明 |
| :--- | :--- | :--- | :--- | :--- |
| 0.1 | 2026-12-17 | 待评审 | lukan | 承接 PLAN-0008 T02b-T/T02b-P/T02b-S：共享工具栏 `CommandId → ICommand` 适配、命令面板 Feature（打开/搜索/最近/`Ctrl+K`/`Ctrl+9`）、User/Automation/All 三态模板示例；不改变已定稿的菜单主链 |
| 0.2 | 2026-12-17 | 待复审 | lukan | 两视角评审处置：补 View 菜单命令面板入口；适配器强制 UI 上下文/按命令过滤/Dispose 语义；命令面板窗口失活关闭、IME 安全键盘路径、普通/最近模式与搜索矩阵、现有手势统一；三态模板载体明确为指南+夹具 |
| 0.3 | 2026-12-17 | 待复审 | lukan | 复审处置：正文与计划同步 View 菜单入口与三态模板载体；IME 组合状态可判定时恢复搜索框 Enter/方向/Esc；搜索范围明确为当前语言标题+DisplayName+Keywords+分类/描述/CommandId，菜单路径与全量跨语言标题登记为缺口 |
| 1.0 | 2026-12-17 | 已定稿 | lukan | 平台与交互复审接受；预算范围为实现 T02b-T 共享工具栏适配、T02b-P 命令面板 Feature（View 菜单入口、当前语言+Keywords 搜索、最近、Ctrl+K/Ctrl+9、IME 安全、失活关闭）与 T02b-S 指南+编译夹具；外观稿完整分区/overlay/菜单路径/跨语言全标题为登记缺口 |
| 1.1 | 2026-12-17 | 已评审 | lukan | 同步 `PLAN-0014`/`DESIGN-0010`：T02b-T 的 Plugins 工具栏与 `lyre.plugins.refresh` 随旧插件面板退役；About 工具栏与命令面板设计不变 |

## 1 目标与范围

本设计完成 T02b 的三个后续入口面：工具栏不再由 Feature 手写 `ICommand` 包装而改为同一 `CommandId`，新增可打开、搜索、显示快捷键、记录最近命令的命令面板 Feature，并给出可编译的 User/Automation/All 三态命令模板。三者共享命令注册表、本地化、键表容器与命令显示回退，不另建第二套命令解析。

范围：T02b-T 工具栏命令适配、About/Plugins 工具栏迁移；T02b-P 命令面板 Feature 与 Ctrl+K/Ctrl+9 命令；T02b-S 模板指南与编译级三态示例。

不包含：Agent 功能与 Agent 分区、命令面板的壳内 overlay 改造、编辑器、ImageJ 映射（T03b）、P2–P6；命令面板窗口的视觉样式提升属于后续 UI 迭代。

## 2 决策摘要

| 编号 | 决策 |
| :--- | :--- |
| D1 | 在 `ImageLyre.Shell.Attachments` 新增共享 `CommandRegistryICommand : System.Windows.Input.ICommand, IDisposable`，以 `CommandId` 查询 `ICommandRegistry.CanExecute` 并异步执行 `ExecuteAsync`；不在各 Feature 重复包装 |
| D2 | 工具栏适配器不直接调用 Feature；CanExecute 不可用时按钮禁用；构造必须在 UI 线程或显式注入 `SynchronizationContext`，无法取得 UI 上下文时构造抛出 `InvalidOperationException`；只对自身 `CommandId` 的单条事件与批量 `AvailabilityChanged` 触发 `CanExecuteChanged`；Dispose 后 `CanExecute=false`、`Execute` 无操作、丢弃排队通知，Feature 负责构造/释放 |
| D3 | About 工具栏改用共享适配器；Plugins 工具栏随 `PLAN-0014` 的旧插件面板退役；Preference 无工具栏不受影响；工具栏标题与图标不改 |
| D4 | 新增 `ImageLyre.Feature.CommandPalette`（插件 Id `lyre.feature.commandpalette`）：`Require<ICommandRegistry>`，`Optional<IKeybindingService>`、`Optional<IHabitService>`；由 `ISupportUsingIoC` 取本地化服务，不依赖菜单注册表 |
| D5 | 注册 `lyre.commands.palette`（Ctrl+K）与 `lyre.commands.recent`（Ctrl+9）两个 User 命令；Shell 的 View 菜单同时承载 `lyre.commands.palette` 命令项作为不依赖快捷键/键表的入口（命令属于命令面板 Feature，菜单项属于 Shell）；`palette` 打开普通模式，`recent` 打开最近模式 |
| D6 | 命令面板使用无边框、无模态的 AtomUI `Window` 作为浮动层，宽 560、最大高 480，居中拥有者；窗口失活/放弃激活时自动关闭，避免主窗口在面板仍可见时接收全局快捷键；当前没有壳内 overlay 槽位，不修改 `ShellSlots`；窗口式实现与后续壳内 overlay 的差异登记为已知限制 |
| D7 | 面板列出全部 `Surfaces` 含 User 的命令（含当前不可用命令）；不可用命令可搜索但置灰且不可执行；搜索覆盖当前语言标题、DisplayName、Keywords、分类、描述与 CommandId；现有命令补充中英文旧名/别名 Keywords；不声称全量跨语言标题或菜单路径搜索，并在计划/README 登记该外观稿缺口 |
| D8 | 手势只从可选 `IKeybindingService.FindByCommand` 的 Effective 条目取，按现有 `KeyCombination.ToString` 文本显示；键表缺席不显示手势；不硬编码 F1/Ctrl+,/Ctrl+K |
| D9 | 最近命令按命令 Id 去重，最多 10 条；可选 `IHabitService` 以 `HabitKey("recent", "commandpalette")` 的 `string[]` 持久化，服务缺席时仅内存；成功执行后写入并在关闭/停止时 Flush；不把最近记录写成首选项 |
| D10 | 面板用 `TextBox` 搜索框与可选择列表；通过文本输入法客户端跟踪组合态：未组合时搜索框聚焦的 Esc/Enter/上下键由窗口处理，组合期间全部留给文本控件；跟踪不可用时退化为 Tab 到结果列表后处理，不误执行；Ctrl+K/Ctrl+9 在窗口内切换普通/最近模式；执行前关闭面板，命令失败只记录日志/结果；窗口失活即关闭并归还先前焦点；命令面板打开时不触发 Shell 全局快捷键 |
| D11 | 普通模式：空查询显示“最近”（非空时）与“命令”，非空查询同时过滤两区并隐藏空区；最近模式：只显示“最近”分区，查询只匹配最近项，无最近时显示本地化空态；初始焦点在搜索框；Ctrl+K/Ctrl+9 可在两模式间切换并清空查询；当前没有 Agent 服务，不伪造 Agent 分区；视图类命令在命令列表中；外观稿的完整四分区/Tab 切区作为后续 UI 迭代并登记未交付 |
| D12 | 新增 `docs/guide/01-插件命令三态模板.md` 作为模板载体，包含可复制的命令/Feature 最小骨架与 README 链接；在 `UnitTest.ImageLyre.Module.Commands` 加入编译级 User/Automation/All 三态示例测试；不新建生产插件工程；PLAN-0008 的 T02b-S 产出同步改为“指南+编译夹具” |
| D13 | T02b-T/T02b-P/T02b-S 的完成只覆盖工具栏、命令面板与三态模板；T03b ImageJ 映射、P2–P6、G-QUIESCE 与既有输入平台限制不因本设计关闭 |

## 3 T02b-T 工具栏命令化

### 3.1 共享适配器

```csharp
public sealed class CommandRegistryICommand : System.Windows.Input.ICommand, IDisposable
{
    public CommandRegistryICommand(
        ICommandRegistry commands,
        string commandId,
        Action<Exception>? onError = null,
        Action<CommandResult>? onCompleted = null,
        SynchronizationContext? synchronizationContext = null);

    public event EventHandler? CanExecuteChanged;
    public bool CanExecute(object? parameter);
    public void Execute(object? parameter);
    public void Dispose();
}
```

- 构造校验命令注册表与 CommandId；`CanExecute` 实时调用 `ICommandRegistry.CanExecute(commandId, null)` 并捕获异常返回 false；`Execute` 不阻塞 UI，捕获异常交给 `onError`，命令结果交给 `onCompleted`（无回调时丢弃结果，不弹窗）。
- 构造时必须提供 UI `SynchronizationContext`（构造时捕获或显式传入）；没有上下文直接抛 `InvalidOperationException`，不悄悄在后台线程触发事件；Feature 在 UI 线程的 `RegisterAttachments` 创建适配器。订阅命令变更时只对与自身 CommandId 匹配的 Registered/Unregistered 与批量 AvailabilityChanged 作出反应；`CanExecuteChanged` 在 UI 上下文投递。
- Dispose 后适配器停止订阅、丢弃已排队通知，`CanExecute` 返回 false，`Execute` 无操作，不再触发事件；Feature 停止/释放时释放适配器，工具栏若仍持有其引用也只能禁用或空操作。
- 适配器只作为工具栏的 `ICommand` 桥，不注册命令、不保存菜单、不改命令注册表；它不引用 Feature，不懂业务动作。
- 放在 `ImageLyre.Shell.Attachments` 是因为工具栏附着物和 `ICommand` 桥属于壳的应用词汇；不进入 `ImageLyre.Contracts` 或 `ImageLyre.Shell.Contracts`，也不引用任何插件工程。README 需更新本工程职责与测试接缝。

### 3.2 工具栏迁移

- About：删除 `Internal/ShowAboutCommand.cs`；`RegisterAttachments` 用 `CommandRegistryICommand(commands, "lyre.help.about", ...)` 构造 `ToolbarButtonAttachment`；Feature 持有适配器，在 OnStart 之后创建，在 OnStop/OnDispose 释放。现有关闭关于窗口、命令注册与单实例逻辑不改。
- Plugins：本设计原将 `Internal/RefreshCommand.cs` 替换为 `lyre.plugins.refresh` 的共享适配器；`PLAN-0014`/`DESIGN-0010` 已将旧插件面板、工具栏刷新按钮与 `lyre.plugins.refresh` 一起退役，当前不再存在 Plugins 工具栏命令，Feature 只保留插件中心内容提供者职责。
- About/Plugins 的工具栏 `Title` 继续由 Feature 用本地化服务取文本；T02b-T 不改工具栏渲染器，不对 `ToolbarButtonAttachment` 契约做破坏性修改。
- 测试：共享适配器的 CanExecute/执行/异常/结果/事件/Dispose/同步上下文；About 工具栏在命令不可用时禁用、可用时点击执行同一 CommandId；Feature 停止后释放适配器；无直接 Feature 回调路径；Plugins 工具栏退役后的旧断言不得作为回归保留。

> 2026-12-17 后续变化：Plugins 工具栏不再是现行交付物；相关旧工具栏命令与测试随 `PLAN-0014` 退役。About 工具栏仍使用 `lyre.help.about` 与共享适配器；插件中心入口由 Shell 的「扩展→插件…」和宿主级 `lyre.plugins.center` 提供，详见 `DESIGN-0010` 与 `PLAN-0014`。

## 4 T02b-P 命令面板

### 4.1 Feature 与命令

- 新 Feature `ImageLyre.Feature.CommandPalette`，插件 Id `lyre.feature.commandpalette`；`Require<ICommandRegistry>()` + `After`，`Optional<IKeybindingService>()`、`Optional<IHabitService>()` 及各自 `After`；`ILocalizationService` 走宿主 IoC。
- 命令：
  - `lyre.commands.palette`：`Surfaces=User`、标题/描述键、默认 `Ctrl+K`（`KeyCombination(KeyCode.K, ModifierKeys.Control)`）；
  - `lyre.commands.recent`：`Surfaces=User`、标题/描述键、默认 `Ctrl+9`（`KeyCombination(KeyCode.D9, ModifierKeys.Control)`）；
  - 两个命令都以 `ExecuteAsync` 打开同一面板窗口，后者以最近模式进入；执行体只处理窗口显示，不绕命令注册表。
- 命令注册顺序：本地化源 → 命令；Shell 在 View 菜单注册 `lyre.commands.palette` 命令项（命令属于命令面板 Feature，菜单项属于 Shell），因此即使 Ctrl+K 冲突或键表服务缺席，菜单项仍提供入口；命令未注册时 Shell 隐藏该项。命令面板 Feature 不依赖 `IMenuRegistry`。Feature 停止关闭窗口、释放命令句柄；本地化源无 RemoveSource 的残留按既有缺口。
- 为使旧菜单名可搜，给 About/Preference/Plugins/Theme 的 `CommandDescriptor.Keywords` 补充中英文旧名/词条（只增加数据，不改变标题、命令 Id、执行或可用性）；命令面板自身也提供关键词。`Keywords` 只用于搜索，不作为本地化文案展示。

### 4.2 窗口与交互

```mermaid
flowchart TD
    K[Ctrl+K / Ctrl+9] --> R[IKeyboardShortcutDispatcher]
    R --> C[lyre.commands.palette / recent]
    C --> W[CommandPaletteWindow]
    W --> Q[搜索词]
    Q --> F[命令目录快照 + Keywords + 可用性]
    F --> L[最近 / 命令列表]
    L -->|Enter| E[ICommandRegistry.ExecuteAsync]
    E --> H[成功命令记入最近并关闭]
```

- 窗口：AtomUI `Window`，无系统装饰、无任务栏、不可调整，宽 560、最大高 480，按拥有者居中；无模态浮动窗口（`Show(owner)`），不阻塞主窗口；窗口失活（例如用户点击主窗）即关闭，避免主窗在面板仍可见时触发全局快捷键。再次打开复用/激活单实例；关闭释放窗口并退订事件。无壳内 overlay 是已知限制。
- 搜索框：`TextBox` 监听查询，自动聚焦；面板包装搜索框的 `TextInputMethodClient` 以跟踪 preedit 组合态：非组合态时搜索框的 Esc/Enter/上下键交给面板处理（Esc 关闭、Enter 执行、上下移动），组合态时这些键全部留给输入法；无法取得客户端或组合状态时退化到 Tab 将焦点移到结果列表后再处理，宁可不处理组合键也不误执行。鼠标可把焦点移到结果列表；结果列表处理上下键/Enter/Esc。窗口内 Ctrl+K/Ctrl+9 可切换普通/最近模式并清空查询；关闭按钮/失焦/执行成功均关闭窗口，关闭后把焦点归还打开前的控件（执行命令打开自有窗口时由命令窗口接管焦点）。真实中文 IME 组合确认纳入人工冒烟。
- 列表：单一可选择行列表 + 分区标题；每行显示本地化标题、可选分类/描述摘要与右侧手势。不可用命令仍可见但置灰，列表聚焦时 Enter 不执行；手称为空时不显示手势。
- 检索：`CommandPaletteSearch` 内部纯逻辑，使用当前语言 `CommandDisplayText` 解析标题/分类/描述，字段包括当前语言标题、DisplayName、Keywords、分类、描述、CommandId；查询按不区分大小写的分词/子串匹配（全部词命中），空词匹配全部。结果顺序固定为：最近分区按最近使用倒序，命令分区按标题/CommandId 稳定排序；不引入第三方模糊库。现有命令的 Keywords 同时提供中英文旧菜单名/别名，但搜索不保证跨语言解析未写入 Keywords 的标题，也不做菜单路径索引；该外观稿缺口在计划/README 登记。测试需覆盖中英文、旧菜单名关键词、不可用命令、无裸键与空结果。
- 最近：按命令 Id 去重，最多 10 条；选择后若命令执行返回 `IsSuccess` 则写入最近并 Flush；可选 `IHabitService` 缺席时保留内存列表；最近项引用的命令已注销时只过滤显示、不删除历史记录，重新注册后可再次出现。最近模式的空态与普通/最近模式的过滤规则按 D11 固定；窗口打开时读取习惯值；读取失败不阻塞面板。
- 执行：面板在 Enter/双击选中时先关闭窗口，再调用 `ICommandRegistry.ExecuteAsync`；结果由 Feature 记录日志（不新增通知 UI）；命令不可用/已注销时置灰且不调用；执行异常捕获记录，不向 UI 线程抛出。
- 刷新：窗口订阅命令注册表、可选键表服务与本地化变化；后台流回调经 UI 线程重查快照并重绘列表；语言切换更新所有展示文案；窗口 Dispose 退订。命令面板打开期间其窗口关闭主窗失活，Shell 的 `WindowActive=false` 输入门抑制全局快捷键；面板自身处理 Tab/列表键/Ctrl+K/Ctrl+9/Esc，不让 Shell 二次分发。
- 关闭/停止：失活、Esc（列表聚焦时）、执行前、Feature 停止或窗口释放关闭窗口；窗口不阻止主窗口关闭；Feature OnStop 的 UI 清理按 DESIGN-0005 的 UI 线程规则执行。命令执行体必须通过 UI 调度打开/关闭窗口；Feature 用 `_disposed` 与在途执行令牌阻止停止后的窗口/习惯服务续体访问，最近记录读写与 Flush 只发生在 UI 线程。

### 4.3 命令面板边界

- 不实现 Agent 分区（没有 Agent 服务）、不实现壳内 overlay 槽位、不实现视图/Agent 完整四分区，也不实现菜单路径与全量跨语言标题搜索；这些在外观稿中属于更大的命令面板设计，本设计只完成可打开、可搜索（当前语言+Keywords）、可显示快捷键、可最近、可用性可判定的命令面板 Feature，并把这些缺口同步到计划/README 与外观验收说明。
- 不把命令面板打开键硬编码进 Shell；Ctrl+K/Ctrl+9 来自命令 `DefaultShortcut`，由键表分发。Shell 的 View 菜单提供 `lyre.commands.palette` 菜单项作为不依赖快捷键/键表的入口；命令面板 Feature 不拥有该菜单项。
- 与菜单共享命令身份、命令可用性、键表手势和本地化回退；命令面板不是第二个命令注册表。
- 工具栏不新增命令面板按钮（T02b-T 只迁移已有 About/Plugins 工具栏）；命令面板入口为 Ctrl+K/Ctrl+9、命令目录与 Shell View 菜单项。

## 5 T02b-S 三态模板

- 新增 `docs/guide/01-插件命令三态模板.md`：适用对象、前置条件、步骤、常见问题；给出 User、Automation、All 三个 `CommandDescriptor` 示例、可复制的 Feature/Module 最小骨架（依赖声明、注册顺序、失败回滚）、`Keywords`/TitleKey/DisplayName/Category/Description 规则、菜单 `CommandId` 注册顺序、可用性与 Surface 过滤说明；指向 `DESIGN-0006`/`DESIGN-0008` 作为行为权威。
- 新增 `tests/UnitTest.ImageLyre.Module.Commands/CommandSurfaceTemplateTests.cs` 编译级示例：构造三条 User/Automation/All 命令并断言 `GetAllCommands(User)`、`GetAllCommands(Automation)`、`GetAllCommands(All)` 投影；不新增生产插件工程，不改变命令实现。
- 模板演示 `Surfaces=User` 仅 UI、`Surfaces=Automation` 仅 CLI/Agent、`Surfaces=User|Automation` 三面可见；Automation 命令不进入菜单/键表默认来源；User 命令必须有标题键，缺键不展示裸键。
- 指南使用 `docs/guide` 的统一命名；README 变更只需链接该指南，不复制整篇规范。

## 6 测试与验收

- **工具栏**：适配器查询/执行/结果/异常/事件/Dispose/同步上下文；About/Plugins 工具栏命令不可用置灰、可用执行同一命令；Feature 停止后无订阅/无回调；旧手写包装删除后现有工具栏行为不回归。
- **命令面板**：Feature 依赖声明与命令注册（ID、默认键、Surfaces、TitleKey/DisplayName/Keywords）；Ctrl+K/Ctrl+9 真实/集成键表分发；窗口打开/单实例/关闭/焦点；搜索中英文/旧菜单名/不可用/无结果；最近去重/上限/持久化/服务缺席/命令注销；手势 Effective/无键表；命令执行成功/失败/注销竞态；命令/键表/语言变化刷新；Stop/Dispose 清理；窗口式浮层和缺失 Agent/overlay 的限制登记。
- **三态模板**：指南可读、示例代码与测试夹具对应；User/Automation/All 过滤断言；Menu/键表默认只取 User；不把 Automation-only 默认键暴露为 UI 手势。
- **集成**：真实 F1/Ctrl+K 打开命令面板、搜索旧菜单名、Enter 执行命令、Esc 关闭；工具栏按钮可用性与点击；全量构建/测试/QA/smoke 与插件计数同步；新 Feature 插件 Id 与 README 合规。
- **范围**：T03b ImageJ 映射、P2–P6、G-QUIESCE、IME/AltGr/非 QWERTY/NumPadEnter 平台限制仍为登记缺口，不在本设计验收内。

## 7 待评审问题

1. 命令面板使用无模态无边框浮动窗口（不新增壳内 overlay 槽位）是否接受；如要求壳内居中浮层与四分区，需要另设计 Shell overlay 与 Agent/View 数据来源。
2. 命令面板显示不可用命令为置灰可搜索项，是否接受；是否要求只显示可用命令。
3. 最近命令用 `IHabitService` 持久化、成功后记录、最多 10 条，是否接受；是否要求跨会话/首选项或按使用次数排序。
4. `lyre.commands.palette`/`lyre.commands.recent` 命令 ID、Ctrl+K/Ctrl+9 默认键与两个独立命令是否接受。
5. 旧菜单名仅通过命令 `Keywords` 提供，是否需要命令面板额外读取菜单路径或旧菜单映射表。
6. 关于/Plugins 工具栏改共享适配器后，是否接受适配器放在 `ImageLyre.Shell.Attachments`；是否要求新增独立基础设施工程。
7. T02b-S 只提供指南与编译级测试夹具，不新建可直接复制的插件模板工程；是否需要真实模板工程。
