using System.Collections.Immutable;
using Cangming.PicoPlugins;
using Cangming.PicoPlugins.Core;
using Cangming.PicoPlugins.Core.Features;
using Cangming.PicoPlugins.Core.Modules;
using ImageLyre.Contracts;
using ImageLyre.Contracts.Commands;
using ImageLyre.Contracts.Habits;
using ImageLyre.Module.Shell;
using ImageLyre.Shell.Contracts.Menus;

namespace ImageLyre.UI.Headless.Tests;

/// <summary>headless 壳夹具使用的最小命令注册表：保存壳启动时注册的主题命令并视为可执行。</summary>
internal sealed class TestCommandRegistry : ICommandRegistry
{
    private readonly Lock _gate = new();
    private readonly Dictionary<string, CommandDescriptor> _commands = new(StringComparer.Ordinal);

    /// <inheritdoc />
    public IDisposable RegisterCommand(CommandDescriptor descriptor)
    {
        ArgumentNullException.ThrowIfNull(descriptor);

        lock (_gate)
        {
            if (_commands.ContainsKey(descriptor.CommandId))
                throw new InvalidOperationException($"命令 '{descriptor.CommandId}' 已注册。");

            _commands[descriptor.CommandId] = descriptor;
        }

        return new Registration(this, descriptor);
    }

    /// <inheritdoc />
    public void UnregisterCommand(string commandId)
    {
        lock (_gate)
        {
            _commands.Remove(commandId);
        }
    }

    /// <inheritdoc />
    public CommandDescriptor? GetCommand(string commandId)
    {
        lock (_gate)
        {
            return !string.IsNullOrWhiteSpace(commandId) && _commands.TryGetValue(commandId, out CommandDescriptor? descriptor)
                ? descriptor
                : null;
        }
    }

    /// <inheritdoc />
    public IReadOnlyList<CommandDescriptor> GetAllCommands(CommandSurface surface = CommandSurface.User)
    {
        lock (_gate)
        {
            return _commands.Values
                .Where(descriptor => (descriptor.Surfaces & surface) != 0)
                .ToArray();
        }
    }

    /// <inheritdoc />
    public IReadOnlyList<CommandDescriptor> GetAvailableCommands(CommandSurface surface = CommandSurface.User) =>
        GetAllCommands(surface);

    /// <inheritdoc />
    public bool CanExecute(string commandId, object? parameter = null)
    {
        lock (_gate)
        {
            return !string.IsNullOrWhiteSpace(commandId) && _commands.ContainsKey(commandId);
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
            _commands.TryGetValue(commandId, out descriptor);
        }

        if (descriptor is null)
            return Task.FromResult(CommandResult.Failed($"命令 '{commandId}' 未注册。"));

        return descriptor.ExecuteAsync(parameter, cancellationToken);
    }

    /// <inheritdoc />
    public IObservable<CommandRegistryChange> AvailableCommandsChanged { get; } = new NeverObservable<CommandRegistryChange>();

    private sealed class Registration(TestCommandRegistry owner, CommandDescriptor descriptor) : IDisposable
    {
        private int _disposed;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) != 0)
                return;

            lock (owner._gate)
            {
                if (owner._commands.TryGetValue(descriptor.CommandId, out CommandDescriptor? current)
                    && ReferenceEquals(current, descriptor))
                {
                    owner._commands.Remove(descriptor.CommandId);
                }
            }
        }
    }

    private sealed class NeverObservable<T> : IObservable<T>
    {
        public IDisposable Subscribe(IObserver<T> observer) => EmptyDisposable.Instance;
    }

    private sealed class EmptyDisposable : IDisposable
    {
        public static readonly EmptyDisposable Instance = new();

        public void Dispose()
        {
        }
    }
}

/// <summary>headless 壳夹具的模块管理器：只提供命令注册表与可选习惯服务。</summary>
internal sealed class TestModulesManager(ICommandRegistry commands, IHabitService? habits) : IModulesManager
{
    /// <inheritdoc />
    public IImmutableList<(PluginInfo Info, IPicoPlugin Plugin)> Modules { get; } =
        ImmutableList<(PluginInfo Info, IPicoPlugin Plugin)>.Empty;

    /// <inheritdoc />
    public bool IsAllModulesStarted => true;

    /// <inheritdoc />
    public IModuleBuilder<TContract>? FindModuleBuilder<TContract>() where TContract : class
    {
        if (typeof(TContract) == typeof(ICommandRegistry))
            return (IModuleBuilder<TContract>)(object)new ConstantModuleBuilder<ICommandRegistry>(commands);

        if (habits is not null && typeof(TContract) == typeof(IHabitService))
            return (IModuleBuilder<TContract>)(object)new ConstantModuleBuilder<IHabitService>(habits);

        return null;
    }

    private sealed class ConstantModuleBuilder<TService>(TService service) : IModuleBuilder<TService>
        where TService : class
    {
        public Lazy<TService> Build(params object[] args) => new(() => service);
    }
}
