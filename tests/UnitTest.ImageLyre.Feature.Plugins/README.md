# UnitTest.ImageLyre.Feature.Plugins

`ImageLyre.Feature.Plugins` 的单元测试工程：`lyre.plugins.refresh` 命令注册与菜单 `CommandId` 化、命令描述符中英文旧名关键词、菜单/命令/订阅生命周期与停止撤销、工具栏使用共享 `CommandRegistryICommand` 且命令注销后禁用、停止后点击不再触发、无手写包装类型、`OnStartAsync` 失败回滚、`Require<ICommandRegistry>` 与可选契约声明、可选契约缺席与异常传播、附件不捕获 context、以及面板首次加载/显式刷新时的契约求值。

## 意义

插件治理面板是 G2 只读治理的界面消费者，它的启动注册、附着访问器与刷新链一旦把 context 捕获进长期对象，后续插件生命周期就无法收敛。本工程把这些约束钉成可复跑的断言，并覆盖无测试工程时期的空白。

## 边界（不放什么）

- 不启动完整 HostPlan：只注入测试用的 IoC、模块管理器、菜单注册表、本地化与治理桩；插件扫描与真实窗口仍由冒烟脚本覆盖。
- 不放真实用户数据目录：所有用例只用内存桩，不读写偏好或习惯文件。
- 不做截图与视觉像素断言：headless 只验证控件构造、附件调用与刷新行为。

## 测试口径

先红后绿：T07 的 Lazy 属性、附件不捕获 context、附着时不求值契约、面板异常不被 catch-all 吞掉与 `OnStart` 回滚用例先失败，再实现到绿；交付前做改坏验证。

## 依赖方向

引用被测工程 `ImageLyre.Feature.Plugins`、`ImageLyre.Shell.Attachments`（断言工具栏命令适配器）、`ImageLyre.Shell.Menus`、`ImageLyre.Localization`，并复用 `UnitTest.ImageLyre.UI.Headless` 的 headless 会话夹具；不直接引用 App、Bootstrap 或其他插件工程，headless 夹具的传递依赖只用于无窗口会话。被 `src/ImageLyre.slnx` 的 `/Tests/` 引用。

## 怎么跑

构建走 `dotnet build src/ImageLyre.slnx`；跑测试直接执行产出的测试程序集：

```powershell
dotnet tests\UnitTest.ImageLyre.Feature.Plugins\bin\Debug\net10.0\UnitTest.ImageLyre.Feature.Plugins.dll
```

## 边界变化时改哪份文档

先改 `docs/plans/lukan/PLAN-0009-插件形态统一.md` 的 T07、`docs/design/lukan/DESIGN-0005-插件形态与依赖约定.md` §2.1/§2.4/§4/§6、`docs/design/lukan/DESIGN-0009-工具栏命令化与命令面板.md` §3，再改 `ImageLyre.Feature.Plugins` 的 README 与本工程用例。
