using System.Collections.Immutable;
using Cangming.PicoPlugins.Core.Features;
using ImageLyre.Contracts.Diagnostics;

namespace ImageLyre.UI.Desktop.Diagnostics;

/// <summary>槽位诊断的桌面宿主适配器：持有可注入的 cangming v1 槽位管理器并输出 Lyre 侧只读投影。</summary>
/// <remarks>
/// <para>
/// 组合根先注册本服务，Presentation 创建槽位管理器后通过 <see cref="Attach"/> 接入；未接入、已释放或宿主没有槽位时
/// <see cref="CaptureAsync"/> 返回带错误码的不可用快照，不返回伪装的空表。窗口与测试只消费
/// <see cref="ISlotDiagnostics"/> 与 <see cref="SlotTableSnapshot"/>，不引用 cangming v1 槽位管理器类型。
/// </para>
/// <para>
/// 生命周期与并发：槽位内容变化事件会把缓存整表标为失效，并通过 <see cref="Changed"/> 向外部订阅方转发整表失效信号；
/// 外部信号的合并与切 UI 线程由订阅方负责，未接入、Detach 或 Dispose 后不再转发；多次内部事件合并为下一次采集的一次重读，
/// 采集在后台线程读取完整快照，取消令牌可中止读取或等待，读取失败返回带错误的不可用快照且不缓存，后续采集可以重试。
/// </para>
/// </remarks>
public sealed class SlotDiagnosticsAdapter : ISlotDiagnostics, IDisposable
{
    internal const string NotAttachedErrorCode = "LYRE-SLOT-001";
    internal const string NoSlotsErrorCode = "LYRE-SLOT-002";
    internal const string CaptureFailedErrorCode = "LYRE-SLOT-003";

    private readonly Lock _gate = new();
    private readonly SemaphoreSlim _captureGate = new(1, 1);
    private ISlotSource? _source;
    private EventHandler? _sourceChangedHandler;
    private SlotTableSnapshot? _cachedSnapshot;
    private long _invalidationVersion;
    private bool _invalidated = true;
    private bool _disposed;

    /// <inheritdoc />
    public event EventHandler? Changed;

    /// <summary>当前是否已接入可用的槽位数据源。</summary>
    public bool IsAttached
    {
        get
        {
            lock (_gate)
                return !_disposed && _source is not null;
        }
    }

    /// <summary>接入 cangming v1 槽位管理器；后续整表失效事件只作为重读信号。</summary>
    /// <param name="slotManager">本次启动创建并注入的实际槽位管理器。</param>
    /// <exception cref="ArgumentNullException"><paramref name="slotManager"/> 为 <see langword="null"/>。</exception>
    /// <exception cref="ObjectDisposedException">适配器已释放。</exception>
    public void Attach(ISlotManager slotManager)
    {
        ArgumentNullException.ThrowIfNull(slotManager);
        AttachSource(new CangmingSlotSource(slotManager));
    }

    /// <summary>接入内部数据源；供测试替换槽位管理器，不暴露到宿主组合根。</summary>
    /// <param name="source">槽位数据源。</param>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> 为 <see langword="null"/>。</exception>
    /// <exception cref="ObjectDisposedException">适配器已释放。</exception>
    internal void AttachSource(ISlotSource source)
    {
        ArgumentNullException.ThrowIfNull(source);

        ISlotSource? previous;
        bool disposed = false;
        lock (_gate)
        {
            if (_disposed)
            {
                disposed = true;
                previous = null;
            }
            else
            {
                previous = DetachSourceLocked();
                _source = source;
                EventHandler handler = (_, _) => OnSourceChanged(source);
                _sourceChangedHandler = handler;
                source.Changed += handler;
                ClearSnapshotLocked();
            }
        }

        if (disposed)
        {
            source.Dispose();
            throw new ObjectDisposedException(nameof(SlotDiagnosticsAdapter));
        }

        previous?.Dispose();
    }

    /// <summary>撤下当前槽位数据源并退订整表失效事件；重复调用幂等。</summary>
    public void Detach()
    {
        ISlotSource? previous;
        lock (_gate)
        {
            if (_disposed)
                return;

            previous = DetachSourceLocked();
            ClearSnapshotLocked();
        }

        previous?.Dispose();
    }

    /// <inheritdoc />
    public async Task<SlotTableSnapshot> CaptureAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        ISlotSource? source;
        lock (_gate)
            source = _disposed ? null : _source;

        if (source is null)
            return Unavailable(NotAttachedErrorCode, "槽位管理器尚未接入。");

        await _captureGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            cancellationToken.ThrowIfCancellationRequested();

            long invalidationVersion;
            lock (_gate)
            {
                if (_disposed || !ReferenceEquals(_source, source))
                    return Unavailable(NotAttachedErrorCode, "槽位管理器尚未接入。");

                if (_cachedSnapshot is not null && !_invalidated)
                    return _cachedSnapshot;

                invalidationVersion = _invalidationVersion;
            }

            SlotTableSnapshot snapshot;
            try
            {
                IReadOnlyList<SlotSourceRow> rows = await Task.Run(
                    () => source.ReadSlots(cancellationToken),
                    cancellationToken).ConfigureAwait(false);
                cancellationToken.ThrowIfCancellationRequested();
                snapshot = BuildSnapshot(rows);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                return Unavailable(CaptureFailedErrorCode, $"槽位快照采集失败：{ex.Message}");
            }

