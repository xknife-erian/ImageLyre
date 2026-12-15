using Cangming.Logs;
using Cangming.PicoPlugins;
using Cangming.PicoPlugins.Core.Modules;
using ImageLyre.Contracts.Habits;
using ImageLyre.Module.HabitService.Internal;
using Microsoft.Extensions.Logging;

namespace ImageLyre.Module.HabitService;

/// <summary>用户习惯服务插件：向宿主提供 <see cref="IHabitService"/>，并负责在释放时刷盘。</summary>
/// <remarks>
/// <para>
/// 模块只对外提供 <see cref="IHabitService"/>，不消费任何模块契约，因此依赖声明保持为空；
/// 服务实例的创建推迟到第一次取用，因为构造时会读取习惯文件，那时才需要把目录与文件名定下来。
/// </para>
/// <para>
/// 生命周期：<c>Build</c> 首次求值时创建服务，之后重复调用返回同一个实例；<c>OnDispose</c> 让服务做最后一次刷盘，
/// 没有创建过服务时不做任何事，也不创建空文件。默认路径是 <c>%LOCALAPPDATA%/ImageLyre/habits.toml</c>，
/// <c>Build</c> 的实参可以覆盖目录与文件名，测试用它把文件导向临时目录。
/// </para>
/// </remarks>
[Plugin(id: "lyre.module.habits", name: "用户习惯服务")]
public sealed class HabitServiceModule : BasePicoModule<IHabitService>
{
    private static readonly ILogger s_logger = LogHub.For(typeof(HabitServiceModule));

    private DefaultHabitService? _service;
    private Lazy<IHabitService>? _serviceLazy;

    /// <summary>习惯文件的默认目录：<c>%LOCALAPPDATA%/ImageLyre</c>。</summary>
    /// <remarks>用 <see cref="Environment.SpecialFolder.LocalApplicationData"/> 取本机应用数据目录，不读环境变量。</remarks>
    internal static string DefaultConfigDirectory =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ImageLyre");

    /// <summary>产出习惯服务；<c>args[0]</c> 为目录、<c>args[1]</c> 为文件名。</summary>
    /// <param name="args">可选的路径覆盖实参，非字符串实参被忽略。</param>
    /// <returns>习惯服务的延迟实例；同一模块多次调用返回同一个对象。</returns>
    public override Lazy<IHabitService> Build(params object[] args)
    {
        return _serviceLazy ??= new Lazy<IHabitService>(() =>
        {
            (string directory, string fileName) = ResolvePath(args);

            _service ??= new DefaultHabitService(directory, fileName);

            return _service;
        });
    }

    /// <summary>启动时记录习惯服务插件已就绪。</summary>
    /// <returns>恒为 <see langword="true"/>。</returns>
    protected override Task<bool> OnStartAsync()
    {
        s_logger.LogInformation("用户习惯服务插件已启动。");

        return Task.FromResult(true);
    }

    /// <summary>释放习惯服务，由它做最后一次刷盘。</summary>
    protected override void OnDispose() => _service?.Flush();

    /// <summary>解析习惯文件的目录与文件名，缺省回到本机应用数据目录与默认文件名。</summary>
    private static (string Directory, string FileName) ResolvePath(object[] args)
    {
        string directory = DefaultConfigDirectory;
        string fileName = DefaultHabitService.DefaultFileName;

        if (args.Length > 0 && args[0] is string directoryArgument)
            directory = directoryArgument;

        if (args.Length > 1 && args[1] is string fileNameArgument)
            fileName = fileNameArgument;

        return (directory, fileName);
    }
}
