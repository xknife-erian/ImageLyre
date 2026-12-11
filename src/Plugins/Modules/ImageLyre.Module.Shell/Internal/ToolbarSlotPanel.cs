using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Shapes;
using Avalonia.Layout;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Avalonia.Media;
using AtomUI.Theme.Resources;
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
        Control content = CreateIcon(attachment);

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
                Background = null,
                BorderThickness = new Thickness(0),
                CornerRadius = new CornerRadius(4),
            };
            ToolTip.SetTip(toggle, attachment.Title);
            toggle.IsCheckedChanged += (_, _) => attachment.IsChecked = toggle.IsChecked;
            AttachPointerStates(toggle);

            return toggle;
        }

        var button = new Button
        {
            Content = content,
            Command = attachment.Command,
            Padding = new Thickness(6),
            MinWidth = 32,
            MinHeight = 28,
            Background = null,
            BorderThickness = new Thickness(0),
            CornerRadius = new CornerRadius(4),
        };
        ToolTip.SetTip(button, attachment.Title);
        AttachPointerStates(button);

        return button;
    }

    /// <summary>给按钮挂悬停与按下态：只换中性底，不改变图标颜色，不引入第二强调色。</summary>
    /// <param name="button">工具条按钮或切换按钮。</param>
    /// <remarks>
    /// 悬停底取 <c>ControlItemBgHover</c>，按下底取 <c>ControlItemBgActive</c>；两项都经动态资源解析，
    /// 明暗切换后下一次指针事件即得到新值，不在壳里保存颜色。
    /// </remarks>
    private static void AttachPointerStates(Button button)
    {
        button.PointerEntered += (_, _) => SetTokenBackground(button, SharedTokenKind.ControlItemBgHover);
        button.PointerExited += (_, _) => button.Background = null;
        button.PointerPressed += (_, _) => SetTokenBackground(button, SharedTokenKind.ControlItemBgActive);
        button.PointerReleased += (_, _) => SetTokenBackground(button, SharedTokenKind.ControlItemBgHover);
    }

    private static void SetTokenBackground(Button button, SharedTokenKind kind)
    {
        if (button.TryFindResource(kind, out object? value) && value is IBrush brush)
            button.Background = brush;
    }

    private static Control CreateIcon(ToolbarButtonAttachment attachment)
    {
        var label = new TextBlock
        {
            Text = attachment.Title,
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Center,
        };
        label.Bind(TextBlock.ForegroundProperty, new DynamicResourceExtension(SharedTokenKind.ColorText));

        if (string.IsNullOrWhiteSpace(attachment.Icon))
            return label;

        try
        {
            var icon = new Avalonia.Controls.Shapes.Path
            {
                Data = Geometry.Parse(attachment.Icon),
                Stretch = Stretch.Uniform,
                Width = 16,
                Height = 16,
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center,
            };
            icon.Bind(Shape.FillProperty, new DynamicResourceExtension(SharedTokenKind.ColorText));

            return icon;
        }
        catch (Exception ex)
        {
            s_logger.LogWarning(ex, "工具栏图标解析失败，降级为文字按钮：{Title}。", attachment.Title);
            return label;
        }
    }
}
