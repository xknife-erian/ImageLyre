# DESIGN-0005：插件形态与依赖约定

| 版本 | 日期 | 状态 | 作者 | 说明 |
| :--- | :--- | :--- | :--- | :--- |
| 1.0 | 2026-12-15 | 已评审 | lukan | `PLAN-0009` T02 产物：把 `ADR-0010` 落成 Feature/Module 两套模板、三类依赖通道、context 语义、生命周期、测试接缝与迁移清单 |
| 1.1 | 2026-12-17 | 已评审 | lukan | 同步 `PLAN-0014` R0：宿主基础设施表补入 `IPluginProtectionPolicy`、`IPluginOperationAvailability`、`ISelfCheckDiagnostics`、`ISlotDiagnostics`、`IPluginCenterHost`；不改变插件形态与依赖通道决策 |

## 1 目标与边界

本设计规定 ImageLyre 产品插件（Feature/Module）的统一形态与外部依赖表达，供新增插件、代码评审和静态门禁使用。不新增插件能力、不改 Preference/Habit 数据格式、不改主题/菜单正常呈现；运行期插件启停、槽位撤销、本地化源移除不在本设计承诺内（见 §7）。

规范关系：`ADR-0010` 记录决策；`DESIGN-0001` 保留 M1 结构并按下文更新过期示例/README 规则；本设计是插件形态的现行操作口径。

## 2 两套模板

### 2.1 Feature 模板（人机交互）

```csharp
[Plugin(id: "lyre.feature.xxx", name: "…")]
public sealed class XxxFeature : BasePicoFeatures, ISupportUsingIoC, ILocalizationSource
{
    private readonly XxxFeatureContext _context;
    private IDisposable? _menuHandle;
    private IDisposable? _itemHandle;
    private XxxWindow? _window;

    public XxxFeature() : base()
    {
        _context = new XxxFeatureContext();
        UseContext(_context);
    }

    public Task<IPicoPlugin> InjectAsync(Lazy<IIoCManager> ioc)
    {
        _context.SetIoC(ioc);
        return Task.FromResult<IPicoPlugin>(this);
    }

    protected override void DeclareDependencies(IModuleDeclarationBuilder modules)
    {
        modules.Require<IPreferencesService>();
        modules.After<IPreferencesService>(); // 仅当需要启动先后
    }

    protected override Task<bool> OnStartAsync()
    {
        // 注册文案/菜单/订阅；解析必要契约
        return Task.FromResult(true);
    }

    public override void RegisterAttachments(IAttachmentRegistry registry)
    {
        // 使用 registry.AttachToSlot；不捕获 context、不在这里 Use/UseOptional
    }

    protected override Task<bool> OnStopAsync()
    {
        // 撤销菜单、退订、关闭自有窗口（UI 线程）、取消任务；幂等
        return Task.FromResult(true);
    }

    protected override void OnDispose()
    {
        // 只释放非 UI 句柄；不触碰控件/Dispatcher
    }
}
```

要点：

- `XxxFeatureContext : BaseFeatureContext`；不提供 `Module` 属性；
- 菜单注册返回句柄必须保存并在 `OnStopAsync` 撤销；
- `RegisterAttachments` 只用 `IAttachmentRegistry` 参数附着；允许把 `OnStartAsync` 解析出的契约接口、`Lazy<T>`/`Lazy<T>?` 或窄 `Func<T?>` 交给本插件自己的附件，禁止传 context、禁止附着时解析；
- 自有窗口在 `OnStopAsync` 通过 UI 线程关闭；`OnDispose` 不操作控件。

### 2.2 Module 模板（后台服务）

