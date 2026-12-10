# ImageLyre.Module.TestInstall

## 意义

G4 安装生命周期的测试专用插件夹具。它以 `[Plugin(id: "lyre.test.install", name: "安装夹具")]` 出现在 `--plugins` 清单里，供 `tests/UnitTest.ImageLyre.Bootstrap/Installing/G4InstallLifecycleTests` 用真实 zip 包走通「安装 → 重启激活 → 升级 → 降级 → 两次失败自动回滚」。

正常启动返回成功；当程序集同目录存在 `fail.marker` 时，`StartServiceAsync` 返回 `false`（不是抛异常），让 cangming 把插件置为 `Failed`，从而驱动自动回滚的两次失败路径。包构造器在 zip 根部写 `plugin.json`、入口 DLL `ImageLyre.Module.TestInstall.dll` 与可选的 `fail.marker`。

## 边界（不放什么）

- 不放产品能力、契约实现、UI 或本地化：只覆盖 `BasePicoModule` 的启动返回值。
- 不放安装逻辑：`Stage`、激活、提交与回滚都在宿主与 cangming 的既有权责内，测试代码不调用 `Commit`/`Rollback`。
- 不进 `src/`、不进 `src/ImageLyre.slnx`、不进发行输出：只被测试工程以 `ProjectReference` 构建，`IsPackable=false`。
- 版本矩阵固定为 v1/v2/v3；包内容差异由测试的包构造器决定，本工程只产出一份程序集。

## 依赖方向

只引用 `Cangming.PicoPlugins`（`BasePicoModule` 与 `[Plugin]`），不引用任何 `ImageLyre.*` 工程。由 `tests/UnitTest.ImageLyre.Bootstrap/UnitTest.ImageLyre.Bootstrap.csproj` 的 `ProjectReference` 引入构建与测试输出；不被生产工程引用。

## 怎么跑

测试由 `UnitTest.ImageLyre.Bootstrap` 驱动：

```powershell
dotnet build tests\UnitTest.ImageLyre.Bootstrap\UnitTest.ImageLyre.Bootstrap.csproj
dotnet tests\UnitTest.ImageLyre.Bootstrap\bin\Debug\net10.0\UnitTest.ImageLyre.Bootstrap.dll -class "ImageLyre.Bootstrap.Tests.Installing.G4InstallLifecycleTests"
```

## 版本格式与 cangming 约束

包构造器把 `1.0.0`/`2.0.0`/`3.0.0` 规范化为四段写入 `plugin.json`（`1.0.0.0` 等）。原因是 cangming `0.1.12.1204` 的 `ResolvePackageVersion` 用 `Version.ToString(4)` 落安装键，三段版本会抛 `ArgumentException`。这是 cangming 的已知约束；若后续 cangming 支持三段落键，包构造器恢复原样透传并同步本文件。

## 边界变化时改哪份文档

先改 `docs/design/lukan/DESIGN-0004-G4安装升级宿主接缝.md` §4 与 `docs/plans/lukan/PLAN-0005-架构第一期-基础能力.md` T09，再改本文件与 `G4LifecycleScope.cs` 的包构造规则。
