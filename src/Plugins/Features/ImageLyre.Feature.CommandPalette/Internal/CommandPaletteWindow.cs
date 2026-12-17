using AtomUI.Theme.Resources;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Avalonia.Media;
using Avalonia.Threading;
using Cangming.Logs;
using ImageLyre.Contracts;
using ImageLyre.Contracts.Commands;
using ImageLyre.Shell.Contracts.Keybinding;
using Microsoft.Extensions.Logging;
using AtomUIWindow = AtomUI.Desktop.Controls.Window;

namespace ImageLyre.Feature.CommandPalette.Internal;

/// <summary>命令面板窗口：搜索框、最近与命令分区列表、键表手势与可用性置灰。</summary>
/// <remarks>
/// 窗口无模态、无边框、宽 560、最大高 480，按拥有者居中；失活或执行命令前关闭，关闭时归还打开前焦点。
/// 窗口订阅命令注册表、可选键表与本地化变化，关闭时退订；搜索框通过 IME 组合状态接缝决定是否把 Esc/Enter/上下键留给输入法。</remarks>
internal sealed class CommandPaletteWindow : AtomUIWindow
{
    private static readonly ILogger s_logger = LogHub.For(typeof(CommandPaletteWindow));

    private readonly ICommandRegistry _commands;
    private readonly ILocalizationService _localization;
    private readonly IKeybindingService? _keybindings;
    private readonly CommandPaletteRecentStore _recents;
    private readonly CommandPaletteLifetime _lifetime;
    private readonly Window? _owner;
    private readonly IInputElement? _previousFocus;
    private readonly ICommandPaletteImeState _imeState;
    private readonly bool _ownsImeState;
    private readonly TextBox _searchBox;
    private readonly TextBlock _emptyBlock;
    private readonly ScrollViewer _resultsScroll;
    private readonly StackPanel _resultsPanel;
    private readonly List<Border> _rowControls = [];
    private readonly List<CommandPaletteItem> _visibleItems = [];
    private readonly IDisposable? _commandSubscription;
    private readonly IDisposable? _keybindingSubscription;
    private CommandPaletteMode _mode;
    private CommandPaletteResult _result = new([], CommandPaletteEmptyState.None);
    private string _query = string.Empty;
    private int _selectedIndex = -1;
    private bool _suppressQueryChange;
    private bool _opened;
    private bool _closing;
    private bool _disposed;

    /// <summary>创建一个命令面板窗口。</summary>
    /// <param name="commands">命令注册表，用于取 User 面快照、可用性与执行命令。</param>
    /// <param name="localization">本地化服务。</param>
    /// <param name="keybindings">可选键表服务；为 <see langword="null"/> 时不显示手势。</param>
    /// <param name="recents">最近命令存储。</param>
    /// <param name="lifetime">Feature 活动标记。</param>
    /// <param name="owner">拥有者窗口；为 <see langword="null"/> 时按无拥有者显示。</param>
    /// <param name="imeState">IME 组合状态接缝；为 <see langword="null"/> 时跟踪搜索框真实客户端。</param>
    /// <param name="mode">初始显示模式。</param>
    public CommandPaletteWindow(
        ICommandRegistry commands,
        ILocalizationService localization,
        IKeybindingService? keybindings,
        CommandPaletteRecentStore recents,
        CommandPaletteLifetime lifetime,
        Window? owner,
        ICommandPaletteImeState? imeState = null,
        CommandPaletteMode mode = CommandPaletteMode.Palette)
    {
        ArgumentNullException.ThrowIfNull(commands);
        ArgumentNullException.ThrowIfNull(localization);
        ArgumentNullException.ThrowIfNull(recents);
        ArgumentNullException.ThrowIfNull(lifetime);

        _commands = commands;
        _localization = localization;
        _keybindings = keybindings;
        _recents = recents;
        _lifetime = lifetime;
        _owner = owner;
        _previousFocus = owner?.FocusManager?.GetFocusedElement();
        _mode = mode;

        Title = _localization.Get(CommandPaletteStringKeys.WindowTitle);
        Width = 560;
        MaxHeight = 480;
        MinHeight = 180;
        CanResize = false;
        ShowInTaskbar = false;
        ShowActivated = true;
        WindowDecorations = WindowDecorations.None;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        SizeToContent = SizeToContent.Height;
        BindWindowBackgrounds();

        _searchBox = new TextBox
        {
            PlaceholderText = _localization.Get(CommandPaletteStringKeys.SearchPlaceholder),
            Margin = new Thickness(0, 0, 0, 8),
        };
        _searchBox.TextChanged += OnSearchTextChanged;
        _searchBox.AddHandler(InputElement.KeyDownEvent, OnSearchKeyDown, RoutingStrategies.Tunnel);

        _resultsPanel = new StackPanel
        {
            Spacing = 2,
        };
        _resultsScroll = new ScrollViewer
        {
            Content = _resultsPanel,
            Focusable = true,
            TabIndex = 1,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Padding = new Thickness(4),
        };
        _resultsScroll.AddHandler(InputElement.KeyDownEvent, OnResultsKeyDown, RoutingStrategies.Tunnel);

        _emptyBlock = new TextBlock
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            TextWrapping = TextWrapping.Wrap,
            IsVisible = false,
        };
        _emptyBlock.Bind(TextBlock.ForegroundProperty,
            new DynamicResourceExtension(SharedTokenKind.ColorTextSecondary));

