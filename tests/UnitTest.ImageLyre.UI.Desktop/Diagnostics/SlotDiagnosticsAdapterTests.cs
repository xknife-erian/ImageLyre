using System.Windows.Input;
using Avalonia.Controls;
using Cangming.PicoPlugins.Avalonias.Core;
using Cangming.PicoPlugins.Core.Features;
using FluentAssertions;
using ImageLyre.Contracts.Diagnostics;
using ImageLyre.Shell.Attachments;
using ImageLyre.UI.Desktop.Diagnostics;
using Xunit;

namespace ImageLyre.UI.Desktop.Tests.Diagnostics;

/// <summary>槽位诊断投影：四列表、附件类别映射、接入时序、不可用降级、事件失效合并与异步采集语义。</summary>
public sealed class SlotDiagnosticsAdapterTests
{
    [Fact(DisplayName = "1.四列表按槽位管理器顺序投影，附件类别覆盖五种稳定类别")]
    public async Task Test001()
    {
        // Arrange
        var source = new FakeSlotSource
        {
            Rows =
            [
                Row(
                    "toolbar",
                    "工具栏",
                    new ToolbarButtonAttachment("按钮", new StubCommand(), "icon", false, "group"),
                    new StatusBarAttachment("就绪", "状态"),
                    new ContentAttachment(new Border()),
                    new DockPaneAttachment("面板", new Border()),
                    new UnknownAttachment()),
            ],
        };
        var adapter = new SlotDiagnosticsAdapter();
        adapter.AttachSource(source);
        DateTimeOffset before = DateTimeOffset.UtcNow;

        // Act
        SlotTableSnapshot snapshot = await adapter.CaptureAsync(CancellationToken.None);

        // Assert
        DateTimeOffset after = DateTimeOffset.UtcNow;
        snapshot.CapturedAt.Should().BeOnOrAfter(before).And.BeOnOrBefore(after);
        snapshot.ErrorCode.Should().BeNull();
        snapshot.Error.Should().BeNull();
        SlotTableRow row = snapshot.Rows.Should().ContainSingle().Subject;
        row.SlotName.Should().Be("toolbar");
        row.DisplayName.Should().Be("工具栏");
        row.AttachmentCount.Should().Be(5);
        row.AttachmentKinds.Should().Equal(
            AttachmentKind.ToolbarButton,
            AttachmentKind.StatusBar,
            AttachmentKind.Content,
            AttachmentKind.DockPane,
            AttachmentKind.Other);
        adapter.IsAttached.Should().BeTrue();
        adapter.Dispose();
    }

    [Fact(DisplayName = "2.接入前与撤下后返回不可用快照，接入后返回真实槽位行")]
    public async Task Test002()
    {
        // Arrange
        var source = new FakeSlotSource { Rows = [Row("alpha", "Alpha", new StatusBarAttachment("a", "b"))] };
        var adapter = new SlotDiagnosticsAdapter();

        // Act & Assert：接入前
        SlotTableSnapshot beforeAttach = await adapter.CaptureAsync(CancellationToken.None);
        beforeAttach.ErrorCode.Should().Be("LYRE-SLOT-001");
        beforeAttach.Error.Should().NotBeNullOrWhiteSpace();
        beforeAttach.Rows.Should().BeEmpty();
        adapter.IsAttached.Should().BeFalse();

        adapter.AttachSource(source);
        SlotTableSnapshot attached = await adapter.CaptureAsync(CancellationToken.None);
        attached.ErrorCode.Should().BeNull();
        attached.Rows.Should().ContainSingle().Which.SlotName.Should().Be("alpha");

        adapter.Detach();
        adapter.IsAttached.Should().BeFalse();
        SlotTableSnapshot afterDetach = await adapter.CaptureAsync(CancellationToken.None);
        afterDetach.ErrorCode.Should().Be("LYRE-SLOT-001");
        afterDetach.Rows.Should().BeEmpty();
        adapter.Dispose();
    }

