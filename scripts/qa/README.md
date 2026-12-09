# scripts/qa

## 用途

仓库内可复跑的 QA 入口：两份静态检查脚本与两份冒烟脚本。静态脚本只读、不修改文件；冒烟脚本会启动实际宿主。每项结果打印 `PASS`/`FAIL` 并给出原因，任一项失败时退出码为 1。所有脚本都从 `$PSScriptRoot` 反推仓库根，不依赖当前工作目录，也不写死盘符。

## 四份脚本的分工

| 脚本 | 作用 | 关键断言 |
| :--- | :--- | :--- |
| `verify-m1.ps1` | M1 七类静态检查 | 引用方向、机制层词表、通配引用计数、工程 README、平台专属符号、壳契约纯度、Bootstrap 无 UI 引用 |
| `smoke-m1.ps1` | M1 回归与 Feature 注册 | 无界面 `--plugins` 的 Feature 0、About 与 Plugins 注册、桌面 2 个 Feature；菜单展开与中英切换由 `tests/UnitTest.ImageLyre.UI.Headless` 的 headless 测试覆盖 |
| `verify-g2.ps1` | G2 治理静态检查 | 治理契约纯度、治理工程依赖、三份 schema、发行清单与分发项、命令 Id 唯一、面板工程 README/边界 |
| `smoke-g2.ps1` | G2 治理 CLI 与受限模式 | `plugins`/`platform` JSON、`plugins --text`、治理钩子、临时移出 Platform.dll 的受限与恢复 |

`verify-m1` 与 `verify-g2` 都不改文件。`smoke-m1` 与 `smoke-g2` 的桌面启动统一显式传 `--dev`，走进程内启动画面；CLI 命令保持原参数。`smoke-g2` 的受限用例是唯一会临时改名的步骤：把输出目录里的 `ImageLyre.Module.Platform.dll` 改名为 `.bak`，在 `finally` 中恢复；恢复失败同样写 `FAIL` 并以 1 退出。

## 运行顺序与前置

先构建统一入口，再依次跑静态检查、冒烟，避免冒烟读到旧输出：

```powershell
dotnet build src/ImageLyre.slnx --nologo

pwsh scripts/qa/verify-m1.ps1
pwsh scripts/qa/smoke-m1.ps1
pwsh scripts/qa/verify-g2.ps1
pwsh scripts/qa/smoke-g2.ps1
```

`smoke-g2.ps1` 可传配置：

```powershell
pwsh scripts/qa/smoke-g2.ps1 -Configuration Debug
```

## 七类静态检查（verify-m1）

1. **引用方向**：`src/Plugins` 下插件 csproj 不引用 `ImageLyre.Module.*`/`ImageLyre.Feature.*`；三个契约工程不引用 Avalonia、AtomUI、SkiaSharp、`Cangming.*` 或任何插件工程。
2. **词表**：剥离 `//`、`/* */`、`///` 注释后，检索 `ImageLyre.Bootstrap` 与 `ImageLyre.App` 的标识符与字符串字面量，禁止图像、image、ROI、选区、测量、measure、分析、analysis、通道、像素、pixel、TIFF、标尺、校准。
3. **通配引用计数**：`ImageLyre.App.csproj` 按名引用插件为 0，指向 `Plugins` 的通配 `ProjectReference` 恰为 1。
4. **README**：`src` 与 `tests` 下每个含 `*.csproj` 的目录（排除 `src/cangming`）都有 `README.md`。
5. **平台符号**：契约、领域与插件源码不命中 `Microsoft.Win32.Registry`、`DllImport`、`System.Windows.Forms`、盘符字面量与反斜杠拼接。
6. **壳契约纯度**：`ImageLyre.Shell.Contracts.csproj` 只允许唯一一个到 `ImageLyre.Contracts` 的 `ProjectReference`，且没有 `PackageReference`。
7. **Bootstrap 无 UI 引用**：`ImageLyre.Bootstrap.csproj` 的 `ProjectReference` 不含 `ImageLyre.Presentation.*`，`PackageReference` 不含 Avalonia/AtomUI，保证 Host 阶段可脱离 UI 运行。

## 退出码与失败口径

- 退出码 `0`：所有项 PASS。
- 退出码 `1`：至少一项 FAIL，或脚本执行异常。
- `smoke-g2` 的受限用例无论断言是否失败都先恢复 Platform.dll；恢复后额外用 `--plugins` 断言 `lyre.capability.platform` 仍可见。
- `verify-g2` 的命令 Id 用正则近似扫描源码中的 `CommandId:`/`CommandId=` 字面量；重复或缺少 `lyre.plugins.refresh`、`lyre.help.about` 都失败。
- `ponytail`：七类静态检查是 M1 的最小集，G2 之后已扩到治理契约与清单校验；故障样本 `ImageLyre.Module.Broken` 只进 Debug 输出是 M1 约定，G4 装包后由发行清单取代。

## 边界变化时改哪份文档

先改对应计划的检查项与 `DESIGN-0001` 的检查口径，再改脚本头注释、脚本检查函数与本文件；脚本只做验证，不在脚本里修补产品代码。不要写死仓库盘符或当前目录。
