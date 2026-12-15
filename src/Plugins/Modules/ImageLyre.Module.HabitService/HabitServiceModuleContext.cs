using Cangming.PicoPlugins.Core.Modules;
using ImageLyre.Module.HabitService.Internal;

namespace ImageLyre.Module.HabitService;

/// <summary>用户习惯服务插件自己的上下文：保存路径配置与服务实例。</summary>
/// <remarks>
/// <para>
/// 依赖声明为空，本类只提供状态入口；路径在构造时确定，服务实例由模块属性在首次求值时写入并缓存。
/// 服务构造只根据路径读取文件，不依赖插件清单，因此路径可以在模块构造前完全确定。
/// </para>
/// </remarks>
internal sealed class HabitServiceModuleContext : BaseModuleContext
{
    /// <summary>创建一个使用默认目录与默认文件名的上下文。</summary>
    public HabitServiceModuleContext()
        : this(HabitServiceModule.DefaultConfigDirectory, DefaultHabitService.DefaultFileName)
    {
    }

    /// <summary>创建一个使用指定目录与默认文件名的上下文。</summary>
    /// <param name="configDirectory">习惯文件所在目录，不可为空白。</param>
    /// <exception cref="ArgumentException"><paramref name="configDirectory"/> 为空白。</exception>
    public HabitServiceModuleContext(string configDirectory)
        : this(configDirectory, DefaultHabitService.DefaultFileName)
    {
    }

    /// <summary>创建一个使用指定目录与文件名的上下文。</summary>
    /// <param name="configDirectory">习惯文件所在目录，不可为空白。</param>
    /// <param name="fileName">习惯文件名，不可为空白。</param>
    /// <exception cref="ArgumentException"><paramref name="configDirectory"/> 或 <paramref name="fileName"/> 为空白。</exception>
    public HabitServiceModuleContext(string configDirectory, string fileName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(configDirectory);
        ArgumentException.ThrowIfNullOrWhiteSpace(fileName);
        ConfigDirectory = configDirectory;
        FileName = fileName;
    }

    /// <summary>习惯文件所在目录。</summary>
    public string ConfigDirectory { get; }

    /// <summary>习惯文件名，不含路径。</summary>
    public string FileName { get; }

    /// <summary>已创建的习惯服务；尚未取用或创建失败时为 <see langword="null"/>。</summary>
    public DefaultHabitService? Service { get; set; }
}
