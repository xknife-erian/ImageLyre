using Cangming.PicoPlugins.Core.Modules;
using ImageLyre.Contracts.Commands;
using ImageLyre.Module.Keybindings.Internal;
using Microsoft.Extensions.Logging;

namespace ImageLyre.Module.Keybindings;

/// <summary>快捷键键表插件自己的上下文：保存路径、停止预算、可选测试接缝与键表服务实例。</summary>
/// <remarks>
/// 本模块声明对 <see cref="ICommandRegistry"/> 的必需依赖，上下文以 <see cref="Lazy{T}"/> 暴露它；
/// 路径、停止预算与可选存储、预设目录、日志接缝在构造或测试注入时确定，服务实例由模块在首次取用时写入。
/// </remarks>
internal sealed class KeybindingsModuleContext : BaseModuleContext
{
    /// <summary>默认快捷键文件名。</summary>
    public const string DefaultFileName = "shortcuts.toml";

    /// <summary>默认停止预算：5 秒，覆盖本插件的所有停止等待。</summary>
    public static TimeSpan DefaultStopBudget => TimeSpan.FromSeconds(5);

    /// <summary>创建一个使用默认目录、默认文件名与默认停止预算的上下文。</summary>
    public KeybindingsModuleContext()
        : this(KeybindingsModule.DefaultConfigDirectory, DefaultFileName)
    {
    }

    /// <summary>创建一个使用指定目录、默认文件名与默认停止预算的上下文。</summary>
    /// <param name="configDirectory">快捷键文件所在目录，不可为空白。</param>
    /// <exception cref="ArgumentException"><paramref name="configDirectory"/> 为空白。</exception>
    public KeybindingsModuleContext(string configDirectory)
        : this(configDirectory, DefaultFileName)
    {
    }

    /// <summary>创建一个使用指定目录与文件名的上下文。</summary>
    /// <param name="configDirectory">快捷键文件所在目录，不可为空白。</param>
    /// <param name="fileName">快捷键文件名，不可为空白。</param>
    /// <exception cref="ArgumentException"><paramref name="configDirectory"/> 或 <paramref name="fileName"/> 为空白。</exception>
    public KeybindingsModuleContext(string configDirectory, string fileName)
        : this(configDirectory, fileName, DefaultStopBudget)
    {
    }

    /// <summary>创建一个使用指定目录、文件名与停止预算的上下文。</summary>
    /// <param name="configDirectory">快捷键文件所在目录，不可为空白。</param>
    /// <param name="fileName">快捷键文件名，不可为空白。</param>
    /// <param name="stopBudget">停止阶段的等待预算，不可为负数。</param>
    /// <exception cref="ArgumentException"><paramref name="configDirectory"/> 或 <paramref name="fileName"/> 为空白。</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="stopBudget"/> 为负数。</exception>
    public KeybindingsModuleContext(string configDirectory, string fileName, TimeSpan stopBudget)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(configDirectory);
        ArgumentException.ThrowIfNullOrWhiteSpace(fileName);
        ArgumentOutOfRangeException.ThrowIfLessThan(stopBudget, TimeSpan.Zero);
        ConfigDirectory = configDirectory;
        FileName = fileName;
        StopBudget = stopBudget;
    }

    /// <summary>快捷键文件所在目录。</summary>
    public string ConfigDirectory { get; }

    /// <summary>快捷键文件名，不含路径。</summary>
    public string FileName { get; }

    /// <summary>快捷键文件的完整路径。</summary>
    public string FilePath => Path.Combine(ConfigDirectory, FileName);

    /// <summary>停止阶段等待在途提交、回调与订阅处理器结束的预算。</summary>
    public TimeSpan StopBudget { get; }

    /// <summary>命令注册表，延迟求值；构造与注入阶段不读取。</summary>
    public Lazy<ICommandRegistry> Commands => Use<ICommandRegistry>();

    /// <summary>已创建的键表服务；尚未取用或创建失败时为 <see langword="null"/>。</summary>
    public DefaultKeybindingService? Service { get; set; }

    /// <summary>测试注入的存储实现；为 <see langword="null"/> 时使用默认文件存储。</summary>
    public IKeybindingStore? Store { get; set; }

    /// <summary>测试注入的预设目录；为 <see langword="null"/> 时使用内建预设目录。</summary>
    public KeybindingPresetCatalog? PresetCatalog { get; set; }

    /// <summary>测试注入的日志记录器；为 <see langword="null"/> 时使用各实现的 <c>LogHub</c> 默认日志。</summary>
    public ILogger? Logger { get; set; }
}
