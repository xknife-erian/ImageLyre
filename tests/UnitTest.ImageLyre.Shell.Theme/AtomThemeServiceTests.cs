using FluentAssertions;
using ImageLyre.Shell.Contracts.Theming;
using ImageLyre.Shell.Theme.Preferences;
using ImageLyre.Shell.Theme.Services;
using Xunit;

namespace UnitTest.ImageLyre.Shell.Theme;

/// <summary>主题服务的串行提交、最后一次意图获胜、失败与持久化口径。</summary>
public sealed class AtomThemeServiceTests
{
    private static readonly ThemeOption[] Themes =
    [
        new("LyreLab", "Lyre Lab", true),
        new("HighContrast", "High Contrast", false),
    ];

    private readonly FakeThemeApplyPort _port = new();
    private readonly FakeThemePreferenceStore _store = new();
    private readonly List<ThemeChoice> _changed = [];

    private AtomThemeService CreateService(ThemeChoice initial)
    {
        var service = new AtomThemeService(_store, _port, Themes, initial);
        service.Changed += (_, choice) => _changed.Add(choice);
        return service;
    }

    [Fact(DisplayName = "1.初始 Current 来自 store 读出的 state")]
    public void Test001()
    {
        _store.LoadResult = new ThemePreferenceState("LyreLab", ThemePreference.Dark);
        var service = CreateService(new ThemeChoice(_store.LoadResult.ThemeId, _store.LoadResult.Appearance));

        service.Current.Should().Be(new ThemeChoice("LyreLab", ThemePreference.Dark));
        service.IsApplying.Should().BeFalse();
        service.Themes.Should().BeEquivalentTo(Themes);
    }

    [Fact(DisplayName = "2.合法切换提交端口、Current、store 与 Changed 各一次")]
    public async Task Test002()
    {
        var service = CreateService(new ThemeChoice("LyreLab", ThemePreference.System));
        _port.Handler = _ => Task.FromResult(ThemeChangeOutcome.Committed);

        ThemeChangeOutcome outcome = await service.ApplyAsync(
            new ThemeChoice("LyreLab", ThemePreference.Dark), CancellationToken.None);

        outcome.Should().Be(ThemeChangeOutcome.Committed);
        _port.Calls.Should().ContainSingle()
            .Which.Should().Be(new ThemeChoice("LyreLab", ThemePreference.Dark));
        service.Current.Should().Be(new ThemeChoice("LyreLab", ThemePreference.Dark));
        _store.Saved.Should().ContainSingle()
            .Which.Should().Be(new ThemePreferenceState("LyreLab", ThemePreference.Dark));
        _changed.Should().ContainSingle()
            .Which.Should().Be(new ThemeChoice("LyreLab", ThemePreference.Dark));
    }

    [Fact(DisplayName = "3.与 Current 相同返回 NoOp 且不调端口、不写 store")]
    public async Task Test003()
    {
        var service = CreateService(new ThemeChoice("LyreLab", ThemePreference.Dark));

        ThemeChangeOutcome outcome = await service.ApplyAsync(
            new ThemeChoice("LyreLab", ThemePreference.Dark), CancellationToken.None);

        outcome.Should().Be(ThemeChangeOutcome.NoOp);
        _port.Calls.Should().BeEmpty();
        _store.Saved.Should().BeEmpty();
        _changed.Should().BeEmpty();
        service.Current.Should().Be(new ThemeChoice("LyreLab", ThemePreference.Dark));
    }

    [Fact(DisplayName = "4.未知主题 Id 返回 Failed 且不调端口、不写 store")]
    public async Task Test004()
    {
        var service = CreateService(new ThemeChoice("LyreLab", ThemePreference.System));

        ThemeChangeOutcome outcome = await service.ApplyAsync(
            new ThemeChoice("Missing", ThemePreference.Dark), CancellationToken.None);

        outcome.Should().Be(ThemeChangeOutcome.Failed);
        _port.Calls.Should().BeEmpty();
        _store.Saved.Should().BeEmpty();
        _changed.Should().BeEmpty();
        service.Current.Should().Be(new ThemeChoice("LyreLab", ThemePreference.System));
    }

    [Fact(DisplayName = "5.端口返回 Failed 时 Current 不变、不写 store、不触发 Changed")]
    public async Task Test005()
    {
        var service = CreateService(new ThemeChoice("LyreLab", ThemePreference.System));
        _port.Handler = _ => Task.FromResult(ThemeChangeOutcome.Failed);

        ThemeChangeOutcome outcome = await service.ApplyAsync(
            new ThemeChoice("LyreLab", ThemePreference.Dark), CancellationToken.None);

        outcome.Should().Be(ThemeChangeOutcome.Failed);
        service.Current.Should().Be(new ThemeChoice("LyreLab", ThemePreference.System));
        _store.Saved.Should().BeEmpty();
        _changed.Should().BeEmpty();
    }

