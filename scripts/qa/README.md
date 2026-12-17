# scripts/qa

## 用途

仓库内可复跑的 QA 入口：四份静态检查脚本、两份冒烟脚本、两份主题截图/采样脚本与一份系统明暗跟随脚本。静态脚本只读、不修改文件；冒烟脚本会启动实际宿主；`theme-capture` 会启动主程序并截一张终态图；`theme-follow` 会临时切换当前用户系统明暗并恢复。每项结果打印 `PASS`/`FAIL`/`NOT-COVERED` 并给出原因，任一项失败时退出码为 1；`verify-theme`/`theme-visual` 的脚本自身错误为 2，`theme-capture` 的人工退路为 3。所有脚本都从 `$PSScriptRoot` 反推仓库根，不依赖当前工作目录，也不写死盘符。

## 九份脚本的分工

| 脚本 | 作用 | 关键断言 / 输出 |
| :--- | :--- | :--- |
| `verify-m1.ps1` | M1 七类静态检查 | 引用方向、机制层词表、通配引用计数、工程 README、平台专属符号、壳契约纯度、Bootstrap 无 UI 引用 |
| `verify-theme.ps1` | Lyre Lab 主题边界静态检查 | 主题 Token 白名单、壳颜色字面量、非壳插件主题切换 API；`-SelfTest` 验证误报/漏报 |
| `verify-plugins.ps1` | 插件形态门禁骨架 | IoC/Plugin 白名单（实现类型 + 目标 + 文件/调用点）、Build/上下文/属性/README 债务基线、README 必备节；`-Strict` 将已登记债务升级为失败；`-SelfTest` 验证误报/漏报 |
| `smoke-m1.ps1` | M1 回归与 Feature 注册 | 无界面 `--plugins` 的 Feature 0、About 注册、插件中心内容提供者注册、桌面 4 个 Feature；菜单展开与中英切换由 `tests/UnitTest.ImageLyre.UI.Headless` 的 headless 测试覆盖 |
| `verify-g2.ps1` | G2 治理静态检查 | 治理契约纯度、治理工程依赖、四份 schema（含 manifest v2 与 selfcheck v1）、发行清单与保护名单、命令 Id 唯一、插件中心 Feature README/边界 |
| `smoke-g2.ps1` | G2 治理 CLI 与受限模式 | `plugins`/`platform` JSON、`plugins --text`、治理钩子、临时移出 Platform.dll 的受限与恢复 |
| `theme-capture.ps1` | 截取主窗体/菜单/关于/工具提示 | 按 Light/Dark/System 准备偏好，PrintWindow/屏幕裁剪输出 `main-`/`menu-`/`dialog-`/`tooltip-<appearance>.png`、stderr 与 metadata；Tooltip 目标为工具条「关于」按钮，首帧明确写 `first-frame=unavailable` |
| `theme-visual.ps1` | 按采样 JSON 验图 | 18 点相对坐标、±通道容差/邻域、对比度阈值；输出 PASS/FAIL/NOT-COVERED 汇总 |
| `theme-follow.ps1` | 运行时系统明暗跟随 | 临时切换 `AppsUseLightTheme` 并广播，截 before/after、比像素、查 `theme.commit`，finally 恢复注册表 |

四份旧脚本保持原分工；`verify-theme` 守卫主题边界，`verify-plugins` 守卫插件形态，`theme-capture`/`theme-visual` 只做截图与验图，不重复 M1/G2 检查。`verify-m1`、`verify-theme`、`verify-g2` 与 `verify-plugins` 都不改文件。`verify-plugins` 只读 `src/Plugins` 与 `scripts/qa/verify-plugins-rules.json`，不重复 `verify-m1` 的引用方向检查。`smoke-m1` 与 `smoke-g2` 的桌面启动统一显式传 `--dev`，走进程内启动画面；CLI 命令保持原参数。`smoke-g2` 的受限用例是唯一会临时改名的步骤：把输出目录里的 `ImageLyre.Module.Platform.dll` 改名为 `.bak`，在 `finally` 中恢复；恢复失败同样写 `FAIL` 并以 1 退出。

## 运行顺序与前置

先构建统一入口，再依次跑静态检查、主题截图/验图、冒烟，避免冒烟读到旧输出：

