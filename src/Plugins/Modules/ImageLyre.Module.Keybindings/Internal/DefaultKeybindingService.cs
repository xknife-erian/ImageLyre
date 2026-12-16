using Cangming.Logs;
using ImageLyre.Contracts.Commands;
using ImageLyre.Contracts.Keyboard;
using ImageLyre.Shell.Contracts.Keybinding;
using Microsoft.Extensions.Logging;

namespace ImageLyre.Module.Keybindings.Internal;

/// <summary>快捷键键表服务的默认实现：默认装载、预设、用户覆盖、冲突、存储提交与事件分发。</summary>
/// <remarks>
/// <para>
/// 线程与生命周期：查询与写入允许从任意线程发生，写入由私有写门串行化；事件由独立 drainer 线程按序分发，
/// 命令目录重载由独立重载线程串行合并；停止时在共享截止时间内等待在途提交、回调与订阅处理结束，超时后资源延迟释放。
/// </para>
/// <para>
/// 失败语义：所有变更先完成校验与持久化，再提交内存并入队事件；写盘失败不改变内存与事件，冲突不产生部分提交，
/// 只读降级状态下全部变更抛 <see cref="KeybindingStoreReadOnlyException"/>；停止后变更安全无操作。
/// </para>
/// </remarks>
internal sealed class DefaultKeybindingService : IKeybindingService, IDisposable
{
    private readonly object _gate = new();
    private readonly object _writeGate = new();
    private readonly Lazy<ICommandRegistry> _commands;
    private readonly IKeybindingStore _store;
    private readonly KeybindingPresetCatalog _presets;
    private readonly ILogger _logger;
    private readonly KeybindingObservable _observable;
    private readonly Queue<KeybindingChange> _pendingEvents = new();
    private readonly List<Subscription> _subscriptions = [];
    private readonly TaskCompletionSource<bool> _resourcesReleased = new(TaskCreationOptions.RunContinuationsAsynchronously);

    private Dictionary<string, CommandDescriptor> _commandsSnapshot = new(StringComparer.Ordinal);
    private Dictionary<string, Dictionary<string, StoredUserBinding>> _overrides = new(StringComparer.Ordinal);
    private string _currentPresetId = KeybindingPresetCatalog.DefaultPresetId;
    private KeybindingStoreStatus _storeStatus = new(KeybindingStoreState.Writable, null, null);
    private IReadOnlyList<KeybindingEntry> _entries = Array.AsReadOnly(Array.Empty<KeybindingEntry>());
    private IReadOnlyList<KeybindingConflict> _conflicts = Array.AsReadOnly(Array.Empty<KeybindingConflict>());
    private Dictionary<string, KeybindingEntry> _entryByCommand = new(StringComparer.Ordinal);
    private HashSet<string> _reportedOrphans = new(StringComparer.Ordinal);
    private ICommandRegistry? _registry;
    private IDisposable? _registrySubscription;
    private bool _started;
    private bool _stopped;
    private bool _threadsStarted;
    private bool _drainerExited;
    private bool _reloadExited;
    private bool _reloadRequested;
    private int _activeCallbacks;
    private int _activeMutations;
    private int _activeReloads;

    /// <summary>创建键表服务并装载存储；装载失败进入只读降级而不抛异常。</summary>
    /// <param name="commands">命令注册表延迟引用，不可为 <see langword="null"/>。</param>
    /// <param name="store">快捷键存储，不可为 <see langword="null"/>。</param>
    /// <param name="presets">内建预设目录，不可为 <see langword="null"/>。</param>
    /// <param name="logger">日志记录器；为 <see langword="null"/> 时使用 <c>LogHub</c> 门面。</param>
    public DefaultKeybindingService(
        Lazy<ICommandRegistry> commands,
        IKeybindingStore store,
        KeybindingPresetCatalog presets,
        ILogger? logger = null)
    {
        ArgumentNullException.ThrowIfNull(commands);
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(presets);
        _commands = commands;
        _store = store;
        _presets = presets;
        _logger = logger ?? LogHub.For(typeof(DefaultKeybindingService));
        _observable = new KeybindingObservable(this);
        LoadStore();
    }

    /// <summary>资源完成释放时完成的任务；供模块与测试确认延迟释放的终点。</summary>
    internal Task WhenResourcesReleased => _resourcesReleased.Task;

    /// <summary>订阅命令目录变化并装载当前默认绑定；重复调用幂等。</summary>
    /// <remarks>
    /// 顺序固定为：先订阅命令目录变更流，再读取 User 面命令快照并重建派生状态，最后在处理线程上消费订阅期间到达的变更事件；
    /// 订阅与快照之间的注册事件不会丢失默认值，重载读取注册表当前快照，重复处理幂等。
    /// </remarks>
    internal void Start()
    {
        lock (_gate)
        {
            if (_started || _stopped)
            {
                return;
            }
        }

        ICommandRegistry registry = _commands.Value;
        IDisposable subscription = registry.AvailableCommandsChanged.Subscribe(new RegistryObserver(this));
        bool aborted;
        lock (_gate)
        {
            aborted = _stopped;
            if (!aborted)
            {
                _started = true;
                _registry = registry;
                _registrySubscription = subscription;
            }
        }

        if (aborted)
        {
            subscription.Dispose();
            return;
        }

        ReconcileDefaults(registry, emitEvent: false);

        lock (_gate)
        {
            if (_stopped || _threadsStarted)
            {
                return;
            }

            _threadsStarted = true;
            var drainer = new Thread(DrainerLoop)
            {
                IsBackground = true,
                Name = "ImageLyre.Keybindings.Events",
            };
            var reloader = new Thread(ReloadLoop)
            {
                IsBackground = true,
                Name = "ImageLyre.Keybindings.Reload",
            };
            drainer.Start();
            reloader.Start();
        }
    }

