using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Input.Platform;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Cangming.Logs;
using ImageLyre.Contracts;
using ImageLyre.Contracts.Diagnostics;
using ImageLyre.Contracts.Governance;
using Microsoft.Extensions.Logging;
using AtomButton = AtomUI.Desktop.Controls.Button;
using AtomTextBlock = AtomUI.Desktop.Controls.TextBlock;
using AtomUIWindow = AtomUI.Desktop.Controls.Window;

namespace ImageLyre.Feature.Plugins;

/// <summary>插件中心只读模态窗口：左侧插件/诊断导航，右侧插件、概览、依赖、槽位、启动与日志页。</summary>
/// <remarks>
/// 窗口由 <see cref="PluginsFeature"/> 单实例持有和关闭；订阅治理、槽位与语言变化并在 UI 线程合并刷新，关闭时取消在途读取并退订。
/// 窗口只消费宿主契约，不直接引用插件管理器、安装服务或 Bootstrap/App/UI.Desktop 实现。
/// </remarks>
internal sealed class PluginCenterWindow : AtomUIWindow
{
    private static readonly ILogger s_logger = LogHub.For(typeof(PluginCenterWindow));

    private readonly ILocalizationService _localization;
    private readonly IPluginGovernance _governance;
    private readonly IPluginProtectionPolicy _protection;
    private readonly IPluginOperationAvailability _operations;
    private readonly ISelfCheckDiagnostics? _selfCheck;
    private readonly ISlotDiagnostics? _slotDiagnostics;
    private readonly Lazy<IPerformanceMonitor>? _performance;
    private readonly Func<Window?>? _ownerProvider;
    private readonly PluginCenterReportService _report;
    private readonly CancellationTokenSource _lifetime = new();
    private readonly StackPanel _content = new() { Margin = new Thickness(20), Spacing = 8 };
    private readonly AtomButton _pluginsNav;
    private readonly AtomButton _diagnosticsNav;
    private readonly AtomButton _overviewNav;
    private readonly AtomButton _dependenciesNav;
    private readonly AtomButton _slotsNav;
    private readonly AtomButton _startupLogsNav;
    private readonly AtomButton _refreshButton;
    private readonly AtomButton _closeButton;
    private readonly string _outputDirectory;
    private PluginSnapshot? _snapshot;
    private SelfCheckSnapshot? _selfCheckSnapshot;
    private PerformanceSnapshot? _performanceSnapshot;
    private SlotTableSnapshot? _slotSnapshot;
    private LogTailResult? _recentLog;
    private SelfCheckSupportPackagePreview? _lastPreview;
    private string? _selectedPluginId;
    private string _reportStatus = string.Empty;
    private CheckBox? _logTailCheckBox;
    private TextBox? _previewBox;
    private AtomTextBlock? _reportStatusText;
    private int _pendingRefresh;
    private int _refreshPosted;
    private bool _initialized;
    private bool _closed;
    private Page _page = Page.Plugins;

    /// <summary>创建插件中心窗口并装配导航与事件订阅；构造时不读取异步服务。</summary>
    internal PluginCenterWindow(
        ILocalizationService localization,
        IPluginGovernance governance,
        IPluginProtectionPolicy protection,
        IPluginOperationAvailability operations,
        ISelfCheckDiagnostics? selfCheck,
        ISlotDiagnostics? slotDiagnostics,
        Lazy<IPerformanceMonitor>? performance,
        Func<Window?>? ownerProvider)
    {
        ArgumentNullException.ThrowIfNull(localization);
        ArgumentNullException.ThrowIfNull(governance);
        ArgumentNullException.ThrowIfNull(protection);
        ArgumentNullException.ThrowIfNull(operations);

        _localization = localization;
        _governance = governance;
        _protection = protection;
        _operations = operations;
        _selfCheck = selfCheck;
        _slotDiagnostics = slotDiagnostics;
        _performance = performance;
        _ownerProvider = ownerProvider;
        _report = new PluginCenterReportService(selfCheck);
        _outputDirectory = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
            "ImageLyre");

        Width = 960;
        Height = 640;
        MinWidth = 820;
        MinHeight = 520;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Title = T(PluginsStringKeys.WindowTitle);