    [Fact(DisplayName = "3.公开 Attach 接收真实 SlotManager 并读取其槽位与附件")]
    public async Task Test003()
    {
        // Arrange
        var slotManager = new SlotManager();
        slotManager.ContributeSlot("toolbar", "工具栏");
        slotManager.AttachToSlot(
            "toolbar",
            new ToolbarButtonAttachment("按钮", new StubCommand(), "icon", false, "group"));
        var adapter = new SlotDiagnosticsAdapter();
        adapter.Attach(slotManager);

        // Act
        SlotTableSnapshot snapshot = await adapter.CaptureAsync(CancellationToken.None);

        // Assert
        snapshot.ErrorCode.Should().BeNull();
        SlotTableRow row = snapshot.Rows.Should().ContainSingle().Subject;
        row.SlotName.Should().Be("toolbar");
        row.DisplayName.Should().Be("工具栏");
        row.AttachmentCount.Should().Be(1);
        row.AttachmentKinds.Should().Equal(AttachmentKind.ToolbarButton);
        adapter.Dispose();
    }

    [Fact(DisplayName = "4.无槽位返回不可用而不伪造空表，无附件槽位是有效行")]
    public async Task Test004()
    {
        // Arrange
        var source = new FakeSlotSource { Rows = [] };
        var adapter = new SlotDiagnosticsAdapter();
        adapter.AttachSource(source);

        // Act：宿主没有槽位
        SlotTableSnapshot noSlots = await adapter.CaptureAsync(CancellationToken.None);

        // Assert：无槽位不是成功空表
        noSlots.ErrorCode.Should().Be("LYRE-SLOT-002");
        noSlots.Error.Should().NotBeNullOrWhiteSpace();
        noSlots.Rows.Should().BeEmpty();

        // Act：槽位存在但附件为空
        source.Rows = [Row("empty", "空槽位")];
        SlotTableSnapshot emptySlot = await adapter.CaptureAsync(CancellationToken.None);

        // Assert：无附件不是错误
        emptySlot.ErrorCode.Should().BeNull();
        emptySlot.Error.Should().BeNull();
        SlotTableRow row = emptySlot.Rows.Should().ContainSingle().Subject;
        row.SlotName.Should().Be("empty");
        row.AttachmentCount.Should().Be(0);
        row.AttachmentKinds.Should().BeEmpty();
        adapter.Dispose();
    }

    [Fact(DisplayName = "5.连续 SlotContentChanged 合并为一次整表重读，未失效时复用上次快照")]
    public async Task Test005()
    {
        // Arrange
        var source = new FakeSlotSource { Rows = [Row("alpha", "Alpha")] };
        var adapter = new SlotDiagnosticsAdapter();
        adapter.AttachSource(source);
        SlotTableSnapshot first = await adapter.CaptureAsync(CancellationToken.None);
        source.Rows = [Row("beta", "Beta")];

        // Act：五个事件只应要求下一次采集重读一次
        for (int i = 0; i < 5; i++)
            source.RaiseChanged();
        SlotTableSnapshot second = await adapter.CaptureAsync(CancellationToken.None);
        SlotTableSnapshot third = await adapter.CaptureAsync(CancellationToken.None);

        // Assert
        source.ReadCount.Should().Be(2);
        second.Rows.Should().ContainSingle().Which.SlotName.Should().Be("beta");
        third.Should().BeSameAs(second);
        first.Rows.Should().ContainSingle().Which.SlotName.Should().Be("alpha");
        adapter.Dispose();
    }

    [Fact(DisplayName = "6.Attach 拒绝空管理器，Dispose 后释放接入并返回不可用快照")]
    public async Task Test006()
    {
        // Arrange
        var adapter = new SlotDiagnosticsAdapter();
        var source = new FakeSlotSource { Rows = [Row("alpha", "Alpha")] };

        // Act & Assert：空参数
        Action attachNull = () => adapter.Attach(null!);
        attachNull.Should().Throw<ArgumentNullException>().WithParameterName("slotManager");

        // Act：释放后
        adapter.AttachSource(source);
        adapter.Dispose();
        SlotTableSnapshot snapshot = await adapter.CaptureAsync(CancellationToken.None);
        Action attachAfterDispose = () => adapter.AttachSource(source);

        // Assert
        snapshot.ErrorCode.Should().Be("LYRE-SLOT-001");
        snapshot.Rows.Should().BeEmpty();
        adapter.IsAttached.Should().BeFalse();
        attachAfterDispose.Should().Throw<ObjectDisposedException>();
        source.RaiseChanged();
        source.ReadCount.Should().Be(0);
    }

