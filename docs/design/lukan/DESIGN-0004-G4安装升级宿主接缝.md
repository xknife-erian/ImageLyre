# DESIGN-0004：G4 安装升级的宿主接缝

| 版本 | 日期 | 状态 | 作者 | 说明 |
| :--- | :--- | :--- | :--- | :--- |
| 0.1 | 2026-12-09 | 待评审 | lukan | T06 产物：定宿主接缝、安装根、版本区间载体与拒绝点、安装记录投影来源；激活/提交/回滚仍归 cangming `Launch`/`StartAsync`，本设计不重写事务 |
| 0.2 | 2026-12-09 | 待评审 | lukan | 处置机制评审 8 条：明确 `InstallRoot` 只是基根、用 scope 标记发现实际根；启动链走 internal `PrepareStartup`；宿主版本由 App 注入，不引 Bootstrap→App；启用 `plugin.json` 清单文件名；zip 只认根部清单并校验 `v/id/version`；投影失败原因改用治理 JSON、`HasPreviousVersion` 只认正式 previous；`requiresHost` 只做宿主兼容，不冒充 §6.2.2 的插件依赖区间 |
| 0.3 | 2026-12-09 | 待评审 | lukan | 处置第二轮 5 条：实际根发现固定当前库名与 schema=1，旧 schema 显式拒绝而非误认损坏；枚举跳过四类特殊项；manifest 为权威身份、id 必须与 `[Plugin]` 一致；`v` 缺失按 1；`requiresHost` 的 G4 范围切割登记到 `PLAN-0005` |
| 0.4 | 2026-12-09 | 待评审 | lukan | 处置第三轮 4 条：清单 id 覆盖 `[Plugin]` 但不自动判失败，夹具断言一致性；schema 发现改为「存在更高 schema 即拒绝、恰好一个当前 schema 才采用」；标记缺失/损坏只影响投影不阻塞启动；`Stage` 的 `Skipped=true` 单独分支，不误报需重启 |
| 0.5 | 2026-12-09 | 待评审 | lukan | 处置第四轮 2 条：当前 cangming schema=1 时以唯一 `v1` 为准，更高 schema 只作诊断；`Skipped=true` 只表示没有新暂存，是否需重启按投影判断，`StagingDirectory` 为空跳过根校验 |
| 0.6 | 2026-12-09 | 待评审 | lukan | 处置第五轮 2 条：`HasStagedTransaction` 改为按包检查 `.staging/{包名}-*`，空/别包 staged 不污染；`StagingDirectory` 只在非 Skipped 时校验根；schema 绑定加 T07 契约测试（0.1.12.1204→1），发现更高 schema 仍返回 v1 但写安装审计事件 `SchemaOutdated` |
| 0.7 | 2026-12-09 | 待评审 | lukan | 处置第六轮 2 条存疑：schema 契约测试改为反射读 cangming internal `InstallSchema`，不维护手工映射；`Skipped` 分支必须读治理快照判断可运行，投影本身不含运行状态 |
| 0.8 | 2026-12-09 | 待评审 | lukan | 处置第七轮 2 条存疑：`Skipped` 分支用宿主 DI 的同一 `IPluginManager`/`IPluginGovernance` 读实时状态，不用另起 CLI 的 JSON；`SchemaOutdated` 明确为安装审计事件，不进治理诊断码表 |
| 1.0 | 2026-12-09 | 已评审 | lukan | 收口：机制评审八轮，最后两轮无阻断、无应改、无存疑；设计冻结，T07 可开工 |
| 1.1 | 2026-12-10 | 已评审 | lukan | T09 发现 cangming 0.1.12.1204 的 Stage 对三段版本调用 `Version.ToString(4)` 会抛 `ArgumentException`；安装前要求 `plugin.json.version` 为四段（`1.0.0.0`），三段以 `VersionNotFourPart` 拒绝，待 cangming 修复后移除；区间 min/max 仍可三段并在宿主侧规范化 |

