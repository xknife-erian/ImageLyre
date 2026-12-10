using Cangming.PicoPlugins;
using Cangming.PicoPlugins.Core.Modules;

namespace ImageLyre.Module.TestInstall;

/// <summary>G4 安装生命周期的测试夹具插件：正常启动成功，包根出现 <c>fail.marker</c> 时启动返回失败。</summary>
/// <remarks>
/// <para>
/// 清单 <c>plugin.json</c> 与本类型的 <see cref="PluginAttribute"/> 都声明 <c>lyre.test.install</c>；
/// 安装测试断言两者一致，避免清单身份覆盖后出现非预期 Id。
/// </para>
/// <para>
/// 失败路径刻意返回 <see langword="false"/> 而不是抛异常：cangming 会把该插件置为 <c>Failed</c>，
/// 两次启动都没有成功证据时由 <c>DefaultPluginManager.StartAsync</c> 自动结算回滚，不需要测试调用
/// <c>Rollback</c>/<c>Commit</c>。
/// </para>
/// </remarks>
[Plugin(id: "lyre.test.install", name: "安装夹具")]
public sealed class TestInstallModule : BasePicoModule
{
    /// <summary>按程序集同目录的 <c>fail.marker</c> 决定启动结果。</summary>
    /// <returns>没有 marker 时为 <see langword="true"/>；存在 marker 时为 <see langword="false"/>。</returns>
    public override Task<bool> StartServiceAsync()
    {
        string directory = Path.GetDirectoryName(typeof(TestInstallModule).Assembly.Location) ?? string.Empty;
        bool shouldFail = File.Exists(Path.Combine(directory, "fail.marker"));
        return Task.FromResult(!shouldFail);
    }
}
