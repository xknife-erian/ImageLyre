# UnitTest.ImageLyre.Shell.Theme

`ImageLyre.Shell.Theme` 的主题偏好存储测试：TOML 读写、原子替换、损坏留档与回落。

## 意义

主题偏好是用户显式选择，读坏了不能拦住启动，写坏了不能把视觉结果说成失败；本工程用真实临时目录守住 `preferences.toml` 的形状、版本、损坏留档与原子写，避免 T05 的切换服务把存储错误当成主题错误。测试只覆盖主题专用偏好，不覆盖全局设置服务。

## 边界

- 只测 `ThemePreferenceState`、`IThemePreferenceStore` 与 `TomlThemePreferenceStore` 的文件行为。
- 不测 `IThemeService` 实现、切换、App 接线与全局首选项；这些属于 T05 或后续全局设置任务。
- 所有读写落在测试临时目录，测试结束删除；不写仓库内 `preferences.toml`，不读环境变量。

## 依赖方向

引用 `ImageLyre.Shell.Theme` 与被测契约 `ImageLyre.Shell.Contracts`；被 `src/ImageLyre.slnx` 的 Tests 分组引用。

## 边界变化

偏好文件形状、版本号、损坏留档命名或原子写策略变化时，先改 `DESIGN-0003` §6.4 与 T04 任务书，再改本工程与被测实现。
