using System.Collections.Immutable;
using Cangming.PicoPlugins;
using Cangming.PicoPlugins.Core;
using Cangming.PicoPlugins.Core.Features;
using Cangming.PicoPlugins.Core.Modules;
using ImageLyre.Contracts;
using ImageLyre.Contracts.Commands;
using ImageLyre.Shell.Contracts.Menus;

namespace UnitTest.ImageLyre.Feature.About;

/// <summary>只解析本地化与菜单两项的容器桩；命令注册表不在容器里，经模块契约提供。</summary>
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

/// <summary>只提供命令注册表模块的模块管理器桩，其余契约一律视为缺席。</summary>
internal sealed class FakeModulesManager(ICommandRegistry commands) : IModulesManager
{
    /// <inheritdoc />
    public IImmutableList<(PluginInfo Info, IPicoPlugin Plugin)> Modules { get; } =
        ImmutableList<(PluginInfo Info, IPicoPlugin Plugin)>.Empty;

    /// <inheritdoc />
    public bool IsAllModulesStarted => true;

    /// <inheritdoc />
    public IModuleBuilder<T>? FindModuleBuilder<T>() where T : class =>
        typeof(T) == typeof(ICommandRegistry)
            ? (IModuleBuilder<T>)(object)new CommandRegistryModuleBuilder(commands)
            : null;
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
            {
                throw exception;
            }

            if (_active.Any(command => command.CommandId == descriptor.CommandId))
            {
                throw new InvalidOperationException($"命令 {descriptor.CommandId} 已注册。");
            }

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
        {
            throw new ArgumentException($"命令 {commandId} 未注册。", nameof(commandId));
        }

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
            {
                return;
            }

            lock (registry._gate)
            {
                int index = registry._active.FindIndex(command => ReferenceEquals(command, descriptor));
                if (index >= 0)
                {
                    registry._active.RemoveAt(index);
                }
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

/// <summary>捕获工具条附着的注册表桩。</summary>
internal sealed class CapturingAttachmentRegistry : IAttachmentRegistry
{
    private readonly List<(string Slot, IFeatureAttachment Attachment)> _attachments = [];

    /// <summary>按调用顺序记录的附着内容。</summary>
    public IReadOnlyList<(string Slot, IFeatureAttachment Attachment)> Attachments => _attachments;

    /// <inheritdoc />
    public void ContributeSlot(string slotName, string? displayName = null) =>
        throw new NotSupportedException("关于 Feature 不贡献槽位。");

    /// <inheritdoc />
    public void AttachToSlot(string slot, IFeatureAttachment attachment) =>
        _attachments.Add((slot, attachment));
}
