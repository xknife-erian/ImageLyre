# 菜单与入口 CommandId 迁移分析

| 版本 | 日期 | 状态 | 作者 | 说明 |
| :--- | :--- | :--- | :--- | :--- |
| 0.1 | 2026-12-16 | 待评审 | lukan | 承接 `PLAN-0008` 0.22 T02b：盘点壳/Feature 菜单、工具栏、命令注册、Gesture、本地化与命令面板现状，提出迁移范围与前置决策 |

## 1 结论摘要

T02b 不是把 `MenuItemDefinition.Invoke` 改名为 `CommandId` 的机械迁移。当前菜单层仍以“菜单项自带回调 + 自带 Gesture 字符串”为主，只有 About 真正注册了命令；Preference、Plugins、Shell 主题菜单的 `CommandId` 只有名字、没有注册命令；Shell 渲染菜单时不查命令注册表、不查 `CanExecute`、不查键表；`ILocalizationService` 也没有不返回裸键的 TryGet 面。直接替换字段会让菜单失去启用/禁用判断、快捷键显示和本地化回退三条链路。

建议把本 T02b 的实现范围收窄为“**菜单入口命令化**”：

- 所有 Feature/壳贡献的可执行菜单项以 `CommandId` 为唯一动作身份，壳不再调用菜单项回调；
- 菜单项动作对应命令必须真实注册；主题、首选项、插件刷新、关于四条线均补齐 `CommandDescriptor`；
- Shell 经 `ICommandRegistry` 判断命令存在与 `CanExecute`、执行命令，经 `IKeybindingService` 取当前生效快捷键；
- 补 `ILocalizationService.TryGet` 或等价 helper，使命令标题/分类/描述和菜单标题不展示裸键；
- `IMenuRegistry` 从全局 `CommandId` 唯一改为同菜单 `(MenuId, CommandId)` 唯一、跨菜单允许。

**命令面板 UI 尚不存在**，工具栏附着仍走 cangming `ICommand` 而非 `CommandId`。这两项不能在本分析中声称完成；建议命令面板另立任务，工具栏是否纳入本次 T02b 作为单独决策。若把命令面板强制并入 T02b，就会把“菜单迁移”扩张为“新建一个命令面板功能”，破坏任务边界。

## 2 当前状态

### 2.1 菜单契约与渲染

- `MenuItemDefinition` 同时有 `Invoke`、`CommandId` 与 `Gesture` 字符串；`Gesture` 只用于标题右侧显示，`CommandId` 只作治理与诊断用途，不参与渲染（`ImageLyre.Shell.Contracts/Menus/IMenuRegistry.cs`）。
- `MenuDefinition` 也有 `CommandId`/`Gesture`，但顶层菜单当前不渲染动作或手势。
- `MenuRegistry` 校验 `CommandId` 全局唯一：`CommandIdExists` 扫描所有顶层菜单和全部菜单项（`MenuRegistry.CommandIdExists`，测试 `MenuRegistryTests.Test013` 明确守住该规则）。
- `ShellWindow.CreateMenuItem` 用 `item.IsEnabled && item.Invoke is not null` 决定启用，并用 `item.Invoke` 挂接点击；`item.CommandId` 没有进入渲染或执行路径（`ShellWindow.CreateMenuItem`、`BuildMenuHeader`）。
- `ShellWindow` 只订阅 `IMenuRegistry.Changed` 与 `ILocalizationService.LanguageChanged`；不订阅 `ICommandRegistry.AvailableCommandsChanged` 或 `IKeybindingService.KeybindingsChanged`，因此命令可用性、快捷键冲突、解绑或预设切换不会刷新菜单。
- 壳自有「文件」菜单里的语言切换与占位项由壳直接构造，不在 `IMenuRegistry` 中；它们不属于本次 Feature 菜单迁移的自然范围。

### 2.2 命令注册现状

全仓只有 `lyre.help.about` 通过 `ICommandRegistry.RegisterCommand` 注册（`AboutFeature.CreateCommandDescriptor`）。其余菜单项带着 `CommandId` 却没有对应命令：