```csharp
[Plugin(id: "lyre.module.xxx", name: "…")]
public sealed class XxxModule : BasePicoModule<IXxxService>
{
    private static readonly ILogger s_logger = LogHub.For(typeof(XxxModule));
    private readonly XxxModuleContext _context;
    private IXxxService? _service;

    public XxxModule() : base()
    {
        _context = new XxxModuleContext();
        UseContext(_context);
    }

    protected override IXxxService Module => _service ??= new DefaultXxxService(_context);

    protected override void DeclareDependencies(IModuleDeclarationBuilder modules)
    {
        modules.Optional<IYyyContract>();
    }

    protected override Task<bool> OnStartAsync() { /* 启动服务/注册 */ return Task.FromResult(true); }
    protected override Task<bool> OnStopAsync() { /* 停止接收、释放/刷盘；幂等 */ return Task.FromResult(true); }
    protected override void OnDispose() { /* 只做非 UI 兜底 */ }
}
```

要点：

- 普通 Module 只覆盖 `Module`，不覆盖 `Build`；`Build` 只在真实产品参数化实例需求时使用并写 README；
- `Module` 返回单实例；无资源的 Module 不需要空覆盖 `OnStop/OnDispose`；
- `ISupportUsingPlugin` 仅用于插件清单/元信息（当前 `PreferencesServiceModule` 扫描 manifest），登记例外。

### 2.3 UI 型 Module：Shell

- 保留 `Module` 属性，用 `Lazy` 缓存 `ShellWindow`，多次 `Build().Value` 返回同一窗口；
- 只在宿主 `BuildShell`、UI 线程求值；`OnStartAsync`/`InjectAsync` 不触碰窗口；非 UI 线程求值明确失败；
- 保留 `ISupportSlotManager` 与四槽位贡献；槽位注入在插件 Start 后、取壳/Feature 附着前；
- 主窗体由宿主先关；Shell 的 `OnStopAsync` 在 UI 线程调用 `ShellWindow.Dispose`（退订本地化/菜单、释放槽位引用，不调用 `Close`）并撤销自己的菜单/订阅/任务；不重复关闭主窗体；
- `IWorkbenchShell` 的注释写清释放由插件生命周期调用；
- `--plugins` 宿主必须注册 `IMenuRegistry`，不注册 `IThemeService`；Shell 不再依赖菜单注册缺失时的 catch。

## 3 依赖通道

### 3.1 模块契约（默认）

| 声明 | 语义 | 顺序 |
| :--- | :--- | :--- |
| `Require<T>()` | 提供方必须存在；缺失/失败时本插件启动失败 | 不保证 |
| `Optional<T>()` | 提供方缺席时降级 | 不保证 |
| `After<T>()` | 仅声明启动先后 | 需与 `Require/Optional` 同时使用顺序意义才成立 |

- 需要“先启动再调用”时写 `Require<T>()` + `After<T>()`；不得把 `Require` 注释成顺序保证；
- 成环的 `Require` 即使提供方存在，`OnStartAsync` 也不得求值环上提供方；`FindModuleBuilder` 不作为常规访问/解环手段；
- 一个契约只有一个提供者；继承子接口只是同一提供者的使用视图，不作独立 `Require` 目标。

### 3.2 宿主基础设施（固定 IoC 例外）

组合根创建、在某个宿主模式中首个消费者前可用、生命周期覆盖消费者、不依赖插件生命周期的服务，经 `ISupportUsingIoC` 注入访问器，context 用强类型属性解析：

