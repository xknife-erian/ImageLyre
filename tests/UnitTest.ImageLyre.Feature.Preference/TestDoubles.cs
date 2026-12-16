using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using Cangming.PicoPlugins;
using Cangming.PicoPlugins.Core;
using Cangming.PicoPlugins.Core.Modules;
using ImageLyre.Contracts;
using ImageLyre.Contracts.Commands;
using ImageLyre.Contracts.Preferences;
using ImageLyre.Shell.Contracts.Menus;
using PreferenceEntry = ImageLyre.Contracts.Preferences.Preference;

// 契约类型 Preference 与工程命名空间末段同名，C# 名称查找会把裸 Preference 解析成命名空间，
// 因此本工程与测试统一用 PreferenceEntry 别名指代契约里的 Preference。
namespace UnitTest.ImageLyre.Feature.Preference;

/// <summary>构造测试用偏好的工厂，统一默认来源与默认选项板，避免用例里重复字面量。</summary>
internal static class TestPreferences
{
    /// <summary>创建一条带默认值的偏好。</summary>
    /// <param name="key">键名。</param>
    /// <param name="groups">分组路径。</param>
    /// <param name="palette">选项板参数；省略时为不进入选项板的默认项。</param>
    /// <returns>当前值等于默认值的偏好。</returns>
    public static PreferenceEntry Create(string key, string[] groups, PreferencePaletteParams? palette = null)
    {
        var preferenceKey = new PreferenceKey(key, groups);

        return new PreferenceEntry(preferenceKey,
                                   0,
                                   new PreferenceSourceParams(),
                                   palette ?? new DefaultPreferencePaletteParams(preferenceKey))
        {
            CurrentValue = 0,
        };
    }
}

/// <summary>首选项服务桩：只记录保存调用，其余成员按「测试用不到」抛异常。</summary>
internal sealed class FakePreferencesService : IPreferencesService
{
    private readonly List<IReadOnlyList<PreferenceEntry>> _saveCalls = [];
    private readonly List<PreferenceEntry> _palettePreferences = [];

    /// <summary>每次 <see cref="MultiModifyPreference"/> 收到的偏好集合，按调用顺序。</summary>
    public IReadOnlyList<IReadOnlyList<PreferenceEntry>> SaveCalls => _saveCalls;

    /// <summary><see cref="MultiModifyPreference"/> 的返回值。</summary>
    public bool SaveResult { get; set; } = true;

    /// <summary>非空时 <see cref="MultiModifyPreference"/> 抛出该异常。</summary>
    public Exception? SaveException { get; set; }

    /// <summary>进入选项板的首选项；默认空，供窗口构造测试预置。</summary>
    public IReadOnlyList<PreferenceEntry> PalettePreferences => _palettePreferences;

    /// <summary>添加一条进入选项板的首选项。</summary>
    public void AddPalette(PreferenceEntry preference) => _palettePreferences.Add(preference);

    /// <summary>本桩从不触发更新事件。</summary>
    public event EventHandler<PreferencesChangedEventArgs>? PreferenceUpdated
    {
        add { }
        remove { }
    }

    /// <inheritdoc />
    public bool MultiModifyPreference(IEnumerable<PreferenceEntry> preferences)
    {
        var page = preferences.ToList();
        _saveCalls.Add(page);

        if (SaveException is not null)
            throw SaveException;

        return SaveResult;
    }

    /// <inheritdoc />
    public void ModifyPreferenceValue(PreferenceKey key, [NotNull] object value) => throw new NotSupportedException();

    /// <inheritdoc />
    public object GetPreferenceValue(PreferenceKey preferenceKey) => throw new NotSupportedException();

    /// <inheritdoc />
    public T GetPreferenceValue<T>(PreferenceKey preferenceKey) => throw new NotSupportedException();

    /// <inheritdoc />
    public IEnumerable<PreferenceKey> GetPreferenceKeys() => throw new NotSupportedException();

    /// <inheritdoc />
    public IEnumerable<PreferenceEntry> GetPreferences() => throw new NotSupportedException();

    /// <inheritdoc />
    public bool TryGetPreference(PreferenceKey preferenceKey, out PreferenceEntry? preference)
        => throw new NotSupportedException();

    /// <inheritdoc />
    public IEnumerable<PreferenceKey> GetAllPaletteOrientedPreferenceKeys() =>
        _palettePreferences.Select(preference => preference.PreferenceKey);

    /// <inheritdoc />
    public IEnumerable<PreferenceEntry> GetAllPaletteOrientedPreferences() => _palettePreferences;
}