| 菜单项 | 当前命令状态 |
| :--- | :--- |
| `lyre.help.about` | 已注册；菜单仍以 `Invoke = ExecuteAboutCommandAsync` 执行；Gesture 硬编码 `F1` |
| `lyre.tools.preferences` | 仅菜单项有 `CommandId`；无 `RegisterCommand`；Gesture 硬编码 `Ctrl+,` |
| `lyre.plugins.refresh` | 仅菜单项有 `CommandId`；无命令；命令点击直接调用 `RefreshGovernanceAsync` |
| `lyre.theme.light` / `dark` / `system` | 仅菜单项有 `CommandId`；无命令；点击直接调 `ApplyThemeAsync`，无 Gesture |
| 壳「文件」语言项 | 由壳直接构造，无命令 |

这说明当前 `CommandId` 还不是动作权威，只是未来迁移的占位符；菜单、工具栏、命令面板无法共享同一条动作和可用性链路。

### 2.3 工具栏、命令面板与本地化

- About 工具条按钮的 `ShowAboutCommand` 实现了 `ICommand`，内部调用 `ExecuteAboutCommandAsync`，最终经命令注册表执行；Plugins 工具条的 `RefreshCommand` 直接调 `_governance.Refresh()`，没有经过命令注册表；Preference 没有工具条入口。
- cangming 的 `ToolbarButtonAttachment` 接收 `System.Windows.Input.ICommand`，没有 `CommandId` 字段；工具条渲染器只绑定 `Command`，没有对命令注册表可用性的订阅。
- 全仓没有命令面板实现；只有 `KeybindingScope.CommandPalette`、菜单/快捷键契约注释与要求 IX-15 的“菜单与命令面板可查”。T02b 原文所称“工具栏/命令面板同源”在当前实现上只有菜单与关于工具条的一半基础。
- `ILocalizationService` 只有 `Get`，缺键直接返回资源键并留诊断；`ILocalizationSource` 才有 `TryGet`。消费方无法在不展示裸键的情况下执行 `TitleKey → DisplayName`、`CategoryKey → Category`、`DescriptionKey → Description` 的回退；菜单标题目前直接 `Get(TitleKey)`。

### 2.4 壳的依赖与可扩展性

- `ShellModule` 目前通过 IoC 取 `IMenuRegistry`、`ILocalizationService`；T04 只增加了可选的 `IKeyboardShortcutDispatcher` 依赖，没有 `ICommandRegistry` 依赖。
- `IMenuRegistry` 仍是 ADR-0010 规定的宿主 IoC 例外；命令、键表和本地化应保持模块/IoC 的既有归属，不能为了菜单迁移把命令注册表塞进 IoC。
- 菜单项 `TitleKey` 是必填；Feature 用自身资源键提供菜单显示文本。命令描述符也有 `TitleKey`、`DisplayName`、`Category`/`CategoryKey`、`Description`/`DescriptionKey`，两条标题来源是否会分叉，需要在设计中定案。

## 3 问题与风险

1. **动作双轨**：只要菜单还能以 `Invoke` 执行，菜单与命令面板/快捷键就可能出现两套动作实现；About 现在就是“命令真实注册 + 菜单回调再绕到命令”的过渡形态，不是最终形态。
2. **可用性不一致**：菜单只看 `IsEnabled` 与是否存在回调，不看命令的 `When`/`CanExecutePredicate`；条件变化后菜单不刷新；命令不可用时仍可点击或仍显示为可用。
3. **手势失真**：菜单手势是 Feature 硬编码的字符串，与 `IKeybindingService` 的用户覆盖、显式解绑、默认冲突和预设切换完全脱节。用户改键后菜单仍显示旧键，按旧键却触发新键。
4. **注册缺失**：Preference、Plugins、主题只在菜单里“声明”了 CommandId，没有命令注册；如果壳改为只按 CommandId 执行，这些菜单会立刻失效，且失败路径会变成运行时异常而不是启动期错误。
5. **本地化裸键**：`Get` 缺键返回键名；命令描述符有回退字段但无服务端能判定的 TryGet；菜单标题、未来命令面板、分类与描述可能显示裸键或错误语言。
6. **唯一性规则错误**：全局 `CommandId` 唯一阻止同一命令出现在多个菜单（例如「编辑→撤销」与右键菜单、工具菜单与帮助菜单），与“同一命令四入口”模型冲突；同时菜单 Id 仍在同菜单内唯一。
7. **无命令面板/工具栏桥**：命令面板没有代码，工具栏仍是 `ICommand` 直调；如果在 T02b 中把两者都视为验收对象，会把任务扩张为新建功能，而不是完成菜单命令化。
8. **生命周期与订阅**：Shell 需要在 UI 线程重建菜单并订阅命令/键表流；若订阅不随窗口/模块停止退订，或把后台流回调当 UI 线程处理，会产生泄漏或线程错误。
9. **空命令/缺失命令的处理**：菜单项引用的命令可能在菜单注册后才注册、启动失败或被注销；壳必须定义禁用、隐藏或诊断行为，不能静默可点击后抛异常。
10. **Feature 启动回滚**：Feature 目前按“菜单 → 本地化源 → 命令”注册并在失败时回滚；命令注册提前后会改变失败顺序与回滚范围，必须在新设计中写清。

