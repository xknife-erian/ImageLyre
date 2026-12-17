# UnitTest.ImageLyre.Feature.Preference

`ImageLyre.Feature.Preference` 的单元测试：首选项树构建、编辑器种类映射、保存会话、`lyre.tools.preferences` 命令注册与菜单 `CommandId` 化、命令描述符中英文旧名关键词、`Ctrl+,` 默认快捷键，以及 T07 的 `Lazy<IPreferencesService>` 迁移、启动失败回滚与窗口生命周期。

## 意义

首选项窗口的树、编辑器映射与保存会话必须可复跑地守住：树按 group 建节点并且只把严格同组的偏好放进右侧页面，编辑器种类按选项板类型固定映射、未知类型降级只读，保存会话把当前页原样交给 `IPreferencesService.MultiModifyPreference` 并在失败时保留编辑值。这三处一旦漂移，症状会出现在窗口之外的模块里（选错页、编辑器选错、保存悄悄丢值）。T07 起，窗口与保存会话只持有 `Lazy<IPreferencesService>` 访问器，停止时在 UI 线程关闭窗口，`OnDispose` 不触碰 UI。

## 边界（不放什么）

- 不放真实首选项服务实现：TOML 往返、原子写与重复键由 `UnitTest.ImageLyre.Module.PreferenceService` 覆盖，本工程只用假服务验证调用契约。
- 窗口生命周期用例在 headless 会话中创建真实 `PreferenceWindow`，只验证打开、停止关闭、非 UI 线程停止与释放语义，不做截图、主题或像素断言。
- 不放真实菜单渲染与点击：菜单只验证注册表里的定义、`CommandId` 与撤销，命令通过手写假命令注册表验证注册/描述符/执行路径，壳渲染由桌面冒烟覆盖。
- 不启动真实插件宿主，也不读写用户目录。

## 测试口径

纯逻辑用例沿用先建骨架再实现到绿的特征化口径；T07 的生命周期、回滚与 Lazy 形态用例先红后绿。交付前做改坏验证（把 `Lazy` 改回值缓存、把窗口关闭移回 `OnDispose`、去掉启动回滚，对应用例必须变红，恢复后绿）。

## 依赖方向

引用 `ImageLyre.Feature.Preference`、`ImageLyre.Shell.Menus`、`ImageLyre.Localization`，并复用 `UnitTest.ImageLyre.UI.Headless` 的 headless 会话夹具，以及 `xunit.v3`、`xunit.runner.visualstudio`、`Microsoft.NET.Test.Sdk`、`FluentAssertions`。不直接引用 App、Bootstrap、主题实现或其他插件工程，headless 夹具的传递依赖只用于无窗口会话；被 `src/ImageLyre.slnx` 的 `/Tests/` 引用。

## 怎么跑

构建走 `dotnet build src/ImageLyre.slnx`；跑测试直接执行产出的测试程序集：

```powershell
dotnet tests\UnitTest.ImageLyre.Feature.Preference\bin\Debug\net10.0\UnitTest.ImageLyre.Feature.Preference.dll
```

`dotnet test` 在本机沙箱里会因为 MTP 的命名管道被拒而握手失败，这不是测试本身的问题。

## 边界变化时改哪份文档

先改 `docs/plans/lukan/PLAN-0007-首选项插件移植.md` 的 T03/T04、`docs/design/lukan/DESIGN-0005-插件形态与依赖约定.md` §2.1/§2.4/§4/§6 与 `ImageLyre.Feature.Preference/README.md` 的「契约与行为」，再改用例；新增编辑器类型或插件编辑器扩展点时同步扩本工程。