    [Fact(DisplayName = "6.端口抛异常时返回 Failed 且 Current 不变")]
    public async Task Test006()
    {
        var service = CreateService(new ThemeChoice("LyreLab", ThemePreference.System));
        _port.Handler = _ => throw new InvalidOperationException("apply failed");

        ThemeChangeOutcome outcome = await service.ApplyAsync(
            new ThemeChoice("LyreLab", ThemePreference.Dark), CancellationToken.None);

        outcome.Should().Be(ThemeChangeOutcome.Failed);
        service.Current.Should().Be(new ThemeChoice("LyreLab", ThemePreference.System));
        _store.Saved.Should().BeEmpty();
        _changed.Should().BeEmpty();
    }

    [Fact(DisplayName = "7.并发第二次替换第一次，第一次返回第二次的结果，Current 为第二次")]
    public async Task Test007()
    {
        var service = CreateService(new ThemeChoice("LyreLab", ThemePreference.System));
        var firstStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseFirst = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _port.Handler = async choice =>
        {
            if (choice.Preference == ThemePreference.Dark)
            {
                firstStarted.SetResult();
                await releaseFirst.Task;
                return ThemeChangeOutcome.Failed;
            }

            return ThemeChangeOutcome.Committed;
        };

        Task<ThemeChangeOutcome> first = service.ApplyAsync(
            new ThemeChoice("LyreLab", ThemePreference.Dark), CancellationToken.None);
        await firstStarted.Task;
        Task<ThemeChangeOutcome> second = service.ApplyAsync(
            new ThemeChoice("LyreLab", ThemePreference.Light), CancellationToken.None);
        releaseFirst.SetResult();

        ThemeChangeOutcome[] outcomes = await Task.WhenAll(first, second);

        outcomes.Should().AllBeEquivalentTo(ThemeChangeOutcome.Committed);
        service.Current.Should().Be(new ThemeChoice("LyreLab", ThemePreference.Light));
        _port.Calls.Select(call => call.Preference)
            .Should().ContainInOrder(ThemePreference.Dark, ThemePreference.Light);
        _port.MaxActive.Should().Be(1);
        _store.Saved.Should().ContainSingle()
            .Which.Should().Be(new ThemePreferenceState("LyreLab", ThemePreference.Light));
        _changed.Should().ContainSingle()
            .Which.Should().Be(new ThemeChoice("LyreLab", ThemePreference.Light));
    }

    [Fact(DisplayName = "8.store.Save 返回 false 时仍返回 Committed 并触发 Changed")]
    public async Task Test008()
    {
        var service = CreateService(new ThemeChoice("LyreLab", ThemePreference.System));
        _store.SaveResult = false;
        _port.Handler = _ => Task.FromResult(ThemeChangeOutcome.Committed);

        ThemeChangeOutcome outcome = await service.ApplyAsync(
            new ThemeChoice("LyreLab", ThemePreference.Dark), CancellationToken.None);

        outcome.Should().Be(ThemeChangeOutcome.Committed);
        service.Current.Should().Be(new ThemeChoice("LyreLab", ThemePreference.Dark));
        _store.Saved.Should().ContainSingle();
        _changed.Should().ContainSingle();
    }

    [Fact(DisplayName = "9.端口返回 NoOp 但意图变化时更新 Current、持久化并触发 Changed")]
    public async Task Test009()
    {
        var service = CreateService(new ThemeChoice("LyreLab", ThemePreference.System));
        _port.Handler = _ => Task.FromResult(ThemeChangeOutcome.NoOp);

        ThemeChangeOutcome outcome = await service.ApplyAsync(
            new ThemeChoice("LyreLab", ThemePreference.Dark), CancellationToken.None);

        outcome.Should().Be(ThemeChangeOutcome.NoOp);
        service.Current.Should().Be(new ThemeChoice("LyreLab", ThemePreference.Dark));
        _store.Saved.Should().ContainSingle()
            .Which.Should().Be(new ThemePreferenceState("LyreLab", ThemePreference.Dark));
        _changed.Should().ContainSingle()
            .Which.Should().Be(new ThemeChoice("LyreLab", ThemePreference.Dark));
    }