## 4 推荐目标形态

```mermaid
flowchart LR
    A[IMenuRegistry<br/>MenuId + ItemId + CommandId] --> B[ShellWindow]
    B --> C[ICommandRegistry<br/>GetCommand / CanExecute / ExecuteAsync]
    B --> D[IKeybindingService<br/>FindByCommand / Effective]
    B --> E[ILocalizationService<br/>TryGet / fallback helper]
    C --> F[CommandDescriptor]
    D --> F
```

- **菜单贡献**：`MenuItemDefinition` 的可执行项只携带 `CommandId`；`Invoke` 与 `Gesture` 从贡献契约中移除或明确停用，由壳统一通过命令注册表与键表解析。保留菜单项 Id 与排序；菜单位置与命令身份分离。
- **命令注册**：About、Preferences、Plugins 刷新、Theme light/dark/system 都必须注册带 `Surfaces=User`、TitleKey/DisplayName、执行体的命令；按钮、菜单与未来命令面板共享同一命令。Feature 在 `OnStartAsync` 中按可回滚顺序注册命令与菜单，任何一步失败释放已获取的句柄。
- **菜单执行**：Shell 只在命令已注册且 `CanExecute(commandId, null)` 为真时启用菜单项；点击调用 `ICommandRegistry.ExecuteAsync(commandId)`，捕获/记录失败，不直接调用 Feature。命令不可用、未注册或服务停止时的禁用/隐藏/诊断语义在设计里固定。
- **Gesture 显示**：Shell 从 `IKeybindingService.FindByCommand(commandId)` 读取当前有效绑定；只有 `Effective` 显示，`Unbound` 不显示，`Shadowed`/`Conflict` 不显示可执行手势。Shell 订阅 `KeybindingsChanged`、命令可用性流与语言变化，在 UI 线程刷新菜单。`IKeybindingService` 仍按 T04 采用可选依赖，键表缺席时菜单不显示手势。
- **本地化**：新增可判缺键的 `TryGet` 面（或同层 helper），保留现有 `Get` 行为以兼容旧调用方；命令显示按 `TitleKey → DisplayName`、`CategoryKey → Category`、`DescriptionKey → Description` 回退，菜单标题与命令标题的来源在设计中明确，任何路径不展示裸键。
- **IMenuRegistry 规则**：同菜单内 ItemId 唯一，同菜单内 CommandId 唯一；不同菜单允许同 CommandId；顶层菜单 Id 仍全局唯一。顶层 `MenuDefinition.CommandId/Gesture` 若不使用，应在设计中决定移除或明确保留为无效元数据，不继续让它们参与全局唯一性校验。
- **工具条**：若纳入 T02b，需要把 cangming `ToolbarButtonAttachment` 的 `ICommand` 适配层接到 `CommandId`/命令注册表，并订阅可用性；这是一项独立的 UI 适配工作，不应在菜单迁移里顺手硬编码。
- **命令面板**：当前没有 UI；建议另立任务，T02b 只保证命令目录、命令注册和菜单共用的动作语义，不宣称命令面板已完成。

## 5 推荐范围与分期