```powershell
dotnet build src/ImageLyre.slnx --nologo

pwsh scripts/qa/verify-m1.ps1
pwsh scripts/qa/verify-theme.ps1
pwsh scripts/qa/verify-plugins.ps1
pwsh scripts/qa/theme-capture.ps1 -OutDir artifacts/theme-t07 -Appearance Dark
pwsh scripts/qa/theme-capture.ps1 -OutDir artifacts/theme-t07 -Appearance Light
pwsh scripts/qa/theme-visual.ps1 -FramesDir artifacts/theme-t07
pwsh scripts/qa/theme-follow.ps1 -OutDir artifacts/theme-t06
pwsh scripts/qa/smoke-m1.ps1
pwsh scripts/qa/verify-g2.ps1
pwsh scripts/qa/smoke-g2.ps1
```

主题白名单可单独回归误报/漏报：

```powershell
pwsh scripts/qa/verify-theme.ps1 -SelfTest
```

`smoke-g2.ps1` 可传配置：

```powershell
pwsh scripts/qa/smoke-g2.ps1 -Configuration Debug
```

## 主题边界检查（verify-theme）

白名单与禁止项是 `scripts/qa/theme-token-allowlist.json` 的可执行数据，不是埋在脚本里的数组；JSON 的 `source` 字段标明同源于 `DESIGN-0003` §4.4/§5.1–§5.3/§6.5/§9。设计表新增颜色、字号、形状 Token，或输入底策略变化时，同步 JSON、`verify-theme.ps1` 与本文件。

1. **主题 Token 白名单**：解析 `Themes/Lyre.theme.xml` 的全部 `<Token Name>`，只允许设计 §5 的颜色/字号/形状 Token，以及 `RestingShadows`、`ToolTipShadows` 等当前实际使用者；明确拒绝 `canvas.ink`、`canvas.edge`、`surface.canvas`、`surface.input` 与 `Input`/`InputNumber`/`TextBox`/`TextInput`/`LineEdit` 控件级输入底覆盖。画布常量仍在 `LyreCanvasPalette`，不进入主题 XML。
2. **壳颜色字面量**：扫描 `ImageLyre.Module.Shell` 的 `*.cs`/`*.axaml`，禁止 `#RRGGBB`/`#AARRGGBB`、`Color.FromRgb`、无调色板上下文的 `Color.FromArgb`，以及 `Brushes.<具体颜色>`（`Brushes.Transparent` 与 `LyreCanvasPalette` 的 uint ARGB 机械转换除外）。`Welcome` 不在主题范围，不扫描。
3. **插件主题 API 黑名单**：扫描 `src/Plugins` 下除 `ImageLyre.Module.Shell` 外的插件源码，禁止 `WithInitialTheme`、`ApplyAsync`、`ApplyThemeAsync`、`Inherit=false`、`IAtomUIThemeService` 与 `IThemeManager` 的 `Apply*` 切换成员；`SharedTokenResource`、`ThemeConfigProvider` 与 `UseAntDesign` 取值包提及不受影响。只读 `IThemeManager` 类型本身不判违规，切换调用才判。

`-SelfTest` 在系统临时目录构造最小文件，对三条检查各放一个违规与一个合法样例，断言违规被报、合法不报；自测失败退出 2，不触碰仓库文件。

## 插件形态门禁（verify-plugins）

白名单、债务与 README 字段是 `scripts/qa/verify-plugins-rules.json` 的可执行数据，不是埋在脚本里的数组；JSON 的 `source` 字段标明同源于 `PLAN-0009` T03 与 `DESIGN-0005` §3.2、§3.3、§6。设计或计划变化时同步 JSON、`verify-plugins.ps1` 与本文件。

