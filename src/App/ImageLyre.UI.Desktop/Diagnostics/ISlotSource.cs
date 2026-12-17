using Cangming.PicoPlugins.Core.Features;
using ImageLyre.Contracts.Diagnostics;

namespace ImageLyre.UI.Desktop.Diagnostics;

/// <summary>槽位诊断适配器的内部数据源；v1 槽位管理器只通过本接口进入投影，测试可替换为内存源。</summary>
internal interface ISlotSource : IDisposable
{
    /// <summary>槽位内容发生变化的整表失效信号。</summary>
    event EventHandler? Changed;

    /// <summary>读取全部槽位及其附件，保持管理器给出的槽位顺序。</summary>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>当前槽位行；空集合表示宿主还没有贡献任何槽位。</returns>
    IReadOnlyList<SlotSourceRow> ReadSlots(CancellationToken cancellationToken);
}

/// <summary>适配器读取到的一行槽位数据，尚未映射为契约投影。</summary>
/// <param name="SlotName">槽位名称。</param>
/// <param name="DisplayName">槽位显示名。</param>
/// <param name="Attachments">挂在该槽位上的附件，按管理器顺序排列。</param>
internal sealed record SlotSourceRow(
    string SlotName,
    string DisplayName,
    IReadOnlyList<IFeatureAttachment> Attachments);

/// <summary>一个附件的稳定类别与实际 CLR 类型名；实际类型名留给后续详情展示，不进入四列投影。</summary>
/// <param name="Kind">稳定附件类别。</param>
/// <param name="TypeName">附件的实际 CLR 类型全名。</param>
internal readonly record struct SlotAttachmentClassification(AttachmentKind Kind, string TypeName);
