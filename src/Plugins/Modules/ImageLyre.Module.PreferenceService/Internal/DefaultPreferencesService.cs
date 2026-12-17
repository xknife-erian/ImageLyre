using System.Diagnostics.CodeAnalysis;
using Cangming.Logs;
using Cangming.PicoPlugins.Core;
using ImageLyre.Contracts.Preferences;
using ImageLyre.Module.PreferenceService.Errors;
using Microsoft.Extensions.Logging;
using Tomlyn;
using Tomlyn.Model;

namespace ImageLyre.Module.PreferenceService.Internal;

/// <summary>用户首选项服务：把默认记录、TOML 文件与内存映射三者合成一份可读写的首选项集合。</summary>
/// <remarks>
/// <para>
/// 生命周期：实例由首选项服务插件在 <c>Build</c> 里创建，插件释放时调用 <see cref="Dispose"/> 做最后一次落盘；
/// 构造期只做「读文件或建文件」，不注册任何默认记录，注册动作由 <see cref="Initialize"/> 在拿到插件清单后触发。
/// </para>
/// <para>
/// 线程安全：读取路径可被任意线程调用，注册路径用私有锁串行化并带双重检查；写入路径不加锁，
/// 调用方必须自己保证同一时刻只有一个写入方，否则内存映射、文件与事件会各说各话。
/// </para>
/// <para>
/// 异常隔离：缺键与转换失败向调用方抛异常；文件读取、创建与落盘失败只记错误日志并保留内存值，不让首选项问题演变成启动失败。
/// </para>
/// </remarks>
internal sealed partial class DefaultPreferencesService : IPreferencesService
{
    private static readonly ILogger s_logger = LogHub.For(typeof(DefaultPreferencesService));

    private readonly object _preferenceLoadLock = new();

    private readonly PreferenceMap _preferenceMap = new();

    private TomlTable? _globalPreferencesTable;

    private bool _preferenceMapLoaded;

    /// <summary>在指定目录下读写首选项文件。</summary>
    /// <param name="configPath">首选项文件所在目录，不存在时在首次落盘前创建。</param>
    /// <param name="preferencesFileName">首选项文件名，默认 <see cref="DefaultPreferenceInfo.DEFAULT_FILE_NAME"/>。</param>
    /// <exception cref="ArgumentException"><paramref name="configPath"/> 或 <paramref name="preferencesFileName"/> 为空。</exception>
    /// <exception cref="Tomlyn.TomlException">文件存在但内容不是合法 TOML。</exception>
    /// <remarks>
    /// 文件读取或创建因 <see cref="IOException"/>、<see cref="UnauthorizedAccessException"/> 失败时记录错误并使用空的 TOML 表继续，
    /// 内存首选项仍可注册与读写，后续落盘由 <see cref="SavePreferencesFile"/> 按既有失败路径记录并保留内存值。
    /// 文件存在但内容损坏时的 <see cref="Tomlyn.TomlException"/> 行为保持不变。
    /// </remarks>
    public DefaultPreferencesService(string configPath,
                                     string preferencesFileName = DefaultPreferenceInfo.DEFAULT_FILE_NAME)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(configPath);
        ArgumentException.ThrowIfNullOrWhiteSpace(preferencesFileName);

        PreferencesFileName = preferencesFileName;
        FilePath            = Path.Combine(configPath, PreferencesFileName);

