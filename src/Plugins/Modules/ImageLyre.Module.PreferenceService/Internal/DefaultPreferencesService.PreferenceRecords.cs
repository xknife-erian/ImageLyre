using Cangming.Logs;
using ImageLyre.Contracts.Preferences;
using Microsoft.Extensions.Logging;
using Tomlyn.Model;

namespace ImageLyre.Module.PreferenceService.Internal;

/// <summary>默认首选项记录的校验、注册与 TOML 表重建。</summary>
/// <remarks>
/// 一条记录的生命周期是三步：先校验整批记录没有重复键，再逐条把「默认值 + 文件里已保存的值」合成为
/// <see cref="Preference"/> 登记进内存映射，最后按内存映射重建整张 TOML 表并落盘。
/// </remarks>
internal sealed partial class DefaultPreferencesService
{
    /// <summary>注册一批默认首选项，并按注册结果重建 TOML 表。</summary>
    /// <param name="defaultPreferenceRecords">待注册的默认记录。</param>
    /// <exception cref="InvalidOperationException">批次内有重复键，或与已注册的键冲突。</exception>
    /// <remarks>
    /// 重建会清空整张表：文件里没有被任何清单声明的键在这里消失。这是上游语义，属已知问题，
    /// 修法应当是「保留未知键、只覆盖已声明键」，见 <c>README</c> 的已知问题第 1 条。
    /// </remarks>
    public void HandleDefaultPreferenceRecords(params DefaultPreferenceRecord[] defaultPreferenceRecords)
    {
        var records = defaultPreferenceRecords.ToList();

        ValidatePreferences(records);

        foreach (var record in records)
        {
            if (_globalPreferencesTable == null)
                continue;

            var preference = CreatePreferenceFromRecord(record, _globalPreferencesTable);
            _preferenceMap.SetPreference(preference);
        }

        RebuildTomlTable();
    }

    /// <summary>校验一批记录：批次内不得重复，且不得与已注册的键重复。</summary>
    private void ValidatePreferences(IEnumerable<DefaultPreferenceRecord> records)
    {
        var addingKeySet = new HashSet<string>();
        var duplicateKeys = new List<string>();

        foreach (var key in records.Select(record => record.PreferenceKey.ToString()))
        {
            if (!addingKeySet.Add(key))
                duplicateKeys.Add(key);
        }

        if (duplicateKeys.Count > 0)
            throw new InvalidOperationException(
                $"待添加的首选项中存在重复键名：{string.Join(", ", duplicateKeys)}");

        var intersectKeys = _preferenceMap.PreferenceDict.Keys.Intersect(addingKeySet).ToList();

        if (intersectKeys.Count > 0)
            throw new InvalidOperationException(
                $"已存在相同键名的首选项：{string.Join(", ", intersectKeys)}");
    }

    /// <summary>从默认记录合成一条首选项：默认值加文件里已保存的值。</summary>
    private static Preference CreatePreferenceFromRecord(DefaultPreferenceRecord record, TomlTable tomlTable)
    {
        var preference = new Preference(record.PreferenceKey,
                                        record.DefaultValue,
                                        record.PreferenceSource ?? new PreferenceSourceParams(),
                                        record.PreferencePalette ?? new DefaultPreferencePaletteParams(record.PreferenceKey));

        if (record.ForceResetToDefaultValue)
        {
            preference.CurrentValue = record.DefaultValue;

            return preference;
        }

        var targetTable = tomlTable.GetTableForKey(record.PreferenceKey, out var finalKey);

        if (targetTable != null && targetTable.TryGetValue(finalKey, out var savedValue))
        {
            try
            {
                // 按默认值的运行时类型反解，因此复杂对象与枚举都能还原成声明时的类型。
                var convertedValue = ObjectTomlConverter.ConvertFromTomlValue(savedValue,
                                                                             record.DefaultValue.GetType());

                preference.CurrentValue = convertedValue ?? record.DefaultValue;
            }
            catch (Exception ex)
            {
                s_logger.LogWarning(ex, "加载首选项 '{PreferenceKey}' 的已保存值失败，将使用默认值", record.PreferenceKey);
                preference.CurrentValue = record.DefaultValue;
            }
        }
        else
        {
            preference.CurrentValue = record.DefaultValue;
        }

        return preference;
    }

    /// <summary>清空 TOML 表后用当前全部首选项重新填充并落盘。</summary>
    private void RebuildTomlTable()
    {
        if (_globalPreferencesTable == null)
            return;

        _globalPreferencesTable.Clear();

        foreach (var preference in _preferenceMap.GetAllPreferences())
        {
            var table = _globalPreferencesTable.GetTableForKey(preference.PreferenceKey,
                                                               out var finalKey,
                                                               createIfNotExists: true);

            if (table == null)
                continue;

            var tomlValue = ObjectTomlConverter.ConvertToTomlValue(preference.CurrentValue);

            if (tomlValue != null)
                table[finalKey] = tomlValue;
        }

        SavePreferencesFile();
    }
}
