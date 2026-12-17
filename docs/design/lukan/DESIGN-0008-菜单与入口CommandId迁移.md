# DESIGN-0008：菜单与入口 CommandId 迁移

| 版本 | 日期 | 状态 | 作者 | 说明 |
| :--- | :--- | :--- | :--- | :--- |
| 0.1 | 2026-12-16 | 待评审 | lukan | 承接 [菜单入口 CommandId 迁移分析](../analyses/lukan/2026-12-16-菜单入口CommandId迁移分析.md) 与 `PLAN-0008` 0.22 T02b：菜单项只保留 CommandId 动作身份，命令补齐注册，Shell 经命令注册表执行并显示 `CanExecute` 与键表手势，补本地化 TryGet/helper，修正 `IMenuRegistry` 唯一性；工具栏与命令面板另列 |
| 0.2 | 2026-12-16 | 待复审 | lukan | 两视角评审处置：明确 T02b 计划拆分与三态模板归属；固定 Feature 本地化源/命令/菜单注册与回滚顺序；补菜单刷新合并/打开时延后重建、空顶层菜单隐藏；取消对命令/键表先停的未保证依赖；明确缺翻译中文兜底与局部混用是 IX-11 已知行为 |
| 0.3 | 2026-12-16 | 待复审 | lukan | 复审处置：当前语言缺键而中文回退命中时 `TryGet`/`Get` 的返回与诊断语义固定；PLAN-0008 T02b 引用更新为 0.23 菜单主链；同步 T02b 完成判据的语言兜底口径 |
| 1.0 | 2026-12-16 | 已评审定稿 | lukan | 0.3 经平台架构与交互两视角复核接受；菜单主链范围、命令身份、本地化 TryGet/回退诊断、IMenuRegistry 规则与后续任务拆分定稿 |
| 1.1 | 2026-12-17 | 已评审 | lukan | 同步 `PLAN-0014`/`DESIGN-0010` 的入口变化：旧顶部「插件」菜单与刷新项退役，Shell 注册「扩展」顶层菜单与「插件…」叶子；空菜单兜底继续按 D17 执行，内容提供者失败由宿主在同一入口兜底 |

## 1 目标与范围

本设计把 Feature/壳贡献的菜单迁移到“命令是唯一动作身份”的模型：可执行菜单项只声明 `CommandId`，壳不再保存或调用 Feature 回调；菜单点击、可用性与快捷键提示分别来自 `ICommandRegistry` 与 `IKeybindingService`；补 `ILocalizationService.TryGet` 与命令展示回退，避免缺键裸展示；`IMenuRegistry` 改为同菜单 `CommandId` 唯一、跨菜单允许。范围与 `PLAN-0008` 0.23 的 **T02b 菜单主链**一致；工具栏命令化、命令面板与三态模板分别由 T02b-T、T02b-P、T02b-S 承担。

本设计**不包含**：

- 工具栏命令化：cangming `ToolbarButtonAttachment` 仍是 `System.Windows.Input.ICommand`，About/Plugins 工具栏仍经 Feature 内部包装；共享命令适配层与可用的 `CanExecuteChanged` 策略另立任务；
- 命令面板 UI、最近命令、命令搜索与命令面板快捷键：当前仓库没有该 Feature，属于新功能，不能以 T02b 菜单迁移冒充；
- 壳自有「文件」菜单的语言切换/占位项命令化；它们不是插件菜单贡献，本设计只记录边界；
- 多段快捷键、编辑器、用户集合等键表后续任务。

若作者要求 T02b 同时交付工具栏/命令面板，需要在 PLAN-0008 与设计上另行扩展；本设计不默认为其背书。

## 2 决策摘要