| 服务 | 创建方 | 可用范围 | 说明 |
| :--- | :--- | :--- | :--- |
| `ILocalizationService` | Program/CLI | 所有宿主 | Host 前创建；壳/Feature 启动与运行期使用 |
| `IMenuRegistry` | DesktopStartup / CliHost（含 `--plugins`） | 桌面、CLI | 菜单登记 |
| `IPluginGovernance` | DesktopStartup / CliHost | 桌面、CLI | 只读治理快照 |
| `IThemeService` | DesktopStartup | 仅桌面 UI | 依赖 Avalonia 初始化后的 AtomUI 管理器；**首帧主题由 `Program` 的 `WithInitialTheme` 直接完成，不经过它** |
| `IPluginProtectionPolicy` | DesktopStartup / CliHost（经 `HostDiagnosticsRegistration`） | 桌面、CLI | 读取启动接受的 v2 发行清单；按 Id 查询 protected/critical，不从代码常量派生 |
| `IPluginOperationAvailability` | DesktopStartup / CliHost（经 `HostDiagnosticsRegistration`） | 桌面、CLI | R0 只读宿主对所有插件管理操作返回不可用与原因；能力判定不交给 UI 推断 |
| `ISelfCheckDiagnostics` | DesktopStartup / CliHost（经 `HostDiagnosticsRegistration`） | 桌面、CLI | 宿主共享自检快照与有界日志尾读取；Feature 延迟、可选解析，不参与启动失败判定 |
| `ISlotDiagnostics` | DesktopStartup / CliHost | 桌面、CLI | T03 槽位投影 holder；Presentation 创建槽位后 attach，未 attach/无界面时返回不可用 |
| `IPluginCenterHost` | DesktopStartup | 仅桌面 UI | 插件中心内容提供者注册与打开；CLI 无该服务时 Feature 启动成功但不注册 provider，宿主命令安全降级 |
| `ISlotManager` | 宿主注入 | Feature 与需要贡献槽位的 Module | 经 `ISupportSlotManager`，不归 IoC 例外 |

`ISupportUsingIoC` 只允许解析上表；`ISupportUsingPlugin` 只允许确需插件清单/元信息的点（当前：`PreferencesServiceModule` 扫描 `IPreferenceManifest`，契约级依赖、只读契约成员）。两者按“实现类型 + 允许目标类型/调用点”登记；禁止用 IoC 取模块契约。

### 3.3 Context 属性与异常矩阵

- 模块契约：`Lazy<T>`（必需）/`Lazy<T>?`（可选）；宿主服务：`T`；
- `Use<T>`/`UseOptional<T>` 实际行为：

| 状态 | `Use<T>` | `UseOptional<T>` |
| :--- | :--- | :--- |
| 未声明 | `InvalidOperationException` | `InvalidOperationException` |
| 上下文未完成注入 | `PluginIsNotLoadedYetException` / `PluginDontFoundException` | 同左，不返回 null |
| 已声明可选、已注入、提供者缺席 | — | null |
| 已声明必需、提供者缺席 | 启动失败/托管异常 | — |

- context 内不得 catch 后把“未注入”降级为 null；测试夹具必须完成注入或直接构造 context 后显式注入；
- context 不共享/不静态/不外传；插件自己的非 Feature 窗口可持有本插件 context，但不得跨插件；不长期缓存 `Use.Value` 到字段；
- 当前版本写法：`public Xxx() : base() { UseContext(new XxxContext()); }`。

## 4 生命周期

| 阶段 | Feature | Module | 要求 |
| :--- | :--- | :--- | :--- |
| 构造 | 创建 context | 创建 context | 不读依赖、不建服务/窗口/菜单 |
| `InjectAsync` | 存 `Lazy` | 存 `Lazy` | 不求值 |
| `OnStartAsync` | 注册菜单/文案/订阅 | 启动服务/注册资源 | 失败自行回滚 |
| `Module`/`Build` | — | 返回服务；Shell 返回单实例窗口 | 普通服务不覆盖 Build |
| `RegisterAttachments` | `registry.AttachToSlot` | — | 不捕获 context，不附着时解析 |
| `OnStopAsync` | 撤菜单/订阅、关自有窗口、取消任务 | 停服务、刷盘/释放 | **主清理点**，幂等；UI 清理切 UI 线程 |
| `OnDispose` | 非 UI 句柄兜底 | 非 UI 句柄/资源兜底 | 同步 void；不得触碰控件/Dispatcher |

