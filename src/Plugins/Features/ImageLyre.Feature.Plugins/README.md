# ImageLyre.Feature.Plugins

## 意义

G2 的插件治理面板：消费 `IPluginGovernance` 的只读快照，向辅助面板附一页三页签界面（插件 / 依赖 / 运行），向工具栏附刷新按钮，并向菜单注册表登记「插件 → 刷新治理面板」。它是 `ImageLyre.Feature.Diagnostics` 的正式替代：运行页承载原来的五项读数，因此删除旧诊断 Feature 后 G 的多语言证据仍可复跑。

## 边界（不放什么）

- 不放治理计算：行投影由 `ImageLyre.Governance` 的 `GovernancePanelModelBuilder` 完成，本工程只渲染模型。
- 不放启用/禁用/安装/卸载：G2 只读；任何写操作留给 G3/G4。
- 不引用任何 Module 或既有 Feature 工程；只通过契约、附着物词汇与路线包工作。
- 不放运行期摘除：面板标题、工具条标题与状态栏片段在附着时定稿，语言切换只刷新已有控件文本；受限片段只在启动时受限时附着，G3 再改成可刷新。

## 依赖方向

引用 `ImageLyre.Contracts`（治理、本地化与运行读数契约）、`ImageLyre.Governance`（只读模型）、`ImageLyre.Shell.Contracts`（槽位与菜单注册表）、`ImageLyre.Shell.Attachments`（`DockPaneAttachment`）、`Cangming.PicoPlugins`（Feature 基类与 IoC 注入）、`Cangming.PicoPlugins.Avalonias`（工具条与状态栏附着）、`Cangming.Toolkit`（显式 Order）、`Cangming.Logs`、`Avalonia` 与 `AtomUI.Desktop.Controls`。必需的是治理与本地化；`IPlatformCapabilities`、`IPerformanceMonitor` 只是可选消费，提供者缺席时运行页显示不可用，面板仍能呈现受限状态。不引用 App、Bootstrap、任何 Module 或其它 Feature。

## 边界变化时改哪份文档

先改 `docs/design/lukan/DESIGN-0001-M1-插件骨架.md` §5.8–§5.11 与 `docs/plans/lukan/PLAN-0002-G2-只读治理.md` 的 T08–T11，再改本文件、`GovernancePanelModelBuilder` 与本工程测试/冒烟脚本。G3 引入槽位撤销或可刷新状态栏后，删除本文件里“附着时定稿”的临时说明。
