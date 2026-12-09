# DESIGN-0004：G4 安装升级的宿主接缝

| 版本 | 日期 | 状态 | 作者 | 说明 |
| :--- | :--- | :--- | :--- | :--- |
| 0.1 | 2026-12-09 | 待评审 | lukan | T06 产物：定宿主接缝、安装根、版本区间载体与拒绝点、安装记录投影来源；激活/提交/回滚仍归 cangming `Launch`/`StartAsync`，本设计不重写事务 |

## 1 目标与边界

本设计只回答“宿主在哪里接、接什么、读什么、什么时候拒绝”，不实现安装 UI、不实现安装事务、不提供运行期启停。

**做**：安装根配置与重定向；`Stage` 调用入口；安装前版本区间校验；安装记录投影（公开来源）；启动链上的自动激活与结算由 cangming 负责；失败诊断。

**不做**：激活/提交/回滚算法（`PluginPackageInstaller` 已有）；读写 `.records`、`GetActivatedPackages` 等 internal API；运行期禁用/启用（G3）；安装 UI；签名与来源信任（G5）。

## 2 基座事实（cangming 0.1.12.1204）

| 能力 | 公开面 | 本设计如何使用 |
| :--- | :--- | :--- |
| 暂存 | `PluginPackageInstaller.Stage(zipPath, options, packageId?, replace?)` → `PluginStageResult(PackageId, Version, ContentDigest, StagingDirectory, Skipped)` | 宿主唯一主动调用的安装 API；只暂存，不替换当前包 |
| 激活 | `PluginPackageInstaller.Activate(scope)`，由 `PicoPluginSystem.Launch` 在扫描前自动调用 | 宿主**不调用**；重启后自动发生 |
| 恢复 | `PluginPackageInstaller.Recover(scope)`，由 `Launch` 自动调用 | 宿主**不调用** |
| 提交/回滚 | `PluginPackageInstaller.Commit/Rollback`，由 `DefaultPluginManager.StartAsync` 按启动证据自动结算 | 宿主**不调用**；首次失败记录、第二次仍失败才回滚（`ADR-0023` §5.2） |
| 安装根 | `PicoPluginsOptions.InstallRoot`；缺省 `{UserDataRoot}/.cangming/plugin/installed/{app}/{profile}/{hostBuild}/…` | 由宿主按作用域设置；可环境变量重定向 |
| 清单 | `plugin.json`，cangming 只解释 `id/name/version`，其余原样进 `Raw` | 版本区间放在 `Raw` 的扩展字段，宿主自读 |
| 安装锁 | 安装根级文件锁；激活与扫描期间同一根不允许第二个安装事务 | 宿主不在启动链里并发 `Stage`；安装请求串行 |

## 3 宿主接缝

### 3.1 服务形状

在 `ImageLyre.Bootstrap` 增加 `IPluginInstallService`（宿主内部接缝，不进 `Contracts`，因为它是安装编排而不是跨插件契约）：

```csharp
public interface IPluginInstallService
{
    PluginStageOutcome Stage(string zipPath);
    IReadOnlyList<InstalledPluginProjection> InspectInstalled();
}
```

- `Stage`：校验包清单与版本区间 → 调 cangming `Stage` → 把结果写进宿主安装审计日志并返回。
- `InspectInstalled`：只读枚举安装根，返回投影；不读 `.records`、不读 `.staging` 内部记录、不调用 internal API。
- 不提供 `Activate/Commit/Rollback` 方法：激活与结算由下一次启动的 cangming 链完成，宿主暴露它们会诱导第二套事务语义。

### 3.2 安装根

- 默认沿用 cangming 的 `InstallRoot` 推导；宿主只设置 `PicoPluginsOptions.InstallRoot`。
- 可用 `LYRE_PLUGIN_INSTALL_ROOT` 覆盖，用于测试、可移植部署与多实例隔离；值为空时回落默认。
- 安装根必须与数据作用域同源（同一 app/profile/hostBuild），不允许只改安装根不改作用域。
- 安装根不落部署目录；`Stage` 与扫描都只认该根。

### 3.3 宿主版本

