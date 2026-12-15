using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using Cangming.PicoPlugins;
using Cangming.PicoPlugins.Core;
using Cangming.PicoPlugins.Core.Modules;
using ImageLyre.Contracts;
using ImageLyre.Contracts.Preferences;
using ImageLyre.Shell.Contracts.Menus;
using PreferenceEntry = ImageLyre.Contracts.Preferences.Preference;

// 契约类型 Preference 与工程命名空间末段同名，C# 名称查找会把裸 Preference 解析成命名空间，
// 因此本工程与测试统一用 PreferenceEntry 别名指代契约里的 Preference。
namespace UnitTest.ImageLyre.Feature.Preference;

/// <summary>构造测试用偏好的工厂，统一默认来源与默认选项板，避免用例里重复字面量。</summary>
internal static class TestPreferences
{
    /// <summary>创建一条带默认值的偏好。</summary>
    /// <param name="key">键名。</param>
    /// <param name="groups">分组路径。</param>
    /// <param name="palette">选项板参数；省略时为不进入选项板的默认项。</param>
    /// <returns>当前值等于默认值的偏好。</returns>
    public static PreferenceEntry Create(string key, string[] groups, PreferencePaletteParams? palette = null)
    {
        var preferenceKey = new PreferenceKey(key, groups);

        return new PreferenceEntry(preferenceKey,
                                   0,
                                   new PreferenceSourceParams(),
                                   palette ?? new DefaultPreferencePaletteParams(preferenceKey))
        {
            CurrentValue = 0,
        };
    }
}

/// <summary>首选项服务桩：只记录保存调用，其余成员按「测试用不到」抛异常。</summary>
internal sealed class FakePreferencesService : IPreferencesService
{
    private readonly List<IReadOnlyList<PreferenceEntry>> _saveCalls = [];
    private readonly List<PreferenceEntry> _palettePreferences = [];

    /// <summary>每次 <see cref="MultiModifyPreference"/> 收到的偏好集合，按调用顺序。</summary>
    public IReadOnlyList<IReadOnlyList<PreferenceEntry>> SaveCalls => _saveCalls;

    /// <summary><see cref="MultiModifyPreference"/> 的返回值。</summary>
    public bool SaveResult { get; set; } = true;

    /// <summary>非空时 <see cref="MultiModifyPreference"/> 抛出该异常。</summary>
    public Exception? SaveException { get; set; }

    /// <summary>进入选项板的首选项；默认空，供窗口构造测试预置。</summary>
    public IReadOnlyList<PreferenceEntry> PalettePreferences => _palettePreferences;

    /// <summary>添加一条进入选项板的首选项。</summary>
    public void AddPalette(PreferenceEntry preference) => _palettePreferences.Add(preference);

    /// <summary>本桩从不触发更新事件。</summary>
    public event EventHandler<PreferencesChangedEventArgs>? PreferenceUpdated
    {
        add { }
        remove { }
    }

    /// <inheritdoc />
    public bool MultiModifyPreference(IEnumerable<PreferenceEntry> preferences)
    {
        var page = preferences.ToList();
        _saveCalls.Add(page);

        if (SaveException is not null)
            throw SaveException;

        return SaveResult;
    }

    /// <inheritdoc />
    public void ModifyPreferenceValue(PreferenceKey key, [NotNull] object value) => throw new NotSupportedException();

    /// <inheritdoc />
    public object GetPreferenceValue(PreferenceKey preferenceKey) => throw new NotSupportedException();

    /// <inheritdoc />
    public T GetPreferenceValue<T>(PreferenceKey preferenceKey) => throw new NotSupportedException();

    /// <inheritdoc />
    public IEnumerable<PreferenceKey> GetPreferenceKeys() => throw new NotSupportedException();

    /// <inheritdoc />
    public IEnumerable<PreferenceEntry> GetPreferences() => throw new NotSupportedException();

    /// <inheritdoc />
    public bool TryGetPreference(PreferenceKey preferenceKey, out PreferenceEntry? preference)
        => throw new NotSupportedException();

    /// <inheritdoc />
    public IEnumerable<PreferenceKey> GetAllPaletteOrientedPreferenceKeys() =>
        _palettePreferences.Select(preference => preference.PreferenceKey);

    /// <inheritdoc />
    public IEnumerable<PreferenceEntry> GetAllPaletteOrientedPreferences() => _palettePreferences;
}

/// <summary>只解析本地化与菜单两项的容器桩。</summary>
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

/// <summary>只提供首选项服务模块的模块管理器桩，其余契约一律视为缺席。</summary>
internal sealed class FakeModulesManager(IPreferencesService preferencesService) : IModulesManager
{
    /// <inheritdoc />
    public IImmutableList<(PluginInfo Info, IPicoPlugin Plugin)> Modules { get; } =
        ImmutableList<(PluginInfo Info, IPicoPlugin Plugin)>.Empty;

    /// <inheritdoc />
    public bool IsAllModulesStarted => true;

    /// <inheritdoc />
    public IModuleBuilder<T>? FindModuleBuilder<T>() where T : class =>
        typeof(T) == typeof(IPreferencesService)
            ? (IModuleBuilder<T>)(object)new PreferenceServiceModuleBuilder(preferencesService)
            : null;
}

/// <summary>首选项服务模块构建器桩。</summary>
internal sealed class PreferenceServiceModuleBuilder(IPreferencesService service) : IModuleBuilder<IPreferencesService>
{
    /// <inheritdoc />
    public Lazy<IPreferencesService> Build(params object[] args) => new(() => service);
}
