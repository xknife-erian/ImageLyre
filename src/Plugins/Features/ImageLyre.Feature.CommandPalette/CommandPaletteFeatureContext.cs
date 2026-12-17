using Cangming.PicoPlugins.Core;
using Cangming.PicoPlugins.Core.Features;
using ImageLyre.Contracts;
using ImageLyre.Contracts.Commands;
using ImageLyre.Contracts.Habits;
using ImageLyre.Shell.Contracts.Keybinding;

namespace ImageLyre.Feature.CommandPalette;

/// <summary>命令面板 Feature 的上下文：保存 IoC 访问器，并提供本地化、命令注册表、键表与习惯服务的取用入口。</summary>
/// <remarks>
/// 本地化服务由宿主在容器里注册并经注入的 <see cref="IIoCManager"/> 取得；命令注册表、键表与习惯服务是模块契约，
/// 走 <c>DeclareDependencies</c> 声明的依赖与上下文的 <c>Use</c>/<c>UseOptional</c> 取得，不经容器解析。</remarks>
internal sealed class CommandPaletteFeatureContext : BaseFeatureContext
{
    private Lazy<IIoCManager>? _ioc;

    /// <summary>接收宿主容器访问器的延迟引用。</summary>
    /// <param name="ioc">IoC 访问器，不得为 <see langword="null"/>。</param>
    public void SetIoC(Lazy<IIoCManager> ioc)
    {
        ArgumentNullException.ThrowIfNull(ioc);
        _ioc = ioc;
    }

    /// <summary>宿主注册的本地化服务。</summary>
    /// <exception cref="InvalidOperationException">IoC 未注入或容器中没有该服务。</exception>
    public ILocalizationService Localization => _ioc?.Value.Resolve<ILocalizationService>()
        ?? throw new InvalidOperationException(
            "宿主未注册 ILocalizationService：命令面板无法取得文案。");

    /// <summary>命令注册表模块提供的实例，延迟求值。</summary>
    /// <exception cref="Cangming.PicoPlugins.Exceptions.PluginDontFoundException">提供者缺席。</exception>
    public Lazy<ICommandRegistry> Commands => Use<ICommandRegistry>();

    /// <summary>键表服务；提供者缺席时为 <see langword="null"/>，命令面板不显示手势。</summary>
    public Lazy<IKeybindingService>? Keybindings => UseOptional<IKeybindingService>();

    /// <summary>习惯服务；提供者缺席时为 <see langword="null"/>，最近命令只保留内存列表。</summary>
    public Lazy<IHabitService>? Habits => UseOptional<IHabitService>();
}
