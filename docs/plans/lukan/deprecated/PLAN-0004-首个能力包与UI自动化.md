# PLAN-0004：首个能力包（图像 IO 与查看）与 UI 自动化

| 退役登记 | 内容 |
| :--- | :--- |
| 原状态 | `Deprecated`（0.1 待评审，未执行） |
| 退役日期 | 2026-12-07 |
| 替代文档 | 无；作者口径是「仍处架构期，只做打基础工作，不做业务相关工作」，图像 IO 与查看属产品能力，留到架构期结束后另立计划 |
| 留存理由 | 进 `deprecated/` 留痕：计划里的 UI 自动化部分（headless 测试替换冒烟钩子）不属于业务，可作为后续基础设施计划的输入，但本文件整体不再执行 |

| 版本 | 日期 | 状态 | 作者 | 说明 |
| :--- | :--- | :--- | :--- | :--- |
| 0.1 | 2026-12-07 | 已弃用 | lukan | M1 与 G2 之后的第一个产品能力包：打开一张标准 TIFF 并显示，同时用 Avalonia headless 测试替换 M1 的冒烟钩子；上游为 `ADR-0001`、`ADR-0004`、`DESIGN-0001` 1.6 与基线 §3.2 |

## 1 目标与完成定义

本计划交付 Core 1.0 的第一条纵切：**能打开一张标准 TIFF 并在视口中看到它**，同时把 M1 遗留的四个环境变量冒烟钩子换成真实 UI 自动化。它是「机制跑通」到「产品可用」之间的第一块，不追求格式全覆盖。

完成定义：B1–B4 全部收口；第八节 A–F 逐条通过并留下证据；`LYRE_SMOKE_OPEN_MENU`、`LYRE_SMOKE_LANGUAGE`、`LYRE_SMOKE_CLOSE_MS` 被 headless 测试替代（`LYRE_SMOKE_GOVERNANCE` 保留到治理面板有自动化为止）；`AGENTS.md`、设计与计划索引同步。

**本包明确不做**：多通道、Z/T 堆栈、BigTIFF 分块懒加载、厂商私有格式（BioFormats）、ROI、测量、主题线、G3–G5。它们各自留给后续能力包，进本计划会让第一条纵切永远合不上。

## 2 前置条件

1. M1、G2、启动器（`ADR-0004`）已完成；构建入口与九套测试为基线（2026-12-03：0 警告 0 错误、132 项）。
2. 基线 §3.2 已定 IO 用 SimdCodecs（`Sdcb.SimdCodecs`，NuGet 现有 2.1.0）与 `IImageCodec` 统一抽象；本包只接 SimdCodecs，BioFormats 留给私有格式包。
3. `Avalonia.Headless.XUnit` 存在 12.2.0 版本，与本仓 Avalonia 版本一致；能否在 headless 下加载 AtomUI 主题需要在 T01 先验证，验证不过就退回「无 AtomUI 的壳窗口子集」测试，并在报告里说明覆盖缺口。
4. `ImageLyre.Contracts` 目前没有图像类型；`ImageLyre.Domains` 为空工程。契约设计是 T04 的产物，先设计后写代码。

## 3 批次与任务

| 任务 | 批次 | 前置 | 产出 | 完成判据 |
| :--- | :--- | :--- | :--- | :--- |
| T01 headless 可行性验证 | B1 | 无 | 临时测试工程或仓外探针：`Avalonia.Headless.XUnit` 启动 `ShellWindow`，能否加载 AtomUI 主题、渲染菜单与点击 | 能创建壳窗口并读到菜单项则可行；不能则记录失败点并改用无 AtomUI 的壳子集方案，结论写进 T02 |
| T02 UI 自动化骨架 | B1 | T01 | `tests/UnitTest.ImageLyre.UI.Headless`：headless 应用、测试基类、创建壳窗口的辅助方法；接入现有测试运行方式 | 一条最小测试能启动壳窗口并断言窗口标题；测试工程进 `slnx` |
| T03 替换冒烟钩子 | B1 | T02、T04 之前的壳代码 | 用 headless 测试覆盖菜单展开、中英切换、关窗三条；移除 `LYRE_SMOKE_OPEN_MENU`、`LYRE_SMOKE_LANGUAGE`、`LYRE_SMOKE_CLOSE_MS` 及 `smoke-m1.ps1` 的对应断言，改为跑 headless 测试 | 三条行为都有自动化测试；`smoke-m1` 不再依赖三个环境变量；钩子代码与设计 §3.9 同步删除 |
| T04 图像契约设计 | B2 | 无 | `DESIGN-0004`：`ImageContainer`、`Calibration`、`IImageCodec`、`IImageOpenService` 的形状、像素类型、线程与只读语义；`ADR-0005` 记录能力域包与契约归属 | 设计冻结后才写契约代码；与基线 §3.2、§5 的 `ImageContainer`/`Calibration`/`IImageCodec` 名称一致 |
| T05 图像契约落地 | B2 | T04 | `ImageLyre.Contracts/Images/`：`ImageContainer`（宽高、像素类型、只读像素访问、校准）、`Calibration`、`IImageCodec`、`IImageOpenService`；`ImageLyre.Domains` 放纯计算 | 契约无 UI、无 SkiaSharp；像素访问是只读且可跨线程；单测覆盖像素类型与校准不变式 |
| T06 IO 能力包 | B2 | T05 | `ImageLyre.Module.Io`：SimdCodecs 解码标准 TIFF（8/16 位、单通道），实现 `IImageOpenService`；README、插件 Id `lyre.capability.io` | 一张 8 位与一张 16 位 TIFF 解码出正确宽高、位深与像素抽样值；损坏文件报可诊断错误；CLI `--plugins` 能看到该 Module |
| T07 查看能力包 | B3 | T06 | `ImageLyre.Feature.ImageView`：File → Open（StorageProvider 选文件）、视口槽位渲染图像、状态栏显示尺寸与位深、滚轮缩放与拖动平移的最小实现 | 打开测试 TIFF 后视口出现图像；状态栏读数正确；缩放/平移不重写像素；`4 个 Slot` 不变 |
| T08 验收与回写 | B4 | T03、T07 | 第八节 A–F 的验收记录；`AGENTS.md`、设计 1.7、计划索引更新 | 证据齐全；文档与实现一致 |