| 编号 | 决策 |
| :--- | :--- |
| D1 | 可执行菜单项以 `CommandId` 为唯一动作身份；`MenuItemDefinition` 去掉 `Invoke` 与 `Gesture`，`CommandId` 必填；壳不再直接调用 Feature 回调 |
| D2 | `MenuDefinition` 只保留菜单身份、标题键、排序与启用状态，去掉当前未消费的 `CommandId`/`Gesture`；顶层菜单不承担动作身份 |
| D3 | 保留 `MenuItemDefinition.TitleKey` 作为菜单位置的显示标签；缺键时回退命令标题，仍无可展示文本则隐藏该项并记诊断；命令标题/分类/描述由 `CommandDisplayText` 统一回退 |
| D4 | `IMenuRegistry` 规则：顶层菜单 Id 全局唯一；同菜单内菜单项 Id 唯一；同菜单内 `CommandId` 唯一；不同菜单允许同一 `CommandId`；注册表不依赖命令注册表，不校验命令存在 |
| D5 | Shell 对 `ICommandRegistry` 采用必需依赖（`Require` + `After`）；`IKeybindingService` 保持可选（仅影响手势显示）；`IKeyboardShortcutDispatcher` 继续独立可选；`IMenuRegistry` 仍是宿主 IoC 例外 |
| D6 | 菜单项命令不存在或不含 `User` 消费面时隐藏并记 `LYRE-MENU-001`/`002`；命令存在但 `CanExecute=false` 或菜单项 `IsEnabled=false` 时置灰；命令执行失败/取消不为菜单抛出异常 |
| D7 | 菜单手势只取 `IKeybindingService.FindByCommand(commandId)` 的 `Effective` 条目；`Unbound`/`Shadowed`/`Conflict` 不显示可执行手势；键表缺席时不显示手势，不硬编码 |
| D8 | Shell 订阅 `ICommandRegistry.AvailableCommandsChanged`、`IKeybindingService.KeybindingsChanged`、`IMenuRegistry.Changed` 与语言变化，经 UI 线程刷新菜单；窗口 Dispose 时退订，不再访问已释放控件 |
| D9 | About 的命令继续存在并去掉菜单过渡回调；Preference、Plugins 刷新与 Theme light/dark/system 必须注册真实命令并改为菜单 CommandId；Preference 的 `Ctrl+,` 从原菜单 Gesture 迁到命令 `DefaultShortcut` |
| D10 | 新增 `ILocalizationService.TryGet(string key, out string value)`；`Get` 的返回行为不变，但诊断口径与 IX-11 对齐：当前语言缺键而 `zh-CN` 回退命中时也记录缺翻译诊断；`TryGet` 不返回裸键；命令显示回退集中在 `CommandDisplayText` |
| D11 | 新增 `LYRE-MENU-001`（命令未注册）、`LYRE-MENU-002`（命令不含 User 面）、`LYRE-MENU-003`（菜单/项无可用标题）、`LYRE-MENU-004`（菜单执行命令失败）诊断码；命令失败反馈仍由后续反馈能力承接 |
| D12 | 工具栏命令化、命令面板 Feature 与命令面板快捷键另立任务；本设计只保证菜单主链与命令目录为后续入口提供同一命令身份 |
| D13 | Feature 注册顺序固定为“本地化源 → 命令 → 菜单”，失败时逆序释放命令与菜单句柄；本地化源仍受 `ILocalizationService` 无 `RemoveSource` 的既有缺口约束，残留源不冒充已回滚 |
| D14 | Shell 的事件刷新采用单待处理标志 + 单次 UI 线程投递合并；连续命令/键表事件不逐个重建菜单；若顶层菜单当前打开，结构重建延后到关闭，不在打开期间清空菜单或丢焦点 |
| D15 | Shell 不假设命令注册表或键表会晚于自己停止；供应商先停时查询按最后快照、菜单点击捕获停止异常并记诊断、订阅仍可独立退订；反向停序纳入测试 |
| D16 | 缺翻译按 IX-11 优先回退 `zh-CN`；菜单项本地化键缺当前语言但存在中文时允许显示中文并记录缺翻译诊断，不把该局部混用隐藏为无问题；当前语言命令标题只作为菜单键完全缺失时的回退 |
| D17 | 顶层菜单过滤后若没有任何可见菜单项则隐藏该顶层菜单并记诊断；壳自有「文件」菜单不受影响；空菜单不出现在菜单栏 |
| D18 | `PLAN-0008` 必须同步拆分：T02b 为菜单主链；工具栏命令化、命令面板 Feature（含搜索/最近命令/`Ctrl+K`）与 User/Automation/All 三态模板示例分别列为后续任务；不把未实现的三项计入 T02b 完成判据 |

