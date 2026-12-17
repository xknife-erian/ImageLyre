# UnitTest.ImageLyre.Feature.Plugins

`ImageLyre.Feature.Plugins` 的单元测试工程：T04 起只守住插件中心核心 Feature 的最小壳身份、无宿主服务启动/停止/释放，以及旧 `PluginsPanel`、`PluginsFeatureContext`、`PluginsStringKeys`、旧菜单/命令/工具栏/停靠面板测试的退役迁移。

## 边界（不放什么）

- 不启动真实插件宿主或窗口：插件扫描与真实窗口由冒烟覆盖。
- 不放旧 `PluginsPanel` 三页签刷新、旧 `lyre.plugins.refresh` 命令或旧工具栏/停靠/状态栏附着测试；这些行为已随 T04 退役。
- 不放 T05 新插件中心窗口与内容提供者测试；T05 接管后在此补充。

## 依赖方向

引用被测工程 `ImageLyre.Feature.Plugins`（与它传递的命令、菜单、治理契约）、`xunit.v3` 与 `FluentAssertions`；不再引用旧面板控件、旧附件注册表或旧 IoC 夹具。被 `src/ImageLyre.slnx` 的 `/Tests/` 引用。

## 怎么跑

```powershell
dotnet tests\UnitTest.ImageLyre.Feature.Plugins\bin\Debug\net10.0\UnitTest.ImageLyre.Feature.Plugins.dll
```

## 边界变化时改哪份文档

先改 `docs/design/lukan/DESIGN-0010-插件中心与自检.md` §2/§4 与 `docs/plans/lukan/PLAN-0014-插件中心与自检实施.md` 的 T04/T05，再改 `ImageLyre.Feature.Plugins` README 与本工程用例。