## 1 目标与边界

本设计只回答“宿主在哪里接、接什么、读什么、什么时候拒绝”，不实现安装 UI、不实现安装事务、不提供运行期启停。

**做**：安装根配置与重定向；`Stage` 调用入口；安装前版本区间校验；安装记录投影（公开来源）；启动链上的自动激活与结算由 cangming 负责；失败诊断。

**不做**：激活/提交/回滚算法（`PluginPackageInstaller` 已有）；读写 `.records`、`GetActivatedPackages` 等 internal API；运行期禁用/启用（G3）；安装 UI；签名与来源信任（G5）。

## 2 基座事实（cangming 0.1.12.1204）

| 能力 | 公开面 | 本设计如何使用 |
| :--- | :--- | :--- |
| 暂存 | `PluginPackageInstaller.Stage(zipPath, options, packageId?, replace?)` → `PluginStageResult(PackageId, Version, ContentDigest, StagingDirectory, Skipped)` | 宿主唯一主动调用的安装 API；只暂存，不替换当前包 |
| 激活 | `PicoPluginSystem.Launch` → `LoadPlugins` → internal `PrepareStartup`（持安装锁）执行 Recover/Activate；公开 `Activate(scope)`/`Recover(scope)` 是宿主/测试入口，不在启动链上 | 宿主**不调用**；重启后自动发生 |
| 恢复 | 同上，由 `PrepareStartup` 在 `Launch` 内完成 | 宿主**不调用** |
| 提交/回滚 | `PluginPackageInstaller.Commit/Rollback`，由 `DefaultPluginManager.StartAsync` 按启动证据自动结算 | 宿主**不调用**；首次失败记录、第二次仍失败才回滚（`ADR-0023` §5.2） |
| 安装根 | `PicoPluginsOptions.InstallRoot` 只是**基根**；实际 scope root 由 internal `PluginDataPaths.ResolveInstallRoot` 推导为 `{基根}/{app}/{profile}/{hostBuild}/{library}/v{schema}` | 宿主用 scope 标记发现实际根，不猜 library/schema |
| 清单 | `plugin.json`；cangming 在 `PluginManifestFileName` 开启时解析 `id/name/version`，其余原样进 `Raw` | 宿主直接读 zip 与安装目录的 `plugin.json`；Bootstrap 启用清单文件名 |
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
- `InspectInstalled`：只读枚举实际根的一级包目录，返回投影；枚举时明确跳过 `.records`、`.staging`、`*.previous-*` 与 `.cangming-scope.json`，`HasStagedTransaction`/`HasPreviousVersion` 只作独立检查，不参与包目录识别；不读 `.records`/`.staging` 内部格式，不调用 internal API。
- 不提供 `Activate/Commit/Rollback` 方法：激活与结算由下一次启动的 cangming 链完成，宿主暴露它们会诱导第二套事务语义。

### 3.2 安装根