- 所有必须完成的窗口/控件清理只放 `OnStopAsync`；非 UI 线程触发时 `await Dispatcher.UIThread.InvokeAsync`（headless 跳过）；
- 主窗体由宿主关闭；Shell `OnStopAsync` 只 `Dispose` 窗口，不 `Close`；
- `OnStartAsync` 失败自行回滚（管理器不会对启动失败调用停止）；
- 槽位无撤销、本地化源无移除、停止不自动 Dispose、`Stopped` 提供方仍可解析：登记缺口；本期不做运行期插件启停，相关消费者语义与测试归 G3/v2；停止后槽位残留不承诺清除。

## 5 脱耦与契约

- 插件间不引用工程；只通过模块契约、宿主基础设施、槽位、菜单注册表通信；
- 一个规范契约一个提供者；重复提供者治理/审计报错；
- `IPluginManager.Plugins` 扫描是契约级跨插件依赖：只读契约接口成员，不读实现成员；不进 `Require/Optional` 图，但登记；
- 不在插件之间共享 context、可变静态状态、`Subject`、窗口或服务实例。

## 6 测试接缝与 README

- 测试需要路径/插件管理器注入时，使用 `internal` 构造接收已创建 context（或内部 context 配置）+ `InternalsVisibleTo`；生产使用无参构造与默认路径；不得把 `Build(args)` 当测试入口，不得写真实 `%APPDATA%/%LOCALAPPDATA%`；
- 默认路径/文件名/读写格式的断言必须保留；测试数量只作下限；
- README = 既有四节（意义、边界、依赖方向、边界变化时改哪份文档）+ 补充节：提供什么、宿主基础设施例外（类型+原因）、释放什么、测试接缝、已知缺口；依赖方向只链接到 `DeclareDependencies` + context，不复制清单；
- 新插件的最小样板：上述 Feature/Module 模板 + 空/最小 context；无资源 Module 可省略 OnStop/OnDispose；`BrokenModule` 不纳入模板。

## 7 迁移映射（T04–T07）

| 插件 | 迁移 |
| :--- | :--- |
| `Module.Shell` | `Module` 属性单实例、服务取用归 context（含 `IThemeService`）、保存/释放主题菜单、OnStop/OnDispose、UI 线程 `ShellWindow.Dispose`、移除 Habits catch、Habits 改 Lazy、`--plugins` 的 `IMenuRegistry`、`IWorkbenchShell` 注释 |
| `Module.PreferenceService` | 增加 context，路径/插件管理器/服务进 context，`Module` 属性，测试接缝，OnStop 刷盘，`ISupportUsingPlugin` 登记 |
| `Module.HabitService` | 同 PreferenceService；窗口几何行为保持 |
| `Module.Performance` | `Capabilities` 改 `Lazy<IPlatformCapabilities>`，同步调用点/测试；保留 Require/After 样板 |
| `Feature.About` | 窗口关闭移到 OnStop UI 线程，OnDispose 不碰 UI，OnStart 失败回滚，测试/README |
| `Feature.Plugins` | `Platform/Performance` 改 Lazy；附件不捕获 context、不在附着时解析；补测试工程/生命周期用例 |
| `Feature.Preference` | `Preferences` 改 Lazy；修正 Require 注释/按需 After；窗口关闭移到 OnStop；测试/README |
| `Module.Platform` | 保持；不因无 OnStop 判违规；README 文档债在 T02/T03 处理 |

## 8 已知缺口

1. cangming v1 槽位附着不可撤销；停止后槽位内容/捕获访问器可能残留；G3/v2 另立。
2. 本地化源只有 AddSource，无移除；停止后旧源仍被宿主追加持有；另立契约变更。
3. 停止路径不自动 Dispose；OnStop 是主清理，OnDispose 仅替换/容器兜底。
4. `Stopped` 提供方仍可能被解析；本期不做运行期插件启停，相关消费者测试归 G3/v2。
5. `--plugins` 无桌面主题服务；主题菜单可登记但 CLI 不调用；`IMenuRegistry` 必须补齐。
6. 无资源 Module 允许无 OnStop/OnDispose；门禁不得以方法存在为判据。
