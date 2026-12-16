using Cangming.PicoPlugins.Core.Modules;
using ImageLyre.Contracts.Commands;
using ImageLyre.Module.KeybindingDispatch.Internal;
using ImageLyre.Shell.Contracts.Keybinding;

namespace ImageLyre.Module.KeybindingDispatch;

/// <summary>快捷键分发插件自己的上下文：保存延迟求值的键表、命令注册表依赖与分发器实例。</summary>
/// <remarks>
/// 本模块声明对 <see cref="IKeybindingService"/> 与 <see cref="ICommandRegistry"/> 的必需依赖，上下文以 <see cref="Lazy{T}"/>
/// 暴露它们，构造函数与注入阶段都不读取；分发器实例由模块在首次取用或启动时写入，测试可经模块管理器注入契约替身。
/// </remarks>
internal sealed class KeybindingDispatchModuleContext : BaseModuleContext
{
    /// <summary>创建一个使用默认上下文的快捷键分发上下文。</summary>
    public KeybindingDispatchModuleContext()
    {
    }

    /// <summary>键表服务，延迟求值；构造与注入阶段不读取。</summary>
    public Lazy<IKeybindingService> Keybindings => Use<IKeybindingService>();

    /// <summary>命令注册表，延迟求值；构造与注入阶段不读取。</summary>
    public Lazy<ICommandRegistry> Commands => Use<ICommandRegistry>();

    /// <summary>已创建的分发器；尚未取用或创建失败时为 <see langword="null"/>。</summary>
    public DefaultKeyboardShortcutDispatcher? Service { get; set; }
}