- 默认沿用 cangming 的 `InstallRoot` 推导；宿主只设置 `PicoPluginsOptions.InstallRoot`。
- 可用 `LYRE_PLUGIN_INSTALL_ROOT` 覆盖，用于测试、可移植部署与多实例隔离；值为空时回落默认；改基根不改 app/profile/hostBuild 是允许的，夹具就是这样隔离。
- **实际根发现**：`PluginDataPaths`/`PluginDirectoryList` 是 internal，宿主不能按字面把 `InstallRoot` 当包目录。新增 `PluginInstallPaths.FindScopeRoot(baseRoot, options)`：在基根下按受限深度查找 `.cangming-scope.json`，解析 ADR-0023 §3.5 的 app/profile/hostBuild/library/installSchema 五个字段。当前库名固定为 `Cangming.PicoPlugins`，当前安装 schema 固定为 `1`（`ADR-0023` §3.5，cangming 0.1.12.1204）；当前 cangming `0.1.12.1204` 的安装 schema 是 `1`，`PrepareStartup` 实际扫描的也是 `v1`，因此**以唯一的 `v1` 根为准**；若同时发现 `installSchema > 1` 的同作用域根，只把它写成“检测到更新 schema 或外来根”的诊断，不因此丢弃 `v1`、不改变投影。多个 `v1` 根视为损坏并返回空投影。宿主把当前 schema 常量与 cangming 版本绑定：只有升级到 schema 2 的 cangming 时，才改为选 `v2` 并拒绝 `v1`，那是一次显式迁移，不在本设计里自动切换。绑定不能只靠约定：T07 增加契约测试，**用测试专用反射读取 cangming 的 internal `PluginDataPaths.InstallSchema`**，断言它与宿主常量一致（当前 `0.1.12.1204 → 1`）；测试允许反射读 internal，宿主运行期投影仍不得读。任何 `Cangming.PicoPlugins` 版本变化都先让该测试失败，人工核对 cangming schema 后才更新映射，不维护手工对照表当真相。`FindScopeRoot` 在发现更高 schema marker 而自身常量仍是 1 时，仍返回唯一的 `v1`（与实际扫描根一致），同时写一条安装审计事件 `SchemaOutdated`；真正的分叉由 T07 契约测试在包版本与常量不匹配时失败来拦截，不靠运行期静默丢弃可用根。低版本 schema 根不当作当前根，只记诊断。
- `PluginStageResult.StagingDirectory` 只在 `Skipped=false` 时非空，用于当前进程校验实际根；`Skipped=true` 时为空，跳过根校验。跨重启时只靠 scope 标记发现。
- 标记缺失或损坏时 `FindScopeRoot` 返回空投影并写一条诊断，不抛异常、不阻塞启动；只有经 `Stage` 创建的受管根才保证投影可见，手工复制进安装根的包不在本设计的承诺内（cangming 仍可能扫描到它，但宿主不会据此声称安装成功）。
- 安装根不落部署目录；`Stage` 与扫描都只认实际根。

### 3.3 宿主版本

版本区间比较对象是宿主产品版本，来源由 App/Program 在组合根读取入口程序集版本后**注入** `BootstrapHostBuilder.Build`，Bootstrap 不引用 `ImageLyre.App`（保持 App → Bootstrap 单向）；测试与 CLI 未注入时按 `1.0.0.0` 并在启动日志记一条诊断。不从文件时间、提交号或环境变量猜。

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

cangming 不解释 `lyre` 字段；宿主兼容策略接受从 zip 条目或安装目录直接读到的同一份 `plugin.json` 文本，不要求 cangming 的 `Raw` 作为唯一入口。Bootstrap 在 `Launch` 之前设置 `PicoPluginSettings.PluginManifestFileName = "plugin.json"`，让 Stage 的版本推导与扫描身份读同一份清单；该开关对没有清单的既有插件目录仍回落程序集信息，不改变现有插件身份。`min`/`max` 都是可选的包含边界，缺省表示该侧无界；`lyre` 整体缺失表示不做区间校验（向后兼容），但 `min`/`max` 存在而值非法时整包拒绝，不按“缺省无界”猜。本字段只表达包对宿主的兼容区间，不表达插件之间的依赖版本区间（基线 §6.2.2 的依赖声明另立字段，G4 不覆盖）。

### 4.2 拒绝点

**在 `Stage` 之前**校验，而不是暂存后再删：

1. 宿主直接读 zip **根部**的 `plugin.json` 条目（不落盘；限制条目大小 64 KiB，防 zip bomb；嵌套清单一律拒绝）；
2. 解析 `v/id/name/version` 与 `lyre.requiresHost`；`v` 缺失按 `1`，只有显式 `v != 1` 才拒绝；`id` 为空、`version` 为空或 `plugin.json` 缺失/不可解析一律拒绝（身份与版本是安装前提）；
3. 把 `version` 与 `min`/`max` 规范化为四段 `System.Version`；`min > max`、非法数字、负值都拒绝；**`plugin.json.version` 必须是四段**（`1.0.0.0`），三段会被 cangming `0.1.12.1204` 的 `Version.ToString(4)` 拒绝，宿主在 Stage 前用 `VersionNotFourPart` 明确拒绝并提示补第四段；区间 `min`/`max` 允许三段，仅在宿主侧规范化为四段比较；
4. 宿主版本不在 inclusive 区间内时拒绝，诊断包含包名、包版本、宿主版本、区间与拒绝原因；
5. 全部通过后才调用 cangming `Stage`。

