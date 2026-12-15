using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Avalonia.Media;
using Avalonia.Threading;
using AtomUI.Theme.Resources;
using Cangming.Logs;
using ImageLyre.Contracts;
using ImageLyre.Contracts.Preferences;
using Microsoft.Extensions.Logging;
using AtomButton = AtomUI.Desktop.Controls.Button;
using AtomCheckBox = AtomUI.Desktop.Controls.CheckBox;
using AtomLineEdit = AtomUI.Desktop.Controls.LineEdit;
using AtomNumericUpDown = AtomUI.Desktop.Controls.NumericUpDown;
using AtomSelect = AtomUI.Desktop.Controls.Select;
using AtomSelectOption = AtomUI.Desktop.Controls.SelectOption;
using AtomSelectOptionContract = AtomUI.Desktop.Controls.ISelectOption;
using AtomTextBlock = AtomUI.Desktop.Controls.TextBlock;
using AtomTreeItemClickedEventArgs = AtomUI.Desktop.Controls.TreeItemClickedEventArgs;
using AtomTreeView = AtomUI.Desktop.Controls.TreeView;
using AtomTreeViewItem = AtomUI.Desktop.Controls.TreeViewItem;
using AtomUIWindow = AtomUI.Desktop.Controls.Window;
using PreferenceEntry = ImageLyre.Contracts.Preferences.Preference;

namespace ImageLyre.Feature.Preference.Internal;

/// <summary>首选项窗口：左侧按分组建树，右侧按选项板参数渲染编辑器，底部保存与关闭。</summary>
/// <remarks>
/// <para>
/// 窗口由 Feature 在菜单点击时创建，不进入槽位；关闭即释放，不缓存控件。编辑器直接读写服务里
/// <see cref="PreferenceEntry"/> 实例的 <c>CurrentValue</c>，不建第二套模型，保存由
/// <see cref="PreferenceEditSession"/> 交给 <c>MultiModifyPreference</c>。
/// </para>
/// <para>
/// 主题：窗口底、标题栏与内容框绑 <c>ColorBgLayout</c>，次要文字与分隔线绑各自的令牌，随明暗由资源系统刷新，
/// C# 里不写任何颜色字面量，也不调用主题切换 API。基类用 AtomUI 的 <c>Window</c>，与壳保持同一条 UI 路线，
/// 因为候选下拉等控件需要 OverlayLayer。
/// </para>
/// </remarks>
internal sealed class PreferenceWindow : AtomUIWindow
{
    private static readonly ILogger s_logger = LogHub.For(typeof(PreferenceWindow));

    private readonly Lazy<IPreferencesService> _service;
    private readonly ILocalizationService _localization;
    private readonly PreferenceEditSession _session;
    private readonly AtomTreeView _treeView;
    private readonly StackPanel _editorPanel;
    private readonly ScrollViewer _editorScroll;
    private readonly AtomTextBlock _emptyBlock;
    private readonly AtomTextBlock _statusBlock;
    private readonly AtomButton _saveButton;
    private readonly AtomButton _closeButton;
    private readonly Dictionary<PreferenceTreeNode, AtomTreeViewItem> _treeItems = [];

    private AtomTreeViewItem? _generalTreeItem;
    private PreferenceTreeNode? _selectedNode;
    private PreferenceSaveOutcome? _lastOutcome;
    private bool _disposed;

    /// <summary>创建一个首选项窗口。</summary>
    /// <param name="service">首选项服务的延迟访问器，用于读取选项板偏好与保存；构造不立即求值。</param>
    /// <param name="localization">本地化服务，用于取文案并订阅语言切换。</param>
    /// <exception cref="ArgumentNullException">任一参数为 <see langword="null"/>。</exception>
    public PreferenceWindow(Lazy<IPreferencesService> service, ILocalizationService localization)
    {
        ArgumentNullException.ThrowIfNull(service);
        ArgumentNullException.ThrowIfNull(localization);

        _service = service;
        _localization = localization;
        _session = new PreferenceEditSession(service);

        Title = _localization.Get(PreferenceStringKeys.WindowTitle);
        Width = 860;
        Height = 620;
        CanResize = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        BindWindowBackgrounds();

        _treeView = new AtomTreeView
        {
            IsShowLine = true,
            EmptyIndicator = _localization.Get(PreferenceStringKeys.EmptyTree),
        };
        _treeView.ItemClicked += OnTreeItemClicked;
        _treeView.SelectionChanged += OnTreeSelectionChanged;

        _editorPanel = new StackPanel();
        _editorScroll = new ScrollViewer
        {
            Content = _editorPanel,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Padding = new Thickness(16),
        };

        _emptyBlock = CreateSecondaryText(_localization.Get(PreferenceStringKeys.EmptyGroup));
        _emptyBlock.TextWrapping = TextWrapping.Wrap;

        _statusBlock = CreateSecondaryText(string.Empty);
        _statusBlock.VerticalAlignment = VerticalAlignment.Center;
        _statusBlock.TextWrapping = TextWrapping.Wrap;
        _statusBlock.Margin = new Thickness(0, 0, 12, 0);

        _saveButton = new AtomButton { Margin = new Thickness(0, 0, 8, 0) };
        _saveButton.Click += OnSaveClicked;

        _closeButton = new AtomButton();
        _closeButton.Click += (_, _) => Close();

        Content = BuildLayout();
        RefreshTexts();
        BuildTree();

        _localization.LanguageChanged += OnLanguageChanged;
        Closed += OnClosed;
    }

