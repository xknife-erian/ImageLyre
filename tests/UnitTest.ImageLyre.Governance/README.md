# UnitTest.ImageLyre.Governance

`ImageLyre.Governance` 的纯单测工程：直接构造内部 `PluginDescriptor` 与 `PluginGovernanceBuilder`，不启动宿主、不加载插件，验证空快照、Broken 失败原因、状态/来源映射、三类依赖边、缺失与重复提供方、依赖环、分级边界、清单读取、受限模式，以及 `GovernancePanelModelBuilder` 的插件行、依赖树缩进/缺重标记、五项运行读数与受限提示。

## 意义

把 G2 治理层的可判定行为从 UI 与 Bootstrap 中剥离出来：builder 只接受纯描述，测试因此不依赖真实插件管理器；清单读取器用临时文件验证缺失、非法与合法三种路径。

## 边界（不放什么）

- 不启动 Bootstrap、不创建窗口、不加载插件；治理实例与宿主接线由 T06 及后续冒烟验证。
- 不测控件布局；面板控件属 `ImageLyre.Feature.Plugins`，由 B3 的冒烟覆盖；本工程只测它消费的只读模型。
- 不测文件系统持久性；清单读取用临时文件，结束即删除。
- 不复制契约 DTO 的字段实现；测试只断言治理层产出的公开/内部数据形状。

## 依赖方向

引用 `ImageLyre.Governance`、`ImageLyre.Contracts`、`xunit.v3`、`xunit.runner.visualstudio`、`Microsoft.NET.Test.Sdk` 与 `FluentAssertions`。不引用 App、Bootstrap、Avalonia、AtomUI 或任何插件工程。

## 怎么跑

```powershell
dotnet tests\UnitTest.ImageLyre.Governance\bin\Debug\net10.0\UnitTest.ImageLyre.Governance.dll
```

本机 `dotnet test` 走 MTP 管道会被拒，直接运行程序集；runner 由根 `global.json` 指定。

## 边界变化时改哪份文档

先改 `docs/design/lukan/DESIGN-0001-M1-插件骨架.md` §5.8–§5.11、`docs/plans/lukan/PLAN-0002-G2-只读治理.md` T01–T11 与 `ImageLyre.Governance` README，再改本文件与测试。
