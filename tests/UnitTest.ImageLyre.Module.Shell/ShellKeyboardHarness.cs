using Cangming.PicoPlugins;
using Cangming.PicoPlugins.Core;
using Cangming.PicoPlugins.Core.Features;
using ImageLyre.Contracts;
using ImageLyre.Contracts.Keyboard;
using ImageLyre.Localization;
using ImageLyre.Shell.Contracts;
using ImageLyre.Shell.Contracts.Keybinding;
using ImageLyre.Shell.Contracts.Menus;
using ImageLyre.Shell.Menus;

namespace ImageLyre.Module.Shell.Tests;

/// <summary>按宿主取壳顺序装配真实 <see cref="ShellWindow"/>，并提供命令注册表与可选的键表、快捷键分发器替身。</summary>
internal sealed class ShellKeyboardHarness : IDisposable
{
    private readonly ShellModule _module;
    private bool _disposed;

    private ShellKeyboardHarness(
        ShellModule module,
        ShellWindow window,
        SlotManager slots,
        LocalizationService localization,
        MenuRegistry menus,
        FakeCommandRegistry commands,
        FakeKeybindingService? keybindings)
    {
        _module = module;
        Window = window;
        Slots = slots;
        Localization = localization;
        Menus = menus;
        Commands = commands;
        Keybindings = keybindings;
    }

    /// <summary>真实壳窗口。</summary>
    public ShellWindow Window { get; }

    /// <summary>本次会话的槽位管理器。</summary>
    public SlotManager Slots { get; }

    /// <summary>本次会话的本地化服务。</summary>
    public LocalizationService Localization { get; }

    /// <summary>本次会话的菜单注册表。</summary>
    public MenuRegistry Menus { get; }

    /// <summary>本次会话的命令注册表替身。</summary>
    public FakeCommandRegistry Commands { get; }

    /// <summary>本次会话的可选键表服务替身；为 <see langword="null"/> 表示提供者缺席。</summary>
    public FakeKeybindingService? Keybindings { get; }

    /// <summary>装配并返回壳窗口；必须在 Avalonia UI 线程执行。</summary>
    /// <param name="dispatcher">可选快捷键分发器；为 <see langword="null"/> 时模块管理器视为提供者缺席。</param>
    /// <param name="commands">可选命令注册表；为 <see langword="null"/> 时创建空的命令注册表替身。</param>
    /// <param name="keybindings">可选键表服务；为 <see langword="null"/> 时模块管理器视为提供者缺席。</param>
    /// <returns>已贡献槽位的壳窗口。</returns>
    public static ShellKeyboardHarness Create(
        IKeyboardShortcutDispatcher? dispatcher = null,
        FakeCommandRegistry? commands = null,
        FakeKeybindingService? keybindings = null)
    {
        var localization = new LocalizationService();
        var menus = new MenuRegistry();
        var ioc = new TestIoC(localization, menus);
        var slots = new SlotManager();
        FakeCommandRegistry commandRegistry = commands ?? new FakeCommandRegistry();
        var modules = new ShellTestModulesManager(
            commands: commandRegistry,
            dispatcher: dispatcher,
            keybindings: keybindings);
        var module = new ShellModule();

        module.InjectAsync(new Lazy<IModulesManager>(() => modules)).GetAwaiter().GetResult();
        module.InjectAsync(new Lazy<IIoCManager>(() => ioc)).GetAwaiter().GetResult();
        if (!module.StartServiceAsync().GetAwaiter().GetResult())
            throw new InvalidOperationException("壳插件启动失败。");
        module.InjectAsync(new Lazy<ISlotManager>(() => slots)).GetAwaiter().GetResult();

        var window = (ShellWindow)module.Build().Value;
        return new ShellKeyboardHarness(module, window, slots, localization, menus, commandRegistry, keybindings);
    }

    /// <summary>停止壳模块；用于验证窗口随停止路径退订键盘事件。</summary>
    /// <returns>停止结果。</returns>
    public Task<bool> StopAsync() => _module.StopServiceAsync();

    /// <inheritdoc />
    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;

        if (Window.IsVisible)
            Window.Close();

        _module.StopServiceAsync().GetAwaiter().GetResult();
        Window.Dispose();
        _module.Dispose();
    }

    private sealed class TestIoC(ILocalizationService localization, IMenuRegistry menus) : IIoCManager
    {
        public object? Resolve(Type serviceType) =>
            serviceType == typeof(ILocalizationService) ? localization
            : serviceType == typeof(IMenuRegistry) ? menus
            : null;

        public TService? Resolve<TService>() where TService : notnull => (TService?)Resolve(typeof(TService));

        public TService? ResolveKeyed<TService>(object serviceKey) where TService : notnull => default;
    }

}

/// <summary>记录解析与执行调用、可配置返回值或异常的分发器替身。</summary>
internal sealed class FakeKeyboardShortcutDispatcher : IKeyboardShortcutDispatcher
{
    private readonly TaskCompletionSource<KeybindingDispatchResult> _completion =
        new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>Resolve 的默认返回值。</summary>
    public KeybindingResolution Resolution { get; set; }

    /// <summary>按需替换 Resolve 行为。</summary>
    public Func<KeyCombination, KeybindingInputContext, KeybindingResolution>? ResolveHandler { get; set; }

    /// <summary>按需替换 ExecuteAsync 行为。</summary>
    public Func<KeybindingResolution, CancellationToken, Task<KeybindingDispatchResult>>? ExecuteHandler { get; set; }

    /// <summary>记录每次 Resolve 的组合键与上下文。</summary>
    public List<(KeyCombination Shortcut, KeybindingInputContext Context)> Resolved { get; } = [];

    /// <summary>记录每次 ExecuteAsync 的解析结果。</summary>
    public List<KeybindingResolution> Executed { get; } = [];

    /// <summary>是否已由测试完成异步执行。</summary>
    public bool Completed => _completion.Task.IsCompleted;

    /// <summary>等待测试手动完成的执行任务。</summary>
    public Task<KeybindingDispatchResult> Completion => _completion.Task;

    /// <summary>完成等待中的执行任务。</summary>
    /// <param name="result">分发结果。</param>
    public void Complete(KeybindingDispatchResult result) => _completion.SetResult(result);

    /// <inheritdoc />
    public KeybindingResolution Resolve(KeyCombination shortcut, KeybindingInputContext context)
    {
        Resolved.Add((shortcut, context));
        return ResolveHandler?.Invoke(shortcut, context) ?? Resolution;
    }

    /// <inheritdoc />
    public Task<KeybindingDispatchResult> ExecuteAsync(
        KeybindingResolution resolution,
        CancellationToken cancellationToken = default)
    {
        Executed.Add(resolution);
        return ExecuteHandler is not null
            ? ExecuteHandler(resolution, cancellationToken)
            : _completion.Task;
    }
}