        if (File.Exists(FilePath))
        {
            try
            {
                var toml = File.ReadAllText(FilePath);
                _globalPreferencesTable = TomlSerializer.Deserialize<TomlTable>(toml) ?? new TomlTable();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                s_logger.LogError(ex, "读取首选项文件失败，路径 {FilePath}；本次使用空首选项并继续。", FilePath);
                _globalPreferencesTable = new TomlTable();
            }
        }
        else
        {
            CreatePreferencesFile();
        }
    }

    /// <summary>首选项文件名，不含路径；可在构造后替换，但只有下一次落盘才会用到。</summary>
    public string PreferencesFileName { get; set; }

    /// <summary>首选项文件的完整路径。</summary>
    public string FilePath { get; init; }

    /// <summary>是否允许在运行期新增未注册的首选项。</summary>
    /// <remarks>
    /// 生产路径恒为 <see langword="false"/>：新首选项应当由清单声明，允许运行期新增会绕过重复键校验。
    /// 单元测试用它验证「未注册键可被写入」这条分支。
    /// </remarks>
    internal bool CanAddPreferencesAtRuntime { get; set; }

    /// <summary>首选项的值发生更新后触发。</summary>
    public event EventHandler<PreferencesChangedEventArgs>? PreferenceUpdated;

    /// <summary>装载默认首选项。</summary>
    /// <param name="plugins">当前插件清单；为空时退化为「把文件里已有的键读进内存」。</param>
    /// <remarks>
    /// 只生效一次：首次调用完成注册后再次调用直接返回，避免重复注册把已有值覆盖回默认值。
    /// 传入清单时不会把文件里未声明的键读进内存，它们在随后的重建里被丢弃。
    /// </remarks>
    /// <exception cref="InvalidOperationException">清单之间有重复键，或清单声明的记录不合法。</exception>
    public void Initialize(IEnumerable<IPicoPlugin>? plugins = null)
    {
        if (_preferenceMapLoaded)
            return;

        lock (_preferenceLoadLock)
        {
            if (_preferenceMapLoaded)
                return;

            if (plugins is not null)
            {
                DefaultPreferenceRecordLoader.Load(this, plugins);
            }
            else if (_globalPreferencesTable != null && _preferenceMap.PreferenceDict.Count == 0)
            {
                foreach (var (key, value) in Helper.FlattenTomlTable(_globalPreferencesTable))
                {
                    var preferenceKey = Helper.ParsePreferenceKey(key);
                    var preference = new Preference(preferenceKey,
                                                   value,
                                                   new PreferenceSourceParams(),
                                                   new DefaultPreferencePaletteParams(preferenceKey))
                    {
                        CurrentValue = value,
                    };

                    _preferenceMap.SetPreference(preference);
                }
            }

            _preferenceMapLoaded = true;
        }
    }

    /// <inheritdoc />
    public object GetPreferenceValue(PreferenceKey preferenceKey)
    {
        var preference = _preferenceMap.GetPreference(preferenceKey)
                         ?? throw new InvalidOperationException($"首选项 '{preferenceKey}' 不存在");

        return preference.CurrentValue ?? preference.DefaultValue;
    }

    /// <inheritdoc />
    public T GetPreferenceValue<T>(PreferenceKey preferenceKey)
    {
        var preference = _preferenceMap.GetPreference(preferenceKey)
                         ?? throw new InvalidOperationException($"首选项 '{preferenceKey}' 不存在");

        var value = preference.CurrentValue ?? preference.DefaultValue;

        return Helper.ConvertPreferenceValue<T>(value, preferenceKey);
    }

    /// <inheritdoc />
    public IEnumerable<PreferenceKey> GetAllPaletteOrientedPreferenceKeys() =>
        GetAllPaletteOrientedPreferences().Select(preference => preference.PreferenceKey);

    /// <inheritdoc />
    public IEnumerable<Preference> GetAllPaletteOrientedPreferences() =>
        _preferenceMap.GetAllPaletteOrientedPreferences();

    /// <inheritdoc />
    public IEnumerable<PreferenceKey> GetPreferenceKeys() =>
        _preferenceMap.PreferenceDict.Values.Select(preference => preference.PreferenceKey);

    /// <inheritdoc />
    public IEnumerable<Preference> GetPreferences() => _preferenceMap.PreferenceDict.Values;

    /// <inheritdoc />
    public bool TryGetPreference(PreferenceKey preferenceKey, out Preference? preference)
    {
        preference = _preferenceMap.GetPreference(preferenceKey);

        return preference is not null;
    }

    /// <inheritdoc />
    public void ModifyPreferenceValue(PreferenceKey key, [NotNull] object value) => UpdatePreferenceToTomlTable(key, value);

    /// <inheritdoc />
    /// <remarks>逐项调用单值写入，因此每一项都会落盘并各自触发一次 <see cref="PreferenceUpdated"/>。</remarks>
    public bool MultiModifyPreference(IEnumerable<Preference> preferences)
    {
        foreach (var preference in preferences)
            ModifyPreferenceValue(preference.PreferenceKey, preference.CurrentValue);

        return true;
    }

    /// <summary>做最后一次落盘；重复释放不会改变文件内容。</summary>
    public void Dispose() => SavePreferencesFile();

    /// <summary>把文件内容全部清空并立即落盘，随后以空键触发一次更新通知。</summary>
    public void ClearAllPreferences()
    {
        _globalPreferencesTable?.Clear();
        SavePreferencesFile();
        PreferenceUpdated?.Invoke(this, new PreferencesChangedEventArgs(null, null, null));
    }

    /// <summary>删除并重建首选项文件。</summary>
    /// <returns>文件被删除重建或原本不存在而直接创建返回 <see langword="true"/>；删除或重建失败返回 <see langword="false"/>。</returns>
    public bool ResetPreferencesFile()
    {
        try
        {
            if (File.Exists(FilePath))
            {
                File.Delete(FilePath);
                _globalPreferencesTable?.Clear();
                PreferenceUpdated?.Invoke(this, new PreferencesChangedEventArgs(null, null, null));

                return CreatePreferencesFile();
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            s_logger.LogError(ex, "删除首选项文件失败。");

            return false;
        }

        return CreatePreferencesFile();
    }

    /// <summary>尝试创建首选项文件与所在目录；失败时记录错误并把内存表置为空表。</summary>
    /// <returns>成功创建文件并进入初始落盘时为 <see langword="true"/>；文件或目录创建失败时为 <see langword="false"/>。</returns>
    private bool CreatePreferencesFile()
    {
        var directory = Path.GetDirectoryName(FilePath);

        try
        {
            if (!string.IsNullOrEmpty(directory))
                Directory.CreateDirectory(directory);

            using (var stream = File.Create(FilePath))
                stream.Flush();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            s_logger.LogError(ex, "创建首选项文件失败，路径 {FilePath}；本次使用内存首选项并继续。", FilePath);
            _globalPreferencesTable = new TomlTable();

            return false;
        }

        _globalPreferencesTable = new TomlTable();
        SavePreferencesFile();

        return true;
    }

    private void UpdatePreferenceToTomlTable(PreferenceKey key, object newValue)
    {
        var table = _globalPreferencesTable.GetTableForKey(key, out var finalKey, createIfNotExists: true);

        if (table == null)
            return;

        object? oldValue = null;

        if (table.TryGetValue(finalKey, out var storedValue))
            oldValue = storedValue;

        if (oldValue is not null && oldValue.Equals(newValue))
            return;

        var existsInMap = _preferenceMap.GetPreference(key) is not null;

        if (!existsInMap && !CanAddPreferencesAtRuntime)
            throw new InvalidOperationException($"首选项 '{key}' 在内存映射中不存在");

        var tomlValue = ObjectTomlConverter.ConvertToTomlValue(newValue);

        if (tomlValue == null)
            return;

        table[finalKey] = tomlValue;

        if (existsInMap)
        {
            var preference = _preferenceMap.GetPreference(key)!;
            preference.CurrentValue = newValue;
            _preferenceMap.SetPreference(preference);
        }
        else
        {
            // CanAddPreferencesAtRuntime 为真的分支：注册一条以当前值为默认值的临时首选项。
            var added = new Preference(key,
                                       newValue,
                                       new PreferenceSourceParams(),
                                       new DefaultPreferencePaletteParams(key))
            {
                CurrentValue = newValue,
            };

            _preferenceMap.SetPreference(added);
        }

        SavePreferencesFile();
        PreferenceUpdated?.Invoke(this, new PreferencesChangedEventArgs(key, oldValue, newValue));
    }

    private void SavePreferencesFile()
    {
        if (_globalPreferencesTable == null)
            return;

        // 只序列化一次；写入同目录临时文件后原子替换，避免半截文件覆盖原文件。
        var toml = TomlSerializer.Serialize(_globalPreferencesTable);
        var tempFilePath = FilePath + ".tmp-" + Guid.NewGuid().ToString("N");
        var directory = Path.GetDirectoryName(FilePath);

        try
        {
            // 只对瞬时占用重试；三次仍失败就只记日志，让启动流程继续。
            for (var attempt = 1; attempt <= 3; attempt++)
            {
                try
                {
                    if (!string.IsNullOrEmpty(directory))
                        Directory.CreateDirectory(directory);

                    File.WriteAllText(tempFilePath, toml);
                    File.Move(tempFilePath, FilePath, overwrite: true);

                    return;
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    if (attempt == 3)
                    {
                        s_logger.LogError(ex, "保存首选项文件失败，路径 {FilePath}；本次修改仅保留在内存中。", FilePath);

                        return;
                    }

                    Thread.Sleep(attempt * 100);
                }
            }
        }
        finally
        {
            try
            {
                if (File.Exists(tempFilePath))
                    File.Delete(tempFilePath);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // 清理失败不影响启动，下一次保存会使用新的临时文件名。
            }
        }
    }
}
