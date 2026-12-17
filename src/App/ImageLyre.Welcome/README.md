# ImageLyre.Welcome

## 意义

独立 Avalonia 启动画面进程：先显示产品名与一行状态，再拉起 `ImageLyre.App.exe --session <guid> --splash-pid <pid>`，通过命名管道接收主程序的进度、实际日志目录、`READY` 与 `FAILED`。主窗体就绪后关闭自己；失败时显示原因、失败步骤/日志目录摘要、复制摘要与打开日志按钮，并可读取 `%LOCALAPPDATA%\ImageLyre\startup-last.json` 的 `lyre.startup/v1` 失败载荷。它是正常桌面入口，不是插件，也不进入插件扫描。

## 启动画面

窗口固定 **640×400**、无边框、居中、不可缩放，保持轻量首帧。背景是嵌入程序集的 `Assets/welcome-background.png`（当前 640×400，与窗口同尺寸，减少解码像素），由 `ImageLyre.Welcome.csproj` 的 `AvaloniaResource` 编入，窗口构造期通过 `avares://ImageLyre.Welcome/Assets/welcome-background.png` 同步解码一次；布局为 `Image`（`UniformToFill`）+ 顶部透明、55% 处约 22% 黑、底部约 69% 黑的渐变遮罩 + 左下角内容（`Margin=32`）。产品名白色 22px SemiBold，状态浅灰 `#D6D6D6`，失败态用高对比红 `#FF8A80`；退出按钮为深色半透明底 + 1px 浅边。

失败态复用同一窗口与退出按钮，另显示失败摘要文本、“复制摘要”和“打开日志”；日志目录优先取 `LOGDIR` 协议行中的宿主实际目录，其次取启动载荷；文件缺失、损坏或 schema 不匹配时保留最小原因与“实际日志目录：未知。”，不阻塞退出或主进程启动。`LOGDIR` 与启动载荷读取逻辑都在源码链接的 `WelcomeProtocol.cs` 中，保持零 Bootstrap 项目依赖。

替换背景：用同名 PNG 覆盖 `Assets/welcome-background.png` 后重新构建即可，不需要改代码；若换文件名或目录，同时改 csproj 的 `AvaloniaResource Include` 与 `WelcomeSplashWindow` 的 `s_backgroundUri`。建议继续使用深色、横向的图片，保证左下角浅色文字可读。

回退：资源缺失或解码失败时 `TryLoadBackground` 捕获异常并返回 `null`，窗口仍以纯色 `#15171A` 构造，不抛异常、不写日志、不阻塞启动；不会在首帧后补加载图片。该回退只为启动画面可用；若将来需要区分“缺资源/解码失败”或上报诊断，再引入不进入首帧热路径的最小日志。

## 边界（不放什么）

- 不放业务启动：Host 构建、插件扫描、治理、壳与 Feature 都在主程序；本工程只做 launcher 与画面。
- 不放 AtomUI：原生 Avalonia `Window`、`TextBlock`、`Button`，避免等待主题与控件包。
- 不放 Bootstrap/插件工程依赖：协议通过 `<Compile Include="..\ImageLyre.Bootstrap\Welcome\WelcomeProtocol.cs" Link="WelcomeProtocol.cs" />` 源码链接，保持零项目依赖；其中包含 `LOGDIR` 行、固定启动载荷读取与失败摘要格式化。
- 不放 WinForms：三端统一使用 Avalonia 与 `System.IO.Pipes`，未来独立进程方案也只沿 Avalonia 路线。
- 不接管主进程生命周期：`READY` 后只关闭 Welcome，不杀 App；`FAILED` 后由用户退出。

## 依赖方向

只引用 `Avalonia` 与 `Avalonia.Desktop` 两个包；不引用 `ImageLyre.App`、`ImageLyre.Bootstrap`、`ImageLyre.Presentation.*` 或任何插件工程。**本工程独立编译、独立产出**：App 工程不引用它，也不复制它的输出；部署时把两个发布目录并排放在同一文件夹，或调试时用 `LYRE_APP_PATH` 指向直接构建的 App。运行时优先在 `AppContext.BaseDirectory` 找 `ImageLyre.App.exe`。

## 日志

Welcome 不引 NLog：正常路径不创建日志目录、不写文件，只有启动异常与握手失败才调用 `WelcomeLog.Error` 做最小追加写。默认目录是 `%LocalAppData%\ImageLyre.Welcome\logs\welcome.log`，可用 `LYRE_LOG_DIR` 覆盖；进程内锁串行化追加，目录/文件写入失败静默，不覆盖启动画面原有的失败提示，也不进入首帧热路径。

## 边界变化时改哪份文档

先改启动宿主与 Welcome 协议的相关设计/计划，再改 `WelcomeProtocol`、本文件、`ImageLyre.App` 的参数解析。协议行格式、管道名或参数名变化要同步 App 与 Welcome 两侧，不能只改一端；部署布局（两目录并排）变化时同步发布脚本与安装说明。
