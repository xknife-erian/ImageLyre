# 2026-12-10 工作小结

| 项目 | 内容 |
| :--- | :--- |
| 日期 | 2026-12-10 |
| 记录人 | lukan |
| 当日主线 | 收口架构第一期（G4 安装升级、G5/G3 前置、发布形态），并把主题线从需求分析推进到 T02；Welcome 背景图作为插单完成 |
| 基准 | 分支 `dev`，起点提交 `35d9c42`，业务终点 `76ccf65`（收尾快照自身不写）；build 0 警告 0 错误；十套 170 项与四份 QA 由执行记录转引，收工复核 build 0/0、Bootstrap 63 项通过 |

说明：`docs/spec/workgroup-binding.md` 仍不存在，分支、身份与构建命令按实际发现值执行（`lukan` / `lukan@xknife.net` / `dotnet build src/ImageLyre.slnx`），属「发现值，未绑定」。远端 `origin/dev` 的 ref 为 `001fa87`，当日与后续本地提交均未推送。

## 完成事项

### A 架构第一期收口（PLAN-0005）

1. T07 安装路径、清单/区间校验、`Stage` 服务与公开投影落地（`94eb7f2`），20 条契约测试；T08 接入 `InstallRoot`、`plugin.json`、HostVersion、服务注册与 `host.install.audit`（`a0b1e08`）。
2. T09 用真实夹具插件包走通装 v1、升 v2、降 v1、v3 两次失败自动回滚到 v2、`HostOutOfRange` 拒绝（`2512038`）；T09b 发现 cangming 三段版本缺陷，改为 Stage 前 `VersionNotFourPart` 明确拒绝（`8389588`）。
3. T12 完成 G3 前置侦察（`2026-12-10-G3槽位撤销前置侦察.md`），确认 cangming 0.1.12.1204 无槽位撤销 v2；T14 完成发布形态结论（`2026-12-10-发布形态结论.md`），R2R 继续、SC/单文件/裁剪正式关闭。
4. T10 以 `ADR-0009` 裁决 G5 第一期不做进程外沙箱，M2 或首次第三方插件需求时重评；T11 因「不做」不立项，T13 因 cangming v2 未发布不立项。
5. T15 按作者口径转为自行处理并移出本期；T16 完成 A–F/H 取证，G 顺延；`PLAN-0005` 置 1.13 已完成（`804a1c4`）。

### B 主题线（PLAN-0003）

1. 产出 `2026-12-10-主题线需求分析.md`：拆解 CORE-10/THEME-001/002/004/IX-11 与 `DESIGN-0003` 的对应、现状差距、七项待拍板与第一期范围。
2. 作者拍板七项后，`DESIGN-0003` 升 1.0→1.1：画布底随明暗、未显式选择跟随系统；焦点先让步四面 1px；字重 T2 再定；密度归布局；取值源锁定 `2026-11-20-appearance`；暗色输入底先同面板；契约先白名单。
3. `PLAN-0003` 经机制/交付两轮循环评审，从 0.1 升到 1.0「已评审」（`32c3223`）；期间补了壳 C# 颜色清理、切换入口、`FollowSystemAppearance`、Shadcn 对照、首帧时间戳、采样配置与截图证据链。
4. T01 主题骨架完成（`ce941e4`）：新建 `ImageLyre.Shell.Theme`，`Lyre.theme.xml` 骨架、`AtomUIThemeDefinition`、`WithInitialTheme` 与 `theme.commit`；亮/暗首帧有 PrintWindow 像素证据，改坏 `WithInitialTheme` 能被分类器抓出默认白帧；十套 170 项与四份 QA 未回退。
5. T02 映射交付（`76ccf65`）：§5.1–§5.3 Token、`LyreCanvasPalette`、`theme-sampling.json`；Shadcn 对照结论维持 Ant Design；字重二选一选 400（中文 600 回退接近 700，已写 README 偏差）。

### C Welcome 插单