## 3 契约与归属

### 3.1 菜单契约

```csharp
public sealed record MenuDefinition(
    string Id,
    string TitleKey,
    int Order = 0,
    bool IsEnabled = true);

public sealed record MenuItemDefinition(
    string MenuId,
    string Id,
    string TitleKey,
    string CommandId,
    int Order = 0,
    bool IsEnabled = true);
```

- `MenuDefinition.CommandId/Gesture` 当前没有被壳消费，保留会让读者误以为顶层菜单可执行命令；本设计删除它们。
- `MenuItemDefinition` 保留 `MenuId`/`Id`/`TitleKey`/`Order`/`IsEnabled`；`CommandId` 从可选外挂变为必填动作身份；`Invoke` 与 `Gesture` 删除。菜单项标题仍可展示菜单专用标签，例如“刷新治理面板”；标题键缺失时按 D3 回退到命令标题。
- `MenuRegistry` 不再做全局 `CommandIdExists` 扫描；`RegisterItem` 在同菜单内检查 `Id` 与 `CommandId` 重复，跨菜单重复允许。`RegisterMenu` 只检查菜单 Id、TitleKey 等字段。
- `IMenuRegistry` 仍不引用 `ICommandRegistry`；它只管理菜单结构，命令存在性由 Shell 在渲染/执行时判定。这样菜单可在命令注册前后任意顺序登记，也不把菜单注册表升级为命令验证器。

### 3.2 命令与命令注册补齐

| Feature/模块 | 要注册的命令 | 菜单动作 | 默认快捷键/备注 |
| :--- | :--- | :--- | :--- |
| `ImageLyre.Feature.About` | `lyre.help.about` | 已有命令；菜单去掉 `Invoke` 与硬编码 `Gesture` | `DefaultShortcut = F1` 已存在 |
| `ImageLyre.Feature.Preference` | `lyre.tools.preferences` | 执行打开首选项窗口的命令 | 原来菜单硬编码 `Ctrl+,`，迁移到命令 `DefaultShortcut` |
| `ImageLyre.Feature.Plugins` | 旧 `lyre.plugins.refresh` 已退役（`PLAN-0014`） | 不再注册旧面板/刷新菜单；本 Feature 改为插件中心内容提供者 | 旧顶层「插件」菜单、工具栏刷新按钮与旧面板随 `DESIGN-0010` 退役 |
| `ImageLyre.Module.Shell` | `lyre.theme.light`/`dark`/`system`、`lyre.plugins.center` | 执行切换主题、打开插件中心；`lyre.plugins.center` 对应「扩展→插件…」 | 无默认快捷键；ShellModule 需要命令注册表访问 |

- Preference、Plugins Feature 的依赖声明增加 `Require<ICommandRegistry>()` + `After<ICommandRegistry>()`；Shell 模块同样增加命令注册表依赖。命令句柄与现有菜单句柄一起参与启动失败回滚与 `OnStopAsync`/`OnDispose` 释放。
- About 的 `ExecuteAboutCommandAsync` 仍在 Feature 内部存在，作为命令执行体与后续工具栏适配的共享实现；菜单不再通过 `Invoke` 调用它。菜单命令通过 `ICommandRegistry.ExecuteAsync` 进入同一执行体。
- 主题命令的 `TitleKey` 使用现有 `ShellStringKeys.MenuTheme*`；Preference、Plugins 使用现有菜单/标题键或新增的命令描述键，新增键必须在语言源中补中英文；`DisplayName` 作为非本地化回退。命令 `Surfaces` 固定 `User`；分类/描述若填写则遵守命令注册表的键配套校验。
- 命令描述符的 `DefaultShortcut` 是唯一默认键来源；菜单项不再保存 `Gesture`。Preference 原菜单字符串 `"Ctrl+,"` 迁移为 `new KeyCombination(KeyCode.Comma, ModifierKeys.Control)`（按设计用结构化键，不用字符串）。
- 每个 Feature 的启动顺序固定为：先注册自己的本地化源（使标题与描述键立即可解析），再注册命令，最后注册菜单与菜单项；菜单注册事件是触发 Shell 刷新的最终步骤。启动失败按“菜单句柄 → 命令句柄 → 本地化源”逆序清理；由于 `ILocalizationService` 没有移除源接口，源残留按既有契约缺口登记，不能把回滚写成全部完成。
- 已有 Shell 窗口存在时，后启动的 Feature 也走同一顺序：本地化源就绪后命令注册事件先到（菜单尚未出现），菜单注册事件最后到并触发刷新；不依赖 `ILocalizationService.AddSource` 触发事件。若后续需要运行期卸载/重装，源与订阅的移除仍是独立缺口。

