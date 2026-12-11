using System.Collections.Immutable;
using Cangming.PicoPlugins;
using Cangming.PicoPlugins.Core;
using Cangming.PicoPlugins.Core.Modules;
using ImageLyre.Contracts.Preferences;

namespace ImageLyre.Module.PreferenceService.Tests;

/// <summary>测试用的首选项键，键名与分组与 <see cref="ServiceTestManifest"/> 的声明一一对应。</summary>
internal static class TestPreferences
{
    /// <summary>测试清单共用的分组名。</summary>
    public static string[] GroupNames { get; } = ["Test"];

    /// <summary>整型项，默认 7。</summary>
    public static PreferenceKey Count => new("count", GroupNames);

    /// <summary>布尔项，默认 false。</summary>
    public static PreferenceKey Flag => new("flag", GroupNames);

    /// <summary>字符串项，默认「默认标题」。</summary>
    public static PreferenceKey Title => new("title", GroupNames);

    /// <summary>枚举项，默认 <see cref="AlignmentOrientation.Horizontal"/>。</summary>
    public static PreferenceKey Orientation => new("orientation", GroupNames);

    /// <summary>复杂对象项。</summary>
    public static PreferenceKey Options => new("options", GroupNames);

    /// <summary>进入选项板的布尔项。</summary>
    public static PreferenceKey BoolValue => new("boolValue", GroupNames);

    /// <summary>显式声明为不进入选项板的项。</summary>
    public static PreferenceKey PlainValue => new("plainValue", GroupNames);

    /// <summary>没有选项板参数的项，服务会补一个不进入选项板的默认值。</summary>
    public static PreferenceKey NoPalette => new("noPalette", GroupNames);
}

/// <summary>首选项往返测试用的复杂对象。</summary>
public sealed class PreferenceSampleOptions
{
    /// <summary>整数属性。</summary>
    public int Width { get; set; }

    /// <summary>字符串属性。</summary>
    public string Title { get; set; } = string.Empty;

    /// <summary>浮点属性。</summary>
    public double Ratio { get; set; }
}

/// <summary>覆盖基础类型、枚举、复杂对象与三种选项板形态的默认清单。</summary>
internal sealed class ServiceTestManifest : BaseModulePreference
{
    /// <inheritdoc />
    public override string[] GroupNames => TestPreferences.GroupNames;

    /// <summary>整型项。</summary>
    public DefaultPreferenceRecord Count => CreateRecord("count", 7);

    /// <summary>布尔项。</summary>
    public DefaultPreferenceRecord Flag => CreateRecord("flag", false);

    /// <summary>字符串项。</summary>
    public DefaultPreferenceRecord Title => CreateRecord("title", "默认标题");

    /// <summary>枚举项。</summary>
    public DefaultPreferenceRecord Orientation => CreateRecord("orientation", AlignmentOrientation.Horizontal);

    /// <summary>复杂对象项。</summary>
    public DefaultPreferenceRecord Options =>
        CreateRecord("options", new PreferenceSampleOptions { Width = 10, Title = "默认", Ratio = 1.5 });

    /// <summary>带布尔选项板参数的项，应出现在选项板筛选结果里。</summary>
    public DefaultPreferenceRecord BoolValue =>
        CreateRecord("boolValue", true, new BoolPreferencePaletteParams(TestPreferences.BoolValue, "布尔开关"));

    /// <summary>显式声明为不进入选项板的项。</summary>
    public DefaultPreferenceRecord PlainValue =>
        CreateRecord("plainValue", 5, new DefaultPreferencePaletteParams(TestPreferences.PlainValue, false, "内部项"));

    /// <summary>没有选项板参数的项。</summary>
    public DefaultPreferenceRecord NoPalette => CreateRecord("noPalette", "x");

    /// <summary>把本清单的全部记录取成数组，供 <see cref="FakeManifestPlugin"/> 使用。</summary>
    public DefaultPreferenceRecord[] ToRecordArray() => [.. GetDefaultPreferenceRecords().Values];
}