    [Fact(DisplayName = "7.采集异常返回带错误的不可用快照，后续采集仍可重试恢复")]
    public async Task Test007()
    {
        // Arrange
        var source = new FakeSlotSource
        {
            Failure = new InvalidOperationException("读取槽位失败"),
            Rows = [Row("alpha", "Alpha")],
        };
        var adapter = new SlotDiagnosticsAdapter();
        adapter.AttachSource(source);

        // Act：第一次失败
        SlotTableSnapshot failed = await adapter.CaptureAsync(CancellationToken.None);

        // Assert：错误完整性
        failed.ErrorCode.Should().Be("LYRE-SLOT-003");
        failed.Error.Should().Contain("读取槽位失败");
        failed.Rows.Should().BeEmpty();
        failed.CapturedAt.Offset.Should().Be(TimeSpan.Zero);

        // Act：修复后重试
        source.Failure = null;
        SlotTableSnapshot recovered = await adapter.CaptureAsync(CancellationToken.None);

        // Assert
        recovered.ErrorCode.Should().BeNull();
        recovered.Rows.Should().ContainSingle().Which.SlotName.Should().Be("alpha");
        source.ReadCount.Should().Be(2);
        adapter.Dispose();
    }

    [Fact(DisplayName = "8.采集在后台异步执行，预取消不读取，读取中取消传播 OperationCanceledException")]
    public async Task Test008()
    {
        // Arrange：预取消
        var canceledSource = new FakeSlotSource { Rows = [Row("alpha", "Alpha")] };
        var canceledAdapter = new SlotDiagnosticsAdapter();
        canceledAdapter.AttachSource(canceledSource);
        using var canceled = new CancellationTokenSource();
        canceled.Cancel();

        // Act & Assert
        Func<Task<SlotTableSnapshot>> captureCanceled = () => canceledAdapter.CaptureAsync(canceled.Token);
        await FluentActions.Awaiting(captureCanceled).Should().ThrowAsync<OperationCanceledException>();
        canceledSource.ReadCount.Should().Be(0);
        canceledAdapter.Dispose();

        // Arrange：读取中取消
        var gate = new ManualResetEventSlim(false);
        var source = new FakeSlotSource { Rows = [Row("alpha", "Alpha")], Gate = gate };
        var adapter = new SlotDiagnosticsAdapter();
        adapter.AttachSource(source);
        using var cancellation = new CancellationTokenSource();
        Task<SlotTableSnapshot> capture = adapter.CaptureAsync(cancellation.Token);
        await source.Started.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        capture.IsCompleted.Should().BeFalse("采集已卸载到后台线程，等待槽位读取");

        // Act
        cancellation.Cancel();
        gate.Set();

        // Assert
        await FluentActions.Awaiting(() => capture).Should().ThrowAsync<OperationCanceledException>();
        source.ReadCount.Should().Be(1);
        gate.Dispose();
        adapter.Dispose();
    }

    [Fact(DisplayName = "9.未知附件类型映射为 Other 并保留实际 CLR 类型名")]
    public void Test009()
    {
        // Arrange
        var unknown = new UnknownAttachment();

        // Act
        SlotAttachmentClassification classification = SlotDiagnosticsAdapter.ClassifyAttachment(unknown);

        // Assert
        classification.Kind.Should().Be(AttachmentKind.Other);
        classification.TypeName.Should().Be(unknown.GetType().FullName);
    }

    [Fact(DisplayName = "10.公开 Attach 后真实 SlotContentChanged 使缓存失效并读到新附件")]
    public async Task Test010()
    {
        // Arrange
        var slotManager = new SlotManager();
        slotManager.ContributeSlot("status", "状态栏");
        var adapter = new SlotDiagnosticsAdapter();
        adapter.Attach(slotManager);
        SlotTableSnapshot before = await adapter.CaptureAsync(CancellationToken.None);
        before.Rows.Should().ContainSingle().Which.AttachmentCount.Should().Be(0);

        // Act
        slotManager.AttachToSlot("status", new StatusBarAttachment("就绪", "状态"));
        SlotTableSnapshot after = await adapter.CaptureAsync(CancellationToken.None);

        // Assert
        after.Rows.Should().ContainSingle().Which.AttachmentCount.Should().Be(1);
        after.Rows.Single().AttachmentKinds.Should().Equal(AttachmentKind.StatusBar);
        adapter.Dispose();
    }