/// <summary>只解析本地化与菜单两项的容器桩。</summary>
internal sealed class FakeIoC(ILocalizationService localization, IMenuRegistry menus) : IIoCManager
{
    /// <inheritdoc />
    public object? Resolve(Type serviceType) =>
        serviceType == typeof(ILocalizationService) ? localization
        : serviceType == typeof(IMenuRegistry) ? menus
        : throw new InvalidOperationException($"测试容器未注册 {serviceType.Name}。");

    /// <inheritdoc />
    public T Resolve<T>() where T : notnull => (T)Resolve(typeof(T))!;

    /// <inheritdoc />
    public T? ResolveKeyed<T>(object serviceKey) where T : notnull => default;
}

/// <summary>提供首选项服务与命令注册表模块的模块管理器桩，其余契约一律视为缺席。</summary>
internal sealed class FakeModulesManager(IPreferencesService preferencesService, ICommandRegistry? commands = null) : IModulesManager
{
    /// <inheritdoc />
    public IImmutableList<(PluginInfo Info, IPicoPlugin Plugin)> Modules { get; } =
        ImmutableList<(PluginInfo Info, IPicoPlugin Plugin)>.Empty;

    /// <inheritdoc />
    public bool IsAllModulesStarted => true;

    /// <inheritdoc />
    public IModuleBuilder<T>? FindModuleBuilder<T>() where T : class
    {
        if (typeof(T) == typeof(IPreferencesService))
            return (IModuleBuilder<T>)(object)new PreferenceServiceModuleBuilder(preferencesService);

        if (typeof(T) == typeof(ICommandRegistry) && commands is not null)
            return (IModuleBuilder<T>)(object)new CommandRegistryModuleBuilder(commands);

        return null;
    }
}

/// <summary>首选项服务模块构建器桩。</summary>
internal sealed class PreferenceServiceModuleBuilder(IPreferencesService service) : IModuleBuilder<IPreferencesService>
{
    /// <inheritdoc />
    public Lazy<IPreferencesService> Build(params object[] args) => new(() => service);
}

/// <summary>命令注册表模块构建器桩。</summary>
internal sealed class CommandRegistryModuleBuilder(ICommandRegistry service) : IModuleBuilder<ICommandRegistry>
{
    /// <inheritdoc />
    public Lazy<ICommandRegistry> Build(params object[] args) => new(() => service);
}

/// <summary>一次经由命令注册表的执行调用记录。</summary>
internal sealed record CommandExecuteCall(string CommandId, object? Parameter);

/// <summary>命令注册表桩：记录注册与执行调用，执行时委托给已注册描述符以验证真实调用点。</summary>
internal sealed class FakeCommandRegistry : ICommandRegistry
{
    private readonly object _gate = new();
    private readonly List<CommandDescriptor> _registerCalls = [];
    private readonly List<CommandDescriptor> _active = [];
    private readonly List<CommandExecuteCall> _executeCalls = [];

    /// <summary>每次注册尝试收到的描述符，按调用顺序。</summary>
    public IReadOnlyList<CommandDescriptor> RegisterCalls
    {
        get
        {
            lock (_gate)
            {
                return _registerCalls.ToArray();
            }
        }
    }

    /// <summary>当前仍处于注册状态的描述符。</summary>
    public IReadOnlyList<CommandDescriptor> ActiveCommands
    {
        get
        {
            lock (_gate)
            {
                return _active.ToArray();
            }
        }
    }

    /// <summary>每次 <see cref="ExecuteAsync"/> 收到的调用，按调用顺序。</summary>
    public IReadOnlyList<CommandExecuteCall> ExecuteCalls
    {
        get
        {
            lock (_gate)
            {
                return _executeCalls.ToArray();
            }
        }
    }

    /// <summary>非空时 <see cref="RegisterCommand"/> 抛出该异常。</summary>
    public Exception? RegisterException { get; set; }

    /// <inheritdoc />
    public IDisposable RegisterCommand(CommandDescriptor descriptor)
    {
        lock (_gate)
        {
            _registerCalls.Add(descriptor);

            if (RegisterException is { } exception)
                throw exception;

            if (_active.Any(command => command.CommandId == descriptor.CommandId))
                throw new InvalidOperationException($"命令 {descriptor.CommandId} 已注册。");

            _active.Add(descriptor);
            return new Registration(this, descriptor);
        }
    }

    /// <inheritdoc />
    public void UnregisterCommand(string commandId)
    {
        lock (_gate)
        {
            _active.RemoveAll(command => command.CommandId == commandId);
        }
    }

