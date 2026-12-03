using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Cangming.Logs;
using Cangming.PicoPlugins.Avalonias.Core;
using Cangming.PicoPlugins.Avalonias.Slots;
using Cangming.PicoPlugins.Core.Features;
using Cangming.Toolkit.Ordering;
using ImageLyre.Shell.Contracts;
using Microsoft.Extensions.Logging;

namespace ImageLyre.Module.Shell.Internal;

/// <summary>工具栏专用呈现器：把 <see cref="ToolbarButtonAttachment"/> 渲染成图标按钮，标题只作悬浮提示。</summary>
/// <remarks>
/// <para>
/// cangming 的 <see cref="SlotPanel"/> 会同时显示图标与文字，而工具栏的惯例是只放图标、文字进 ToolTip；
/// 这里继承 <see cref="SlotPanel"/> 覆写 <see cref="SlotPanel.UpdateContent"/>，是 cangming <c>ADR-0007</c>
/// 规定的应用词汇扩展方式，不改基座渲染器。
/// </para>
/// <para>
/// 没有图标数据的附着物降级为文字按钮，避免一块坏数据让工具条丢掉入口；排序仍按 <see cref="IOrderable"/>。
/// </para>
/// </remarks>
internal sealed class ToolbarSlotPanel : SlotPanel
{
    private static readonly ILogger s_logger = LogHub.For(typeof(ToolbarSlotPanel));

    /// <summary>创建绑定工具栏槽位的图标按钮面板。</summary>
    /// <param name="slotManager">与视口、面板共享的槽位管理器。</param>
    /// <exception cref="ArgumentNullException"><paramref name="slotManager"/> 为 <see langword="null"/>。</exception>
    internal ToolbarSlotPanel(ISlotManager slotManager)
    {
        ArgumentNullException.ThrowIfNull(slotManager);

        SlotName = ShellSlots.Toolbar;
        SlotManager = slotManager;
        Orientation = Orientation.Horizontal;
        MinHeight = 36;
    }

    /// <summary>重新读取工具栏槽位，按顺序渲染图标按钮。</summary>
    /// <remarks>非 <see cref="ToolbarButtonAttachment"/> 的附着物跳过并记警告；空槽位保持空白。</remarks>
    protected override void UpdateContent()
    {
        if (SlotManager is null || string.IsNullOrEmpty(SlotName))
        {
            Content = null;
            return;
        }

        IReadOnlyList<IFeatureAttachment> attachments = SlotManager.GetSlotContents(SlotName);
        var buttons = new List<ToolbarButtonAttachment>();

        foreach (IFeatureAttachment attachment in attachments)
        {
            if (attachment is ToolbarButtonAttachment button)
                buttons.Add(button);
            else
                s_logger.LogWarning("工具栏忽略不支持的附着物类型：{AttachmentType}。", attachment.GetType().Name);
        }

        if (buttons.Count == 0)
        {
            Content = null;
            return;
        }

        // ponytail: M1 没有工具栏容量准入策略，多项按 Order 全部呈现；G3 换成准入策略后再收窄。
        buttons.SortBySpecifiedOrder();

        var panel = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 4,
            VerticalAlignment = VerticalAlignment.Center,
        };

        foreach (ToolbarButtonAttachment button in buttons)
            panel.Children.Add(CreateButton(button));

        Content = panel;
    }

    private static Control CreateButton(ToolbarButtonAttachment attachment)
    {
        (Control content, Color accent) = CreateIcon(attachment);

        if (attachment.IsChecked is { } checkedState)
        {
            var toggle = new ToggleButton
            {
                Content = content,
                Command = attachment.Command,
                IsChecked = checkedState,
                Padding = new Thickness(6),
                MinWidth = 32,
                MinHeight = 28,
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                CornerRadius = new CornerRadius(4),
            };
            ToolTip.SetTip(toggle, attachment.Title);
            toggle.IsCheckedChanged += (_, _) => attachment.IsChecked = toggle.IsChecked;
            AttachPointerStates(toggle, accent);

            return toggle;
        }

        var button = new Button
        {
            Content = content,
            Command = attachment.Command,
            Padding = new Thickness(6),
            MinWidth = 32,
            MinHeight = 28,
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            CornerRadius = new CornerRadius(4),
        };
        ToolTip.SetTip(button, attachment.Title);
        AttachPointerStates(button, accent);

        return button;
    }

    /// <summary>给按钮挂悬停与按下态：以图标主色的低透明度底色表达，不改变图标颜色本身。</summary>
    /// <param name="button">工具条按钮或切换按钮。</param>
    /// <param name="accent">该按钮的主色。</param>
    private static void AttachPointerStates(Button button, Color accent)
    {
        button.PointerEntered += (_, _) => SetTint(button, accent, 0x18);
        button.PointerExited += (_, _) => SetTint(button, accent, 0x00);
        button.PointerPressed += (_, _) => SetTint(button, accent, 0x30);
        button.PointerReleased += (_, _) => SetTint(button, accent, 0x18);
    }

    private static void SetTint(Button button, Color accent, byte alpha) =>
        button.Background = new SolidColorBrush(Color.FromArgb(alpha, accent.R, accent.G, accent.B));

    private static (Control Content, Color Accent) CreateIcon(ToolbarButtonAttachment attachment)
    {
        Color accent = ResolveAccent(attachment);
        var label = new TextBlock
        {
            Text = attachment.Title,
            Foreground = new SolidColorBrush(accent),
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Center,
        };

        if (string.IsNullOrWhiteSpace(attachment.Icon))
            return (label, accent);

        try
        {
            var icon = new Avalonia.Controls.Shapes.Path
            {
                Data = Geometry.Parse(attachment.Icon),
                Fill = new SolidColorBrush(accent),
                Stretch = Stretch.Uniform,
                Width = 16,
                Height = 16,
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center,
            };

            return (icon, accent);
        }
        catch (Exception ex)
        {
            s_logger.LogWarning(ex, "工具栏图标解析失败，降级为文字按钮：{Title}。", attachment.Title);
            return (label, accent);
        }
    }

    /// <summary>按附着物声明的分组取主色；未声明时用主题蓝，避免所有图标同色。</summary>
    /// <param name="attachment">工具条附着物。</param>
    /// <returns>图标与悬停底色使用的主色。</returns>
    private static Color ResolveAccent(ToolbarButtonAttachment attachment) => attachment.GroupId switch
    {
        "governance" => Color.FromRgb(0x16, 0x77, 0xFF),
        "help" => Color.FromRgb(0xFA, 0x8C, 0x16),
        _ => Color.FromRgb(0x16, 0x77, 0xFF),
    };
}