    [Fact(DisplayName = "11.Changed 订阅只转发失效信号，Attach 本身不触发，退订后不再收到")]
    public void Test011()
    {
        // Arrange
        var source = new FakeSlotSource();
        var adapter = new SlotDiagnosticsAdapter();
        int changed = 0;
        EventHandler handler = (_, _) => changed++;

        // Act & Assert：订阅、接入与第一次失效
        adapter.Changed += handler;
        adapter.AttachSource(source);
        changed.Should().Be(0);
        source.RaiseChanged();
        changed.Should().Be(1);

        // Act & Assert：退订后不再转发
        adapter.Changed -= handler;
        source.RaiseChanged();
        changed.Should().Be(1);
        adapter.Dispose();
    }

    [Fact(DisplayName = "12.Detach 后 Changed 不再触发，重新 Attach 后订阅者恢复接收")]
    public void Test012()
    {
        // Arrange
        var source = new FakeSlotSource();
        var adapter = new SlotDiagnosticsAdapter();
        int changed = 0;
        adapter.Changed += (_, _) => changed++;
        adapter.AttachSource(source);
        source.RaiseChanged();
        changed.Should().Be(1);

        // Act：撤下数据源
        adapter.Detach();

        // Assert
        source.RaiseChanged();
        changed.Should().Be(1);

        // Act：重新接入
        adapter.AttachSource(source);
        source.RaiseChanged();
        changed.Should().Be(2);
        adapter.Dispose();
    }

    [Fact(DisplayName = "13.Dispose 后源事件仍到达也不再触发 Changed")]
    public void Test013()
    {
        // Arrange
        var source = new FakeSlotSource();
        var adapter = new SlotDiagnosticsAdapter();
        int changed = 0;
        adapter.Changed += (_, _) => changed++;
        adapter.AttachSource(source);
        source.RaiseChanged();
        changed.Should().Be(1);

        // Act
        adapter.Dispose();

        // Assert
        source.RaiseChanged();
        changed.Should().Be(1);
    }

    [Fact(DisplayName = "14.事件风暴每个信号都触发 Changed，但 Cache 仍只重读一次并返回最新行")]
    public async Task Test014()
    {
        // Arrange
        var source = new FakeSlotSource { Rows = [Row("alpha", "Alpha")] };
        var adapter = new SlotDiagnosticsAdapter();
        adapter.AttachSource(source);
        SlotTableSnapshot first = await adapter.CaptureAsync(CancellationToken.None);
        int changed = 0;
        adapter.Changed += (_, _) => changed++;
        source.Rows = [Row("beta", "Beta")];

        // Act
        for (int index = 0; index < 20; index++)
            source.RaiseChanged();
        SlotTableSnapshot second = await adapter.CaptureAsync(CancellationToken.None);

        // Assert
        changed.Should().Be(20);
        source.ReadCount.Should().Be(2);
        first.Rows.Should().ContainSingle().Which.SlotName.Should().Be("alpha");
        second.Rows.Should().ContainSingle().Which.SlotName.Should().Be("beta");
        adapter.Dispose();
    }

    private static SlotSourceRow Row(string slotName, string displayName, params IFeatureAttachment[] attachments) =>
        new(slotName, displayName, attachments);

    private sealed class FakeSlotSource : ISlotSource
    {
        private readonly Lock _gate = new();

        public IReadOnlyList<SlotSourceRow> Rows { get; set; } = [];

        public Exception? Failure { get; set; }

        public ManualResetEventSlim? Gate { get; set; }

        public TaskCompletionSource<bool> Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public int ReadCount { get; private set; }

        public event EventHandler? Changed;

        public IReadOnlyList<SlotSourceRow> ReadSlots(CancellationToken cancellationToken)
        {
            lock (_gate)
                ReadCount++;

            Started.TrySetResult(true);
            Gate?.Wait();
            cancellationToken.ThrowIfCancellationRequested();
            if (Failure is not null)
                throw Failure;

            return Rows;
        }

        public void RaiseChanged() => Changed?.Invoke(this, EventArgs.Empty);

        public void Dispose()
        {
        }
    }

    private sealed record UnknownAttachment : IFeatureAttachment;

    private sealed class StubCommand : ICommand
    {
        public event EventHandler? CanExecuteChanged
        {
            add { }
            remove { }
        }

        public bool CanExecute(object? parameter) => true;

        public void Execute(object? parameter)
        {
        }
    }
}
