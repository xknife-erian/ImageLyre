# ImageLyre.Welcome

## 意义

独立 Avalonia 启动画面进程：先显示产品名与一行状态，再拉起 `ImageLyre.App.exe --session <guid> --splash-pid <pid>`，通过命名管道接收主程序的进度、`READY` 与 `FAILED`。主窗体就绪后关闭自己，失败时显示原因与退出按钮。它是正常桌面入口，不是插件，也不进入插件扫描。

## 边界（不放什么）

- 不放业务启动：Host 构建、插件扫描、治理、壳与 Feature 都在主程序；本工程只做 launcher 与画面。
- 不放 AtomUI：原生 Avalonia `Window`、`TextBlock`、`Button`，避免等待主题与控件包。
- 不放 Bootstrap/插件工程依赖：协议通过 `<Compile Include="..\ImageLyre.Bootstrap\Welcome\WelcomeProtocol.cs" Link="WelcomeProtocol.cs" />` 源码链接，保持零项目依赖。
- 不放 WinForms：三端统一使用 Avalonia 与 `System.IO.Pipes`，未来独立进程方案也只沿 Avalonia 路线。
- 不接管主进程生命周期：`READY` 后只关闭 Welcome，不杀 App；`FAILED` 后由用户退出。

## 依赖方向

只引用 `Avalonia` 与 `Avalonia.Desktop` 两个包；不引用 `ImageLyre.App`、`ImageLyre.Bootstrap`、`ImageLyre.Presentation.*` 或任何插件工程。**本工程独立编译、独立产出**：App 工程不引用它，也不复制它的输出；部署时把两个发布目录并排放在同一文件夹，或调试时用 `LYRE_APP_PATH` 指向直接构建的 App。运行时优先在 `AppContext.BaseDirectory` 找 `ImageLyre.App.exe`。

## 日志

Welcome 不引 NLog：正常路径不创建日志目录、不写文件，只有启动异常与握手失败才调用 `WelcomeLog.Error` 做最小追加写。默认目录是 `%LocalAppData%\ImageLyre.Welcome\logs\welcome.log`，可用 `LYRE_LOG_DIR` 覆盖；进程内锁串行化追加，目录/文件写入失败静默，不覆盖启动画面原有的失败提示，也不进入首帧热路径。

## 边界变化时改哪份文档

先改启动宿主与 Welcome 协议的相关设计/计划，再改 `WelcomeProtocol`、本文件、`ImageLyre.App` 的参数解析。协议行格式、管道名或参数名变化要同步 App 与 Welcome 两侧，不能只改一端；部署布局（两目录并排）变化时同步发布脚本与安装说明。