    [Fact(DisplayName = "14.视觉已亮时切跟随系统：NoOp 仍保存 System 并触发一次")]
    public async Task Test014()
    {
        var service = CreateService(new ThemeChoice("LyreLab", ThemePreference.Light));
        _port.Handler = _ => Task.FromResult(ThemeChangeOutcome.NoOp);

        ThemeChangeOutcome outcome = await service.ApplyAsync(
            new ThemeChoice("LyreLab", ThemePreference.System), CancellationToken.None);

        outcome.Should().Be(ThemeChangeOutcome.NoOp);
        service.Current.Should().Be(new ThemeChoice("LyreLab", ThemePreference.System));
        _store.Saved.Should().ContainSingle()
            .Which.Should().Be(new ThemePreferenceState("LyreLab", ThemePreference.System));
        _changed.Should().ContainSingle()
            .Which.Should().Be(new ThemeChoice("LyreLab", ThemePreference.System));
    }

    [Fact(DisplayName = "15.NoOp 持久化后再次请求同一 System 是真 NoOp")]
    public async Task Test015()
    {
        var service = CreateService(new ThemeChoice("LyreLab", ThemePreference.Light));
        _port.Handler = _ => Task.FromResult(ThemeChangeOutcome.NoOp);
        await service.ApplyAsync(new ThemeChoice("LyreLab", ThemePreference.System), CancellationToken.None);
        int portCalls = _port.Calls.Count;
        int savedCount = _store.Saved.Count;
        int changedCount = _changed.Count;

        ThemeChangeOutcome outcome = await service.ApplyAsync(
            new ThemeChoice("LyreLab", ThemePreference.System), CancellationToken.None);

        outcome.Should().Be(ThemeChangeOutcome.NoOp);
        _port.Calls.Should().HaveCount(portCalls);
        _store.Saved.Should().HaveCount(savedCount);
        _changed.Should().HaveCount(changedCount);
        service.Current.Should().Be(new ThemeChoice("LyreLab", ThemePreference.System));
    }

    [Fact(DisplayName = "16.NoOp 持久化失败仍返回 NoOp、Current 更新且 Changed 触发")]
    public async Task Test016()
    {
        var service = CreateService(new ThemeChoice("LyreLab", ThemePreference.Light));
        _store.SaveResult = false;
        _port.Handler = _ => Task.FromResult(ThemeChangeOutcome.NoOp);

        ThemeChangeOutcome outcome = await service.ApplyAsync(
            new ThemeChoice("LyreLab", ThemePreference.System), CancellationToken.None);

        outcome.Should().Be(ThemeChangeOutcome.NoOp);
        service.Current.Should().Be(new ThemeChoice("LyreLab", ThemePreference.System));
        _store.Saved.Should().ContainSingle();
        _changed.Should().ContainSingle();
    }

    [Fact(DisplayName = "10.已取消的令牌不进入端口，返回取消")]
    public async Task Test010()
    {
        var service = CreateService(new ThemeChoice("LyreLab", ThemePreference.System));
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        Func<Task> act = async () => await service.ApplyAsync(
            new ThemeChoice("LyreLab", ThemePreference.Dark), cancellation.Token);

        await act.Should().ThrowAsync<OperationCanceledException>();
        _port.Calls.Should().BeEmpty();
        _store.Saved.Should().BeEmpty();
        _changed.Should().BeEmpty();
    }

    [Fact(DisplayName = "11.排队中取消的意图不进入端口，已开始的第一次照常提交")]
    public async Task Test011()
    {
        var service = CreateService(new ThemeChoice("LyreLab", ThemePreference.System));
        var firstStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseFirst = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _port.Handler = async choice =>
        {
            firstStarted.SetResult();
            await releaseFirst.Task;
            return ThemeChangeOutcome.Committed;
        };

        Task<ThemeChangeOutcome> first = service.ApplyAsync(
            new ThemeChoice("LyreLab", ThemePreference.Dark), CancellationToken.None);
        await firstStarted.Task;
        using var cancellation = new CancellationTokenSource();
        Task<ThemeChangeOutcome> second = service.ApplyAsync(
            new ThemeChoice("LyreLab", ThemePreference.Light), cancellation.Token);
        cancellation.Cancel();

        Func<Task> act = async () => await second;
        await act.Should().ThrowAsync<OperationCanceledException>();

        releaseFirst.SetResult();
        (await first).Should().Be(ThemeChangeOutcome.Committed);
        service.Current.Should().Be(new ThemeChoice("LyreLab", ThemePreference.Dark));
        _store.Saved.Should().ContainSingle()
            .Which.Should().Be(new ThemePreferenceState("LyreLab", ThemePreference.Dark));
    }

