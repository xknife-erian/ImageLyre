using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using ImageLyre.Contracts;
using ImageLyre.Contracts.Diagnostics;
using ImageLyre.Contracts.Governance;
using ImageLyre.Contracts.Platform;
using ImageLyre.Governance;
using AtomTabControl = AtomUI.Desktop.Controls.TabControl;
using AtomTabItem = AtomUI.Desktop.Controls.TabItem;
using AtomTextBlock = AtomUI.Desktop.Controls.TextBlock;

namespace ImageLyre.Feature.Plugins.Internal;

/// <summary>治理面板的三页签 UI：只把 <see cref="GovernancePanelModel"/> 转成文本控件。</summary>
/// <remarks>
/// 控件在构造时创建，<see cref="Refresh"/> 只改已有文本；行数变化时才替换对应 StackPanel 的子项，
/// 不重建窗口或附着物。受限提示在顶部，红色文本即可。
/// </remarks>
internal sealed class PluginsPanel
{
    private readonly ILocalizationService _localization;
    private readonly IPluginGovernance _governance;
    private readonly Func<IPlatformCapabilities?> _platform;
    private readonly Func<IPerformanceMonitor?> _performance;
    private readonly AtomTextBlock _restricted;
    private readonly AtomTextBlock _pluginsHeader;
    private readonly AtomTextBlock _dependenciesHeader;
    private readonly AtomTextBlock _runtimeHeader;
    private readonly StackPanel _pluginsRows = new() { Spacing = 2 };
    private readonly StackPanel _dependencyRows = new() { Spacing = 2 };
    private readonly StackPanel _runtimeRows = new() { Spacing = 2 };
    private readonly AtomTabItem _pluginsTab;
    private readonly AtomTabItem _dependenciesTab;
    private readonly AtomTabItem _runtimeTab;
    private readonly List<AtomTextBlock> _pluginTexts = [];
    private readonly List<AtomTextBlock> _dependencyTexts = [];
    private readonly List<AtomTextBlock> _runtimeTexts = [];

    internal PluginsPanel(
        ILocalizationService localization,
        IPluginGovernance governance,
        Func<IPlatformCapabilities?> platform,
        Func<IPerformanceMonitor?> performance)
    {
        ArgumentNullException.ThrowIfNull(localization);
        ArgumentNullException.ThrowIfNull(governance);
        ArgumentNullException.ThrowIfNull(platform);
        ArgumentNullException.ThrowIfNull(performance);

        _localization = localization;
        _governance = governance;
        _platform = platform;
        _performance = performance;

        _restricted = new AtomTextBlock
        {
            Foreground = Brushes.Red,
            Margin = new Thickness(12, 8),
            IsVisible = false,
        };
        _pluginsHeader = Header();
        _dependenciesHeader = Header();
        _runtimeHeader = Header();

        _pluginsRows.Children.Add(_pluginsHeader);
        _dependencyRows.Children.Add(_dependenciesHeader);
        _runtimeRows.Children.Add(_runtimeHeader);

        _pluginsTab = new AtomTabItem { Content = _pluginsRows };
        _dependenciesTab = new AtomTabItem { Content = _dependencyRows };
        _runtimeTab = new AtomTabItem { Content = _runtimeRows };

        var tabs = new AtomTabControl();
        tabs.Items.Add(_pluginsTab);
        tabs.Items.Add(_dependenciesTab);
        tabs.Items.Add(_runtimeTab);

        var root = new Grid
        {
            RowDefinitions = new RowDefinitions("Auto,*"),
        };
        root.Children.Add(_restricted);
        Grid.SetRow(tabs, 1);
        root.Children.Add(tabs);
        Root = root;

        Refresh();
    }

    /// <summary>面板根控件，挂入 <c>DockPaneAttachment.Content</c>。</summary>
    internal Control Root { get; }

    /// <summary>按当前快照、语言与运行读数刷新已有控件文本。</summary>
    internal void Refresh()
    {
        GovernancePanelModel model = GovernancePanelModelBuilder.Build(
            _governance.Snapshot,
            TryPerformance(),
            TryPlatform());

        _restricted.IsVisible = model.RestrictedHint is not null;
        _restricted.Text = model.RestrictedHint is null
                               ? string.Empty
                               : $"{_localization.Get(PluginsStringKeys.Restricted)} {model.RestrictedHint}";

        _pluginsTab.Header = _localization.Get(PluginsStringKeys.TabPlugins);
        _dependenciesTab.Header = _localization.Get(PluginsStringKeys.TabDependencies);
        _runtimeTab.Header = _localization.Get(PluginsStringKeys.TabRuntime);
        _pluginsHeader.Text = _localization.Get(PluginsStringKeys.HeaderPlugins);
        _dependenciesHeader.Text = _localization.Get(PluginsStringKeys.HeaderDependencies);
        _runtimeHeader.Text = _localization.Get(PluginsStringKeys.HeaderRuntime);

        SetRows(
            _pluginsRows,
            _pluginTexts,
            [.. model.PluginRows.Select(FormatPlugin)]);

        SetRows(
            _dependencyRows,
            _dependencyTexts,
            [.. model.DependencyRows.Select(FormatDependency)]);

        SetRows(
            _runtimeRows,
            _runtimeTexts,
            [.. model.RuntimeRows.Select(FormatRuntime)]);
    }

    private PerformanceSnapshot? TryPerformance()
    {
        try
        {
            return _performance()?.GetPerformanceSnapshot();
        }
        catch
        {
            return null;
        }
    }

    private IPlatformCapabilities? TryPlatform()
    {
        try
        {
            return _platform();
        }
        catch
        {
            return null;
        }
    }

    private string FormatPlugin(PluginPanelRow row) =>
        $"{row.Id} | {row.Name} | {row.State} | {row.IsModule} | {row.Origin} | " +
        $"{string.Join(", ", row.ProvidedContracts)} | {row.DependencyCount} | {row.Grade} | {row.FailureReason ?? string.Empty}";

    private string FormatDependency(DependencyPanelRow row) =>
        $"{new string(' ', row.Indent * 2)}{row.Text}";

    private string FormatRuntime(RuntimePanelRow row)
    {
        if (row.IsAvailable)
            return $"{_localization.Get(row.LabelKey)}: {row.Value}";

        string unavailableKey = row.LabelKey == GovernancePanelRuntimeKeys.Os
                                    ? PluginsStringKeys.PlatformUnavailable
                                    : PluginsStringKeys.Unavailable;
        return $"{_localization.Get(row.LabelKey)}: {_localization.Get(unavailableKey)}";
    }

    private static AtomTextBlock Header() => new()
    {
        FontWeight = FontWeight.SemiBold,
        Margin = new Thickness(0, 0, 0, 4),
    };

    private void SetRows(StackPanel container, List<AtomTextBlock> controls, IReadOnlyList<string> texts)
    {
        if (controls.Count != texts.Count)
        {
            while (container.Children.Count > 1)
                container.Children.RemoveAt(container.Children.Count - 1);
            controls.Clear();
            foreach (string text in texts)
            {
                var block = new AtomTextBlock { Text = text };
                controls.Add(block);
                container.Children.Add(block);
            }

            if (controls.Count == 0)
                return;
        }

        for (int index = 0; index < controls.Count; index++)
            controls[index].Text = texts[index];
    }
}
