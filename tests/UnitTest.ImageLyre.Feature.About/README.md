# UnitTest.ImageLyre.Feature.About

`ImageLyre.Feature.About` 的单元测试：帮助菜单与 `lyre.help.about` 命令注册、菜单项只声明 `CommandId`、注册顺序与失败逆序回滚、停止撤销、命令描述符口径与中英文旧名关键词、菜单与工具条经命令执行、工具栏使用共享 `CommandRegistryICommand` 且命令注销后禁用、停止后点击空操作、无手写包装类型、单实例开窗、中英双语文案完整性、停止关窗与释放不触碰 UI。

## 意义

关于功能的价值在“菜单里能点开一个说得清产品信息的窗口”，菜单没注册上就等于功能不存在；本工程用假 IoC 与假模块管理器（提供记录调用的假命令注册表）驱动 Feature 的启动与停止，守住注册、撤销、文案键完整性、命令执行路径与窗口生命周期。菜单项不再保存动作回调，菜单点击经 `CommandId` 在命令注册表中执行同一开窗逻辑；T07 起，窗口由 `OnStopAsync` 在 UI 线程关闭，`OnDispose` 只释放菜单与命令句柄，不再通过 `Dispatcher.Post` 关窗；命令注册表语义由 `UnitTest.ImageLyre.Module.Commands` 覆盖，本工程只验证 About 的真实调用点。

## 边界

- 只测 Feature 的注册、本地化、命令调用点与窗口生命周期，不测菜单渲染与点击手势（由桌面冒烟覆盖），不重复测试 T03 命令注册表的实现。
- 窗口生命周期用例在 headless 会话中创建真实 `AboutWindow`，不启动真实插件宿主，也不读写用户目录。
- 不覆盖桌面主窗体创建与主题呈现。

## 依赖方向

引用 `ImageLyre.Feature.About`（经它取得 `ImageLyre.Contracts` 的命令与按键契约）、`ImageLyre.Shell.Attachments`（断言工具栏命令适配器）、`ImageLyre.Shell.Menus`、`ImageLyre.Localization`，并复用 `UnitTest.ImageLyre.UI.Headless` 的 headless 会话夹具；不引用 `ImageLyre.Module.Commands` 或其他插件工程，假命令注册表按 `ICommandRegistry` 契约手写；不直接引用 App 或 Bootstrap，headless 夹具的传递依赖只用于无窗口会话。被 `src/ImageLyre.slnx` 的 Tests 分组引用。

## 怎么跑

构建走 `dotnet build src/ImageLyre.slnx`；测试直接执行产出的程序集：

```powershell
dotnet tests\UnitTest.ImageLyre.Feature.About\bin\Debug\net10.0\UnitTest.ImageLyre.Feature.About.dll
```

## 边界变化

新增关于信息、菜单项、命令描述符、工具栏命令桥或生命周期规则时，在此补对应用例并更新 README；先改 `DESIGN-0006` §7.3/§8.1、`DESIGN-0005` §2.1/§2.4/§4/§6、`DESIGN-0009` §3 与对应计划任务。