> 2026-12-17 后续变化：`PLAN-0014` 按 `DESIGN-0010` 落地插件中心入口。Shell 注册「扩展」顶层菜单与「插件…」叶子，叶子绑定宿主级 `lyre.plugins.center`、无默认快捷键；旧顶部「插件」菜单、旧菜单刷新项、工具栏刷新按钮与 `lyre.plugins.refresh` 显式退役。空顶层菜单仍按 D17 隐藏并记录诊断，Shell 对命令缺失/非 User 面隐藏该项的规则不变；内容提供者缺失或显示前异常由宿主在同一「扩展→插件…」入口打开兜底诊断内容，不增加第二个用户菜单功能。

### 3.3 本地化与命令展示

```csharp
public interface ILocalizationService
{
    // 现有成员保持不变
    bool TryGet(string key, out string value);
}
```

- `TryGet` 使用与 `Get` 相同的当前语言 → `zh-CN` 回退顺序；当前语言命中时返回 true 且不记诊断；当前语言缺失但 `zh-CN` 回退命中时返回 true 并记录一次缺翻译诊断（请求键与当前语言）；两者都不命中时返回 false 并记录一次诊断，绝不把资源键当作值返回。`Get` 委托同一解析路径，失败时仍返回键名；返回值行为不变，但诊断从“两轮都缺失才记”扩展为“当前语言缺失即记，回退命中仍记录”。接口注释与现有测试须同步这一 IX-11 口径。
- `CommandDisplayText` 放在基础 `ImageLyre.Contracts/Commands/`，无 UI 依赖：
  - `TryResolveTitle(ILocalizationService, CommandDescriptor, out string)`：`TitleKey` 命中优先，否则 `DisplayName`；都不可用返回 false；
  - `TryResolveCategory`：`CategoryKey` 命中，否则 `Category`，省略时返回 false；
  - `TryResolveDescription`：`DescriptionKey` 命中，否则 `Description`，省略时返回 false。
- 菜单顶层标题只用 `MenuDefinition.TitleKey`；无法本地化时隐藏菜单并记 `LYRE-MENU-003`。菜单项标题先尝试自身 `TitleKey`，失败再尝试命令标题回退，仍失败则隐藏该菜单项并记 `LYRE-MENU-003`；任何路径都不展示裸资源键。
- 缺翻译按 IX-11 先回退 `zh-CN`，因此菜单项当前语言缺键但存在中文时会显示中文而不是跳到命令标题的当前语言；这是需求明确的中文兜底行为的已知副作用，验收需覆盖并记录，不写成“永不混用”。如果作者要求局部不混用，需改为当前语言优先的命令标题回退，并明确对 IX-11 的修订。
- 语言切换后 Shell 重建菜单，命令描述符、菜单标题与快捷键显示按新语言/平台重新解析；命令描述符本身不因语言切换改写。

### 3.4 键表手势展示