1. **IoC/Plugin 白名单**：扫描 `src/Plugins` 下 `ISupportUsingIoC`/`ISupportUsingPlugin` 实现类型、每个 `Resolve<T>` 目标与 `IPluginManager.Plugins` 扫描点，按实现类型 + 允许目标类型/文件/调用点登记。`Resolve<T>` 目标必须限于宿主基础设施固定例外（`ILocalizationService`、`IMenuRegistry`、`IPluginGovernance`、`IThemeService`、`IPluginProtectionPolicy`、`IPluginOperationAvailability`、`ISelfCheckDiagnostics`、`ISlotDiagnostics`、`IPluginCenterHost`）；当前 10 处 `Resolve`、5 个 `ISupportUsingIoC` 实现与 `PreferencesServiceModule` 的 1 个扫描点在基线内。新增未登记实现、目标、扫描点，或已登记插件内新增 `Resolve<模块契约>`，都 FAIL。
2. **Build 覆盖/债务**：扫描产品 Module 的 `Build(params object[] args)` 覆盖；T04/T05/T06 已移除 ShellModule、PreferencesServiceModule、HabitServiceModule 的覆盖，当前无 Build 覆盖债务；未登记 Build 覆盖 FAIL。
3. **上下文/属性形态**：扫描 context 的 `Use`/`UseOptional` 与 Module 是否 `UseContext`；T04/T05/T06 已迁走 ShellModuleContext.Habits、为 PreferencesServiceModule 与 HabitServiceModule 补 context，T07 已把 PerformanceModuleContext.Capabilities、PreferenceFeatureContext.Preferences、PluginsFeatureContext.Platform/Performance 迁移到 `Lazy`，当前无上下文/属性债务；新增未登记偏差 FAIL。不要求必须有 `OnStop`/`OnDispose`。
4. **README 必备节**：按 `DESIGN-0005` 的既有四节 + 插件补充节（提供什么、宿主基础设施例外、释放什么、测试接缝、已知缺口）并集检查产品插件 README；T04–T07 已补齐全部产品插件 README，当前 13 个产品插件必备节齐全，无 README 缺节债务；新增或未登记插件缺节 FAIL。

默认（非 `-Strict`）只把已登记债务报为 warning，当前仓库应 PASS；T07 债务清零后 `-Strict` 也 PASS，若未来债务非 0 时 `-Strict` 退出 1，供 T08 升级判断。`-SelfTest` 在系统临时目录构造合法样本与未登记 IoC 目标/实现、未登记 Build、未登记上下文属性或 Module 无 context、新增插件 README 缺节等违规，另断言 `Module.Broken` 与 `tests` 夹具不误报、已登记债务只报 warning、`-Strict` 会升级；自测失败退出 2。退出码：`0` 无 FAIL 且未触发 Strict；`1` 有 FAIL 或 Strict 下债务非 0；`2` 脚本自身错误、缺配置或自测失败。脚本不检查插件间引用方向（`verify-m1` 已有）、动态生命周期、槽位/本地化源移除。

## 主题截图与采样（theme-capture / theme-visual）

`theme-capture.ps1`：

- 参数：`-OutDir`（必填）、`-Appearance Light|Dark|System`（默认 `System`）、`-Surface Main|Menu|About|Tooltip`（默认 `Main`）、`-TimeoutSeconds`（默认 30）。
- 在临时目录生成 `preferences.toml`（`id=LyreLab`、`appearance=<小写>`），并用 `LYRE_PLUGIN_USER_DATA`、`LYRE_LOG_DIR` 指向临时目录隔离插件数据与日志。主题存储当前不读环境变量，脚本把临时偏好暂存到 `%APPDATA%/ImageLyre/preferences.toml`，退出时恢复原文件或删除本次写入；这是脚本的 `ponytail` 妥协，存储将来支持路径覆盖时应删除暂存。
- 启动 `ImageLyre.App.exe --dev`，等待主窗体。`-Surface Main` 用 `PrintWindow(PW_RENDERFULLCONTENT)` 截整窗后裁客户区，保存 `main-<appearance>.png`；`-Surface Menu` 用 UIA 展开「视图」菜单，取三项菜单项外接矩形，只保存 `menu-<appearance>.png`（不拿主窗体冒充菜单）；`-Surface About` 用 UIA「帮助 → 关于」打开关于窗口（Help 展开失败时用工具条「关于」同一入口兜底），只截关于窗口（含标题栏），保存 `dialog-<appearance>.png`；`-Surface Tooltip` 找工具条「关于」按钮并悬停，截 ToolTip 顶层 + 外沿 8px，保存 `tooltip-<appearance>.png`。同时保留 `stderr[-surface]-<appearance>.log`、`stdout[-surface]-<appearance>.log` 与 `capture[-surface]-<appearance>.json`。首帧捕获不可靠，输出明确写 `first-frame=unavailable`，不伪造首帧。
- 当前会话 Win32 光标实测：工具条「关于」按钮 HelpText=`关于`，但外部桌面持续移动光标/抢前台，T03c 接入 ToolTip Token 后仍无法稳定出现 ToolTip 顶层，未取得 `tooltip-<appearance>.png`；tooltip 两点保持 not-covered，不假 pass。脚本删除旧目标、打印人工步骤并退出 3，诊断含按钮矩形、光标、HelpText、前台窗口与全部顶层窗口。
- 退出码：`0` 成功；`3` 非 Windows、找不到主窗体、菜单/关于 UIA 失败、ToolTip 未出现、PrintWindow 失败或全黑图，打印人工步骤（偏好 TOML、启动命令、目标路径、恢复提醒），旧目标会先删除，不拿旧 PNG 冒充；`2` 缺主程序/参数前置错误；`1` 其它失败。