/// <summary>两个属性声明同一个键的清单，用于锁定重复键的处理方式。</summary>
internal sealed class DuplicateKeyManifest : BaseModulePreference
{
    /// <inheritdoc />
    public override string[] GroupNames => TestPreferences.GroupNames;

    /// <summary>第一条重复键记录。</summary>
    public DefaultPreferenceRecord First => CreateRecord("count", 1);

    /// <summary>第二条重复键记录。</summary>
    public DefaultPreferenceRecord Second => CreateRecord("count", 2);
}

/// <summary>请求强制重置的清单，用于锁定「重置标记不生效」这条已知问题。</summary>
internal sealed class ForceResetManifest : BaseModulePreference
{
    /// <inheritdoc />
    public override string[] GroupNames => TestPreferences.GroupNames;

    /// <summary>构造时请求强制重置为默认值的记录。</summary>
    public DefaultPreferenceRecord Forced =>
        CreateRecord("forced", 3, forceResetToDefaultValue: true);
}

/// <summary>只提供清单能力的插件桩，继承 <see cref="BasePicoPlugin"/> 以复用状态与生命周期。</summary>
internal sealed class FakeManifestPlugin(params DefaultPreferenceRecord[] records) : BasePicoPlugin, IPreferenceManifest
{
    /// <inheritdoc />
    public IImmutableDictionary<string, DefaultPreferenceRecord> GetDefaultPreferenceRecords() =>
        records.ToImmutableDictionary(record => record.PreferenceKey.ToString(), record => record);
}

/// <summary>插件管理器桩：只实现清单读取，其余成员按「测试用不到」抛异常。</summary>
/// <remarks>
/// 服务插件在 <c>Build</c> 里只访问 <see cref="Plugins"/>，因此其余成员抛
/// <see cref="NotSupportedException"/> 比返回假数据更能暴露「实现意外用到别的成员」。
/// </remarks>
internal sealed class FakePluginManager(params IPicoPlugin[] plugins) : IPluginManager
{
    /// <inheritdoc />
    public IImmutableList<IPicoPlugin> Plugins { get; } = ImmutableList.Create(plugins);

    /// <inheritdoc />
    public IImmutableList<(PluginInfo Info, IPicoPlugin Plugin)> Modules =>
        ImmutableList<(PluginInfo Info, IPicoPlugin Plugin)>.Empty;

    /// <inheritdoc />
    public bool IsAllModulesStarted => true;

    /// <summary>插件实例集合被替换时触发；测试桩不发生变化。</summary>
    public event EventHandler? PluginsChanged
    {
        add { }
        remove { }
    }

    /// <inheritdoc />
    public IModuleBuilder<T>? FindModuleBuilder<T>() where T : class => null;

    /// <inheritdoc />
    public ModuleLoadStatus GetModuleStatus<TContract>() where TContract : class =>
        throw new NotSupportedException();

    /// <inheritdoc />
    public IObservable<ModuleLoadStatus> ObserveModule<TContract>() where TContract : class =>
        throw new NotSupportedException();

    /// <inheritdoc />
    public TPlugin? GetPlugin<TPlugin>() where TPlugin : class, IPicoPlugin => null;

    /// <inheritdoc />
    public Task StartAsync() => Task.CompletedTask;

    /// <inheritdoc />
    public Task StopAsync() => Task.CompletedTask;

    /// <inheritdoc />
    public Task<bool> StartPluginAsync(string pluginId) => Task.FromResult(false);

    /// <inheritdoc />
    public Task<bool> StopPluginAsync(string pluginId) => Task.FromResult(false);

    /// <inheritdoc />
    public Task<bool> EnablePluginAsync(string pluginId) => Task.FromResult(false);

    /// <inheritdoc />
    public Task<bool> DisablePluginAsync(string pluginId) => Task.FromResult(false);

    /// <inheritdoc />
    public PluginInfo GetPluginInfo(Type pluginType) => throw new NotSupportedException();

    /// <inheritdoc />
    public IPicoPlugin? GetPluginById(string id) => null;

    /// <inheritdoc />
    public IPicoPlugin? GetPluginByName(string name) => null;
}