- Shell 在渲染菜单项时调用 `IKeybindingService.FindByCommand(commandId)`；只对 `Status == Effective` 且 `Shortcut` 非空的条目显示手势。`Unbound`、`Shadowed`、`Conflict` 不显示可执行手势；`Conflict` 可留给后续反馈/编辑界面标记。
- 手势文本用 Shell 内部格式化器把 `KeyCombination` 转成平台显示文本（至少保证 F1、Ctrl+逗号、方向键等与现有菜单手势一致）；格式化器不持久化、不修改键表、不进入基础契约。后续命令面板可复用同一实现或另立契约。
- `IKeybindingService` 在 Shell 中为可选依赖；提供者缺席时菜单照常渲染但不显示手势。键表变化事件从后台线程到来时由 Shell 调度到 UI 线程刷新，不能直接触碰控件。

## 4 Shell 菜单渲染与生命周期

### 4.1 渲染规则

1. 读取 `IMenuRegistry.Menus`，按排序渲染顶层菜单；顶层菜单 `IsEnabled=false` 时仍显示但置灰（保持现有 Level 语义）。
2. 对每项读取 `ICommandRegistry.GetCommand(CommandId)`：
   - 未注册 → 隐藏该项并记 `LYRE-MENU-001`；
   - 描述符 `Surfaces` 不含 `User` → 隐藏并记 `LYRE-MENU-002`；
   - `IsEnabled=false` 或 `CanExecute(CommandId, null)` 为 false → 显示为禁用项；
   - 可执行 → 挂接受控点击执行。
3. 点击只调用 `ICommandRegistry.ExecuteAsync(CommandId, null, CancellationToken.None)`，捕获异常并按 `LYRE-MENU-004` 记录；不直接调用 Feature。命令返回失败/取消/超时由 `CommandResult` 承载，本任务只记录，不新增通知 UI。
4. 菜单项标题按 D3 解析；命令手势按 D7 解析。菜单项若不可见，不因菜单 Id 被移除而从注册表删除其注册。
5. Shell 自有的语言/占位菜单保持现状；它们不属于 Feature 菜单迁移范围，不在本设计中改成命令。
6. 一个贡献顶层菜单在过滤后没有任何可见项时，不加入菜单栏并记诊断；壳自有「文件」菜单不受影响。若 Feature 启动中菜单先于命令到达，Shell 只按其快照呈现可用项，后续命令事件/合并刷新会更新，不保留空顶层菜单。

```mermaid
sequenceDiagram
    participant Reg as ICommandRegistry
    participant Key as IKeybindingService
    participant Shell as ShellWindow
    participant Menu as IMenuRegistry
    Menu-->>Shell: Changed / 快照
    Reg-->>Shell: AvailableCommandsChanged
    Key-->>Shell: KeybindingsChanged
    Shell->>Reg: GetCommand / CanExecute
    Shell->>Key: FindByCommand
    Shell->>Shell: UI 线程重建菜单
    Shell->>Reg: 点击后 ExecuteAsync(CommandId)
```

### 4.2 依赖与事件

- `ShellModule` 声明 `Require<ICommandRegistry>()` + `After<ICommandRegistry>()`；`IKeyboardShortcutDispatcher` 与 `IKeybindingService` 继续 `Optional`，分别服务键盘输入适配与菜单手势显示；`IHabitService` 保持 Optional。`IMenuRegistry` 与 `ILocalizationService` 保持宿主 IoC 例外（ADR-0010），不改为模块依赖。
- `ShellWindow` 构造时订阅菜单注册表、命令注册表、键表服务与语言变化；命令/键表流使用自定义 Observer，回调只标记“待刷新”并在没有待处理投递时做一次 `Dispatcher.UIThread.Post`，不在后台线程读取控件或访问已释放窗口。
- 刷新合并：多个事件到达只保留一个待重建标志和一次 UI 投递；若任一贡献顶层菜单当前处于打开状态，结构重建延后到菜单关闭后再执行；未打开时在下一 UI 调度执行。窗口 Dispose 时丢弃待处理标志；已排队委托检查 `_disposed` 后直接返回。首版不做就地单控件更新，避免菜单打开期间被清空导致焦点丢失。
- Shell 不依赖“命令/键表晚于自己停止”。供应商先停止时，菜单查询使用其最后快照、点击命中停止后的 `ExecuteAsync` 异常按 `LYRE-MENU-004` 或不可用处理，Shell 仍可独立退订；命令/键表模块停止后不再有刷新事件属于其自身契约。G-QUIESCE 的运行期停用/重建仍是既有缺口，本设计不新增运行期重建。