`theme-visual.ps1`：

- 参数：`-FramesDir`（必填）、`-Sampling`（默认 `scripts/qa/theme-sampling.json`）、`-Rules`（默认 `scripts/qa/theme-visual-rules.json`）。
- 只消费 PNG，不调用截屏工具。按采样 `appearances` 与相对坐标取像素；允许 `channelTolerance`（默认 ±3/通道）与每点 `tolerancePx` 邻域。采样 `results` 中 `not-yet-covered` 的点保持 `NOT-COVERED`；缺失 PNG/expected/坐标越界也标 `NOT-COVERED`；坏 PNG、缺采样/规则、缺目录退出 `2`。
- 对比度按规则文件的 `pairs` 用 sampling 的 token 期望值计算：正文 `bodyMin=4.5`，弱化/大字 `largeMin=3.0`；缺失像素/文件时对比度也标 `NOT-COVERED`。
- 18 个采样点逐行输出 `PASS`/`FAIL`/`NOT-COVERED` 与 `expected/actual`，并汇总 PASS/FAIL/NOT-COVERED；任一 FAIL 退出 `1`；全部 pass 或仅 not-covered 退出 `0`；脚本错误 `2`。旧证据目录可递归找到 `final-<...>/main-light.png`/`main-dark.png`，优先 `final-*` 于 `sample-*`。

规则文件只放阈值与对比度配对，不复制采样坐标；采样点仍以 `theme-sampling.json` 为唯一来源。

T01b 已把「视图」菜单接进主题：基础段与暗色条件段各写 `Menu` 控制段，使用 6.3.3 实际存在的 `MenuPopupBgColor`/`ItemBg`/`ItemHoverBg`/`ItemColor` 四个 Token（`ItemSelectedBg`/`ItemSelectedColor` 不在 MenuToken 清单，写入会触发 `ATOMUITOKEN002`，故不写）。菜单截图仍为三项菜单项外接矩形（112×96），三个 menu 点改为面板、首项 hover 底、ClearType 文字核心像素，亮/暗均 PASS；`theme-sampling.json` 的 actual/status 已同步。

## 系统明暗跟随（theme-follow）

`theme-follow.ps1`：

- 参数：`-OutDir`（必填）、`-WaitSeconds`（默认 3）。
- 读取 `HKCU\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize\AppsUseLightTheme` 原值（0/1），用写回原值验证可写；临时把 `appearance=system` 偏好暂存到 `%APPDATA%/ImageLyre`，启动 App `--dev`，截 `follow-before.png`。
- 把注册表写成相反值，`SendMessageTimeout(HWND_BROADCAST, WM_SETTINGCHANGE, "ImmersiveColorSet")` 广播，等待后截 `follow-after.png`；比较 5 个表面点与全图网格差异，检查 `theme.commit` 仍只有初始 1 条。
- `finally` 恢复原值并再次广播，读回验证；恢复失败退出 3。注册表不可读/不可写、广播失败、找不到主窗体打印证据后退出 3；应用未跟随或新增 `theme.commit` 退出 1；通过退出 0。
- 只临时改当前用户系统设置，不修改产品代码/主题 XML；结果写 `follow.json`，before/after PNG 保留在 OutDir。

## 七类静态检查（verify-m1）