    /// <summary>停止服务并在给定截止时间内等待在途提交、回调与订阅处理结束。</summary>
    /// <param name="deadlineToken">共享停止截止令牌；令牌取消视为等待超时。</param>
    /// <returns>截止时间内完成等待时为 <see langword="true"/>；超时或令牌已取消时为 <see langword="false"/>。</returns>
    internal async Task<bool> StopAsync(CancellationToken deadlineToken)
    {
        IDisposable? subscription;
        lock (_gate)
        {
            _stopped = true;
            _pendingEvents.Clear();
            _reloadRequested = false;
            subscription = _registrySubscription;
            _registrySubscription = null;
            Monitor.PulseAll(_gate);
            TryCompleteReleaseLocked();
        }

        subscription?.Dispose();
        Task releaseTask;
        lock (_gate)
        {
            releaseTask = _resourcesReleased.Task;
        }

        if (releaseTask.IsCompleted)
        {
            return true;
        }

        try
        {
            await releaseTask.WaitAsync(deadlineToken).ConfigureAwait(false);
            return true;
        }
        catch (OperationCanceledException) when (deadlineToken.IsCancellationRequested)
        {
            _logger.LogWarning("LYRE-STOP-001 快捷键键表停止等待超时，资源将在在途提交与回调结束后延迟释放。");
            return false;
        }
    }

    /// <inheritdoc />
    public IReadOnlyList<KeybindingEntry> GetAll()
    {
        lock (_gate)
        {
            return _entries;
        }
    }

    /// <inheritdoc />
    public KeybindingEntry? FindByCommand(string commandId)
    {
        if (string.IsNullOrWhiteSpace(commandId))
        {
            return null;
        }

        lock (_gate)
        {
            return _entryByCommand.TryGetValue(commandId, out KeybindingEntry? entry) ? entry : null;
        }
    }

    /// <inheritdoc />
    public KeybindingEntry? FindEffectiveByShortcut(
        KeyCombination shortcut,
        KeybindingScope focusScope = KeybindingScope.Global)
    {
        if (shortcut.Key == KeyCode.None)
        {
            return null;
        }

        lock (_gate)
        {
            KeybindingEntry? direct = FindEffectiveInScopeLocked(shortcut, focusScope);
            if (direct is not null)
            {
                return direct;
            }

            if (HasCandidateInScopeLocked(shortcut, focusScope))
            {
                return null;
            }

            if (focusScope is KeybindingScope.Canvas or KeybindingScope.Panel or KeybindingScope.TextInput)
            {
                return FindEffectiveInScopeLocked(shortcut, KeybindingScope.Global);
            }

            return null;
        }
    }

    /// <inheritdoc />
    public IReadOnlyList<KeybindingConflict> GetConflicts()
    {
        lock (_gate)
        {
            return _conflicts;
        }
    }

    /// <inheritdoc />
    public KeybindingStoreStatus StoreStatus
    {
        get
        {
            lock (_gate)
            {
                return _storeStatus;
            }
        }
    }

    /// <inheritdoc />
    public IReadOnlyList<KeybindingPreset> GetPresets() => _presets.Presets;

    /// <inheritdoc />
    public string CurrentPresetId
    {
        get
        {
            lock (_gate)
            {
                return _currentPresetId;
            }
        }
    }

    /// <inheritdoc />
    public void SwitchPreset(string presetId)
        => RunMutation(() => SwitchPresetCore(presetId));

    /// <inheritdoc />
    public void SetUserKeybinding(string commandId, KeyCombination shortcut)
        => RunMutation(() => SetUserKeybindingCore(commandId, shortcut));

    /// <inheritdoc />
    public void UnbindUserKeybinding(string commandId)
        => RunMutation(() => UnbindUserKeybindingCore(commandId));

    /// <inheritdoc />
    public void ResetUserKeybinding(string commandId)
        => RunMutation(() => ResetUserKeybindingCore(commandId));

    /// <inheritdoc />
    public KeybindingReplacement ReplaceUserKeybinding(string commandId, KeyCombination shortcut)
        => RunMutation(
            () => ReplaceUserKeybindingCore(commandId, shortcut),
            () => new KeybindingReplacement(commandId, shortcut, Array.AsReadOnly(Array.Empty<string>())));

    /// <inheritdoc />
    public void ResetAllUserKeybindings()
        => RunMutation(ResetAllUserKeybindingsCore);

