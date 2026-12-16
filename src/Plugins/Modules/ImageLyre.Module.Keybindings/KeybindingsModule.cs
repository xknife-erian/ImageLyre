using Cangming.Logs;
using Cangming.PicoPlugins;
using Cangming.PicoPlugins.Core.Modules;
using ImageLyre.Contracts.Commands;
using ImageLyre.Module.Keybindings.Internal;
using ImageLyre.Shell.Contracts.Keybinding;
using Microsoft.Extensions.Logging;

namespace ImageLyre.Module.Keybindings;

/// <summary>快捷键键表插件：向宿主提供 <see cref="IKeybindingService"/>。</summary>
/// <remarks>
/// 模块声明对 <see cref="ICommandRegistry"/> 的必需依赖与启动先后，构造与注入阶段不求值该依赖；
/// 服务实例在首次取用或启动时创建并缓存，启动时订阅命令目录变化并装载默认绑定。
/// </remarks>
[Plugin(id: "lyre.module.keybindings", name: "快捷键键表")]
public sealed class KeybindingsModule : BasePicoModule<IKeybindingService>
{
    private static readonly ILogger s_logger = LogHub.For(typeof(KeybindingsModule));

    private readonly KeybindingsModuleContext _context;

    /// <summary>快捷键文件的默认目录：<c>%APPDATA%/ImageLyre</c>。</summary>
    internal static string DefaultConfigDirectory =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ImageLyre");

    /// <summary>创建一个使用默认路径与默认停止预算的快捷键键表插件。</summary>
    public KeybindingsModule() : this(new KeybindingsModuleContext())
    {
    }

    /// <summary>用调用方提供的上下文创建快捷键键表插件；供测试注入路径与接缝。</summary>
    /// <param name="context">快捷键键表上下文，不可为 <see langword="null"/>。</param>
    /// <exception cref="ArgumentNullException"><paramref name="context"/> 为 <see langword="null"/>。</exception>
    internal KeybindingsModule(KeybindingsModuleContext context) : base()
    {
        ArgumentNullException.ThrowIfNull(context);
        _context = context;
        UseContext(context);
    }

    /// <summary>返回单实例的键表服务；首次取用时创建，重复取用返回同一实例。</summary>
    protected override IKeybindingService Module => EnsureService();

    /// <summary>创建或返回缓存的键表服务。</summary>
    private DefaultKeybindingService EnsureService() => _context.Service ??= CreateService();

    /// <summary>用上下文的路径、存储与预设创建键表服务。</summary>
    private DefaultKeybindingService CreateService()
    {
        KeybindingPresetCatalog presets = _context.PresetCatalog ?? new KeybindingPresetCatalog();
        IKeybindingStore store = _context.Store ?? new FileKeybindingStore(_context.FilePath, presets, _context.Logger);
        return new DefaultKeybindingService(_context.Commands, store, presets, _context.Logger);
    }

    /// <summary>声明对命令注册表的必需依赖与启动先后。</summary>
    /// <param name="modules">依赖声明构建器。</param>
    protected override void DeclareDependencies(IModuleDeclarationBuilder modules)
    {
        modules.Require<ICommandRegistry>();
        modules.After<ICommandRegistry>();
    }

    /// <summary>启动键表服务：订阅命令目录变化并装载默认绑定。</summary>
    /// <returns>恒为 <see langword="true"/>。</returns>
    /// <remarks>订阅、快照或服务创建失败时释放已创建的实例并清空上下文缓存，不留下半启动状态。</remarks>
    protected override Task<bool> OnStartAsync()
    {
        try
        {
            EnsureService().Start();
        }
        catch
        {
            DefaultKeybindingService? failed = _context.Service;
            _context.Service = null;
            failed?.Dispose();
            throw;
        }

        s_logger.LogInformation("快捷键键表插件已启动。");
        return Task.FromResult(true);
    }

    /// <summary>停止键表服务并在上下文停止预算内等待在途提交与回调结束。</summary>
    /// <returns>恒为 <see langword="true"/>；重复调用幂等。</returns>
    protected override async Task<bool> OnStopAsync()
    {
        DefaultKeybindingService? service = _context.Service;
        if (service is null)
        {
            return true;
        }

        using var deadline = new CancellationTokenSource();
        if (_context.StopBudget <= TimeSpan.Zero)
        {
            deadline.Cancel();
        }
        else
        {
            deadline.CancelAfter(_context.StopBudget);
        }

        bool completed = await service.StopAsync(deadline.Token).ConfigureAwait(false);
        s_logger.LogInformation(
            completed ? "快捷键键表已停止。" : "快捷键键表停止等待超时，资源将在在途工作结束后延迟释放。");
        return true;
    }

    /// <summary>兜底停止键表服务；不等待阻塞回调，也不触碰界面、控件或 Dispatcher。</summary>
    protected override void OnDispose() => _context.Service?.Dispose();
}
