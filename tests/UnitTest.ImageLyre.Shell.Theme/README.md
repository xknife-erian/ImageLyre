# UnitTest.ImageLyre.Shell.Theme

`ImageLyre.Shell.Theme` 的主题偏好存储与主题服务测试：TOML 读写、原子替换、损坏留档与回落，以及串行提交、最后一次意图获胜、失败与持久化。

## 意义

主题偏好是用户显式选择，读坏了不能拦住启动，写坏了不能把视觉结果说成失败；本工程用真实临时目录守住 `preferences.toml` 的形状、版本、损坏留档与原子写，并用 Fake 端口验证 `AtomThemeService` 的串行队列、最后一次意图、`NoOp`/`Failed`/`Committed` 与 `Changed` 时机，避免 T05b 的 AtomUI 适配器把并发或存储错误当成主题错误。测试只覆盖主题专用偏好与服务语义，不覆盖全局设置服务。

## 边界

- 测 `ThemePreferenceState`、`IThemePreferenceStore` 与 `TomlThemePreferenceStore` 的文件行为，`AtomThemeService` 在 Fake `IThemeApplyPort`/`IThemePreferenceStore` 下的服务语义，以及 `AtomUiThemeApplyPort` 在 Fake `IThemeManager` 下的选择拼装与状态映射；端口测试不启动 Avalonia。
- 不测 AtomUI 真实管理器、App 接线、壳菜单、切换入口与全局首选项；这些属于 T05b 的桌面集成或后续全局设置任务。
- 所有读写落在测试临时目录，测试结束删除；不写仓库内 `preferences.toml`，不读环境变量。

## 依赖方向

引用 `ImageLyre.Shell.Theme` 与被测契约 `ImageLyre.Shell.Contracts`；被 `src/ImageLyre.slnx` 的 Tests 分组引用。

## 边界变化

偏好文件形状、版本号、损坏留档命名、原子写策略或服务并发语义变化时，先改 `DESIGN-0003` §6.3/§6.4 与对应任务书，再改本工程与被测实现。