1. 生成并提交背景图资产（`0686f06`），窗口从 360×180 改为 640×400，加图片背景、底部渐变遮罩与深色失败态控件（`e2b017c`）。
2. 作者反馈只看到黑色后，调亮背景到平均亮度约 38/255（`228f466`、`cf67293`），遮罩从 `0%→40%→85%` 减到 `0%→22%→69%`（`eda243b`）；结构探针确认 640×400、`Image.Source` 非空、资源 91,482 字节；当前仍待作者实际观感确认。

### D 构建与门禁

- 全量 `dotnet build src/ImageLyre.slnx`：0 警告 0 错误。
- 十套测试 170 项全绿；`verify-m1` 7、`verify-g2` 6、`smoke-m1` 5、`smoke-g2` 6 由执行记录转引。
- 主题 T01/T02 的证据在 gitignore 的 `artifacts/theme-t01/`、`artifacts/theme-t02/`，未入库。

## 进行中

- **T02 待处置**：暗色 `ColorPrimary` 运行时为 `#926B36`，设计值为 `#D89A4A`。当前假设是暗色 `<When>` 里的 `ColorPrimary` 覆盖没有带 `Locked="true"`，而基础段是锁定的；明天先验证该假设，再决定「补 Locked」「接受推导值并回写设计」或「设计给等效种子」，不能悄悄让主题文件与设计表不一致。
- T03（壳控件与硬编码颜色清理）未开；窗口/菜单/状态栏仍用 `ColorBgContainer`，视口未接 `LyreCanvasPalette`，`ToolbarSlotPanel` 的蓝/橙字面量与 `ShellWindow` 的 `Brushes.LightGray` 仍在。

## 阻塞

1. **暗色 `ColorPrimary` 决策**：属缺决策，需在 T02 的采样差异上拍板；未拍板前 T02 不能算闭合，T03 不启动。
2. **AtomUI 授权归档**：作者 2026-12-10 起自行处理，移出 `PLAN-0005`，不阻塞本期。
3. **G3 运行期收敛**：cangming 槽位撤销 v2 未发布，只能等；**G5**：按 `ADR-0009` 不做，M2 或第三方插件需求时重评。

## 次日计划

1. 先验证 T02 的暗色 `ColorPrimary` 假设：给暗色 `<When>` 的 `ColorPrimary` 加 `Locked="true"`，构建后用 PrintWindow/Token 探针确认是否为 `#D89A4A`。
2. 若假设成立且采样通过，闭合 T02 并更新 `PLAN-0003`；若不成立，按「接受 `#926B36` 并回写设计」「设计给等效种子」二选一拍板，登记偏差后再闭合。
3. T02 闭合后才开 T03：清壳 C# 颜色字面量、视口接 `LyreCanvasPalette`、窗口/菜单/状态栏改用 `ColorBgLayout`，并复测 `theme-sampling.json` 的 18 个点。
4. 继续 T04 契约/存储、T05 服务/入口、T06 守卫、T07 验收；不越过 T03 提前做服务。

## 关联文档

- `docs/plans/lukan/PLAN-0005-架构第一期-基础能力.md`
- `docs/plans/lukan/PLAN-0003-主题体系实施.md`
- `docs/design/lukan/DESIGN-0003-主题体系.md`
- `docs/adr/lukan/ADR-0009-G5信任隔离裁决.md`
- `docs/analyses/lukan/2026-12-10-主题线需求分析.md`
- `docs/analyses/lukan/2026-12-10-G3槽位撤销前置侦察.md`
- `docs/analyses/lukan/2026-12-10-发布形态结论.md`
- `src/App/ImageLyre.Welcome/README.md`

## 遗留与说明

1. 当日未写小结的缺口只有今天本身；`docs/daily/lukan/` 仍缺 12-01、12-02、12-03 等历史日，属既有缺口，本次未补。
2. `docs/spec/workgroup-binding.md` 仍缺失，分支/身份/构建命令按发现值执行。
3. T02 的 `artifacts/theme-t02/` 证据未入库，明天若清理临时目录，需要先用其中的采样与 Shadcn 截图复核；建议先复跑再清理。
4. Welcome 的最终观感仍待作者确认；背景是占位图，正式图同名覆盖即可。
5. 本地领先 `origin/dev` 的提交未推送，按约定由作者统一推送。
