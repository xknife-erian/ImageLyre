using Cangming.PicoPlugins;
using Cangming.PicoPlugins.Core.Modules;
using ImageLyre.Contracts.Commands;
using ImageLyre.Module.KeybindingDispatch.Internal;
using ImageLyre.Shell.Contracts.Keybinding;

namespace ImageLyre.Module.KeybindingDispatch;

/// <summary>快捷键分发插件：向宿主提供 <see cref="IKeyboardShortcutDispatcher"/>。</summary>
/// <remarks>
/// 模块声明对 <see cref="IKeybindingService"/> 与 <see cref="ICommandRegistry"/> 的必需依赖与启动先后，构造与注入阶段不求值它们；
/// 分发器实例在首次取用或启动时创建并缓存，停止时置分发器停止门，不等待在途命令。
/// </remarks>
[Plugin(id: "lyre.module.keybindingdispatch", name: "快捷键分发")]
public sealed class KeybindingDispatchModule : BasePicoModule<IKeyboardShortcutDispatcher>
{
    private readonly KeybindingDispatchModuleContext _context;

    /// <summary>创建一个使用默认上下文的快捷键分发插件。</summary>
    public KeybindingDispatchModule() : this(new KeybindingDispatchModuleContext())
    {
    }

    /// <summary>用调用方提供的上下文创建快捷键分发插件；供测试注入模块管理器与接缝。</summary>
    /// <param name="context">快捷键分发上下文，不可为 <see langword="null"/>。</param>
    /// <exception cref="ArgumentNullException"><paramref name="context"/> 为 <see langword="null"/>。</exception>
    internal KeybindingDispatchModule(KeybindingDispatchModuleContext context) : base()
    {
        ArgumentNullException.ThrowIfNull(context);
        _context = context;
        UseContext(context);
    }

    /// <summary>返回单实例的分发器；首次取用时创建，重复取用返回同一实例。</summary>
    protected override IKeyboardShortcutDispatcher Module => EnsureService();

    /// <summary>创建或返回缓存的分发器。</summary>
    private DefaultKeyboardShortcutDispatcher EnsureService()
        => _context.Service ??= new DefaultKeyboardShortcutDispatcher(_context.Keybindings.Value, _context.Commands.Value);

    /// <summary>声明对键表服务与命令注册表的必需依赖与启动先后。</summary>
    /// <param name="modules">依赖声明构建器。</param>
    protected override void DeclareDependencies(IModuleDeclarationBuilder modules)
    {
        modules.Require<IKeybindingService>();
        modules.Require<ICommandRegistry>();
        modules.After<IKeybindingService>();
        modules.After<ICommandRegistry>();
    }

    /// <summary>启动快捷键分发器。</summary>
    /// <returns>恒为 <see langword="true"/>。</returns>
    /// <remarks>分发器创建失败时清空上下文缓存并停止已创建实例，不留下半启动状态。</remarks>
    protected override Task<bool> OnStartAsync()
    {
        try
        {
            EnsureService();
        }
        catch
        {
            DefaultKeyboardShortcutDispatcher? failed = _context.Service;
            _context.Service = null;
            failed?.Stop();
            throw;
        }

        return Task.FromResult(true);
    }

    /// <summary>停止快捷键分发器，停止后不再解析按键或开始新的命令执行。</summary>
    /// <returns>恒为 <see langword="true"/>；重复调用幂等。</returns>
    protected override Task<bool> OnStopAsync()
    {
        _context.Service?.Stop();
        return Task.FromResult(true);
    }

    /// <summary>兜底停止分发器；不等待在途命令，也不触碰界面、控件或 Dispatcher。</summary>
    protected override void OnDispose() => _context.Service?.Stop();
}