        _pluginsNav = CreateNavButton(PluginsStringKeys.NavPlugins, Page.Plugins);
        _diagnosticsNav = CreateNavButton(PluginsStringKeys.NavDiagnostics, Page.Overview);
        _overviewNav = CreateSubNavButton(PluginsStringKeys.DiagnosticsOverview, Page.Overview);
        _dependenciesNav = CreateSubNavButton(PluginsStringKeys.DiagnosticsDependencies, Page.Dependencies);
        _slotsNav = CreateSubNavButton(PluginsStringKeys.DiagnosticsSlots, Page.Slots);
        _startupLogsNav = CreateSubNavButton(PluginsStringKeys.DiagnosticsStartupLogs, Page.StartupLogs);
        _refreshButton = new AtomButton { HorizontalAlignment = HorizontalAlignment.Stretch };
        _refreshButton.Click += OnRefreshClicked;
        _closeButton = new AtomButton { HorizontalAlignment = HorizontalAlignment.Stretch };
        _closeButton.Click += (_, _) => Close();

        var nav = new StackPanel { Margin = new Thickness(12), Spacing = 6 };
        nav.Children.Add(_pluginsNav);
        nav.Children.Add(_diagnosticsNav);
        nav.Children.Add(new AtomTextBlock
        {
            Text = T(PluginsStringKeys.NavDiagnostics),
            Opacity = 0.65,
            Margin = new Thickness(6, 10, 0, 2),
        });
        nav.Children.Add(_overviewNav);
        nav.Children.Add(_dependenciesNav);
        nav.Children.Add(_slotsNav);
        nav.Children.Add(_startupLogsNav);
        nav.Children.Add(_refreshButton);
        nav.Children.Add(_closeButton);

        var root = new Grid { ColumnDefinitions = new ColumnDefinitions("180,*") };
        root.Children.Add(nav);
        var scroller = new ScrollViewer { Content = _content };
        Grid.SetColumn(scroller, 1);
        root.Children.Add(scroller);
        Content = root;

