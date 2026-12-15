using ImageLyre.Contracts.Preferences;
using PreferenceEntry = ImageLyre.Contracts.Preferences.Preference;

namespace ImageLyre.Feature.Preference.Internal;

/// <summary>一次保存的结果。</summary>
internal enum PreferenceSaveOutcome
{
    /// <summary>服务接受了本次保存。</summary>
    Saved,

    /// <summary>服务抛异常或返回失败；编辑值保留在内存里。</summary>
    Failed,
}

/// <summary>把当前页的一批偏好交给首选项服务保存。</summary>
/// <remarks>
/// <para>
/// 会话不复制偏好，<see cref="Page"/> 就是节点里的同一批实例；编辑器改它们的 <c>CurrentValue</c>，
/// 保存时原样交给服务。失败只把异常记进 <see cref="LastError"/> 并返回
/// <see cref="PreferenceSaveOutcome.Failed"/>，不动页面上的值，因此用户的编辑不会因一次保存失败而丢失。
/// </para>
/// <para>
/// 重复保存每次都调用服务：同值短路由服务侧负责（写出与 TOML 表里相同的值时服务直接返回），
/// 会话不缓存「已保存」标记，避免别的插件改过值后界面还以为是自己的旧值。
/// </para>
/// </remarks>
internal sealed class PreferenceEditSession
{
    private readonly Lazy<IPreferencesService> _service;

    private IReadOnlyList<PreferenceEntry> _page = [];

    /// <summary>创建保存会话。</summary>
    /// <param name="service">首选项服务的延迟访问器，不可为 <see langword="null"/>；构造与换页不立即求值。</param>
    public PreferenceEditSession(Lazy<IPreferencesService> service)
    {
        ArgumentNullException.ThrowIfNull(service);
        _service = service;
    }

    /// <summary>当前页的偏好；元素就是服务里的同一批实例，编辑器改它们的 <c>CurrentValue</c>。</summary>
    public IReadOnlyList<PreferenceEntry> Page => _page;

    /// <summary>最近一次保存抛出的异常；没有异常时为 <see langword="null"/>。</summary>
    public Exception? LastError { get; private set; }

    /// <summary>切换当前页为某个树节点下的偏好。</summary>
    /// <param name="node">被选中的树节点，不可为 <see langword="null"/>。</param>
    public void SelectNode(PreferenceTreeNode node)
    {
        ArgumentNullException.ThrowIfNull(node);
        _page = node.Preferences;
    }

    /// <summary>把当前页交给服务的 <c>MultiModifyPreference</c>，并返回结果。</summary>
    /// <returns>保存成功返回 <see cref="PreferenceSaveOutcome.Saved"/>，否则返回 <see cref="PreferenceSaveOutcome.Failed"/>。</returns>
    /// <remarks>
    /// 未选节点或选中空分组时也调用服务一次（传空集合），使调用方的保存路径不因页面为空而分叉。
    /// 服务实现抛出的任何异常都在这里收容，不向窗口事件链传播。
    /// </remarks>
    public PreferenceSaveOutcome Save()
    {
        LastError = null;

        try
        {
            return _service.Value.MultiModifyPreference(_page)
                       ? PreferenceSaveOutcome.Saved
                       : PreferenceSaveOutcome.Failed;
        }
        catch (Exception ex)
        {
            LastError = ex;

            return PreferenceSaveOutcome.Failed;
        }
    }
}