    /// <summary>把窗口、标题栏与内容框的底绑到 <c>ColorBgLayout</c>，随明暗自动更新。</summary>
    private void BindWindowBackgrounds()
    {
        this.Bind(AtomUIWindow.ContentFrameBackgroundProperty,
            new DynamicResourceExtension(SharedTokenKind.ColorBgLayout));
        this.Bind(AtomUIWindow.TitleBarFrameBackgroundProperty,
            new DynamicResourceExtension(SharedTokenKind.ColorBgLayout));
        this.Bind(TemplatedControl.BackgroundProperty,
            new DynamicResourceExtension(SharedTokenKind.ColorBgLayout));
    }

    private static AtomTextBlock CreateSecondaryText(string text)
    {
        var block = new AtomTextBlock { Text = text };
        block.Bind(AtomTextBlock.ForegroundProperty,
            new DynamicResourceExtension(SharedTokenKind.ColorTextSecondary));

        return block;
    }

    /// <summary>拼装左右分栏与底部按钮栏。</summary>
    private Control BuildLayout()
    {
        var treeHost = new Border
        {
            Child = _treeView,
            Padding = new Thickness(8, 8, 4, 8),
            BorderThickness = new Thickness(0, 0, 1, 0),
        };
        treeHost.Bind(Border.BorderBrushProperty,
            new DynamicResourceExtension(SharedTokenKind.ColorBorderSecondary));

        var body = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("180,*"),
        };
        body.Children.Add(treeHost);
        Grid.SetColumn(_editorScroll, 1);
        body.Children.Add(_editorScroll);