`Stage` 自身失败（zip 损坏、包名非法、摘要冲突、已有未完成事务）由 cangming 抛出，宿主转成同一种诊断结构，不伪造“装好了”。

### 4.3 与 cangming 清单的关系

cangming 的 `PluginPackageManifest` 只保证 `id/name/version`；宿主不复制它的解析器，也不在 cangming 侧加字段。宿主的 `PluginCompatibilityPolicy` 只读同一份 JSON 文本的 `lyre` 节点，不依赖 `Raw` 是否被 cangming 装载。启用 `PluginManifestFileName` 后，`plugin.json` 的 `id/name/version` 是安装包的权威身份并覆盖 `[Plugin]` 的 `PluginInfo`；因此安装包必须让 `plugin.json.id` 与该程序集 `[Plugin]` id 一致；不一致时 cangming 直接用清单 id 覆盖 `[Plugin]` id，`--plugins` 会出现非预期 Id，但不会因此自动判失败——T07/T09 的夹具必须把「两者一致」作为断言，而不是把一致性当成结算逻辑。坏清单的解析失败与 cangming 的“清单坏了按无清单继续”不同——安装是显式动作，坏清单必须拒绝，不能静默放行。

## 5 安装记录投影

### 5.1 公开来源

| 来源 | 提供什么 | 不提供什么 |
| :--- | :--- | :--- |
| `PluginStageResult` | 本次 `Stage` 的包名、版本、摘要、暂存目录、是否 skipped | 跨重启的激活/结算状态 |
| 安装根目录 | 已安装包目录、`plugin.json` 的 id/name/version、`.previous-*` 是否存在、`.staging` 是否有待激活 | 事务状态机、attemptCount、LastOutcome |
| `IPluginManager.Plugins`、治理 `plugins` JSON 与 `IPluginGovernance` | 已装载插件的 Id、状态与失败原因 | 包名到插件的映射（清单 Id 在启用清单后覆盖 `[Plugin]`，两者必须一致；`--plugins` 文本没有失败原因，不能替代治理 JSON） |
| 宿主安装审计日志 | 每次 `Stage` 的请求、校验结果、拒绝原因、耗时 | cangming 内部事务细节 |

### 5.2 投影形状

`InstalledPluginProjection(PackageId, Version, Directory, HasPreviousVersion, HasStagedTransaction)`：

- `PackageId` 取包目录名，`Version` 取该目录 `plugin.json` 的 `version`；
- `HasPreviousVersion` 只匹配 `{包名}.previous-{version}-{guid}`，`previous-failed-*`/`previous-uninstalled-*` 不算；无法可靠区分时字段改名为 `HasPreviousArtifact`，不得声称是回滚窗口；
- `HasStagedTransaction` **按包**检查 `.staging/{包名}-*` 条目，不读取根级 `.staging` 的存在性；空 `.staging` 或别的包的 staged 条目不污染本包。它只提示“该包有未激活的暂存”，是否需重启还要结合治理 `plugins` 的当前运行状态。`IPluginInstallService` 在 `Skipped` 分支必须拿到**同一宿主**的 `IPluginManager` 实例并读其实时 `Plugins`（或先 `IPluginGovernance.Refresh()` 再读快照）；`plugins` JSON 是另起 CLI 宿主的结果，不能用于运行中的服务。服务由宿主 DI 注入 `IPluginManager`/`IPluginGovernance`，与治理面板共享同一实例；不能只凭 `InstalledPluginProjection` 判断“可运行”；
- 不暴露 `attemptCount`、`LastOutcome`、`state`：这些只存在于 cangming 私有记录，本设计禁止读取。需要判断启动失败原因时，用治理 `plugins` JSON 的失败原因、进程日志与安装目录变化组合判断；`--plugins` 只提供状态。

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
        alt Skipped = true
            H-->>U: 没有新的暂存；看该包 HasStagedTransaction 与治理 plugins 当前状态
        else Skipped = false
            H-->>U: 已暂存，需重启激活
        end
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
## 11 评审处置