## 5 测试与验收

- **契约测试**：`MenuDefinition`/`MenuItemDefinition` 新形状；`IMenuRegistry` 同菜单 ItemId/CommandId 唯一、跨菜单同 CommandId 允许、顶层菜单 CommandId 不再由注册表校验；`TryGet` 的命中/缺键/回退；`CommandDisplayText` 的标题/分类/描述回退与不返回裸键。
- **Feature 测试**：About 菜单去掉 Invoke/Gesture 后仍经 `lyre.help.about` 执行；Preference、Plugins 注册真实命令，命令与菜单句柄随启动/停止/失败回滚；主题命令注册与菜单项切换到 CommandId；命令 `DefaultShortcut` 迁移（Preference `Ctrl+,`）与菜单标题来源。
- **Shell 测试**：菜单项按命令可用性置灰；命令缺失/非 User 隐藏；点击调用命令注册表而非 Feature 回调；手势从生效键表条目读取，Unbound/Conflict/Shadowed 不显示；命令/键表/菜单/语言变化触发 UI 线程重建；窗口 Dispose 后事件不访问控件；无键表服务时菜单仍显示但无手势。
- **并发/刷新测试**：连续命令可用性与键表事件风暴只产生有界次数菜单重建；菜单打开期间收到刷新事件时延后到关闭，不丢失焦点；顶层菜单全部项被过滤时消失；命令注册表或键表先停止时菜单查询/点击/退订不抛未处理异常。
- **注册顺序/本地化测试**：Feature 按本地化源→命令→菜单注册，菜单注册事件发生前标题已可解析；启动失败逆序清理菜单/命令并登记本地化源残留；缺当前语言但有中文的菜单键按 IX-11 显示中文并记录诊断；命令标题/分类/描述缺键时按回退链不显示裸键。
- **真实冒烟**：桌面壳菜单中 F1 对应的“关于”项显示与快捷键一致；点击菜单项经命令执行；切换语言后菜单标题与命令标题均为当前语言；命令不可用状态（可使用测试命令或条件）置灰。
- **范围边界**：工具栏（About/Plugins 内部 `ICommand` 包装）和命令面板未迁移；测试不得把这两个入口写成已满足；验收报告在 PLAN-0011/PLAN-0008 相关位置登记。

## 6 待评审问题

1. 是否接受 T02b 先只做菜单主链，工具栏单列、命令面板另立？若要求命令面板在本次内完成，请先明确 UI 载体、搜索/最近命令与测试验收，再扩设计。
2. 菜单项标题保留菜单专用 `TitleKey` 并在缺键时回退命令标题，还是直接改为命令标题为唯一显示来源？
3. Shell 对 `ICommandRegistry` 采用必需依赖是否接受；无命令注册表的无界面宿主是否仍需支持 Shell 菜单渲染？
4. 菜单项引用未注册/非 User 命令采用隐藏 + 诊断（本稿推荐）还是置灰显示？
5. 工具栏是否在本 T02b 内补 `CommandId` → `ICommand` 适配层；若暂不做，About/Plugins 工具栏是否接受继续运行在原包装上？
6. 命令面板是否作为下一项任务，是否需要在 T02b 先补命令标题/分类/描述 helper 与搜索数据准备；本稿已把 helper 放入基础 `CommandDisplayText`，但命令面板 UI 不在本期。
7. 是否接受 D16 的 IX-11 中文兜底优先（菜单局部可能显示中文并记录诊断），还是修订需求改为当前语言命令标题优先以避免混用？
8. 是否接受 T02b 的菜单打开期间延后结构重建、关闭后整树重建的策略；若要求打开期间实时更新标题/启用状态，需要另设计就地更新控件模型。
