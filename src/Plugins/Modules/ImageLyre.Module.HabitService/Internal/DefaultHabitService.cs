using System.Globalization;
using Cangming.Logs;
using ImageLyre.Contracts.Habits;
using ImageLyre.Contracts.Preferences;
using Microsoft.Extensions.Logging;
using Tomlyn;
using Tomlyn.Model;

namespace ImageLyre.Module.HabitService.Internal;

/// <summary>用户习惯服务实现：内存聚合，显式刷盘到分组 TOML。</summary>
/// <remarks>
/// <para>
/// 内存里的真相就是一张 <see cref="TomlTable"/>：构造时从文件读入，<see cref="RecordValue{T}"/> 原地改表，
/// 刷盘时整表序列化写回。这样文件里本服务读不认识的键、分组与嵌套结构都原样保留，不需要额外迁移表。
/// </para>
/// <para>
/// <see cref="Flush"/> 与 <see cref="Reset"/> 的读写失败只记日志、不抛，内存保留且保持待刷盘；
/// 文件损坏时改名留档后从空表开始，习惯丢了只是回到默认行为，不阻塞调用方。
/// </para>
/// <para>
/// 本类不保证线程安全，调用方须串行访问（壳在 UI 线程读写）；读写都是同步的，不做后台刷盘。
/// </para>
/// </remarks>
internal sealed class DefaultHabitService : IHabitService
{
    /// <summary>默认习惯文件名。</summary>
    public const string DefaultFileName = "habits.toml";

    private static readonly ILogger s_logger = LogHub.For(typeof(DefaultHabitService));

    private readonly TomlTable _table;
    private bool _dirty;

    /// <summary>在指定目录下读写习惯文件；构造时读入文件，损坏时留档后从空状态开始。</summary>
    /// <param name="directoryPath">习惯文件所在目录。</param>
    /// <param name="fileName">习惯文件名，默认 <see cref="DefaultFileName"/>。</param>
    /// <exception cref="ArgumentException"><paramref name="directoryPath"/> 或 <paramref name="fileName"/> 为空白。</exception>
    public DefaultHabitService(string directoryPath, string fileName = DefaultFileName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(directoryPath);
        ArgumentException.ThrowIfNullOrWhiteSpace(fileName);

        FilePath = Path.Combine(directoryPath, fileName);
        _table = Load(FilePath);
    }

    /// <summary>习惯文件的完整路径。</summary>
    public string FilePath { get; }

    /// <inheritdoc />
    public T GetValue<T>(PreferenceKey key, T defaultValue)
    {
        ArgumentNullException.ThrowIfNull(key);

        return TryGetValue(key, out T value) ? value : defaultValue;
    }

    /// <inheritdoc />
    public bool TryGetValue<T>(PreferenceKey key, out T value)
    {
        ArgumentNullException.ThrowIfNull(key);
        value = default!;

        if (!TryFindValue(key, out object? raw) || !TryConvert(raw, out T converted))
            return false;

        value = converted;
        return true;
    }

    /// <inheritdoc />
    public void RecordValue<T>(PreferenceKey key, T value)
    {
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(value);

        object tomlValue = ToTomlValue(value);
        GetOrCreateTable(key)[key.Key] = tomlValue;
        _dirty = true;
    }

    /// <inheritdoc />
    public void Flush()
    {
        if (!_dirty)
            return;

        Save();
    }

    /// <inheritdoc />
    public void Reset()
    {
        _table.Clear();
        _dirty = true;
        Save();
    }

    /// <summary>读取文件并反序列化成表；缺失或空白内容给空表，解析失败先留档再给空表。</summary>
    private static TomlTable Load(string filePath)
    {
        if (!File.Exists(filePath))
            return new TomlTable();

        try
        {
            string text = File.ReadAllText(filePath);
            if (string.IsNullOrWhiteSpace(text))
                return new TomlTable();

            return TomlSerializer.Deserialize<TomlTable>(text) ?? new TomlTable();
        }
        catch (Exception ex) when (ex is TomlException or IOException or UnauthorizedAccessException or NotSupportedException)
        {
            ArchiveCorruptFile(filePath, ex);

            return new TomlTable();
        }
    }