            lock (_gate)
            {
                if (!_disposed && ReferenceEquals(_source, source) && _invalidationVersion != invalidationVersion)
                    _invalidated = true;
                else if (!_disposed && ReferenceEquals(_source, source) && snapshot.ErrorCode is null)
                {
                    _cachedSnapshot = snapshot;
                    _invalidated = false;
                }
            }

            return snapshot;
        }
        finally
        {
            _captureGate.Release();
        }
    }

    /// <summary>释放适配器、撤下数据源并退订槽位事件；重复调用幂等。</summary>
    public void Dispose()
    {
        ISlotSource? previous;
        lock (_gate)
        {
            if (_disposed)
                return;

            _disposed = true;
            previous = DetachSourceLocked();
            ClearSnapshotLocked();
        }

        previous?.Dispose();
    }

    /// <summary>把附件 CLR 类型映射为稳定类别，并返回实际类型名供后续详情使用。</summary>
    /// <param name="attachment">槽位管理器返回的附件对象。</param>
    /// <returns>稳定类别与实际类型名；未知类型归 <see cref="AttachmentKind.Other"/>。</returns>
    internal static SlotAttachmentClassification ClassifyAttachment(IFeatureAttachment attachment)
    {
        if (attachment is null)
            return new SlotAttachmentClassification(AttachmentKind.Other, "(null)");

        Type type = attachment.GetType();
        string typeName = type.FullName ?? type.Name;
        AttachmentKind kind = typeName switch
        {
            "Cangming.PicoPlugins.Avalonias.Core.ToolbarButtonAttachment" => AttachmentKind.ToolbarButton,
            "ImageLyre.Shell.Attachments.DockPaneAttachment" => AttachmentKind.DockPane,
            "Cangming.PicoPlugins.Avalonias.Core.StatusBarAttachment" => AttachmentKind.StatusBar,
            "Cangming.PicoPlugins.Avalonias.Core.ContentAttachment" => AttachmentKind.Content,
            _ => AttachmentKind.Other,
        };

        return new SlotAttachmentClassification(kind, typeName);
    }

    private void OnSourceChanged(ISlotSource source)
    {
        EventHandler? handlers;
        lock (_gate)
        {
            if (_disposed || !ReferenceEquals(_source, source))
                return;

            _cachedSnapshot = null;
            _invalidated = true;
            _invalidationVersion++;
            handlers = Changed;
        }

        handlers?.Invoke(this, EventArgs.Empty);
    }

    private ISlotSource? DetachSourceLocked()
    {
        ISlotSource? previous = _source;
        if (previous is not null && _sourceChangedHandler is not null)
            previous.Changed -= _sourceChangedHandler;

        _source = null;
        _sourceChangedHandler = null;
        return previous;
    }

    private void ClearSnapshotLocked()
    {
        _cachedSnapshot = null;
        _invalidated = true;
        _invalidationVersion++;
    }

    private static SlotTableSnapshot BuildSnapshot(IReadOnlyList<SlotSourceRow> rows)
    {
        DateTimeOffset capturedAt = DateTimeOffset.UtcNow;
        if (rows.Count == 0)
            return new SlotTableSnapshot(capturedAt, [], NoSlotsErrorCode, "宿主没有可用槽位。");

        var projectedRows = new List<SlotTableRow>(rows.Count);
        foreach (SlotSourceRow row in rows)
        {
            IReadOnlyList<IFeatureAttachment> attachments = row.Attachments;
            var kinds = new AttachmentKind[attachments.Count];
            for (int index = 0; index < attachments.Count; index++)
                kinds[index] = ClassifyAttachment(attachments[index]).Kind;

            projectedRows.Add(new SlotTableRow(
                row.SlotName,
                row.DisplayName,
                attachments.Count,
                Array.AsReadOnly(kinds)));
        }

        return new SlotTableSnapshot(capturedAt, projectedRows.AsReadOnly(), null, null);
    }

    private static SlotTableSnapshot Unavailable(string errorCode, string error) =>
        new(DateTimeOffset.UtcNow, [], errorCode, error);

    /// <summary>把 cangming v1 槽位管理器包成内部数据源；v1 的读取与事件 API 只在本适配器内出现。</summary>
    private sealed class CangmingSlotSource : ISlotSource
    {
        private readonly ISlotManager _slotManager;

        /// <summary>包装实际槽位管理器并订阅其整表失效事件。</summary>
        public CangmingSlotSource(ISlotManager slotManager)
        {
            _slotManager = slotManager;
            _slotManager.SlotContentChanged += OnSlotContentChanged;
        }

        /// <inheritdoc />
        public event EventHandler? Changed;

        /// <inheritdoc />
        public IReadOnlyList<SlotSourceRow> ReadSlots(CancellationToken cancellationToken)
        {
            IImmutableList<SlotInfo> slots = _slotManager.GetAllSlots();
            var rows = new List<SlotSourceRow>(slots.Count);
            foreach (SlotInfo slot in slots)
            {
                cancellationToken.ThrowIfCancellationRequested();
                IReadOnlyList<IFeatureAttachment> attachments = _slotManager.GetSlotContents(slot.Name);
                rows.Add(new SlotSourceRow(slot.Name, slot.DisplayName ?? slot.Name, attachments));
            }

            return rows;
        }

        /// <inheritdoc />
        public void Dispose() => _slotManager.SlotContentChanged -= OnSlotContentChanged;

        private void OnSlotContentChanged(object? sender, SlotContentChangedEventArgs e) =>
            Changed?.Invoke(this, EventArgs.Empty);
    }
}