        var footerGrid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,Auto,Auto"),
        };
        footerGrid.Children.Add(_statusBlock);
        Grid.SetColumn(_saveButton, 1);
        footerGrid.Children.Add(_saveButton);
        Grid.SetColumn(_closeButton, 2);
        footerGrid.Children.Add(_closeButton);

        var footer = new Border
        {
            Child = footerGrid,
            Padding = new Thickness(12, 8),
            BorderThickness = new Thickness(0, 1, 0, 0),
        };
        footer.Bind(Border.BorderBrushProperty,
            new DynamicResourceExtension(SharedTokenKind.ColorBorderSecondary));

        var root = new DockPanel();
        DockPanel.SetDock(footer, Dock.Bottom);
        root.Children.Add(footer);
        root.Children.Add(body);

        return root;
    }

    /// <summary>从服务当前的首选项重建整棵树，并选中第一个节点。</summary>
    private void BuildTree()
    {
        _treeItems.Clear();
        _generalTreeItem = null;
        _treeView.Items.Clear();

        IReadOnlyList<PreferenceTreeNode> nodes = PreferenceTreeBuilder.Build(
            _service.Value.GetAllPaletteOrientedPreferences(),
            _localization.Get(PreferenceStringKeys.GeneralGroup));

        foreach (PreferenceTreeNode node in nodes)
            _treeView.Items.Add(CreateTreeItem(node));

        if (nodes.Count > 0)
            SelectNode(nodes[0]);
        else
            RefreshEditors(null);
    }

    private AtomTreeViewItem CreateTreeItem(PreferenceTreeNode node)
    {
        var item = new AtomTreeViewItem
        {
            Header = node.Name,
            Tag = node,
            IsExpanded = true,
        };

        if (node.IsGeneral)
            _generalTreeItem = item;

        foreach (PreferenceTreeNode child in node.Children)
            item.Items.Add(CreateTreeItem(child));

        _treeItems[node] = item;

        return item;
    }

    /// <summary>把某个节点设为当前页：会话换页、右侧重绘、树上同步选中。</summary>
    private void SelectNode(PreferenceTreeNode node)
    {
        _selectedNode = node;
        _session.SelectNode(node);
        RefreshEditors(node);

        if (_treeItems.TryGetValue(node, out AtomTreeViewItem? item) && !item.IsSelected)
            item.IsSelected = true;
    }

    private void OnTreeItemClicked(object? sender, AtomTreeItemClickedEventArgs e)
    {
        if (e.ViewItem.Tag is PreferenceTreeNode node && !ReferenceEquals(node, _selectedNode))
            SelectNode(node);
    }

    private void OnTreeSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        PreferenceTreeNode? node = _treeView.SelectedItem switch
        {
            AtomTreeViewItem item => item.Tag as PreferenceTreeNode,
            PreferenceTreeNode direct => direct,
            _ => null,
        };

        if (node is not null && !ReferenceEquals(node, _selectedNode))
            SelectNode(node);
    }

    /// <summary>按选中节点的偏好重建右侧编辑器列表；没有可编辑项时显示空态提示。</summary>
    private void RefreshEditors(PreferenceTreeNode? node)
    {
        _editorPanel.Children.Clear();

        if (node is null || node.Preferences.Count == 0)
        {
            _editorPanel.Children.Add(_emptyBlock);

            return;
        }

        foreach (PreferenceEntry preference in node.Preferences)
            _editorPanel.Children.Add(CreateEditorRow(preference));
    }

    private Control CreateEditorRow(PreferenceEntry preference)
    {
        PreferencePaletteParams? palette = preference.PreferencePaletteParams;

        var label = new AtomTextBlock
        {
            Text = string.IsNullOrWhiteSpace(palette?.PaletteTitle)
                       ? preference.PreferenceKey.Key
                       : palette.PaletteTitle,
            VerticalAlignment = VerticalAlignment.Top,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 4, 12, 0),
        };

        Control editor = PreferenceEditorKindResolver.Resolve(palette) switch
        {
            PreferenceEditorKind.Bool => CreateBoolEditor(preference),
            PreferenceEditorKind.Numeric => CreateNumericEditor(preference, (NumericPreferencePaletteParams)palette!),
            PreferenceEditorKind.Text or PreferenceEditorKind.Path or PreferenceEditorKind.FilePath
                => CreateTextEditor(preference),
            PreferenceEditorKind.Candidate => CreateCandidateEditor(preference, (CandidatePreferencePaletteParams)palette!),
            _ => CreateReadOnlyEditor(preference, palette),
        };

        var row = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("220,*"),
            Margin = new Thickness(0, 0, 0, 12),
        };
        row.Children.Add(label);
        Grid.SetColumn(editor, 1);
        row.Children.Add(editor);

        return row;
    }

    private static Control CreateBoolEditor(PreferenceEntry preference)
    {
        var checkBox = new AtomCheckBox
        {
            IsChecked = preference.CurrentValue is true,
            VerticalAlignment = VerticalAlignment.Center,
        };
        checkBox.IsCheckedChanged += (_, _) => preference.CurrentValue = checkBox.IsChecked ?? false;

        return checkBox;
    }

    private static Control CreateNumericEditor(PreferenceEntry preference, NumericPreferencePaletteParams palette)
    {
        var numericUpDown = new AtomNumericUpDown
        {
            Minimum = (decimal)palette.MinValue,
            Maximum = (decimal)palette.MaxValue,
            Increment = 1,
            FormatString = "F" + palette.Digit.ToString(CultureInfo.InvariantCulture),
            Value = ToDecimal(preference.CurrentValue),
            Width = 180,
            HorizontalAlignment = HorizontalAlignment.Left,
        };
        numericUpDown.ValueChanged += (_, _) =>
        {
            if (numericUpDown.Value is { } value)
                preference.CurrentValue = ConvertNumeric(value, preference.CurrentValue);
        };

        return numericUpDown;
    }

    private static Control CreateTextEditor(PreferenceEntry preference)
    {
        // ponytail: 路径与文件路径都只用文本框手输；加浏览对话框时在这里按 Path/FilePath 分叉，不改选项板契约。
        var lineEdit = new AtomLineEdit
        {
            Text = Convert.ToString(preference.CurrentValue, CultureInfo.InvariantCulture) ?? string.Empty,
            Width = 260,
            HorizontalAlignment = HorizontalAlignment.Left,
        };
        lineEdit.TextChanged += (_, _) => preference.CurrentValue = lineEdit.Text ?? string.Empty;

        return lineEdit;
    }

    private static Control CreateCandidateEditor(PreferenceEntry preference,
                                                 CandidatePreferencePaletteParams palette)
    {
        var select = new AtomSelect
        {
            Width = 260,
            HorizontalAlignment = HorizontalAlignment.Left,
        };

        List<(AtomSelectOption Option, object Candidate, int Index)> options = [];
        IList<object> candidates = [.. palette.CandidatesLoader()];

        for (var index = 0; index < candidates.Count; index++)
        {
            var candidate = candidates[index];
            var text = FormatCandidate(candidate, palette.DisplayMemberPath);
            var option = new AtomSelectOption
            {
                Content = text,
                Header = text,
            };
            select.Options.Add(option);
            options.Add((option, candidate, index));
        }

        var current = preference.CurrentValue;
        var initial = options.FirstOrDefault(
            entry => Equals(ResolveStoredValue(entry.Candidate, entry.Index, palette), current));

        if (initial.Option is not null)
            select.SelectedOption = initial.Option;

        select.SelectionChanged += (_, _) =>
        {
            AtomSelectOptionContract? selected = select.SelectedOption;

            if (selected is null)
                return;

            var matched = options.FirstOrDefault(
                entry => ReferenceEquals(entry.Option, selected)
                         || string.Equals(entry.Option.Header?.ToString(), selected.Header?.ToString(), StringComparison.Ordinal));

            preference.CurrentValue = ResolveStoredValue(matched.Candidate, matched.Index, palette);
        };

        return select;
    }

    private static Control CreateReadOnlyEditor(PreferenceEntry preference, PreferencePaletteParams? palette)
    {
        // 不支持的选项板类型只读显示类型名与当前值，不抛异常；密码与速度都落在这条路径上。
        var typeName = palette?.GetType().Name ?? "null";
        var valueText = Convert.ToString(preference.CurrentValue, CultureInfo.InvariantCulture) ?? string.Empty;
        var block = CreateSecondaryText($"{typeName}：{valueText}");
        block.TextWrapping = TextWrapping.Wrap;
        block.VerticalAlignment = VerticalAlignment.Center;

        return block;
    }

    private static object ResolveStoredValue(object candidate, int index, CandidatePreferencePaletteParams palette) =>
        palette.SelectionType switch
        {
            SelectionType.SelectedValue => ReadMember(candidate, palette.SelectedValuePath) ?? candidate,
            SelectionType.SelectedIndex => index,
            _ => candidate,
        };

    private static object? ReadMember(object candidate, string memberPath)
    {
        if (string.IsNullOrEmpty(memberPath))
            return null;

        var property = candidate.GetType().GetProperty(memberPath);

        return property?.GetValue(candidate);
    }

    private static string FormatCandidate(object candidate, string memberPath) =>
        Convert.ToString(ReadMember(candidate, memberPath), CultureInfo.InvariantCulture)
        ?? Convert.ToString(candidate, CultureInfo.InvariantCulture)
        ?? string.Empty;

    private static decimal ToDecimal(object? value)
    {
        try
        {
            return value is null ? 0m : Convert.ToDecimal(value, CultureInfo.InvariantCulture);
        }
        catch (Exception ex) when (ex is FormatException or InvalidCastException or OverflowException)
        {
            return 0m;
        }
    }

    private static object ConvertNumeric(decimal value, object current)
    {
        Type target = current switch
        {
            sbyte or byte or short or ushort or int or uint or long or ulong or float or double or decimal
                => current.GetType(),
            _ => typeof(double),
        };

        return Convert.ChangeType(value, target, CultureInfo.InvariantCulture);
    }

    private void OnSaveClicked(object? sender, RoutedEventArgs e)
    {
        PreferenceSaveOutcome outcome = _session.Save();
        _lastOutcome = outcome;
        RefreshStatus();

        if (outcome == PreferenceSaveOutcome.Failed)
            s_logger.LogError(_session.LastError, "保存首选项失败。");
    }

    private void RefreshStatus() =>
        _statusBlock.Text = _lastOutcome is { } outcome
            ? _localization.Get(outcome == PreferenceSaveOutcome.Saved
                                     ? PreferenceStringKeys.SaveSucceeded
                                     : PreferenceStringKeys.SaveFailed)
            : string.Empty;

    private void OnLanguageChanged(object? sender, EventArgs e) =>
        Dispatcher.UIThread.Post(RefreshTexts);

    private void OnClosed(object? sender, EventArgs e)
    {
        _disposed = true;
        _localization.LanguageChanged -= OnLanguageChanged;
    }

    private void RefreshTexts()
    {
        if (_disposed)
            return;

        Title = _localization.Get(PreferenceStringKeys.WindowTitle);
        _saveButton.Content = _localization.Get(PreferenceStringKeys.Save);
        _closeButton.Content = _localization.Get(PreferenceStringKeys.Close);
        _emptyBlock.Text = _localization.Get(PreferenceStringKeys.EmptyGroup);
        _treeView.EmptyIndicator = _localization.Get(PreferenceStringKeys.EmptyTree);
        RefreshStatus();

        if (_generalTreeItem is not null)
            _generalTreeItem.Header = _localization.Get(PreferenceStringKeys.GeneralGroup);
    }
}