        _governance.Changed += OnGovernanceChanged;
        _localization.LanguageChanged += OnLanguageChanged;
        if (_slotDiagnostics is not null)
            _slotDiagnostics.Changed += OnSlotChanged;
        Closed += OnClosed;
    }

    /// <summary>打开窗口：已有拥有者时用模态 ShowDialog，否则退回 Show。</summary>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>打开请求完成的任务。</returns>
    internal async Task ShowAsync(CancellationToken cancellationToken)
    {
        if (_closed)
            return;

        if (!_initialized)
        {
            await RefreshAllAsync(cancellationToken).ConfigureAwait(true);
            _initialized = true;
        }

        cancellationToken.ThrowIfCancellationRequested();
        Window? owner = _ownerProvider?.Invoke()
            ?? (Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.MainWindow;
        if (owner is { IsVisible: true })
        {
            await ShowDialog(owner).ConfigureAwait(true);
            return;
        }

        Show();
    }

    private async Task RefreshAllAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        _snapshot = _governance.Snapshot;
        _performanceSnapshot = PluginCenterModel.TryReadPerformance(_performance);
        _selfCheckSnapshot = await CaptureSelfCheckAsync(cancellationToken).ConfigureAwait(true);
        _slotSnapshot = await CaptureSlotsAsync(cancellationToken).ConfigureAwait(true);
        _recentLog = await ReadRecentLogAsync(cancellationToken).ConfigureAwait(true);
        if (_closed)
            return;

        RebuildPage();
    }

    private async Task<SelfCheckSnapshot?> CaptureSelfCheckAsync(CancellationToken cancellationToken)
    {
        if (_selfCheck is null)
            return null;

        try
        {
            return await _selfCheck.CaptureAsync(cancellationToken).ConfigureAwait(true);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            s_logger.LogWarning(ex, "插件中心读取自检快照失败。");
            return null;
        }
    }

    private async Task<SlotTableSnapshot?> CaptureSlotsAsync(CancellationToken cancellationToken)
    {
        if (_slotDiagnostics is null)
            return null;

        try
        {
            return await _slotDiagnostics.CaptureAsync(cancellationToken).ConfigureAwait(true);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            s_logger.LogWarning(ex, "插件中心读取槽位快照失败。");
            return null;
        }
    }

    private async Task<LogTailResult?> ReadRecentLogAsync(CancellationToken cancellationToken)
    {
        if (_selfCheck is null || _selfCheckSnapshot is null)
            return null;

        try
        {
            return await _selfCheck.ReadRecentLogAsync(200, 64 * 1024, cancellationToken).ConfigureAwait(true);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            s_logger.LogWarning(ex, "插件中心读取最近日志失败。");
            return null;
        }
    }

    private async void OnRefreshClicked(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (_closed)
            return;

        try
        {
            await RefreshAllAsync(_lifetime.Token).ConfigureAwait(true);
        }
        catch (OperationCanceledException)
        {
            // 关闭或停止时取消刷新。
        }
        catch (Exception ex)
        {
            s_logger.LogWarning(ex, "插件中心手动刷新失败。");
        }
    }

    private void OnGovernanceChanged(object? sender, EventArgs e) => ScheduleRefresh(1);

    private void OnSlotChanged(object? sender, EventArgs e) => ScheduleRefresh(2);

    private void OnLanguageChanged(object? sender, EventArgs e) => ScheduleRefresh(4);

    private void ScheduleRefresh(int flag)
    {
        if (_closed)
            return;

        Interlocked.Or(ref _pendingRefresh, flag);
        if (Interlocked.Exchange(ref _refreshPosted, 1) == 0)
            Dispatcher.UIThread.Post(() => _ = ProcessRefreshAsync(), DispatcherPriority.Background);
    }

    private async Task ProcessRefreshAsync()
    {
        try
        {
            Interlocked.Exchange(ref _refreshPosted, 0);
            int flags = Interlocked.Exchange(ref _pendingRefresh, 0);
            if (_closed)
                return;

            if ((flags & 1) != 0)
                _snapshot = _governance.Snapshot;
            if ((flags & 2) != 0)
                _slotSnapshot = await CaptureSlotsAsync(_lifetime.Token).ConfigureAwait(true);
            if ((flags & 4) != 0)
                RefreshChrome();
            if (!_closed)
                RebuildPage();
        }
        catch (OperationCanceledException)
        {
            // 窗口关闭时取消。
        }
        catch (Exception ex)
        {
            s_logger.LogWarning(ex, "插件中心合并刷新失败。");
        }
    }

    private void OnClosed(object? sender, EventArgs e)
    {
        if (_closed)
            return;

        _closed = true;
        _governance.Changed -= OnGovernanceChanged;
        _localization.LanguageChanged -= OnLanguageChanged;
        if (_slotDiagnostics is not null)
            _slotDiagnostics.Changed -= OnSlotChanged;
        _lifetime.Cancel();
        _lifetime.Dispose();
    }

    private void RefreshChrome()
    {
        Title = T(PluginsStringKeys.WindowTitle);
        _pluginsNav.Content = T(PluginsStringKeys.NavPlugins);
        _diagnosticsNav.Content = T(PluginsStringKeys.NavDiagnostics);
        _overviewNav.Content = T(PluginsStringKeys.DiagnosticsOverview);
        _dependenciesNav.Content = T(PluginsStringKeys.DiagnosticsDependencies);
        _slotsNav.Content = T(PluginsStringKeys.DiagnosticsSlots);
        _startupLogsNav.Content = T(PluginsStringKeys.DiagnosticsStartupLogs);
        _refreshButton.Content = T(PluginsStringKeys.Refresh);
        _closeButton.Content = T(PluginsStringKeys.Close);
    }

    private void RebuildPage()
    {
        if (_closed || _snapshot is null)
            return;

        _content.Children.Clear();
        switch (_page)
        {
            case Page.Plugins:
                BuildPluginsPage();
                break;
            case Page.Overview:
                BuildOverviewPage();
                break;
            case Page.Dependencies:
                BuildDependenciesPage();
                break;
            case Page.Slots:
                BuildSlotsPage();
                break;
            case Page.StartupLogs:
                BuildStartupLogsPage();
                break;
        }
    }

    private void BuildPluginsPage()
    {
        PluginCenterPluginPage page = PluginCenterModel.BuildPluginPage(_snapshot!, _protection, _localization);
        AddHeading(PluginsStringKeys.NavPlugins);
        AddLine(PluginsStringKeys.CoreGroup);
        AddLine(PluginsStringKeys.CoreGroupNote);
        foreach (PluginCenterUserRow row in page.CoreRows)
            AddPluginRow(row);
        foreach (PluginCenterUserRow row in page.OtherRows)
            AddPluginRow(row);
        if (page.ShowEmptyThirdParty)
            AddLine(PluginsStringKeys.EmptyThirdParty);

        PluginRecord? selected = _selectedPluginId is null
            ? null
            : _snapshot!.Plugins.FirstOrDefault(plugin => plugin.Id == _selectedPluginId);
        AddLine(selected is null
            ? PluginsStringKeys.NoDetail
            : PluginCenterModel.BuildPluginDetail(selected, _protection, _operations, _localization));
    }

    private void AddPluginRow(PluginCenterUserRow row)
    {
        var panel = new StackPanel { Spacing = 2, Margin = new Thickness(8, 4) };
        var header = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10 };
        header.Children.Add(new AtomTextBlock { Text = row.Name, FontWeight = Avalonia.Media.FontWeight.SemiBold });
        header.Children.Add(new AtomTextBlock { Text = row.Version });
        header.Children.Add(new AtomTextBlock { Text = row.State });
        if (row.IsCore)
            header.Children.Add(new AtomTextBlock { Text = T(PluginsStringKeys.CoreBadge), Opacity = 0.7 });
        PluginRecord? plugin = _snapshot!.Plugins.FirstOrDefault(candidate => candidate.Name == row.Name);
        if (plugin is not null)
        {
            var detailButton = new AtomButton { Content = T(PluginsStringKeys.PluginDetail) };
            detailButton.Click += (_, _) =>
            {
                _selectedPluginId = plugin.Id;
                RebuildPage();
            };
            header.Children.Add(detailButton);
        }
        panel.Children.Add(header);
        if (!string.IsNullOrWhiteSpace(row.FailureReason))
            panel.Children.Add(new AtomTextBlock
            {
                Text = $"{T(PluginsStringKeys.PluginFailure)}{row.FailureReason}",
                TextWrapping = TextWrapping.Wrap,
            });
        _content.Children.Add(panel);
    }

    private void BuildOverviewPage()
    {
        AddHeading(PluginsStringKeys.OverviewHeading);
        PluginCenterHealthResult health = PluginCenterModel.EvaluateHealth(_snapshot!);
        string healthText = health.Health switch
        {
            PluginCenterHealth.Normal => T(PluginsStringKeys.HealthNormal),
            PluginCenterHealth.Degraded => T(PluginsStringKeys.HealthDegraded),
            PluginCenterHealth.Restricted => T(PluginsStringKeys.HealthRestricted),
            _ => T(PluginsStringKeys.HealthFailed),
        };
        AddLine($"{T(PluginsStringKeys.HealthSummary)}{healthText}");
        if (health.Affected.Count > 0)
            AddLine($"{T(PluginsStringKeys.AffectedCapabilities)}{string.Join(T(PluginsStringKeys.StatusListSeparator), health.Affected)}");
        string nextStep = health.Health switch
        {
            PluginCenterHealth.Normal => T(PluginsStringKeys.NextStepHealthy),
            PluginCenterHealth.Restricted => T(PluginsStringKeys.NextStepRestricted),
            _ => T(PluginsStringKeys.NextStepDiagnose),
        };
        AddLine($"{T(PluginsStringKeys.NextStep)}{nextStep}");

        AddSubHeading(PluginsStringKeys.OverviewRuntime);
        if (_selfCheckSnapshot is { } self)
        {
            AddLine($"{T(PluginsStringKeys.RuntimeOs)}: {self.OsDescription}（{T(PluginsStringKeys.RuntimeSourceSelfCheck)}）");
            AddLine($"{T(PluginsStringKeys.RuntimeMemory)}: {(self.WorkingSetBytes / 1024d / 1024d).ToString("F1", CultureInfo.InvariantCulture)} MB（{T(PluginsStringKeys.RuntimeSourceSelfCheck)}）");
            AddLine($"{T(PluginsStringKeys.RuntimeUptime)}: {FormatUptime(self)}（{T(PluginsStringKeys.RuntimeSourceSelfCheck)}）");
        }
        else
        {
            AddLine($"{T(PluginsStringKeys.RuntimeOs)}: {T(PluginsStringKeys.RuntimeUnavailableSelfCheck)}");
            AddLine($"{T(PluginsStringKeys.RuntimeMemory)}: {T(PluginsStringKeys.RuntimeUnavailableSelfCheck)}");
            AddLine($"{T(PluginsStringKeys.RuntimeUptime)}: {T(PluginsStringKeys.RuntimeUnavailableSelfCheck)}");
        }
        if (_performanceSnapshot is { } performance)
        {
            AddLine($"{T(PluginsStringKeys.RuntimeThreads)}: {performance.ThreadCount}（{T(PluginsStringKeys.RuntimeSourcePerformance)}）");
            AddLine($"{T(PluginsStringKeys.RuntimeCpu)}: {performance.CpuPercent.ToString("F1", CultureInfo.InvariantCulture)}%（{T(PluginsStringKeys.RuntimeSourcePerformance)}）");
        }
        else
        {
            AddLine($"{T(PluginsStringKeys.RuntimeThreads)}: {T(PluginsStringKeys.RuntimeUnavailablePerformance)}");
            AddLine($"{T(PluginsStringKeys.RuntimeCpu)}: {T(PluginsStringKeys.RuntimeUnavailablePerformance)}");
        }

        AddSubHeading(PluginsStringKeys.OverviewStartup);
        AddStartupSteps(_selfCheckSnapshot);
        AddSubHeading(PluginsStringKeys.OverviewEnvironment);
        if (_selfCheckSnapshot is { } env)
        {
            AddLine($"{T(PluginsStringKeys.EnvironmentApp)}: {env.AppVersion} ({env.BuildConfig}, {env.BuildHash ?? T(PluginsStringKeys.Unavailable)})");
            AddLine($"{T(PluginsStringKeys.EnvironmentRuntime)}: {env.RuntimeVersion}");
            AddLine($"{T(PluginsStringKeys.EnvironmentOs)}: {env.OsDescription}");
            AddLine($"{T(PluginsStringKeys.EnvironmentLogDirectory)}: {env.LogDirectory ?? T(PluginsStringKeys.Unavailable)}");
            AddLine($"{T(PluginsStringKeys.EnvironmentLogFile)}: {env.RecentLogFile ?? T(PluginsStringKeys.Unavailable)}");
        }
        else
        {
            AddLine($"{T(PluginsStringKeys.EnvironmentLogDirectory)}: {T(PluginsStringKeys.Unavailable)}");
        }
    }

    private void BuildDependenciesPage()
    {
        AddHeading(PluginsStringKeys.DependenciesHeading);
        string roots = PluginCenterModel.FormatDependencies(_snapshot!, _localization);
        if (string.IsNullOrWhiteSpace(roots))
            AddLine(PluginsStringKeys.DependenciesNone);
        else
            AddLine(roots);
        if (_snapshot!.Diagnostics.Count > 0)
        {
            AddSubHeading(PluginsStringKeys.DependenciesDiagnostics);
            foreach (GovernanceDiagnostic diagnostic in _snapshot.Diagnostics)
                AddLine($"{diagnostic.Code}: {diagnostic.Message}");
        }
    }

    private void BuildSlotsPage()
    {
        AddHeading(PluginsStringKeys.SlotsHeading);
        var refresh = new AtomButton { Content = T(PluginsStringKeys.SlotsRefresh) };
        refresh.Click += OnRefreshSlotsClicked;
        _content.Children.Add(refresh);
        if (_slotDiagnostics is null)
        {
            AddLine(PluginsStringKeys.SlotsUnavailable);
            return;
        }
        if (_slotSnapshot is null)
        {
            AddLine(PluginsStringKeys.SlotsEmpty);
            return;
        }
        if (_slotSnapshot.ErrorCode is not null)
            AddLine($"{T(PluginsStringKeys.SlotsError)}{_slotSnapshot.ErrorCode}: {_slotSnapshot.Error}");
        if (_slotSnapshot.Rows.Count == 0)
        {
            AddLine(PluginsStringKeys.SlotsEmpty);
            return;
        }
        AddLine($"{T(PluginsStringKeys.SlotColumnSlot)} | {T(PluginsStringKeys.SlotColumnDisplay)} | {T(PluginsStringKeys.SlotColumnCount)} | {T(PluginsStringKeys.SlotColumnKinds)}");
        foreach (SlotTableRow row in _slotSnapshot.Rows)
        {
            AddLine($"{row.SlotName} | {row.DisplayName} | {row.AttachmentCount} | {PluginCenterModel.FormatAttachmentKinds(row.AttachmentKinds)}");
        }
    }

    private async void OnRefreshSlotsClicked(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        try
        {
            _slotSnapshot = await CaptureSlotsAsync(_lifetime.Token).ConfigureAwait(true);
            if (!_closed)
                RebuildPage();
        }
        catch (OperationCanceledException)
        {
            // 窗口关闭时取消。
        }
        catch (Exception ex)
        {
            s_logger.LogWarning(ex, "插件中心刷新槽位失败。");
        }
    }

    private void BuildStartupLogsPage()
    {
        AddHeading(PluginsStringKeys.StartupLogsHeading);
        AddSubHeading(PluginsStringKeys.StartupStepsHeading);
        AddStartupSteps(_selfCheckSnapshot);
        if (_selfCheckSnapshot is { } self)
        {
            AddLine($"{T(PluginsStringKeys.LogDirectory)}{self.LogDirectory ?? T(PluginsStringKeys.Unavailable)}");
            AddLine($"{T(PluginsStringKeys.LogFile)}{self.RecentLogFile ?? T(PluginsStringKeys.Unavailable)}");
        }
        else
        {
            AddLine($"{T(PluginsStringKeys.LogDirectory)}{T(PluginsStringKeys.Unavailable)}");
        }
        AddSubHeading(PluginsStringKeys.RecentLogHeading);
        if (_recentLog is { Available: true } tail)
            AddLine(string.Join(Environment.NewLine, tail.Lines));
        else
            AddLine(PluginsStringKeys.RecentLogUnavailable);

        AddSubHeading(PluginsStringKeys.ReportHeading);
        var reportButtons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        var copy = new AtomButton { Content = T(PluginsStringKeys.CopySummary) };
        copy.Click += OnCopySummaryClicked;
        var preview = new AtomButton { Content = T(PluginsStringKeys.PreviewPackage) };
        preview.Click += OnPreviewClicked;
        var export = new AtomButton { Content = T(PluginsStringKeys.ExportPackage) };
        export.Click += OnExportClicked;
        reportButtons.Children.Add(copy);
        reportButtons.Children.Add(preview);
        reportButtons.Children.Add(export);
        _content.Children.Add(reportButtons);
        _logTailCheckBox = new CheckBox
        {
            Content = T(PluginsStringKeys.IncludeLogTail),
            IsChecked = _logTailCheckBox?.IsChecked == true,
        };
        _content.Children.Add(_logTailCheckBox);
        AddLine(PluginsStringKeys.ExportLimits);
        _previewBox = new TextBox
        {
            IsReadOnly = true,
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,
            MinHeight = 140,
            Text = _lastPreview?.Content ?? T(PluginsStringKeys.PreviewEmpty),
        };
        _content.Children.Add(new AtomTextBlock { Text = T(PluginsStringKeys.PreviewLabel) });
        _content.Children.Add(_previewBox);
        _reportStatusText = new AtomTextBlock { Text = _reportStatus, TextWrapping = TextWrapping.Wrap };
        _content.Children.Add(_reportStatusText);
    }

    private async void OnCopySummaryClicked(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        string status;
        try
        {
            string? summary = await _report.FormatSummaryAsync(_lifetime.Token).ConfigureAwait(true);
            if (_closed)
                return;
            if (summary is null)
                status = T(PluginsStringKeys.SummaryUnavailable);
            else
            {
                var clipboard = TopLevel.GetTopLevel(this)?.Clipboard;
                if (clipboard is null)
                    status = T(PluginsStringKeys.SummaryCopyFailed);
                else
                {
                    await clipboard.SetTextAsync(summary).ConfigureAwait(true);
                    status = T(PluginsStringKeys.SummaryCopied);
                }
            }
        }
        catch (OperationCanceledException)
        {
            return;
        }
        catch (Exception ex)
        {
            s_logger.LogWarning(ex, "插件中心复制摘要失败。");
            status = T(PluginsStringKeys.SummaryCopyFailed);
        }

        SetReportStatus(status);
    }

    private async void OnPreviewClicked(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        try
        {
            var options = new SelfCheckSupportPackageOptions(
                IncludeLogTail: _logTailCheckBox?.IsChecked == true);
            SelfCheckSupportPackagePreview? preview = await _report.PreviewAsync(options, _lifetime.Token)
                .ConfigureAwait(true);
            if (_closed)
                return;
            if (preview is null)
            {
                SetReportStatus(T(PluginsStringKeys.ReportUnavailable));
                return;
            }
            _lastPreview = preview;
            if (_previewBox is not null)
                _previewBox.Text = preview.Content;
            SetReportStatus(string.Empty);
        }
        catch (OperationCanceledException)
        {
            SetReportStatus(T(PluginsStringKeys.PreviewCancelled));
        }
        catch (Exception ex)
        {
            s_logger.LogWarning(ex, "插件中心预览支持包失败。");
            SetReportStatus($"{T(PluginsStringKeys.PreviewFailed)}{ex.Message}");
        }
    }

    private async void OnExportClicked(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (_lastPreview is null)
        {
            SetReportStatus(T(PluginsStringKeys.ReportNoPreview));
            return;
        }

        try
        {
            Directory.CreateDirectory(_outputDirectory);
            SelfCheckReportWriteResult result = await _report.ExportAsync(
                _lastPreview,
                _outputDirectory,
                _lifetime.Token).ConfigureAwait(true);
            if (_closed)
                return;
            SetReportStatus(result.Success
                ? $"{T(PluginsStringKeys.ExportSuccess)}{result.FilePath}"
                : $"{T(PluginsStringKeys.ExportFailed)}{result.Reason}");
        }
        catch (OperationCanceledException)
        {
            SetReportStatus(T(PluginsStringKeys.ExportCancelled));
        }
        catch (Exception ex)
        {
            s_logger.LogWarning(ex, "插件中心导出支持包失败。");
            SetReportStatus($"{T(PluginsStringKeys.ExportFailed)}{ex.Message}");
        }
    }

    private void SetReportStatus(string status)
    {
        if (_closed)
            return;
        _reportStatus = status;
        if (_reportStatusText is not null)
            _reportStatusText.Text = status;
    }

    private void AddStartupSteps(SelfCheckSnapshot? snapshot)
    {
        if (snapshot is null || snapshot.StartupSteps.Count == 0)
        {
            AddLine(PluginsStringKeys.StartupStepsNone);
            return;
        }
        foreach (StartupStepSnapshot step in snapshot.StartupSteps)
        {
            AddLine($"{step.Id} | {step.Group} | {step.Outcome} | {step.ElapsedMs.ToString("F1", CultureInfo.InvariantCulture)} ms");
        }
    }

    private static string FormatUptime(SelfCheckSnapshot snapshot)
    {
        if (snapshot.ProcessStartTime is not { } start || snapshot.CapturedAt < start)
            return "—";
        TimeSpan uptime = snapshot.CapturedAt - start;
        return uptime.ToString(@"d\.hh\:mm\:ss", CultureInfo.InvariantCulture);
    }

    private AtomButton CreateNavButton(string key, Page page)
    {
        var button = new AtomButton { Content = T(key), HorizontalAlignment = HorizontalAlignment.Stretch };
        button.Click += (_, _) =>
        {
            _page = page;
            RebuildPage();
        };
        return button;
    }

    private AtomButton CreateSubNavButton(string key, Page page)
    {
        var button = new AtomButton
        {
            Content = T(key),
            HorizontalAlignment = HorizontalAlignment.Stretch,
            Margin = new Thickness(10, 0, 0, 0),
        };
        button.Click += (_, _) =>
        {
            _page = page;
            RebuildPage();
        };
        return button;
    }

    private void AddHeading(string key)
    {
        _content.Children.Add(new AtomTextBlock
        {
            Text = T(key),
            FontSize = 20,
            FontWeight = Avalonia.Media.FontWeight.SemiBold,
        });
    }

    private void AddSubHeading(string key)
    {
        _content.Children.Add(new AtomTextBlock
        {
            Text = T(key),
            FontSize = 15,
            FontWeight = Avalonia.Media.FontWeight.SemiBold,
            Margin = new Thickness(0, 10, 0, 2),
        });
    }

    private void AddLine(string keyOrText)
    {
        string text = keyOrText.StartsWith("lyre.feature.plugins.", StringComparison.Ordinal)
            ? T(keyOrText)
            : keyOrText;
        _content.Children.Add(new AtomTextBlock { Text = text, TextWrapping = TextWrapping.Wrap });
    }

    private string T(string key) => _localization.Get(key);

    private enum Page
    {
        Plugins,
        Overview,
        Dependencies,
        Slots,
        StartupLogs,
    }
}
