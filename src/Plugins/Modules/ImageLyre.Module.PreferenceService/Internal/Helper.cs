using ImageLyre.Contracts.Preferences;
using ImageLyre.Module.PreferenceService.Errors;
using Tomlyn.Model;

namespace ImageLyre.Module.PreferenceService.Internal;

/// <summary>首选项辅助工具：按分组进入子表、解析展平键、展平表与安全转换。</summary>
/// <remarks>本类的成员都是无状态的纯函数式操作，除 <see cref="GetTableForKey"/> 在 <c>createIfNotExists</c> 为真时建表外不修改入参。</remarks>
internal static class Helper
{
    /// <summary>从表中取指定键对应的子表。</summary>
    /// <param name="sourceTable">源表，可为 <see langword="null"/>。</param>
    /// <param name="key">首选项键，其分组名决定逐层进入的路径。</param>
    /// <param name="finalKey">输出最终的键名，不含分组路径。</param>
    /// <param name="createIfNotExists">分组表不存在时是否创建。</param>
    /// <returns>目标子表；源表为空、路径缺失且不创建、或路径中间是标量时返回 <see langword="null"/>。</returns>
    public static TomlTable? GetTableForKey(this TomlTable? sourceTable,
                                            PreferenceKey key,
                                            out string finalKey,
                                            bool createIfNotExists = false)
    {
        finalKey = key.Key;

        if (sourceTable == null)
            return null;

        var currentTable = sourceTable;

        foreach (var groupName in key.GroupNames)
        {
            if (!currentTable.TryGetValue(groupName, out var value))
            {
                if (!createIfNotExists)
                    return null;

                var newTable = new TomlTable();
                currentTable[groupName] = newTable;
                currentTable = newTable;
            }
            else if (value is TomlTable existingTable)
            {
                currentTable = existingTable;
            }
            else
            {
                // 路径中间是一个标量，无法继续进入；上游同样返回 null 而不改写文件。
                return null;
            }
        }

        return currentTable;
    }

    /// <summary>把用 <c>.</c> 分隔的展平键解析成首选项键。</summary>
    /// <param name="flatKey">展平键名，最后一段是键名，前面各段是分组名。</param>
    /// <returns>解析出的首选项键。</returns>
    public static PreferenceKey ParsePreferenceKey(string flatKey)
    {
        var parts = flatKey.Split('.');

        if (parts.Length == 1)
            return new PreferenceKey(parts[0]);

        return new PreferenceKey(parts[^1], parts[..^1]);
    }

    /// <summary>把表展平成键值对集合，子表本身也作为一个值出现。</summary>
    /// <param name="table">要展平的表。</param>
    /// <param name="prefix">当前路径前缀，递归时使用。</param>
    /// <returns>展平后的键值对；键是 <c>.</c> 连接的点路径。</returns>
    public static IEnumerable<KeyValuePair<string, object>> FlattenTomlTable(TomlTable table, string? prefix = null)
    {
        foreach (var pair in table)
        {
            var key = string.IsNullOrEmpty(prefix) ? pair.Key : $"{prefix}.{pair.Key}";

            if (pair.Value is TomlTable subTable)
            {
                // 子表本身也作为一个值（用于反序列化为复杂对象），随后再递归展平它的成员。
                yield return new KeyValuePair<string, object>(key, subTable);

                foreach (var child in FlattenTomlTable(subTable, key))
                    yield return child;
            }
            else
            {
                yield return new KeyValuePair<string, object>(key, pair.Value!);
            }
        }
    }

    /// <summary>把首选项的值转换成目标类型，失败时抛出带键名的异常。</summary>
    /// <typeparam name="T">目标类型。</typeparam>
    /// <param name="value">首选项的当前值或默认值。</param>
    /// <param name="preferenceKey">首选项键，只用于异常消息。</param>
    /// <returns>转换后的值。</returns>
    /// <exception cref="PreferenceConversionException">值无法转换成 <typeparamref name="T"/>。</exception>
    public static T ConvertPreferenceValue<T>(object value, PreferenceKey preferenceKey)
    {
        try
        {
            return ObjectTomlConverter.ConvertFromTomlValue<T>(value)!;
        }
        catch (Exception ex)
        {
            // 与上游一致：无论内层是哪种转换失败，外层都补上键名，调用方只看一层异常就能定位是哪一项。
            throw new PreferenceConversionException(
                $"无法将首选项 '{preferenceKey}' 的值转换为类型 '{typeof(T).Name}'", ex);
        }
    }
}