    [Fact(DisplayName = "12.订阅者异常不影响提交与其它订阅者")]
    public async Task Test012()
    {
        var service = CreateService(new ThemeChoice("LyreLab", ThemePreference.System));
        service.Changed += (_, _) => throw new InvalidOperationException("subscriber failed");
        _port.Handler = _ => Task.FromResult(ThemeChangeOutcome.Committed);

        ThemeChangeOutcome outcome = await service.ApplyAsync(
            new ThemeChoice("LyreLab", ThemePreference.Dark), CancellationToken.None);

        outcome.Should().Be(ThemeChangeOutcome.Committed);
        _changed.Should().ContainSingle();
    }

    [Fact(DisplayName = "13.Changed 通过 dispatch 派发，事件在派发器内触发")]
    public async Task Test013()
    {
        int dispatchCount = 0;
        bool insideDispatch = false;
        bool eventInsideDispatch = false;
        var service = new AtomThemeService(
            _store,
            _port,
            Themes,
            new ThemeChoice("LyreLab", ThemePreference.System),
            action =>
            {
                dispatchCount++;
                insideDispatch = true;
                action();
                insideDispatch = false;
            });
        service.Changed += (_, _) => eventInsideDispatch = insideDispatch;
        _port.Handler = _ => Task.FromResult(ThemeChangeOutcome.Committed);

        ThemeChangeOutcome outcome = await service.ApplyAsync(
            new ThemeChoice("LyreLab", ThemePreference.Dark), CancellationToken.None);

        outcome.Should().Be(ThemeChangeOutcome.Committed);
        dispatchCount.Should().Be(1);
        eventInsideDispatch.Should().BeTrue();
    }

    [Fact(DisplayName = "17.NoOp 意图变化时真实 TOML 存储写入 System")]
    public async Task Test017()
    {
        string storeRoot = Path.Combine(
            Path.GetTempPath(),
            "ImageLyre.Tests",
            "noop-store-" + Guid.NewGuid().ToString("N"));
        try
        {
            var realStore = new TomlThemePreferenceStore(storeRoot);
            var service = new AtomThemeService(
                realStore,
                _port,
                Themes,
                new ThemeChoice("LyreLab", ThemePreference.Light));
            _port.Handler = _ => Task.FromResult(ThemeChangeOutcome.NoOp);

            ThemeChangeOutcome outcome = await service.ApplyAsync(
                new ThemeChoice("LyreLab", ThemePreference.System), CancellationToken.None);

            outcome.Should().Be(ThemeChangeOutcome.NoOp);
            service.Current.Should().Be(new ThemeChoice("LyreLab", ThemePreference.System));
            realStore.Load().Should().Be(new ThemePreferenceState("LyreLab", ThemePreference.System));
        }
        finally
        {
            if (Directory.Exists(storeRoot))
                Directory.Delete(storeRoot, recursive: true);
        }
    }

    private sealed class FakeThemeApplyPort : IThemeApplyPort
    {
        private readonly object _sync = new();
        private readonly List<ThemeChoice> _calls = [];
        private int _active;
        private int _maxActive;

        public Func<ThemeChoice, Task<ThemeChangeOutcome>>? Handler { get; set; }

        public IReadOnlyList<ThemeChoice> Calls
        {
            get
            {
                lock (_sync)
                    return _calls.ToArray();
            }
        }

        public int MaxActive => Volatile.Read(ref _maxActive);

        public async Task<ThemeChangeOutcome> ApplyAsync(ThemeChoice choice, CancellationToken cancellationToken)
        {
            lock (_sync)
            {
                _calls.Add(choice);
                _active++;
                _maxActive = Math.Max(_maxActive, _active);
            }

            try
            {
                return Handler is null
                    ? ThemeChangeOutcome.Committed
                    : await Handler(choice).ConfigureAwait(false);
            }
            finally
            {
                lock (_sync)
                    _active--;
            }
        }
    }

    private sealed class FakeThemePreferenceStore : IThemePreferenceStore
    {
        private readonly object _sync = new();
        private readonly List<ThemePreferenceState> _saved = [];

        public ThemePreferenceState LoadResult { get; set; } = new("LyreLab", ThemePreference.System);

        public bool SaveResult { get; set; } = true;

        public IReadOnlyList<ThemePreferenceState> Saved
        {
            get
            {
                lock (_sync)
                    return _saved.ToArray();
            }
        }

        public ThemePreferenceState Load() => LoadResult;

        public bool Save(ThemePreferenceState state)
        {
            lock (_sync)
                _saved.Add(state);
            return SaveResult;
        }
    }
}
