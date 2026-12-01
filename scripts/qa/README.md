# scripts/qa

## 用途

仓库内可复跑的 QA 入口：两份静态检查脚本与两份冒烟脚本。静态脚本只读、不修改文件；冒烟脚本会启动实际宿主。每项结果打印 `PASS`/`FAIL`，任一项失败时退出码为 1。

## 四份脚本的分工

| 脚本 | 作用 | 关键断言 |
| :--- | :--- | :--- |
| `verify-m1.ps1` | M1 六类静态检查 | 引用方向、机制层词表、通配引用计数、工程 README、平台专属符号、壳契约纯度 |
| `smoke-m1.ps1` | M1 回归与语言/菜单 | 无界面 `--plugins` 的 Feature 0、桌面菜单展开、en-US/zh-CN 切换、About 与 Plugins 注册、桌面 2 个 Feature |
| `verify-g2.ps1` | G2 治理静态检查 | 治理契约纯度、治理工程依赖、三份 schema、发行清单、命令 Id 唯一、面板工程 README/边界 |
| `smoke-g2.ps1` | G2 治理 CLI 与受限模式 | `plugins`/`platform` JSON、`plugins --text`、治理钩子、临时移出 Platform.dll 的受限与恢复 |

`verify-m1` 与 `verify-g2` 都不改文件。`smoke-g2` 的受限用例是唯一会临时改名的步骤：把输出目录里的 `ImageLyre.Module.Platform.dll` 改名为 `.bak`，在 `finally` 中恢复；恢复失败也会写 FAIL 并以 1 退出。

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

所有脚本都从 `$PSScriptRoot` 反推仓库根，不依赖当前工作目录，也不在脚本里写死盘符。

## 退出码与失败口径

- 退出码 `0`：所有项 PASS。
- 退出码 `1`：至少一项 FAIL，或脚本执行异常。
- `smoke-g2` 的受限用例无论断言是否失败都先恢复 Platform.dll；恢复后额外用 `--plugins` 断言 `lyre.capability.platform` 仍可见。
- `verify-g2` 的命令 Id 用正则近似扫描源码中的 `CommandId:`/`CommandId=` 字面量；重复或缺少 `lyre.plugins.refresh`、`lyre.help.about` 都失败。

## 边界变化时改哪份文档

先改 `docs/plans/lukan/PLAN-0002-G2-只读治理.md` 的 T12 与对应 design 检查项，再改脚本头注释、脚本检查函数与本文件；脚本只做验证，不在脚本里修补产品代码。不要写死仓库盘符或当前目录。