1. **引用方向**：`src/Plugins` 下插件 csproj 不引用 `ImageLyre.Module.*`/`ImageLyre.Feature.*`；三个契约工程不引用 Avalonia、AtomUI、SkiaSharp、`Cangming.*` 或任何插件工程。
2. **词表**：剥离 `//`、`/* */`、`///` 注释后，检索 `ImageLyre.Bootstrap` 与 `ImageLyre.App` 的标识符与字符串字面量，禁止图像、image、ROI、选区、测量、measure、分析、analysis、通道、像素、pixel、TIFF、标尺、校准。
3. **通配引用计数**：`ImageLyre.App.csproj` 按名引用插件为 0，指向 `Plugins` 的通配 `ProjectReference` 恰为 1。
4. **README**：`src` 与 `tests` 下每个含 `*.csproj` 的目录（排除 `src/cangming`）都有 `README.md`。
5. **平台符号**：契约、领域与插件源码不命中 `Microsoft.Win32.Registry`、`DllImport`、`System.Windows.Forms`、盘符字面量与反斜杠拼接。
6. **壳契约纯度**：`ImageLyre.Shell.Contracts.csproj` 只允许唯一一个到 `ImageLyre.Contracts` 的 `ProjectReference`，且没有 `PackageReference`。
7. **Bootstrap 无 UI 引用**：`ImageLyre.Bootstrap.csproj` 的 `ProjectReference` 不含 `ImageLyre.Presentation.*`，`PackageReference` 不含 Avalonia/AtomUI，保证 Host 阶段可脱离 UI 运行。

## 退出码与失败口径

- 退出码 `0`：所有项 PASS。
- 退出码 `1`：至少一项 FAIL，或旧脚本执行异常；`verify-theme` 的违规、`theme-visual` 的 FAIL、`theme-follow` 未跟随/新增 `theme.commit` 也走 1。
- 退出码 `2`：`verify-theme`/`theme-visual` 的脚本自身错误或自测失败，或 `theme-capture`/`theme-follow` 的前置错误；不会把违规误报成脚本错误。
- `verify-plugins`：默认仅未登记偏差退出 `1`，已登记债务报 warning 并退出 `0`；`-Strict` 下债务非 0 也退出 `1`；规则缺失、脚本错误或自测失败退出 `2`。
- 退出码 `3`：`theme-capture` 的人工退路（非 Windows、找不到窗体、PrintWindow 失败/全黑），或 `theme-follow` 的注册表不可读/不可写/恢复失败/广播失败；此时必须按打印步骤手工处理，不能拿旧 PNG 冒充。
- `smoke-g2` 的受限用例无论断言是否失败都先恢复 Platform.dll；恢复后额外用 `--plugins` 断言 `lyre.capability.platform` 仍可见。
- `verify-g2` 的命令 Id 用正则近似扫描源码中的 `CommandId:`/`CommandId=` 字面量；重复、缺少 `lyre.plugins.center`/`lyre.help.about` 或仍登记已退役的 `lyre.plugins.refresh` 都失败。
- `ponytail`：七类静态检查是 M1 的最小集，G2 之后已扩到治理契约与清单校验；故障样本 `ImageLyre.Module.Broken` 只进 Debug 输出是 M1 约定，G4 装包后由发行清单取代。

## 边界变化时改哪份文档

先改对应计划的检查项与 `DESIGN-0001` 的检查口径；主题边界先改 `DESIGN-0003` §4.4/§5.1–§5.3/§6.5/§9 与 `PLAN-0003` T06，再改 `theme-token-allowlist.json`、`verify-theme.ps1` 头注释与检查函数；插件形态先改 `PLAN-0009` T03/T04–T08 与 `DESIGN-0005` §3.2/§3.3/§6，再改 `verify-plugins-rules.json`、`verify-plugins.ps1` 与本文件；主题截图/采样先改 `PLAN-0003` T07 与 `theme-sampling.json` 的采样点/期望，再改 `theme-capture.ps1`、`theme-visual.ps1`、`theme-visual-rules.json`；系统跟随先改 `PLAN-0006` T04 与 `theme-follow.ps1`，最后改本文件。脚本只做验证，不在脚本里修补产品代码。不要写死仓库盘符或当前目录。