1. **T02b-菜单主链（建议纳入本次）**：`ILocalizationService.TryGet`/helper；命令注册补齐（Preference、Plugins、Theme）；`MenuItemDefinition` 去 `Invoke`/`Gesture`、CommandId 必填；`IMenuRegistry` 同菜单 CommandId 唯一；Shell 菜单执行、可用性、Gesture、键表/命令流订阅与停止；About 菜单去掉过渡回调。
2. **T02b-工具栏（建议单列子任务）**：共享的 `CommandId` 到 cangming `ICommand` 适配层，About/Plugins 工具条改为同一命令；如果本轮不做，登记为工具条入口仍未命令化，不把“四入口一致”写成已满足。
3. **命令面板（建议另立任务/设计）**：搜索、最近命令、菜单旧名 `Keywords`、命令标题/分类/描述呈现、快捷键显示与命令可用性；当前没有 UI，属于新功能而非菜单迁移。

## 6 待设计决策

1. `MenuItemDefinition` 是**删除** `Invoke`/`Gesture`（推荐）还是先标记废弃；`MenuDefinition` 的顶层 `CommandId`/`Gesture` 是否删除。
2. `MenuItemDefinition.TitleKey` 与命令 `CommandDescriptor.TitleKey` 谁是菜单位置的权威显示文本；是否保留菜单项专用标题，还是菜单直接显示命令标题。
3. Shell 对 `ICommandRegistry` 采用 `Require` 还是 `Optional`；对 `IKeybindingService` 继续 `Optional` 是否保留。缺失命令/不可执行命令的显示策略（禁用、隐藏、诊断）需固定。
4. 缺失命令或命令启动失败时，菜单是否允许注册成功；诊断码、重建时机与 Feature 回滚顺序。
5. `ILocalizationService` 是给接口增加 `TryGet`（推荐）还是增加外部 helper；缺键是否继续记诊断、是否返回 false。
6. 命令切换/预设切换/解绑/冲突后菜单整树重建还是局部刷新；UI 线程调度与停止退订由谁负责。
7. 工具栏是否纳入 T02b，以及如果纳入，cangming `ICommand` 适配层应放哪里；命令面板是否正式拆出 T02c。
8. 壳自有语言/占位菜单不经过 `IMenuRegistry` 的处理是否保持不变；是否需在未来命令化语言切换。
9. 命令执行失败/取消/超时在菜单路径的反馈出口；T02b 是否只记录日志，还是依赖后续通知/状态栏任务。

## 7 证据索引

- 菜单契约：`src/Infrastructure/Contracts/ImageLyre.Shell.Contracts/Menus/IMenuRegistry.cs`
- 菜单实现与全局 CommandId 校验：`src/Infrastructure/ImageLyre.Shell.Menus/MenuRegistry.cs`、`tests/UnitTest.ImageLyre.Shell.Menus/MenuRegistryTests.cs`
- 菜单渲染与 Invoke：`src/Plugins/Modules/ImageLyre.Module.Shell/ShellWindow.cs`
- 命令注册与菜单贡献：`src/Plugins/Features/ImageLyre.Feature.About/AboutFeature.cs`、`.../PreferenceFeature.cs`、`.../PluginsFeature.cs`、`src/Plugins/Modules/ImageLyre.Module.Shell/ShellModule.cs`
- 工具条：`src/Plugins/Features/ImageLyre.Feature.About/Internal/ShowAboutCommand.cs`、`.../PluginsFeature.cs`、`src/Plugins/Modules/ImageLyre.Module.Shell/Internal/ToolbarSlotPanel.cs`
- 命令注册表与可用性：`src/Infrastructure/Contracts/ImageLyre.Contracts/Commands/ICommandRegistry.cs`、`.../CommandDescriptor.cs`
- 键表查询与事件：`src/Infrastructure/Contracts/ImageLyre.Shell.Contracts/Keybinding/IKeybindingService.cs`、`.../KeybindingEntry.cs`
- 本地化：`src/Infrastructure/Contracts/ImageLyre.Contracts/ILocalizationService.cs`、`src/Infrastructure/ImageLyre.Localization/LocalizationService.cs`
- 需求：`docs/spec/requirements/interaction-requirements.md`（`model.command`、IX-15）