版本区间比较对象是宿主产品版本，来源固定为 `ImageLyre.App` 的程序集版本（当前 `1.0.0.0`），由 Bootstrap 在构建选项时读取一次并冻结；不从文件时间、提交号或环境变量猜。若程序集版本缺失，按 `1.0.0.0` 处理并在启动日志记一条诊断。

## 4 版本区间

### 4.1 载体

`plugin.json` 增加宿主扩展字段，格式固定为：

```json
{
  "id": "lyre.capability.example",
  "name": "示例能力",
  "version": "1.2.0",
  "lyre": {
    "requiresHost": {
      "min": "1.0.0",
      "max": "2.0.0"
    }
  }
}
```

cangming 不解释 `lyre`，它进 `Raw`；宿主解析 `Raw`，不要求 cangming 改清单模型。`min`/`max` 都是可选的包含边界，缺省表示该侧无界；`lyre` 整体缺失表示不做区间校验（向后兼容），但 `min`/`max` 存在而值非法时整包拒绝，不按“缺省无界”猜。

### 4.2 拒绝点

**在 `Stage` 之前**校验，而不是暂存后再删：

1. 宿主直接读 zip 的 `plugin.json` 条目（不落盘、不引入解压库；限制条目大小 64 KiB，防 zip bomb）；
2. 解析 `id/name/version` 与 `lyre.requiresHost`；`plugin.json` 缺失或无法解析一律拒绝（身份与版本是安装前提）；
3. 把 `version` 与 `min`/`max` 规范化为四段 `System.Version`；`min > max`、非法数字、负值都拒绝；
4. 宿主版本不在 inclusive 区间内时拒绝，诊断包含包名、包版本、宿主版本、区间与拒绝原因；
5. 全部通过后才调用 cangming `Stage`。

`Stage` 自身失败（zip 损坏、包名非法、摘要冲突、已有未完成事务）由 cangming 抛出，宿主转成同一种诊断结构，不伪造“装好了”。

### 4.3 与 cangming 清单的关系

cangming 的 `PluginPackageManifest` 只保证 `id/name/version`；宿主不复制它的解析器，也不在 cangming 侧加字段。宿主的 `PluginCompatibilityPolicy` 只读 `Raw` 的 `lyre` 节点，解析失败与 cangming 的“清单坏了按无清单继续”不同——安装是显式动作，坏清单必须拒绝，不能静默放行。

## 5 安装记录投影

### 5.1 公开来源

| 来源 | 提供什么 | 不提供什么 |
| :--- | :--- | :--- |
| `PluginStageResult` | 本次 `Stage` 的包名、版本、摘要、暂存目录、是否 skipped | 跨重启的激活/结算状态 |
| 安装根目录 | 已安装包目录、`plugin.json` 的 id/name/version、`.previous-*` 是否存在、`.staging` 是否有待激活 | 事务状态机、attemptCount、LastOutcome |
| `IPluginManager.Plugins` 与 `--plugins` | 已装载插件的 Id、状态、失败原因 | 包名到插件的映射（清单 Id 与插件 Id 不是同一概念） |
| 宿主安装审计日志 | 每次 `Stage` 的请求、校验结果、拒绝原因、耗时 | cangming 内部事务细节 |

### 5.2 投影形状

`InstalledPluginProjection(PackageId, Version, Directory, HasPreviousVersion, HasStagedTransaction)`：

- `PackageId` 取包目录名，`Version` 取该目录 `plugin.json` 的 `version`；
- `HasPreviousVersion` 表示存在 `{包名}.previous-*`，只作为“有回滚窗口”的提示，不声称当前版本已提交；
- `HasStagedTransaction` 表示安装根下有 `.staging` 待激活目录，提示“需要重启”；
- 不暴露 `attemptCount`、`LastOutcome`、`state`：这些只存在于 cangming 私有记录，本设计禁止读取。需要判断启动失败时，用 `--plugins` 的插件状态、进程日志与安装目录变化组合判断。

### 5.3 诊断