    /// <inheritdoc />
    public IObservable<KeybindingChange> KeybindingsChanged => _observable;

    /// <summary>停止接收新写入并请求后台线程退出；不等待阻塞回调。</summary>
    public void Dispose()
    {
        IDisposable? subscription;
        lock (_gate)
        {
            _stopped = true;
            _pendingEvents.Clear();
            _reloadRequested = false;
            subscription = _registrySubscription;
            _registrySubscription = null;
            Monitor.PulseAll(_gate);
            TryCompleteReleaseLocked();
        }

        subscription?.Dispose();
    }

    private void LoadStore()
    {
        KeybindingStoreLoadResult result;
        try
        {
            result = _store.Load();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "LYRE-KEY-005 读取快捷键存储时抛出异常，进入只读降级。");
            result = KeybindingStoreLoadResult.Failed("LYRE-KEY-005", null, ex.Message);
        }

        if (result.State == KeybindingStoreState.Writable
            && result.Snapshot is not null
            && _presets.Contains(result.Snapshot.CurrentPresetId))
        {
            _currentPresetId = result.Snapshot.CurrentPresetId;
            _overrides = CloneOverrides(result.Snapshot.OverridesByPreset);
            _storeStatus = new KeybindingStoreStatus(KeybindingStoreState.Writable, null, null);
            return;
        }

        string diagnosticCode = result.DiagnosticCode ?? "LYRE-KEY-005";
        if (result.State == KeybindingStoreState.Writable && result.Snapshot is not null)
        {
            _logger.LogError(
                "LYRE-KEY-005 LYRE-KEY-008 快捷键存储的当前预设未知：{PresetId}，进入只读降级。",
                result.Snapshot.CurrentPresetId);
        }
        else if (result.ErrorMessage is not null)
        {
            _logger.LogWarning("LYRE-KEY-005 快捷键存储进入只读降级：{Message}", result.ErrorMessage);
        }