    /// <summary>把损坏文件改名为 <c>&lt;文件名&gt;.corrupt-&lt;时间戳&gt;</c> 留档；改名失败只记日志。</summary>
    private static void ArchiveCorruptFile(string filePath, Exception cause)
    {
        try
        {
            string archivePath = filePath
                                 + ".corrupt-"
                                 + DateTime.UtcNow.ToString("yyyyMMdd'T'HHmmssfff", CultureInfo.InvariantCulture);

            if (File.Exists(archivePath))
                archivePath += "-" + Guid.NewGuid().ToString("N");

            File.Move(filePath, archivePath);
            s_logger.LogWarning(cause, "用户习惯文件损坏，已归档到 {ArchivePath}，从空状态开始。", archivePath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            s_logger.LogError(ex, "用户习惯文件损坏且无法归档，文件 {FilePath} 保持原样并从空状态开始。", filePath);
        }
    }

    /// <summary>按分组路径取出嵌套表；路径中间是标量或表不存在时创建表。</summary>
    private TomlTable GetOrCreateTable(PreferenceKey key)
    {
        TomlTable table = _table;

        foreach (string groupName in key.GroupNames)
        {
            if (table.TryGetValue(groupName, out object? child) && child is TomlTable existing)
            {
                table = existing;
                continue;
            }

            // 路径中间是标量：TOML 同一路径不能既是标量又是表，习惯数据可丢弃，直接换成表。
            var created = new TomlTable();
            table[groupName] = created;
            table = created;
        }

        return table;
    }

    /// <summary>按分组路径查找值；路径中间不是表或键缺失时返回 <see langword="false"/>。</summary>
    private bool TryFindValue(PreferenceKey key, out object? value)
    {
        TomlTable table = _table;

        foreach (string groupName in key.GroupNames)
        {
            if (!table.TryGetValue(groupName, out object? child) || child is not TomlTable childTable)
            {
                value = null;

                return false;
            }

            table = childTable;
        }

        if (table.TryGetValue(key.Key, out value) && value is not null)
            return true;

        value = null;

        return false;
    }

    /// <summary>把内存值转成 TOML 原生形态；不支持的类型抛 <see cref="NotSupportedException"/>。</summary>
    private static object ToTomlValue<T>(T value) =>
        value switch
        {
            bool boolean => boolean,
            string text => text,
            string[] strings => CreateArray(strings),
            Enum => value.ToString()!,
            sbyte or byte or short or ushort or int or uint or long => Convert.ToInt64(value, CultureInfo.InvariantCulture),
            float or double or decimal => Convert.ToDouble(value, CultureInfo.InvariantCulture),
            _ => throw new NotSupportedException($"用户习惯不支持值类型 '{typeof(T).Name}'。"),
        };

    private static TomlArray CreateArray(string[] strings)
    {
        var array = new TomlArray();

        foreach (string item in strings)
            array.Add(item);

        return array;
    }

    /// <summary>按 TOML 存储形态精确匹配目标类型；不匹配或溢出返回 <see langword="false"/>。</summary>
    private static bool TryConvert<T>(object? raw, out T value)
    {
        value = default!;
        Type targetType = typeof(T);

        if (targetType == typeof(bool))
        {
            if (raw is not bool boolean)
                return false;

            value = (T)(object)boolean;

            return true;
        }

        if (targetType == typeof(string))
        {
            if (raw is not string text)
                return false;

            value = (T)(object)text;

            return true;
        }

        if (targetType == typeof(string[]))
        {
            if (raw is not TomlArray array)
                return false;

            var items = new string[array.Count];

            for (var index = 0; index < array.Count; index++)
            {
                if (array[index] is not string item)
                    return false;

                items[index] = item;
            }

            value = (T)(object)items;

            return true;
        }

        if (targetType.IsEnum)
        {
            if (raw is string enumText
                && Enum.TryParse(targetType, enumText, ignoreCase: true, out object? parsed)
                && parsed is not null)
            {
                value = (T)parsed;

                return true;
            }

            return false;
        }

        if (IsIntegral(targetType))
        {
            if (raw is not long integer)
                return false;

            try
            {
                value = (T)Convert.ChangeType(integer, targetType, CultureInfo.InvariantCulture);

                return true;
            }
            catch (OverflowException)
            {
                return false;
            }
        }

        if (targetType == typeof(float) || targetType == typeof(double) || targetType == typeof(decimal))
        {
            if (raw is not double number)
                return false;

            try
            {
                value = (T)Convert.ChangeType(number, targetType, CultureInfo.InvariantCulture);

                return true;
            }
            catch (OverflowException)
            {
                return false;
            }
        }

        return false;
    }

    private static bool IsIntegral(Type type) =>
        type == typeof(sbyte)
        || type == typeof(byte)
        || type == typeof(short)
        || type == typeof(ushort)
        || type == typeof(int)
        || type == typeof(uint)
        || type == typeof(long);

    /// <summary>同目录临时文件写入后原子替换目标文件；失败只记日志、保留内存与待刷盘标记。</summary>
    private void Save()
    {
        string tempFilePath = FilePath + ".tmp-" + Guid.NewGuid().ToString("N");

        try
        {
            string? directory = Path.GetDirectoryName(FilePath);

            if (!string.IsNullOrEmpty(directory))
                Directory.CreateDirectory(directory);

            string toml = TomlSerializer.Serialize(_table);
            File.WriteAllText(tempFilePath, toml);
            File.Move(tempFilePath, FilePath, overwrite: true);
            _dirty = false;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            s_logger.LogError(ex, "保存用户习惯文件失败，路径 {FilePath}；本次修改仅保留在内存中。", FilePath);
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
                // 临时文件清理失败不影响调用方，下一次保存会使用新的临时文件名。
            }
        }
    }
}
