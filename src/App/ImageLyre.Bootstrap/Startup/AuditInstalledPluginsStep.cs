using ImageLyre.Bootstrap.Installing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ImageLyre.Bootstrap.Startup;

/// <summary>只读安装审计步骤：读取实际安装根投影并写日志，不执行任何安装事务。</summary>
/// <remarks>
/// <para>
/// 本步骤在 <c>plugins</c> 组之后执行，服务由 <see cref="BootstrapHostBuilder.Build"/> 注册为单例；
/// 只调用 <see cref="IPluginInstallService.InspectInstalled"/>，不读 <c>.records</c>/<c>.staging</c> 私有格式。
/// 空根或安装根损坏只记一条诊断，步骤始终完成，不阻断启动。
/// </para>
/// </remarks>
public sealed class AuditInstalledPluginsStep : IBootstrapStep<HostBootstrapContext>
{
    /// <summary>稳定步骤标识；发布后不复用。</summary>
    public string Id => "host.install.audit";

    /// <summary>宿主服务组。</summary>
    public string Group => "host-services";

    /// <summary>宿主阶段，不构造 UI。</summary>
    public StepPhase Phase => StepPhase.Host;

    /// <summary>只读审计不持有资源，不参与回滚。</summary>
    public bool CanRollback => false;

    /// <summary>读取安装投影并记录包名、版本、previous 与 staged 标记。</summary>
    /// <param name="context">Host 启动上下文，提供容器与日志。</param>
    /// <param name="cancellationToken">取消令牌；本步骤只在读取前检查。</param>
    /// <returns>始终为 <see cref="StepOutcome.Completed"/>；读取失败只记诊断。</returns>
    /// <exception cref="ArgumentNullException"><paramref name="context"/> 为 <see langword="null"/>。</exception>
    public ValueTask<StepResult> ExecuteAsync(
        HostBootstrapContext context,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);

        // ponytail: 审计是单次同步读取；安装根规模很小，等安装 UI 出现后再考虑异步/缓存。
        try
        {
            IPluginInstallService? service = context.Services.GetService<IPluginInstallService>();
            if (service is null)
            {
                context.Logger.LogWarning("安装审计跳过：容器未注册 IPluginInstallService。");
                return new ValueTask<StepResult>(new StepResult(StepOutcome.Completed));
            }

            IReadOnlyList<InstalledPluginProjection> installed = service.InspectInstalled();
            context.Logger.LogInformation("安装审计：count={Count}", installed.Count);
            foreach (InstalledPluginProjection item in installed)
            {
                context.Logger.LogInformation(
                    "安装审计：package={PackageId} version={Version} previous={HasPreviousVersion} staged={HasStagedTransaction}",
                    item.PackageId,
                    item.Version,
                    item.HasPreviousVersion,
                    item.HasStagedTransaction);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            context.Logger.LogWarning(ex, "安装审计失败，已跳过，不阻断启动。");
        }

        return new ValueTask<StepResult>(new StepResult(StepOutcome.Completed));
    }

    /// <summary>只读步骤不需要回滚。</summary>
    public ValueTask RollbackAsync(HostBootstrapContext context, CancellationToken cancellationToken) =>
        ValueTask.CompletedTask;
}
