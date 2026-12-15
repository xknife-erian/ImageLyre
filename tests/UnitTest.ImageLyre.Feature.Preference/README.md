# UnitTest.ImageLyre.Feature.Preference

`ImageLyre.Feature.Preference` 的纯逻辑单元测试：首选项树构建、编辑器种类映射、保存会话与菜单/文案注册。

## 意义

首选项窗口的窗口与控件不做强单测，但支撑它的三块纯逻辑必须可复跑地守住：树按 group 建节点并且只把严格同组的偏好放进右侧页面，编辑器种类按选项板类型固定映射、未知类型降级只读，保存会话把当前页原样交给 `IPreferencesService.MultiModifyPreference` 并在失败时保留编辑值。这三处一旦漂移，症状会出现在窗口之外的模块里（选错页、编辑器选错、保存悄悄丢值），所以本工程把它们钉成断言。

## 边界（不放什么）

- 不放窗口与控件测试：不构造 `PreferenceWindow`、不创建 Avalonia/AtomUI 控件、不启动桌面生命周期；窗口、主题与保存往返由真实启动截图与 TOML 证据补证。
- 不放首选项服务的单测：TOML 往返、原子写与重复键由 `UnitTest.ImageLyre.Module.PreferenceService` 覆盖，本工程只用假服务验证调用契约。
- 不放真实菜单渲染与点击：菜单只验证注册表里的定义与撤销，壳渲染由桌面冒烟覆盖。

## 测试口径

严格先红后绿：先建被测类型的骨架（方法体 `throw new NotImplementedException()`）与用例，运行看真实红，再实现到绿；交付前做改坏验证（把树的同组过滤/排序或编辑器映射的判断改坏，对应用例必须变红，恢复后绿）。

## 依赖方向

引用 `ImageLyre.Feature.Preference`、`ImageLyre.Shell.Menus`、`ImageLyre.Localization` 以及 `xunit.v3`、`xunit.runner.visualstudio`、`Microsoft.NET.Test.Sdk`、`FluentAssertions`。不引用 App、Bootstrap、主题或其他插件工程；被 `src/ImageLyre.slnx` 的 `/Tests/` 引用。

## 怎么跑

构建走 `dotnet build src/ImageLyre.slnx`；跑测试直接执行产出的测试程序集，单跑一个类用 MTP 的过滤参数：

```powershell
dotnet tests\UnitTest.ImageLyre.Feature.Preference\bin\Debug\net10.0\UnitTest.ImageLyre.Feature.Preference.dll
dotnet tests\UnitTest.ImageLyre.Feature.Preference\bin\Debug\net10.0\UnitTest.ImageLyre.Feature.Preference.dll --filter-class *PreferenceTreeBuilderTests
```

`dotnet test` 在本机沙箱里会因为 MTP 的命名管道被拒而握手失败，这不是测试本身的问题。

## 边界变化时改哪份文档

先改 `docs/plans/lukan/PLAN-0007-首选项插件移植.md` 的 T03/T04 与 `ImageLyre.Feature.Preference/README.md` 的「契约与行为」，再改用例；新增编辑器类型或插件编辑器扩展点时同步扩本工程。