| 编号 | 来源 | 结论 | 落点 |
| :--- | :--- | :--- | :--- |
| 1 | 机制：`InstallRoot` 是基根，内部 layout 不可见 | 采纳 | 新增 `PluginInstallPaths.FindScopeRoot`，按 `.cangming-scope.json` 的五个字段发现实际根；夹具用临时基根 |
| 2 | 机制：`Launch` 不直接调公开 `Activate/Recover` | 采纳 | §2 改为 `LoadPlugins → PrepareStartup`（internal，持锁），公开 API 只作宿主/测试入口 |
| 3 | 机制：`PluginManifestFileName` 未开启时 `Raw` 不成立 | 采纳 | Bootstrap 在 `Launch` 前设置 `plugin.json`；宿主直接读 zip/目录清单，不依赖未开启的 `Raw` |
| 4 | 机制：`previous-*` 匹配过宽 | 采纳 | 只认 `{包名}.previous-{version}-{guid}`，排除 failed/uninstalled，否则改名 `HasPreviousArtifact` |
| 5 | 机制：`--plugins` 没有失败原因 | 采纳 | 失败原因改用治理 `plugins` JSON/`IPluginGovernance`，`--plugins` 只给状态 |
| 6 | 机制：Bootstrap 读 App 版本会反转依赖 | 采纳 | 版本由 App 注入 Build，Bootstrap 不引用 App |
| 7 | 机制：zip 清单未限定根级/`v` | 采纳 | 只接受 zip 根部 `plugin.json`，校验 `v=1`、非空 id/version 后再做区间 |
| 8 | 机制：`requiresHost` 被误读为 §6.2.2 全量 | 采纳 | 明确只做宿主兼容；插件依赖版本区间另立字段，G4 不覆盖 |
### 11.1 第二轮（5 条：0 阻断、3 应改、2 存疑）

| 编号 | 来源 | 结论 | 落点 |
| :--- | :--- | :--- | :--- |
| 9 | 机制：`FindScopeRoot` 未定义当前 library/schema | 采纳 | 固定当前库名 `Cangming.PicoPlugins`、schema `1`；旧 schema 返回空投影并提示显式迁移，不判“损坏”也不误接旧根 |
| 10 | 机制：枚举未排除特殊目录 | 采纳 | 只枚举实际根一级包目录，跳过 `.records`、`.staging`、`*.previous-*`、`.cangming-scope.json` |
| 11 | 机制：清单身份与 `Raw` 说法矛盾 | 采纳 | 启用清单后 `plugin.json.id/name/version` 覆盖 `[Plugin]`，安装包必须让 id 与 `[Plugin]` 一致；兼容策略直接读 zip/目录 JSON，不以 `Raw` 为唯一入口 |
| 12 | 机制：`v` 缺失被误拒 | 采纳 | `v` 缺失按 `1`，只有显式 `v != 1` 拒绝；夹具覆盖缺失 `v` 用例 |
| 13 | 机制：G4 范围切割未登记 | 采纳 | `PLAN-0005` 范围外登记“G4 只做宿主兼容，插件依赖版本区间另立” |
### 11.2 第三轮（4 条：0 阻断、2 应改、2 存疑）