    /// <inheritdoc />
    public CommandDescriptor? GetCommand(string commandId)
    {
        lock (_gate)
        {
            return _active.FirstOrDefault(command => command.CommandId == commandId);
        }
    }

    /// <inheritdoc />
    public IReadOnlyList<CommandDescriptor> GetAllCommands(CommandSurface surface = CommandSurface.User)
    {
        lock (_gate)
        {
            return _active.Where(command => (command.Surfaces & surface) != 0).ToArray();
        }
    }

    /// <inheritdoc />
    public IReadOnlyList<CommandDescriptor> GetAvailableCommands(CommandSurface surface = CommandSurface.User)
    {
        lock (_gate)
        {
            return _active
                .Where(command => (command.Surfaces & surface) != 0)
                .OrderBy(command => command.CommandId, StringComparer.Ordinal)
                .ToArray();
        }
    }

    /// <inheritdoc />
    public bool CanExecute(string commandId, object? parameter = null)
    {
        lock (_gate)
        {
            return _active.Any(command => command.CommandId == commandId);
        }
    }

    /// <inheritdoc />
    public Task<CommandResult> ExecuteAsync(
        string commandId,
        object? parameter = null,
        CancellationToken cancellationToken = default)
    {
        CommandDescriptor? descriptor;
        lock (_gate)
        {
            _executeCalls.Add(new CommandExecuteCall(commandId, parameter));
            descriptor = _active.FirstOrDefault(command => command.CommandId == commandId);
        }

        if (descriptor is null)
            throw new ArgumentException($"命令 {commandId} 未注册。", nameof(commandId));

        return descriptor.ExecuteAsync(parameter, cancellationToken);
    }

    /// <inheritdoc />
    public IObservable<CommandRegistryChange> AvailableCommandsChanged => EmptyObservable.Instance;

    /// <summary>只移除自己那次注册的句柄；重复释放与旧句柄迟到释放均安全。</summary>
    private sealed class Registration(FakeCommandRegistry registry, CommandDescriptor descriptor) : IDisposable
    {
        private int _disposed;

        /// <inheritdoc />
        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) != 0)
                return;

            lock (registry._gate)
            {
                int index = registry._active.FindIndex(command => ReferenceEquals(command, descriptor));
                if (index >= 0)
                    registry._active.RemoveAt(index);
            }
        }
    }

    /// <summary>本桩不推送变更事件。</summary>
    private sealed class EmptyObservable : IObservable<CommandRegistryChange>
    {
        /// <summary>共享的空流实例。</summary>
        public static EmptyObservable Instance { get; } = new();

        /// <inheritdoc />
        public IDisposable Subscribe(IObserver<CommandRegistryChange> observer) => NoopDisposable.Instance;
    }

    /// <summary>空的释放句柄。</summary>
    private sealed class NoopDisposable : IDisposable
    {
        /// <summary>共享的空句柄实例。</summary>
        public static NoopDisposable Instance { get; } = new();

        /// <inheritdoc />
        public void Dispose()
        {
        }
    }
}

/// <summary>包装真实菜单注册表的测试桩：记录注册调用顺序并可在指定步骤抛异常。</summary>
internal sealed class FakeMenuRegistry(IMenuRegistry inner) : IMenuRegistry
{
    private readonly List<string> _calls = [];

    /// <summary>按调用顺序记录的注册调用标签。</summary>
    public IReadOnlyList<string> Calls => _calls;

    /// <summary>非空时 <see cref="RegisterMenu"/> 抛出该异常。</summary>
    public Exception? RegisterMenuException { get; set; }

    /// <summary>非空时 <see cref="RegisterItem"/> 抛出该异常。</summary>
    public Exception? RegisterItemException { get; set; }

    /// <inheritdoc />
    public IReadOnlyList<MenuDefinition> Menus => inner.Menus;

    /// <inheritdoc />
    public IReadOnlyList<MenuItemDefinition> GetItems(string menuId) => inner.GetItems(menuId);

    /// <inheritdoc />
    public IDisposable RegisterMenu(MenuDefinition menu)
    {
        _calls.Add($"menu:{menu.Id}");

        if (RegisterMenuException is { } exception)
            throw exception;

        return inner.RegisterMenu(menu);
    }

    /// <inheritdoc />
    public IDisposable RegisterItem(MenuItemDefinition item)
    {
        _calls.Add($"item:{item.Id}");

        if (RegisterItemException is { } exception)
            throw exception;

        return inner.RegisterItem(item);
    }

    /// <inheritdoc />
    public event EventHandler? Changed
    {
        add => inner.Changed += value;
        remove => inner.Changed -= value;
    }
}
