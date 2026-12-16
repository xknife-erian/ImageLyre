using Cangming.PicoPlugins.Core;
using Cangming.PicoPlugins.Core.Features;
using ImageLyre.Contracts;
using ImageLyre.Contracts.Commands;
using ImageLyre.Contracts.Preferences;
using ImageLyre.Shell.Contracts.Menus;

namespace ImageLyre.Feature.Preference;

/// <summary>首选项 Feature 的上下文：保存 IoC 访问器，并提供本地化、菜单、命令注册表与首选项服务的取用入口。</summary>
/// <remarks>
/// 本地化与菜单注册表由宿主在容器里注册，经注入的 <see cref="IIoCManager"/> 取得；
/// 首选项服务与命令注册表是模块契约，走 <c>DeclareDependencies</c> 声明的依赖与上下文的 <c>Use</c> 取得，
/// 不走容器解析。四类依赖都不在构造期求值。
/// </remarks>
internal sealed class PreferenceFeatureContext : BaseFeatureContext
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
            "宿主未注册 ILocalizationService：首选项 Feature 无法取得本地化服务。");

    /// <summary>宿主注册的菜单注册表。</summary>
    /// <exception cref="InvalidOperationException">IoC 未注入或容器中没有该服务。</exception>
    public IMenuRegistry Menus => _ioc?.Value.Resolve<IMenuRegistry>()
        ?? throw new InvalidOperationException(
            "宿主未注册 IMenuRegistry：首选项 Feature 无法注册工具菜单。");

    /// <summary>首选项服务模块提供的实例，延迟求值。</summary>
    /// <exception cref="Cangming.PicoPlugins.Exceptions.PluginDontFoundException">提供者缺席。</exception>
    public Lazy<IPreferencesService> Preferences => Use<IPreferencesService>();

    /// <summary>命令注册表模块提供的实例，延迟求值。</summary>
    /// <exception cref="Cangming.PicoPlugins.Exceptions.PluginDontFoundException">提供者缺席。</exception>
    public Lazy<ICommandRegistry> Commands => Use<ICommandRegistry>();
}