        _currentPresetId = KeybindingPresetCatalog.DefaultPresetId;
        _overrides = new Dictionary<string, Dictionary<string, StoredUserBinding>>(StringComparer.Ordinal);
        _storeStatus = new KeybindingStoreStatus(KeybindingStoreState.ReadOnly, diagnosticCode, result.BackupPath);
    }

    private static Dictionary<string, Dictionary<string, StoredUserBinding>> CloneOverrides(
        IReadOnlyDictionary<string, IReadOnlyDictionary<string, StoredUserBinding>> source)
    {
        var clone = new Dictionary<string, Dictionary<string, StoredUserBinding>>(StringComparer.Ordinal);
        foreach (KeyValuePair<string, IReadOnlyDictionary<string, StoredUserBinding>> pair in source)
        {
            var map = new Dictionary<string, StoredUserBinding>(StringComparer.Ordinal);
            foreach (KeyValuePair<string, StoredUserBinding> entry in pair.Value)
            {
                map.Add(entry.Key, entry.Value);
            }

            clone.Add(pair.Key, map);
        }

        return clone;
    }

    private Dictionary<string, Dictionary<string, StoredUserBinding>> CloneOverridesLocked()
    {
        var clone = new Dictionary<string, Dictionary<string, StoredUserBinding>>(StringComparer.Ordinal);
        foreach (KeyValuePair<string, Dictionary<string, StoredUserBinding>> pair in _overrides)
        {
            clone.Add(pair.Key, new Dictionary<string, StoredUserBinding>(pair.Value, StringComparer.Ordinal));
        }

        return clone;
    }

    private void ReconcileDefaults(ICommandRegistry registry, bool emitEvent)
    {
        lock (_writeGate)
        {
            lock (_gate)
            {
                if (_stopped)
                {
                    return;
                }
            }

            IReadOnlyList<CommandDescriptor> descriptors;
            try
            {
                descriptors = registry.GetAllCommands(CommandSurface.User);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "读取命令目录以重载快捷键默认值失败。");
                return;
            }

            lock (_gate)
            {
                if (_stopped)
                {
                    return;
                }

                IReadOnlyList<KeybindingEntry> previousEntries = _entries;
                IReadOnlyList<KeybindingConflict> previousConflicts = _conflicts;
                var commands = new Dictionary<string, CommandDescriptor>(StringComparer.Ordinal);
                foreach (CommandDescriptor descriptor in descriptors)
                {
                    if (descriptor is not null && !string.IsNullOrWhiteSpace(descriptor.CommandId))
                    {
                        commands[descriptor.CommandId] = descriptor;
                    }
                }

                _commandsSnapshot = commands;
                RebuildDerivedLocked();
                bool changed = !previousEntries.SequenceEqual(_entries)
                    || !previousConflicts.Select(ConflictKey).SequenceEqual(_conflicts.Select(ConflictKey));
                if (changed && emitEvent)
                {
                    EnqueueLocked(new KeybindingChange(
                        KeybindingChangeKind.DefaultsReloaded,
                        null,
                        _currentPresetId));
                }
            }
        }
    }

    private void RebuildDerivedLocked()
    {
        var oldConflictKeys = new HashSet<string>(
            _conflicts.Select(ConflictKey),
            StringComparer.Ordinal);
        var oldShadowedKeys = new HashSet<string>(
            _entries.Where(entry => entry.Status == KeybindingStatus.Shadowed).Select(ShadowedKey),
            StringComparer.Ordinal);

        var entries = new Dictionary<string, KeybindingEntry>(StringComparer.Ordinal);
        var candidates = new List<Candidate>();
        _overrides.TryGetValue(_currentPresetId, out Dictionary<string, StoredUserBinding>? presetOverrides);
        if (presetOverrides is not null)
        {
            foreach (KeyValuePair<string, StoredUserBinding> pair in presetOverrides)
            {
                if (!_commandsSnapshot.TryGetValue(pair.Key, out CommandDescriptor? descriptor))
                {
                    continue;
                }

                KeybindingScope scope = descriptor.DefaultShortcutScope;
                StoredUserBinding binding = pair.Value;
                if (binding.Status == StoredBindingStatus.Unbound)
                {
                    entries[pair.Key] = new KeybindingEntry
                    {
                        CommandId = pair.Key,
                        Shortcut = null,
                        Scope = scope,
                        Origin = KeybindingOrigin.UserUnbound,
                        Status = KeybindingStatus.Unbound,
                    };
                }
                else if (binding.Shortcut is { } shortcut && shortcut.Key != KeyCode.None)
                {
                    candidates.Add(new Candidate(descriptor, shortcut, scope, KeybindingOrigin.UserBound));
                }
            }
        }

        foreach (CommandDescriptor descriptor in _commandsSnapshot.Values)
        {
            if (presetOverrides is not null && presetOverrides.ContainsKey(descriptor.CommandId))
            {
                continue;
            }

            KeyCombination? shortcut = _presets.GetDefaultShortcut(_currentPresetId, descriptor);
            if (shortcut is { } chord && chord.Key != KeyCode.None)
            {
                candidates.Add(new Candidate(descriptor, chord, descriptor.DefaultShortcutScope, KeybindingOrigin.Default));
            }
        }

        var conflicts = new List<KeybindingConflict>();
        foreach (IGrouping<ChordKey, Candidate> group in candidates.GroupBy(
            candidate => new ChordKey(candidate.Scope, candidate.Shortcut)))
        {
            KeybindingScope scope = group.Key.Scope;
            KeyCombination shortcut = group.Key.Shortcut;
            List<Candidate> list = group.ToList();
            List<Candidate> userBound = list.Where(candidate => candidate.Origin == KeybindingOrigin.UserBound).ToList();
            List<Candidate> defaults = list.Where(candidate => candidate.Origin == KeybindingOrigin.Default).ToList();

            if (userBound.Count == 1)
            {
                Candidate user = userBound[0];
                entries[user.Descriptor.CommandId] = CreateEntry(user, KeybindingStatus.Effective, null);
                foreach (Candidate fallback in defaults)
                {
                    entries[fallback.Descriptor.CommandId] = CreateEntry(
                        fallback,
                        KeybindingStatus.Shadowed,
                        user.Descriptor.CommandId);
                }
            }
            else if (userBound.Count > 1)
            {
                string[] ids = userBound
                    .Select(candidate => candidate.Descriptor.CommandId)
                    .OrderBy(id => id, StringComparer.Ordinal)
                    .ToArray();
                foreach (Candidate user in userBound)
                {
                    entries[user.Descriptor.CommandId] = CreateEntry(user, KeybindingStatus.Conflict, null);
                }

                foreach (Candidate fallback in defaults)
                {
                    entries[fallback.Descriptor.CommandId] = CreateEntry(
                        fallback,
                        KeybindingStatus.Shadowed,
                        ids[0]);
                }

                conflicts.Add(new KeybindingConflict(shortcut, scope, Array.AsReadOnly(ids)));
            }
            else if (defaults.Count == 1)
            {
                Candidate single = defaults[0];
                entries[single.Descriptor.CommandId] = CreateEntry(single, KeybindingStatus.Effective, null);
            }
            else if (defaults.Count > 1)
            {
                string[] ids = defaults
                    .Select(candidate => candidate.Descriptor.CommandId)
                    .OrderBy(id => id, StringComparer.Ordinal)
                    .ToArray();
                foreach (Candidate fallback in defaults)
                {
                    entries[fallback.Descriptor.CommandId] = CreateEntry(fallback, KeybindingStatus.Conflict, null);
                }

                conflicts.Add(new KeybindingConflict(shortcut, scope, Array.AsReadOnly(ids)));
            }
        }

        KeybindingEntry[] orderedEntries = entries.Values
            .OrderBy(entry => entry.CommandId, StringComparer.Ordinal)
            .ToArray();
        KeybindingConflict[] orderedConflicts = conflicts
            .OrderBy(conflict => conflict.Scope)
            .ThenBy(conflict => (int)conflict.Shortcut.Key)
            .ThenBy(conflict => (int)conflict.Shortcut.Modifiers)
            .ThenBy(conflict => conflict.CommandIds.Count > 0 ? conflict.CommandIds[0] : string.Empty, StringComparer.Ordinal)
            .ToArray();
        _entries = Array.AsReadOnly(orderedEntries);
        _conflicts = Array.AsReadOnly(orderedConflicts);
        var entryByCommand = new Dictionary<string, KeybindingEntry>(StringComparer.Ordinal);
        foreach (KeybindingEntry entry in orderedEntries)
        {
            entryByCommand.Add(entry.CommandId, entry);
        }

        _entryByCommand = entryByCommand;

        foreach (KeybindingConflict conflict in orderedConflicts)
        {
            if (!oldConflictKeys.Contains(ConflictKey(conflict)))
            {
                _logger.LogWarning(
                    "LYRE-KEY-001 默认快捷键冲突：{Shortcut} 在 {Scope} 范围被命令 {CommandIds} 同时绑定。",
                    conflict.Shortcut,
                    conflict.Scope,
                    string.Join(", ", conflict.CommandIds));
            }
        }

        foreach (KeybindingEntry entry in orderedEntries)
        {
            if (entry.Status == KeybindingStatus.Shadowed && !oldShadowedKeys.Contains(ShadowedKey(entry)))
            {
                _logger.LogWarning(
                    "LYRE-KEY-003 默认快捷键被用户绑定压制：{CommandId} 被 {ShadowingCommandId} 压制。",
                    entry.CommandId,
                    entry.ShadowedByCommandId);
            }
        }

        LogOrphansLocked();
    }

    private static KeybindingEntry CreateEntry(Candidate candidate, KeybindingStatus status, string? shadowedBy)
        => new()
        {
            CommandId = candidate.Descriptor.CommandId,
            Shortcut = candidate.Shortcut,
            Scope = candidate.Scope,
            Origin = candidate.Origin,
            Status = status,
            ShadowedByCommandId = shadowedBy,
        };

    private void LogOrphansLocked()
    {
        var current = new HashSet<string>(StringComparer.Ordinal);
        foreach (KeyValuePair<string, Dictionary<string, StoredUserBinding>> pair in _overrides)
        {
            foreach (string commandId in pair.Value.Keys)
            {
                if (_commandsSnapshot.ContainsKey(commandId))
                {
                    continue;
                }

                string key = pair.Key + "\n" + commandId;
                current.Add(key);
                if (!_reportedOrphans.Contains(key))
                {
                    _logger.LogWarning(
                        "LYRE-KEY-004 孤儿用户覆盖：{CommandId} 在当前命令目录中不存在（预设 {PresetId}），覆盖保留在存储中。",
                        commandId,
                        pair.Key);
                }
            }
        }

        _reportedOrphans = current;
    }

    private void RunMutation(Action mutation)
    {
        lock (_gate)
        {
            if (_stopped)
            {
                return;
            }

            ThrowIfReadOnlyLocked();
        }

        lock (_writeGate)
        {
            lock (_gate)
            {
                if (_stopped)
                {
                    return;
                }

                ThrowIfReadOnlyLocked();
                _activeMutations++;
            }

            try
            {
                mutation();
            }
            finally
            {
                lock (_gate)
                {
                    _activeMutations--;
                    Monitor.PulseAll(_gate);
                    TryCompleteReleaseLocked();
                }
            }
        }
    }

    private T RunMutation<T>(Func<T> mutation, Func<T> whenStopped)
    {
        lock (_gate)
        {
            if (_stopped)
            {
                return whenStopped();
            }

            ThrowIfReadOnlyLocked();
        }

        lock (_writeGate)
        {
            lock (_gate)
            {
                if (_stopped)
                {
                    return whenStopped();
                }

                ThrowIfReadOnlyLocked();
                _activeMutations++;
            }

            try
            {
                return mutation();
            }
            finally
            {
                lock (_gate)
                {
                    _activeMutations--;
                    Monitor.PulseAll(_gate);
                    TryCompleteReleaseLocked();
                }
            }
        }
    }

    private void ThrowIfReadOnlyLocked()
    {
        if (_storeStatus.State == KeybindingStoreState.ReadOnly)
        {
            throw new KeybindingStoreReadOnlyException("快捷键存储处于只读降级状态。", _storeStatus.DiagnosticCode);
        }
    }

    private void SwitchPresetCore(string presetId)
    {
        string targetPreset;
        lock (_gate)
        {
            if (string.IsNullOrWhiteSpace(presetId) || !_presets.Contains(presetId))
            {
                _logger.LogWarning("LYRE-KEY-007 预设不存在或切换失败：{PresetId}。", presetId);
                throw new ArgumentException($"未知快捷键预设：{presetId}。", nameof(presetId));
            }

            if (string.Equals(presetId, _currentPresetId, StringComparison.Ordinal))
            {
                return;
            }

            targetPreset = presetId;
        }

        Dictionary<string, Dictionary<string, StoredUserBinding>> overrides;
        lock (_gate)
        {
            overrides = CloneOverridesLocked();
        }

        SaveSnapshot(targetPreset, overrides);
        lock (_gate)
        {
            _currentPresetId = targetPreset;
            RebuildDerivedLocked();
            EnqueueLocked(new KeybindingChange(KeybindingChangeKind.PresetChanged, null, targetPreset));
        }
    }

    private void SetUserKeybindingCore(string commandId, KeyCombination shortcut)
    {
        KeybindingConflict? conflict = null;
        Dictionary<string, Dictionary<string, StoredUserBinding>>? nextOverrides = null;
        string preset;
        lock (_gate)
        {
            CommandDescriptor descriptor = GetRegisteredCommandLocked(commandId, nameof(commandId));
            ValidateShortcut(shortcut, nameof(shortcut));
            preset = _currentPresetId;
            KeybindingScope scope = descriptor.DefaultShortcutScope;
            string[] occupying = _entries
                .Where(entry =>
                    entry.Status == KeybindingStatus.Effective
                    && entry.Scope == scope
                    && entry.CommandId != commandId
                    && entry.Shortcut is { } chord
                    && chord == shortcut)
                .Select(entry => entry.CommandId)
                .OrderBy(id => id, StringComparer.Ordinal)
                .ToArray();
            if (occupying.Length > 0)
            {
                string[] ids = occupying
                    .Append(commandId)
                    .Distinct(StringComparer.Ordinal)
                    .OrderBy(id => id, StringComparer.Ordinal)
                    .ToArray();
                conflict = new KeybindingConflict(shortcut, scope, Array.AsReadOnly(ids));
            }
            else
            {
                nextOverrides = CloneOverridesLocked();
                GetOrCreatePresetMap(nextOverrides, preset)[commandId] = new StoredUserBinding(
                    preset,
                    commandId,
                    shortcut,
                    scope,
                    StoredBindingStatus.Bound);
            }
        }

        if (conflict is not null)
        {
            _logger.LogWarning(
                "LYRE-KEY-002 用户快捷键冲突：{CommandId} 请求的 {Shortcut} 在 {Scope} 范围已被占用。",
                commandId,
                shortcut,
                conflict.Scope);
            throw new KeybindingConflictException(conflict);
        }

        SaveSnapshot(preset, nextOverrides!);
        lock (_gate)
        {
            _overrides = nextOverrides!;
            RebuildDerivedLocked();
            EnqueueLocked(new KeybindingChange(
                KeybindingChangeKind.UserBindingChanged,
                commandId,
                preset));
        }
    }

    private void UnbindUserKeybindingCore(string commandId)
    {
        string preset;
        Dictionary<string, Dictionary<string, StoredUserBinding>> nextOverrides;
        lock (_gate)
        {
            CommandDescriptor descriptor = GetRegisteredCommandLocked(commandId, nameof(commandId));
            preset = _currentPresetId;
            nextOverrides = CloneOverridesLocked();
            GetOrCreatePresetMap(nextOverrides, preset)[commandId] = new StoredUserBinding(
                preset,
                commandId,
                null,
                descriptor.DefaultShortcutScope,
                StoredBindingStatus.Unbound);
        }

        SaveSnapshot(preset, nextOverrides);
        lock (_gate)
        {
            _overrides = nextOverrides;
            RebuildDerivedLocked();
            EnqueueLocked(new KeybindingChange(
                KeybindingChangeKind.UserBindingRemoved,
                commandId,
                preset));
        }
    }

    private void ResetUserKeybindingCore(string commandId)
    {
        string? preset = null;
        Dictionary<string, Dictionary<string, StoredUserBinding>>? nextOverrides = null;
        lock (_gate)
        {
            _ = GetRegisteredCommandLocked(commandId, nameof(commandId));
            string current = _currentPresetId;
            if (!_overrides.TryGetValue(current, out Dictionary<string, StoredUserBinding>? map)
                || !map.ContainsKey(commandId))
            {
                return;
            }

            preset = current;
            nextOverrides = CloneOverridesLocked();
            Dictionary<string, StoredUserBinding> targetMap = nextOverrides[current];
            targetMap.Remove(commandId);
            if (targetMap.Count == 0)
            {
                nextOverrides.Remove(current);
            }
        }

        SaveSnapshot(preset!, nextOverrides!);
        lock (_gate)
        {
            _overrides = nextOverrides!;
            RebuildDerivedLocked();
            EnqueueLocked(new KeybindingChange(
                KeybindingChangeKind.BindingReset,
                commandId,
                preset!));
        }
    }

    private KeybindingReplacement ReplaceUserKeybindingCore(string commandId, KeyCombination shortcut)
    {
        string preset;
        Dictionary<string, Dictionary<string, StoredUserBinding>> nextOverrides;
        string[] replacedIds;
        lock (_gate)
        {
            CommandDescriptor descriptor = GetRegisteredCommandLocked(commandId, nameof(commandId));
            ValidateShortcut(shortcut, nameof(shortcut));
            preset = _currentPresetId;
            KeybindingScope scope = descriptor.DefaultShortcutScope;
            replacedIds = _entries
                .Where(entry =>
                    entry.Status == KeybindingStatus.Effective
                    && entry.Scope == scope
                    && entry.CommandId != commandId
                    && entry.Shortcut is { } chord
                    && chord == shortcut)
                .Select(entry => entry.CommandId)
                .OrderBy(id => id, StringComparer.Ordinal)
                .ToArray();
            nextOverrides = CloneOverridesLocked();
            Dictionary<string, StoredUserBinding> targetMap = GetOrCreatePresetMap(nextOverrides, preset);
            foreach (string replacedId in replacedIds)
            {
                KeybindingScope replacedScope = _commandsSnapshot.TryGetValue(replacedId, out CommandDescriptor? replaced)
                    ? replaced.DefaultShortcutScope
                    : scope;
                targetMap[replacedId] = new StoredUserBinding(
                    preset,
                    replacedId,
                    null,
                    replacedScope,
                    StoredBindingStatus.Unbound);
            }

            targetMap[commandId] = new StoredUserBinding(
                preset,
                commandId,
                shortcut,
                scope,
                StoredBindingStatus.Bound);
        }

        SaveSnapshot(preset, nextOverrides);
        lock (_gate)
        {
            _overrides = nextOverrides;
            RebuildDerivedLocked();
            EnqueueLocked(new KeybindingChange(
                KeybindingChangeKind.UserBindingChanged,
                commandId,
                preset));
            foreach (string replacedId in replacedIds)
            {
                EnqueueLocked(new KeybindingChange(
                    KeybindingChangeKind.UserBindingRemoved,
                    replacedId,
                    preset));
            }
        }

        return new KeybindingReplacement(commandId, shortcut, Array.AsReadOnly(replacedIds));
    }

    private void ResetAllUserKeybindingsCore()
    {
        string preset;
        Dictionary<string, Dictionary<string, StoredUserBinding>> nextOverrides;
        lock (_gate)
        {
            preset = _currentPresetId;
            nextOverrides = CloneOverridesLocked();
            nextOverrides.Remove(preset);
        }

        SaveSnapshot(preset, nextOverrides);
        lock (_gate)
        {
            _overrides = nextOverrides;
            RebuildDerivedLocked();
            EnqueueLocked(new KeybindingChange(
                KeybindingChangeKind.AllUserBindingsReset,
                null,
                preset));
        }
    }

    private static Dictionary<string, StoredUserBinding> GetOrCreatePresetMap(
        Dictionary<string, Dictionary<string, StoredUserBinding>> overrides,
        string presetId)
    {
        if (!overrides.TryGetValue(presetId, out Dictionary<string, StoredUserBinding>? map))
        {
            map = new Dictionary<string, StoredUserBinding>(StringComparer.Ordinal);
            overrides.Add(presetId, map);
        }

        return map;
    }

    private void SaveSnapshot(
        string currentPresetId,
        Dictionary<string, Dictionary<string, StoredUserBinding>> overrides)
    {
        var copies = new Dictionary<string, IReadOnlyDictionary<string, StoredUserBinding>>(StringComparer.Ordinal);
        foreach (KeyValuePair<string, Dictionary<string, StoredUserBinding>> pair in overrides)
        {
            var map = new Dictionary<string, StoredUserBinding>(StringComparer.Ordinal);
            foreach (KeyValuePair<string, StoredUserBinding> entry in pair.Value)
            {
                map.Add(entry.Key, entry.Value);
            }

            copies.Add(pair.Key, map);
        }

        _store.Save(new KeybindingStoreSnapshot(currentPresetId, copies));
    }

    private CommandDescriptor GetRegisteredCommandLocked(string commandId, string paramName)
    {
        if (string.IsNullOrWhiteSpace(commandId))
        {
            throw new ArgumentException("命令 Id 不能为空白。", paramName);
        }

        if (!_commandsSnapshot.TryGetValue(commandId, out CommandDescriptor? descriptor))
        {
            throw new ArgumentException($"命令未在当前命令目录中注册：{commandId}。", paramName);
        }

        return descriptor;
    }

    private static void ValidateShortcut(KeyCombination shortcut, string paramName)
    {
        if (shortcut.Key == KeyCode.None)
        {
            throw new ArgumentException("快捷键不能为 default 或主键 None。", paramName);
        }

        if ((shortcut.Modifiers & ~ModifierKeys.All) != 0)
        {
            throw new ArgumentException("快捷键包含未定义的修饰键位。", paramName);
        }
    }

    private KeybindingEntry? FindEffectiveInScopeLocked(KeyCombination shortcut, KeybindingScope scope)
    {
        KeybindingEntry? effective = null;
        foreach (KeybindingEntry entry in _entries)
        {
            if (entry.Scope != scope
                || entry.Status != KeybindingStatus.Effective
                || entry.Shortcut is not { } chord
                || chord != shortcut)
            {
                continue;
            }

            if (effective is not null)
            {
                return null;
            }

            effective = entry;
        }

        return effective;
    }

    private bool HasCandidateInScopeLocked(KeyCombination shortcut, KeybindingScope scope)
    {
        foreach (KeybindingEntry entry in _entries)
        {
            if (entry.Scope == scope && entry.Shortcut is { } chord && chord == shortcut)
            {
                return true;
            }
        }

        return false;
    }

    private void EnqueueLocked(KeybindingChange change)
    {
        if (_stopped)
        {
            return;
        }

        _pendingEvents.Enqueue(change);
        Monitor.PulseAll(_gate);
    }

    private void DrainerLoop()
    {
        try
        {
            while (true)
            {
                KeybindingChange change;
                Subscription[] targets;
                lock (_gate)
                {
                    while (!_stopped && _pendingEvents.Count == 0)
                    {
                        Monitor.Wait(_gate);
                    }

                    if (_stopped)
                    {
                        break;
                    }

                    change = _pendingEvents.Dequeue();
                    targets = _subscriptions.ToArray();
                    _activeCallbacks++;
                }

                try
                {
                    foreach (Subscription target in targets)
                    {
                        try
                        {
                            target.Observer.OnNext(change);
                        }
                        catch (Exception ex)
                        {
                            _logger.LogError(ex, "键表事件观察者抛出异常，已隔离。");
                        }
                    }
                }
                finally
                {
                    lock (_gate)
                    {
                        _activeCallbacks--;
                        Monitor.PulseAll(_gate);
                        TryCompleteReleaseLocked();
                    }
                }
            }
        }
        finally
        {
            lock (_gate)
            {
                _drainerExited = true;
                Monitor.PulseAll(_gate);
                TryCompleteReleaseLocked();
            }
        }
    }

    private void ReloadLoop()
    {
        try
        {
            while (true)
            {
                ICommandRegistry? registry;
                lock (_gate)
                {
                    while (!_stopped && !_reloadRequested)
                    {
                        Monitor.Wait(_gate);
                    }

                    if (_stopped)
                    {
                        break;
                    }

                    _reloadRequested = false;
                    registry = _registry;
                    if (registry is null)
                    {
                        continue;
                    }

                    _activeReloads++;
                }

                try
                {
                    ReconcileDefaults(registry, emitEvent: true);
                }
                finally
                {
                    lock (_gate)
                    {
                        _activeReloads--;
                        Monitor.PulseAll(_gate);
                        TryCompleteReleaseLocked();
                    }
                }
            }
        }
        finally
        {
            lock (_gate)
            {
                _reloadExited = true;
                Monitor.PulseAll(_gate);
                TryCompleteReleaseLocked();
            }
        }
    }

    private void TryCompleteReleaseLocked()
    {
        if (!_stopped)
        {
            return;
        }

        if (_threadsStarted && (!_drainerExited || !_reloadExited))
        {
            return;
        }

        if (_activeCallbacks != 0 || _activeMutations != 0 || _activeReloads != 0)
        {
            return;
        }

        _resourcesReleased.TrySetResult(true);
    }

    private void OnRegistryChanged(CommandRegistryChange change)
    {
        if (change.Kind is not (CommandChangeKind.Registered or CommandChangeKind.Unregistered))
        {
            return;
        }

        lock (_gate)
        {
            if (_stopped)
            {
                return;
            }

            _reloadRequested = true;
            Monitor.PulseAll(_gate);
        }
    }

    private IDisposable Subscribe(IObserver<KeybindingChange> observer)
    {
        ArgumentNullException.ThrowIfNull(observer);
        var subscription = new Subscription(this, observer);
        lock (_gate)
        {
            if (_stopped)
            {
                return subscription;
            }

            _subscriptions.Add(subscription);
        }

        return subscription;
    }

    private void RemoveSubscription(Subscription subscription)
    {
        lock (_gate)
        {
            _subscriptions.Remove(subscription);
        }
    }

    private static string ConflictKey(KeybindingConflict conflict)
        => $"{conflict.Scope}|{(int)conflict.Shortcut.Key}|{(int)conflict.Shortcut.Modifiers}|{string.Join(",", conflict.CommandIds)}";

    private static string ShadowedKey(KeybindingEntry entry)
        => $"{entry.CommandId}|{entry.ShadowedByCommandId}";

    private readonly record struct ChordKey(KeybindingScope Scope, KeyCombination Shortcut);

    private readonly record struct Candidate(
        CommandDescriptor Descriptor,
        KeyCombination Shortcut,
        KeybindingScope Scope,
        KeybindingOrigin Origin);

    private sealed class Subscription(DefaultKeybindingService owner, IObserver<KeybindingChange> observer) : IDisposable
    {
        private int _disposed;

        public IObserver<KeybindingChange> Observer { get; } = observer;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) == 0)
            {
                owner.RemoveSubscription(this);
            }
        }
    }

    private sealed class KeybindingObservable(DefaultKeybindingService owner) : IObservable<KeybindingChange>
    {
        public IDisposable Subscribe(IObserver<KeybindingChange> observer) => owner.Subscribe(observer);
    }

    private sealed class RegistryObserver(DefaultKeybindingService owner) : IObserver<CommandRegistryChange>
    {
        public void OnNext(CommandRegistryChange value) => owner.OnRegistryChanged(value);

        public void OnError(Exception error)
        {
        }

        public void OnCompleted()
        {
        }
    }
}