安装相关日志统一由宿主 `ImageLyre.Bootstrap.Installing` 分类写 NLog：包名、版本、摘要、校验结果、拒绝原因、耗时、是否需要重启。安装失败不阻断启动；启动激活失败由 cangming 记录，宿主只读投影与插件状态，不猜事务阶段。

## 6 启动链与安装时序

```mermaid
sequenceDiagram
    participant U as 调用方（测试/未来的安装 UI）
    participant H as IPluginInstallService
    participant C as cangming Stage
    participant L as PicoPluginSystem.Launch
    participant M as DefaultPluginManager.StartAsync
    U->>H: Stage(zip)
    H->>H: 读 plugin.json + 校验版本区间
    alt 校验失败
        H-->>U: 拒绝（包名/版本/宿主版本/原因）
    else 通过
        H->>C: Stage(zip, options)
        C-->>H: PluginStageResult
        H-->>U: 已暂存，需重启激活
    end
    Note over U: 下次进程启动
    L->>L: 取得安装锁 → Recover → Activate → 扫描
    M->>M: 按启动证据 Commit / 首次失败记录 / 第二次失败 Rollback
    H->>H: InspectInstalled 读安装根投影（不读 .records）
```

关键约束：

- 安装后必须重启才激活；宿主不提供“运行期替换当前包”。
- 启动链里宿主不调用 `Activate/Commit/Rollback`，也不持有安装锁。
- 一次只允许一个 `Stage` 请求；并发请求由宿主串行化或直接拒绝，不靠 cangming 的锁抛异常当流程。
- 两次失败自动回滚的证据由公开目录变化与 `--plugins` 状态组成：两次启动后当前版本从 v3 回到 v2、第三次 v2 Running；宿主不读 `attemptCount`。

## 7 验收映射

| 计划判据 | 本设计的落点 |
| :--- | :--- |
| T07 契约与夹具 | `IPluginInstallService`、`PluginCompatibilityPolicy`、`InstalledPluginProjection`；v1/v2/v3 夹具按 §4.1 写 `plugin.json` |
| T08 启动链接入 | 设置 `InstallRoot`、注册服务、启动后 `InspectInstalled` 审计；不实现事务 |
| T09 装升降低回滚 | `Stage` + 重启路径；降级按 §4.2 区间放行/拒绝；自动回滚只验证两次启动后的目录与 `--plugins` |
| D 诊断 | §5.3 的安装审计日志 + 公开投影 |

## 8 备选方案

| 方案 | 结论 | 理由 |
| :--- | :--- | :--- |
| 宿主自己实现 Stage/Activate/Commit/Rollback | 否决 | cangming 已有事务，重写会分叉语义与锁 |
| 读 `.records` 做安装状态投影 | 否决 | 私有格式，升级即碎；计划明确禁止 |
| 把版本区间放进宿主 `release.manifest.json` | 否决 | 那是宿主随附文件，不能承载第三方包的兼容区间 |
| 用 `plugin.json` 顶层 `requires` 而不加 `lyre` 命名空间 | 否决 | 与未来基座字段冲突风险高；`lyre` 命名空间归本产品 |
| 暂存后再校验区间、失败就删暂存 | 否决 | 会留下待解析事务或需要私有清理，拒绝点必须前置 |
| 安装后运行期热替换 | 否决 | 与 `ADR-0023` 的“下次启动激活”相冲突，G3 前也没有槽位撤销 |

## 9 未决项

1. 宿主版本是否要从 `1.0.0.0` 改为独立的产品版本文件：当前按程序集版本，等版本发布策略定稿后再改，不在本设计里引入第二套版本源。
2. 安装入口是否对外暴露 CLI 命令：本期只到 `IPluginInstallService`，CLI 入口留给安装 UI 或 G4 后续批次；若 T09 需要命令行 e2e，可加一个只读诊断命令，不改变本设计的拒绝点。
3. 签名与来源信任：G5 范围；本设计只校验清单与版本区间，不声称包可信。

## 10 变更条件

出现以下任一情况时先改本设计，再改代码：cangming 把安装根或 `plugin.json` 形状改为不兼容；宿主版本来源变化；需要运行期激活；需要读取私有记录来满足验收。任何“先读 `.records` 再补设计”的做法一律否决。