        var resultsHost = new Grid();
        resultsHost.Children.Add(_resultsScroll);
        resultsHost.Children.Add(_emptyBlock);

        var root = new Grid
        {
            Margin = new Thickness(8),
            RowDefinitions = new RowDefinitions("Auto,*"),
        };
        root.Children.Add(_searchBox);
        Grid.SetRow(resultsHost, 1);
        root.Children.Add(resultsHost);
        Content = root;

        if (imeState is null)
        {
            _imeState = new CommandPaletteImeTracker(_searchBox);
            _ownsImeState = true;
        }
        else
        {
            _imeState = imeState;
            _ownsImeState = false;
        }

        _commandSubscription = _commands.AvailableCommandsChanged.Subscribe(
            new ActionObserver<CommandRegistryChange>(_ => PostRefresh()));
        _keybindingSubscription = _keybindings?.KeybindingsChanged.Subscribe(
            new ActionObserver<KeybindingChange>(_ => PostRefresh()));
        _localization.LanguageChanged += OnLanguageChanged;
        AddHandler(InputElement.KeyDownEvent, OnWindowKeyDown, RoutingStrategies.Tunnel);
        Opened += OnOpened;
        Deactivated += OnDeactivated;
        Closed += OnClosed;

        _recents.Reload();
        RefreshResults(resetSelection: true);
    }

    /// <summary>当前模式。</summary>
    internal CommandPaletteMode Mode => _mode;

    /// <summary>搜索框。</summary>
    internal TextBox SearchTextBox => _searchBox;

    /// <summary>当前搜索结果的完整模型。</summary>
    internal CommandPaletteResult CurrentResult => _result;

    /// <summary>当前可见的命令行，按最近分区在前、命令分区在后的顺序展开。</summary>
    internal IReadOnlyList<CommandPaletteItem> VisibleItems => _visibleItems.ToArray();

    /// <summary>当前选中的行；没有行或没有选择时为 <see langword="null"/>。</summary>
    internal CommandPaletteItem? SelectedItem =>
        _selectedIndex >= 0 && _selectedIndex < _visibleItems.Count
            ? _visibleItems[_selectedIndex]
            : null;

    /// <summary>当前空态提示文本；没有可见空态时为空串。</summary>
    internal string EmptyMessage => _emptyBlock.IsVisible ? _emptyBlock.Text ?? string.Empty : string.Empty;

    /// <summary>搜索框当前是否持有键盘焦点。</summary>
    internal bool IsSearchBoxFocused => _searchBox.IsFocused;

    /// <summary>结果列表当前是否持有键盘焦点。</summary>
    internal bool IsResultsListFocused => _resultsScroll.IsFocused;

    /// <summary>切换到指定模式并清空查询，同时把焦点放回搜索框。</summary>
    /// <param name="mode">目标模式。</param>
    internal void SwitchMode(CommandPaletteMode mode)
    {
        if (_disposed)
            return;

        _mode = mode;
        _suppressQueryChange = true;
        try
        {
            _searchBox.Text = string.Empty;
        }
        finally
        {
            _suppressQueryChange = false;
        }

        _query = string.Empty;
        RefreshResults(resetSelection: true);
        _searchBox.Focus();
    }

    private void BindWindowBackgrounds()
    {
        this.Bind(AtomUIWindow.ContentFrameBackgroundProperty,
            new DynamicResourceExtension(SharedTokenKind.ColorBgLayout));
        this.Bind(AtomUIWindow.TitleBarFrameBackgroundProperty,
            new DynamicResourceExtension(SharedTokenKind.ColorBgLayout));
        this.Bind(TemplatedControl.BackgroundProperty,
            new DynamicResourceExtension(SharedTokenKind.ColorBgLayout));
    }

    private void OnOpened(object? sender, EventArgs e)
    {
        _opened = true;
        _searchBox.Focus();
    }

    private void OnDeactivated(object? sender, EventArgs e)
    {
        if (_disposed || _closing || !_opened)
            return;

        _closing = true;
        Close();
    }

    private void OnClosed(object? sender, EventArgs e)
    {
        if (_disposed)
            return;

        _disposed = true;
        _localization.LanguageChanged -= OnLanguageChanged;
        _commandSubscription?.Dispose();
        _keybindingSubscription?.Dispose();
        _searchBox.TextChanged -= OnSearchTextChanged;
        _searchBox.RemoveHandler(InputElement.KeyDownEvent, OnSearchKeyDown);
        _resultsScroll.RemoveHandler(InputElement.KeyDownEvent, OnResultsKeyDown);
        RemoveHandler(InputElement.KeyDownEvent, OnWindowKeyDown);
        if (_ownsImeState && _imeState is IDisposable disposableIme)
            disposableIme.Dispose();

        if (_lifetime.IsActive)
            _recents.Flush();

        if (_previousFocus is not null)
        {
            try
            {
                _owner?.FocusManager?.Focus(_previousFocus);
            }
            catch (Exception ex)
            {
                s_logger.LogWarning(ex, "命令面板关闭后归还焦点失败。");
            }
        }
    }

    private void OnLanguageChanged(object? sender, EventArgs e)
    {
        if (_disposed)
            return;

        Dispatcher.UIThread.Post(() =>
        {
            if (_disposed)
                return;

            Title = _localization.Get(CommandPaletteStringKeys.WindowTitle);
            _searchBox.PlaceholderText = _localization.Get(CommandPaletteStringKeys.SearchPlaceholder);
            RefreshResults(resetSelection: false);
        });
    }

    private void PostRefresh()
    {
        if (_disposed)
            return;

        Dispatcher.UIThread.Post(() =>
        {
            if (!_disposed)
                RefreshResults(resetSelection: false);
        });
    }

    private void RefreshResults(bool resetSelection)
    {
        if (_disposed)
            return;

        string? selectedId = resetSelection ? null : SelectedItem?.CommandId;
        IReadOnlyList<CommandDescriptor> commands;
        try
        {
            commands = _commands.GetAllCommands(CommandSurface.User);
        }
        catch (Exception ex)
        {
            s_logger.LogError(ex, "命令面板读取命令快照失败。");
            commands = [];
        }

        Dictionary<string, string>? gestures = null;
        if (_keybindings is not null)
        {
            gestures = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (CommandDescriptor descriptor in commands)
            {
                try
                {
                    KeybindingEntry? entry = _keybindings.FindByCommand(descriptor.CommandId);
                    if (entry is { Status: KeybindingStatus.Effective, Shortcut: { } shortcut })
                        gestures[descriptor.CommandId] = shortcut.ToString();
                }
                catch (Exception ex)
                {
                    s_logger.LogWarning(ex, "命令面板读取命令 {CommandId} 手势失败。", descriptor.CommandId);
                }
            }
        }

        HashSet<string> disabled = new(StringComparer.Ordinal);
        foreach (CommandDescriptor descriptor in commands)
        {
            try
            {
                if (!_commands.CanExecute(descriptor.CommandId))
                    disabled.Add(descriptor.CommandId);
            }
            catch (Exception ex)
            {
                s_logger.LogWarning(ex, "命令面板查询命令 {CommandId} 可用性失败。", descriptor.CommandId);
                disabled.Add(descriptor.CommandId);
            }
        }

        _result = CommandPaletteSearch.Build(
            commands,
            _recents.Recent,
            _query,
            _mode,
            _localization,
            gestures,
            disabled);
        RebuildRows(selectedId);
    }

    private void RebuildRows(string? selectedId)
    {
        _resultsPanel.Children.Clear();
        _rowControls.Clear();
        _visibleItems.Clear();

        int index = 0;
        foreach (CommandPaletteSection section in _result.Sections)
        {
            _resultsPanel.Children.Add(CreateSectionHeader(
                section.Kind == CommandPaletteSectionKind.Recent
                    ? CommandPaletteStringKeys.SectionRecent
                    : CommandPaletteStringKeys.SectionCommands));

            foreach (CommandPaletteItem item in section.Items)
            {
                Border row = CreateRow(item, index);
                _resultsPanel.Children.Add(row);
                _rowControls.Add(row);
                _visibleItems.Add(item);
                index++;
            }
        }

        if (_result.EmptyState == CommandPaletteEmptyState.None)
        {
            _emptyBlock.IsVisible = false;
            _emptyBlock.Text = string.Empty;
        }
        else
        {
            _emptyBlock.Text = _localization.Get(
                _result.EmptyState == CommandPaletteEmptyState.NoRecent
                    ? CommandPaletteStringKeys.NoRecent
                    : CommandPaletteStringKeys.NoResults);
            _emptyBlock.IsVisible = true;
        }

        int nextSelection = _visibleItems.Count > 0 ? 0 : -1;
        if (selectedId is not null)
        {
            int preserved = _visibleItems.FindIndex(item => string.Equals(item.CommandId, selectedId, StringComparison.Ordinal));
            if (preserved >= 0)
                nextSelection = preserved;
        }

        _selectedIndex = nextSelection;
        ApplySelectionVisuals();
    }

    private TextBlock CreateSectionHeader(string key)
    {
        var header = new TextBlock
        {
            Text = _localization.Get(key),
            FontWeight = FontWeight.SemiBold,
            Margin = new Thickness(8, 8, 8, 4),
        };
        header.Bind(TextBlock.ForegroundProperty,
            new DynamicResourceExtension(SharedTokenKind.ColorTextTertiary));

        return header;
    }

    private Border CreateRow(CommandPaletteItem item, int index)
    {
        var content = new StackPanel();
        var title = new TextBlock
        {
            Text = item.Title,
            TextWrapping = TextWrapping.Wrap,
        };
        title.Bind(TextBlock.ForegroundProperty,
            new DynamicResourceExtension(
                item.IsEnabled ? SharedTokenKind.ColorText : SharedTokenKind.ColorTextDisabled));
        content.Children.Add(title);

        string secondary = BuildSecondaryText(item);
        if (secondary.Length > 0)
        {
            var detail = new TextBlock
            {
                Text = secondary,
                TextWrapping = TextWrapping.Wrap,
            };
            detail.Bind(TextBlock.ForegroundProperty,
                new DynamicResourceExtension(
                    item.IsEnabled ? SharedTokenKind.ColorTextSecondary : SharedTokenKind.ColorTextDisabled));
            content.Children.Add(detail);
        }

        var grid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,Auto"),
        };
        grid.Children.Add(content);

        if (item.Gesture is { Length: > 0 } gestureText)
        {
            var gesture = new TextBlock
            {
                Text = gestureText,
                Margin = new Thickness(12, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center,
            };
            gesture.Bind(TextBlock.ForegroundProperty,
                new DynamicResourceExtension(
                    item.IsEnabled ? SharedTokenKind.ColorTextTertiary : SharedTokenKind.ColorTextDisabled));
            Grid.SetColumn(gesture, 1);
            grid.Children.Add(gesture);
        }

        var row = new Border
        {
            Child = grid,
            Padding = new Thickness(8, 6),
            CornerRadius = new CornerRadius(4),
            Background = Brushes.Transparent,
        };
        row.PointerPressed += (_, e) => OnRowPointerPressed(index, e);

        return row;
    }

    private static string BuildSecondaryText(CommandPaletteItem item)
    {
        if (item.Category is { Length: > 0 } category && item.Description is { Length: > 0 } description)
            return $"{category} · {description}";

        return item.Description ?? item.Category ?? string.Empty;
    }

    private void OnRowPointerPressed(int index, PointerPressedEventArgs e)
    {
        if (_disposed)
            return;

        _resultsScroll.Focus();
        SelectIndex(index);
        if (e.ClickCount >= 2)
            _ = ExecuteSelectedAsync();

        e.Handled = true;
    }

    private void OnSearchTextChanged(object? sender, TextChangedEventArgs e)
    {
        if (_suppressQueryChange || _disposed)
            return;

        _query = _searchBox.Text ?? string.Empty;
        RefreshResults(resetSelection: true);
    }

    private void OnSearchKeyDown(object? sender, KeyEventArgs e)
    {
        if (_disposed)
            return;

        bool known = _imeState.TryGetCompositionState(out bool composing);
        if ((!known || !composing) && e.Key == Key.Tab)
        {
            e.Handled = true;
            _resultsScroll.Focus();
            return;
        }

        if (!known || composing)
            return;

        switch (e.Key)
        {
            case Key.Escape:
                e.Handled = true;
                Close();
                break;
            case Key.Enter:
                e.Handled = true;
                _ = ExecuteSelectedAsync();
                break;
            case Key.Up:
                e.Handled = true;
                MoveSelection(-1);
                break;
            case Key.Down:
                e.Handled = true;
                MoveSelection(1);
                break;
        }
    }

    private void OnResultsKeyDown(object? sender, KeyEventArgs e)
    {
        if (_disposed)
            return;

        switch (e.Key)
        {
            case Key.Escape:
                e.Handled = true;
                Close();
                break;
            case Key.Enter:
                e.Handled = true;
                _ = ExecuteSelectedAsync();
                break;
            case Key.Up:
                e.Handled = true;
                MoveSelection(-1);
                break;
            case Key.Down:
                e.Handled = true;
                MoveSelection(1);
                break;
        }
    }

    private void OnWindowKeyDown(object? sender, KeyEventArgs e)
    {
        if (_disposed || e.KeyModifiers != KeyModifiers.Control)
            return;

        if (e.Key == Key.K)
        {
            e.Handled = true;
            SwitchMode(CommandPaletteMode.Palette);
        }
        else if (e.Key == Key.D9)
        {
            e.Handled = true;
            SwitchMode(CommandPaletteMode.Recent);
        }
    }

    private void MoveSelection(int delta)
    {
        if (_visibleItems.Count == 0)
            return;

        int next = _selectedIndex < 0
            ? delta > 0 ? 0 : _visibleItems.Count - 1
            : Math.Clamp(_selectedIndex + delta, 0, _visibleItems.Count - 1);
        SelectIndex(next);
    }

    private void SelectIndex(int index)
    {
        if (_visibleItems.Count == 0)
            _selectedIndex = -1;
        else
            _selectedIndex = Math.Clamp(index, 0, _visibleItems.Count - 1);

        ApplySelectionVisuals();
    }

    private void ApplySelectionVisuals()
    {
        for (int index = 0; index < _rowControls.Count; index++)
        {
            Border row = _rowControls[index];
            if (index == _selectedIndex)
            {
                row.Bind(
                    Border.BackgroundProperty,
                    new DynamicResourceExtension(SharedTokenKind.ColorBgTextHover));
            }
            else
            {
                row.ClearValue(Border.BackgroundProperty);
                row.Background = Brushes.Transparent;
            }
        }
    }

    private async Task ExecuteSelectedAsync()
    {
        if (_disposed)
            return;

        CommandPaletteItem? item = SelectedItem;
        if (item is null || !item.IsEnabled)
            return;

        if (!_commands.CanExecute(item.CommandId))
        {
            s_logger.LogInformation("命令面板忽略已不可执行的命令 {CommandId}。", item.CommandId);
            return;
        }

        try
        {
            Close();
        }
        catch (Exception ex)
        {
            s_logger.LogError(ex, "关闭命令面板窗口失败。");
            return;
        }

        CommandResult result;
        try
        {
            result = await _commands.ExecuteAsync(item.CommandId);
        }
        catch (Exception ex)
        {
            s_logger.LogError(ex, "命令面板执行命令 {CommandId} 失败。", item.CommandId);
            return;
        }

        if (!result.IsSuccess)
        {
            s_logger.LogWarning(
                "命令面板执行命令 {CommandId} 未成功：{Message}",
                item.CommandId,
                result.ErrorMessage);
            return;
        }

        if (_lifetime.IsActive && _recents.IsActive)
        {
            _recents.Record(item.CommandId);
            _recents.Flush();
        }
    }

    private sealed class ActionObserver<T>(Action<T> onNext) : IObserver<T>
    {
        public void OnCompleted()
        {
        }

        public void OnError(Exception error)
        {
        }

        public void OnNext(T value) => onNext(value);
    }
}
