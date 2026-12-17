using Cangming.PicoPlugins;
using Cangming.PicoPlugins.Core.Features;

namespace ImageLyre.Feature.Plugins;

/// <summary>插件中心核心 Feature 的最小插件壳：保留 <c>lyre.feature.plugins</c> 身份，内容提供者由后续任务接入。</summary>
/// <remarks>
/// 旧停靠面板、旧顶层“插件”菜单、工具栏刷新、<c>lyre.plugins.refresh</c> 命令与旧附着物已退役；
/// 本类型不再注册菜单、命令或槽位附件，也不实现 <c>ISupportUsingIoC</c>。T05 将在此壳上注册
/// <c>IPluginCenterContentProvider</c> 并实现新的插件中心窗口。
/// </remarks>
[Plugin(id: "lyre.feature.plugins", name: "插件中心")]
public sealed class PluginsFeature : BasePicoFeatures
{
    /// <summary>创建最小插件壳；不注册资源、不解析宿主服务、不创建控件。</summary>
    public PluginsFeature() : base()
    {
    }
}
