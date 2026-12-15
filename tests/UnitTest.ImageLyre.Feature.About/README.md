# UnitTest.ImageLyre.Feature.About

`ImageLyre.Feature.About` 的单元测试：帮助菜单注册、停止撤销、中英双语文案完整性、启动失败回滚、停止关窗与释放不触碰 UI。

## 意义

关于功能的价值在“菜单里能点开一个说得清产品信息的窗口”，菜单没注册上就等于功能不存在；本工程用假 IoC 驱动 Feature 的启动与停止，守住注册、撤销、文案键完整性与窗口生命周期。T07 起，窗口由 `OnStopAsync` 在 UI 线程关闭，`OnDispose` 只撤销菜单，不再通过 `Dispatcher.Post` 关窗。

## 边界

- 只测 Feature 的注册、本地化与窗口生命周期，不测菜单渲染与点击手势（由桌面冒烟覆盖）。
- 窗口生命周期用例在 headless 会话中创建真实 `AboutWindow`，不启动真实插件宿主，也不读写用户目录。
- 不覆盖桌面主窗体创建与主题呈现。

## 依赖方向

引用 `ImageLyre.Feature.About`、`ImageLyre.Shell.Menus`、`ImageLyre.Localization`，并复用 `UnitTest.ImageLyre.UI.Headless` 的 headless 会话夹具；不直接引用 App、Bootstrap 或其他插件工程，headless 夹具的传递依赖只用于无窗口会话。被 `src/ImageLyre.slnx` 的 Tests 分组引用。

## 边界变化

新增关于信息、菜单项或生命周期规则时，在此补对应用例并更新 README；先改 `PLAN-0009` T07 与 `DESIGN-0005` §2.1/§2.4/§4/§6。