## 4 依赖与顺序

```mermaid
flowchart LR
    T01["T01 headless 可行性"] --> T02["T02 UI 自动化骨架"]
    T02 --> T03["T03 替换冒烟钩子"]
    T04["T04 图像契约设计"] --> T05["T05 契约落地"]
    T05 --> T06["T06 IO 能力包"]
    T06 --> T07["T07 查看能力包"]
    T03 --> T08["T08 验收与回写"]
    T07 --> T08
```

两条线可并行：T01–T03（UI 自动化）与 T04–T07（能力包）。T03 不依赖图像契约，先做能把 M1 的脚手架债清掉；T07 必须等 T06，不允许先画假图。

## 5 风险与应对

| 风险 | 触发条件 | 应对 |
| :--- | :--- | :--- |
| headless 跑不起 AtomUI | T01 实测失败 | 退回无 AtomUI 的壳窗口子集，覆盖菜单与语言逻辑而不覆盖渲染；把主题渲染缺口登记到后续 UI 测试计划 |
| SimdCodecs 的分块/懒加载接口与契约不匹配 | T05 设计只留了整图读取 | 契约只承诺「可读整图 + 元数据」，分块留给 BigTIFF 能力包；T06 用整图读取实现，不偷偷假设分块 |
| 文件对话框在 headless 下不可用 | T07 依赖 StorageProvider | 打开动作拆成「由路径打开」与「弹对话框选路径」两层，测试走路径层，对话框只做手工冒烟 |
| 视口渲染引入 SkiaSharp 影响契约纯度 | T07 想在契约里放位图 | 位图与渲染只在 Feature 层；契约只放像素与校准，`verify-m1` 继续守住契约不引 UI/SkiaSharp |
| 能力包被继续塞入 ROI/测量 | 评审时出现范围扩张 | 一律指向 §1 的「本包不做」；新增范围另开计划 |

## 6 验收标准

| 编号 | 动作 | 通过判据 |
| :--- | :--- | :--- |
| A UI 自动化 | 运行 headless 测试 | 菜单展开、中英切换、关窗三条都有断言；不再依赖三个环境变量 |
| B 打开 TIFF | 用路径打开 8 位与 16 位 TIFF | 视口出现图像；宽高、位深、单通道与源文件一致；像素抽样值正确 |
| C 状态与交互 | 缩放、平移、查看状态栏 | 缩放/平移不改变像素；状态栏显示尺寸与位深；1:1 与适应窗口可用 |
| D 错误路径 | 打开损坏文件与不支持格式 | 报可诊断错误（文件、原因），不崩溃、不留半开文档 |
| E 插件边界 | `--plugins` 与槽位探针 | `lyre.capability.io` 可见；视口槽位只有该 Feature 的内容；App 没有按名引用插件 |
| F 纪律与文档 | `verify-m1`、`git status`、README | 构建 0 警告 0 错误；九套旧测试不回退；新工程 README 齐全；设计/AGENTS/计划索引同步；冒烟钩子按 T03 删除 |

验收格式：每条写「提交号 + 命令 + 关键输出 + 结论」；没有摘录视为未执行。

## 7 交付物

`UnitTest.ImageLyre.UI.Headless`、`ImageLyre.Contracts/Images` 契约、`ImageLyre.Module.Io`、`ImageLyre.Feature.ImageView`、`DESIGN-0004` 与 `ADR-0005`、测试 TIFF fixture（8/16 位各一）、验收记录、`AGENTS.md` 与设计 1.7 回写。

## 8 变更与例外

范围只通过增补任务与判据扩张。凡涉及多通道、Z/T、BigTIFF、私有格式、ROI、测量的需求，一律登记为后续能力包；凡涉及启停、安装、沙箱的需求，一律指向 G3–G5。新增包（如 SimdCodecs、Avalonia.Headless.XUnit）必须先进 `Directory.Packages.props` 并说明版本与用途。