| 编号 | 来源 | 结论 | 落点 |
| :--- | :--- | :--- | :--- |
| 14 | 机制：清单 id 不一致不会自动失败 | 采纳 | 改为「清单 id 覆盖 `[Plugin]`，不一致导致 `--plugins` 出现非预期 Id，但不自动判失败」，T07/T09 夹具断言一致 |
| 15 | 机制：schema 并存时仍会返回 v1 | 采纳 | 先收集所有 marker：存在更高 schema 即空投影 + 迁移提示；恰好一个当前 schema 才采用；多个当前 schema 视为损坏 |
| 16 | 机制：标记缺失/损坏时 cangming 仍可能扫描 | 采纳 | 明确只保证 `Stage` 创建的受管根投影可见；标记缺失/损坏只空投影 + 诊断，不阻塞启动 |
| 17 | 机制：`Stage` 的 `Skipped` 未分支 | 采纳 | `Skipped=true` 只表示“没有新的暂存”，不直接等于“无需重启”；`StagingDirectory` 为空时跳过实际根校验，是否需重启由 `InspectInstalled` 的 `HasStagedTransaction`、当前版本与治理状态判断；只有确认没有待激活 staged 且当前版本可运行，才提示“无需重启” |
### 11.3 第四轮（2 条：0 阻断、2 应改）

| 编号 | 来源 | 结论 | 落点 |
| :--- | :--- | :--- | :--- |
| 18 | 机制：更高 schema 导致丢弃正在使用的 `v1` | 采纳 | 当前 schema=1 时以唯一 `v1` 为准，更高 schema 只记“更新 schema/外来根”诊断；只有 cangming 升到 schema 2 才显式迁移 |
| 19 | 机制：`Skipped=true` 不等于无需重启 | 采纳 | `Skipped` 只表示没有新暂存；`StagingDirectory` 为空跳过根校验，重启判断交给投影；确认无 staged 且版本可运行才提示无需重启 |
### 11.4 第五轮（2 条：0 阻断、1 应改、1 存疑）

| 编号 | 来源 | 结论 | 落点 |
| :--- | :--- | :--- | :--- |
| 20 | 机制：根级 `.staging` 会污染逐包投影 | 采纳 | `HasStagedTransaction` 按包检查 `.staging/{包名}-*`；空 `.staging` 或别包条目不参与本包；`Skipped` 的重启判断结合治理状态 |
| 21 | 机制：schema 常量只靠人工约定会分叉 | 采纳 | T07 契约测试断言 cangming 包版本与宿主 schema 常量映射（当前 0.1.12.1204→1）；发现更高 schema 仍返回 v1 并写安装审计事件 `SchemaOutdated`，测试在包升级未改常量时失败 |
### 11.5 第六轮（2 条：0 阻断、0 应改、2 存疑）

| 编号 | 来源 | 结论 | 落点 |
| :--- | :--- | :--- | :--- |
| 22 | 机制：schema 契约测试仍是手工映射 | 采纳 | T07 测试用反射读 cangming internal `PluginDataPaths.InstallSchema` 与宿主常量比较；宿主投影仍禁读 internal；版本变化先让测试失败再人工核对 |
| 23 | 机制：`Skipped` 只看投影无法判断可运行 | 采纳 | `IPluginInstallService` 在 `Skipped` 分支读治理 `plugins` 快照；提示改为看 `HasStagedTransaction` + 治理状态，不只看投影 |
### 11.6 第七轮（2 条：0 阻断、0 应改、2 存疑）

| 编号 | 来源 | 结论 | 落点 |
| :--- | :--- | :--- | :--- |
| 24 | 机制：`Skipped` 分支快照可能过期，`plugins` JSON 是另起宿主 | 采纳 | 服务由宿主 DI 注入同一 `IPluginManager`/`IPluginGovernance`，读实时 `Plugins` 或先 `Refresh()`；CLI JSON 只作诊断 |
| 25 | 机制：`SchemaOutdated` 未说明是否进治理诊断 | 采纳 | 明确为 `ImageLyre.Bootstrap.Installing` 的安装审计事件，不进入治理快照；不新增 `GovernanceDiagnostic` 码 |