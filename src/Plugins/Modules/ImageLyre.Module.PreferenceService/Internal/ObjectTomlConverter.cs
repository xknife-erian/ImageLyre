using System.Collections;
using System.Reflection;
using ImageLyre.Module.PreferenceService.Errors;
using Tomlyn.Model;

namespace ImageLyre.Module.PreferenceService.Internal;

/// <summary>对象与 TOML 原生结构之间的双向转换器。</summary>
/// <remarks>
/// <para>
/// 正向把 .NET 对象转成 <see cref="TomlTable"/>、<see cref="TomlArray"/> 或基础类型：枚举存字符串以便人读，
/// 字典与自定义类型存表，集合存数组，属性名统一改成首字母小写以贴合 TOML 习惯。
/// </para>
/// <para>
/// 反向按目标类型重建对象：基础类型走 <see cref="Convert.ChangeType(object, Type)"/>，枚举按名称解析，
/// 复杂类型用无参构造函数实例化后逐个属性赋值，构造函数抛异常或属性没有可写入口时对应字段被跳过。
/// </para>
/// </remarks>
internal static class ObjectTomlConverter
{
    /// <summary>把任意对象转换为 TOML 兼容的值。</summary>
    /// <param name="value">要转换的对象，可为 <see langword="null"/>。</param>
    /// <returns>基础类型、<see cref="TomlTable"/> 或 <see cref="TomlArray"/>；入参为空时返回 <see langword="null"/>。</returns>
    /// <exception cref="PreferenceConversionException">遇到不支持的类型。</exception>
    public static object? ConvertToTomlValue(object? value)
    {
        if (value == null)
            return null;

        var type = value.GetType();

        if (IsPrimitiveType(type))
            return value;

        // 枚举存字符串：文件可读，界面与手工编辑都不会被数字编码绑死。
        if (type.IsEnum)
            return value.ToString();

        if (IsDictionaryType(type, out _, out _))
            return ConvertDictionaryToTomlTable((IDictionary)value);

        if (typeof(IEnumerable).IsAssignableFrom(type))
            return ConvertEnumerableToTomlArray((IEnumerable)value);

        if (type.IsClass)
            return ConvertObjectToTomlTable(value);

        if (type.IsValueType && !type.IsPrimitive && !type.IsEnum)
            return ConvertObjectToTomlTable(value);

        throw new PreferenceConversionException($"不支持的类型：{type.FullName}");
    }

    /// <summary>把 TOML 值转换为指定类型的对象。</summary>
    /// <typeparam name="T">目标类型。</typeparam>
    /// <param name="tomlValue">TOML 值，可为 <see langword="null"/>。</param>
    /// <returns>转换后的对象；入参为空时返回目标类型的默认值。</returns>
    public static T? ConvertFromTomlValue<T>(object? tomlValue)
    {
        return (T?)ConvertFromTomlValue(tomlValue, typeof(T));
    }

    /// <summary>把 TOML 值转换为指定类型的对象。</summary>
    /// <param name="tomlValue">TOML 值，可为 <see langword="null"/>。</param>
    /// <param name="targetType">目标类型。</param>
    /// <returns>转换后的对象；入参为空时返回目标类型的默认值。</returns>
    /// <exception cref="PreferenceConversionException">目标类型无法从该 TOML 值重建。</exception>
    public static object? ConvertFromTomlValue(object? tomlValue, Type targetType)
    {
        if (tomlValue == null)
            return GetDefaultValue(targetType);

        var sourceType = tomlValue.GetType();

        // 源类型已经可以直接当作目标类型用时不做任何转换，避免把已还原的对象再拆一遍。
        if (targetType.IsAssignableFrom(sourceType))
            return tomlValue;

        if (targetType.IsEnum)
        {
            var text = tomlValue.ToString() ?? string.Empty;

            return Enum.Parse(targetType, text, ignoreCase: true);
        }

        if (IsDictionaryType(targetType, out var keyType, out var valueType))
        {
            if (tomlValue is TomlTable table)
                return ConvertTomlTableToDictionary(table, targetType, keyType!, valueType!);
        }

        if (typeof(IEnumerable).IsAssignableFrom(targetType) && targetType != typeof(string))
        {
            if (tomlValue is TomlArray array)
                return ConvertTomlArrayToEnumerable(array, targetType);
            if (tomlValue is TomlTableArray tableArray)
                return ConvertTomlTableArrayToEnumerable(tableArray, targetType);
        }

        if (tomlValue is TomlTable tomlTable)
        {
            if (targetType.IsClass || (targetType.IsValueType && !targetType.IsPrimitive && !targetType.IsEnum))
                return ConvertTomlTableToObject(tomlTable, targetType);
        }

        try
        {
            var underlyingType = Nullable.GetUnderlyingType(targetType);
            if (underlyingType != null)
                return Convert.ChangeType(tomlValue, underlyingType);

            return Convert.ChangeType(tomlValue, targetType);
        }
        catch (Exception ex) when (ex is InvalidCastException or FormatException or OverflowException or ArgumentException)
        {
            throw new PreferenceConversionException(
                $"无法将类型 '{sourceType.Name}' 转换为 '{targetType.Name}'", ex);
        }
    }

    #region 类型判定

    /// <summary>判断是否为基础类型：这些类型 TOML 能直接表示，不需要拆成表。</summary>
    private static bool IsPrimitiveType(Type type)
    {
        return type.IsPrimitive
               || type == typeof(string)
               || type == typeof(decimal)
               || type == typeof(DateTime)
               || type == typeof(DateTimeOffset)
               || type == typeof(TimeSpan)
               || type == typeof(Guid)
               || type == typeof(Uri);
    }

    /// <summary>判断是否为字典类型并取出键值类型。</summary>
    private static bool IsDictionaryType(Type type, out Type? keyType, out Type? valueType)
    {
        keyType = null;
        valueType = null;

        var dictionaryInterface = type.GetInterfaces()
            .FirstOrDefault(item => item.IsGenericType
                                    && item.GetGenericTypeDefinition() == typeof(IDictionary<,>));

        if (dictionaryInterface != null)
        {
            var arguments = dictionaryInterface.GetGenericArguments();
            keyType = arguments[0];
            valueType = arguments[1];

            return true;
        }

        if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(Dictionary<,>))
        {
            var arguments = type.GetGenericArguments();
            keyType = arguments[0];
            valueType = arguments[1];

            return true;
        }

        return false;
    }

    /// <summary>获取集合类型的元素类型。</summary>
    private static Type? GetElementType(Type collectionType)
    {
        if (collectionType.IsArray)
            return collectionType.GetElementType();

        if (collectionType.IsGenericType)
        {
            var genericDefinition = collectionType.GetGenericTypeDefinition();
            if (genericDefinition == typeof(List<>)
                || genericDefinition == typeof(IList<>)
                || genericDefinition == typeof(ICollection<>)
                || genericDefinition == typeof(IEnumerable<>))
            {
                return collectionType.GetGenericArguments()[0];
            }
        }

        var enumerableInterface = collectionType.GetInterfaces()
            .FirstOrDefault(item => item.IsGenericType
                                    && item.GetGenericTypeDefinition() == typeof(IEnumerable<>));

        return enumerableInterface?.GetGenericArguments()[0];
    }

    /// <summary>获取类型的默认值：值类型给零值，引用类型给 <see langword="null"/>。</summary>
    private static object? GetDefaultValue(Type type)
    {
        if (type.IsValueType)
            return Activator.CreateInstance(type);

        return null;
    }

    #endregion

    #region 对象转 TOML

    /// <summary>把对象转为表，属性名改成首字母小写。</summary>
    private static TomlTable ConvertObjectToTomlTable(object value)
    {
        var table = new TomlTable();
        var type = value.GetType();

        var properties = type.GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(property => property.CanRead);

        foreach (var property in properties)
        {
            var propertyValue = property.GetValue(value);

            if (propertyValue == null)
                continue;

            var tomlValue = ConvertToTomlValue(propertyValue);

            if (tomlValue != null)
                table[char.ToLowerInvariant(property.Name[0]) + property.Name[1..]] = tomlValue;
        }

        return table;
    }

    /// <summary>把字典转为表，键取 <see cref="object.ToString"/> 的结果。</summary>
    private static TomlTable ConvertDictionaryToTomlTable(IDictionary dictionary)
    {
        var table = new TomlTable();

        foreach (DictionaryEntry entry in dictionary)
        {
            var key = entry.Key?.ToString();

            if (string.IsNullOrEmpty(key))
                continue;

            var tomlValue = ConvertToTomlValue(entry.Value);

            if (tomlValue != null)
                table[key] = tomlValue;
        }

        return table;
    }

    /// <summary>把集合转为数组；元素里出现表时仍是同一个 <see cref="TomlArray"/>，由序列化器写成内联表。</summary>
    private static object ConvertEnumerableToTomlArray(IEnumerable enumerable)
    {
        var array = new TomlArray();

        foreach (var item in enumerable)
        {
            var convertedItem = ConvertToTomlValue(item);

            if (convertedItem != null)
                array.Add(convertedItem);
        }

        return array;
    }

    #endregion

    #region TOML 转对象

    /// <summary>把表还原成指定类型的对象，只填可写属性。</summary>
    private static object ConvertTomlTableToObject(TomlTable table, Type targetType)
    {
        var instance = Activator.CreateInstance(targetType);

        if (instance == null)
            throw new PreferenceConversionException($"无法创建类型 '{targetType.Name}' 的实例");

        var properties = targetType.GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(property => property.CanWrite);

        foreach (var property in properties)
        {
            // 键名按原样、首字母小写与首字母大写三种写法依次尝试，兼容手工改过的文件。
            var possibleKeys = new[]
            {
                property.Name,
                char.ToLowerInvariant(property.Name[0]) + property.Name[1..],
                char.ToUpperInvariant(property.Name[0]) + property.Name[1..],
            };

            object? tomlValue = null;

            foreach (var key in possibleKeys)
            {
                if (table.TryGetValue(key, out tomlValue))
                    break;
            }

            if (tomlValue == null)
                continue;

            try
            {
                property.SetValue(instance, ConvertFromTomlValue(tomlValue, property.PropertyType));
            }
            catch (Exception ex)
            {
                throw new PreferenceConversionException($"设置属性 '{property.Name}' 失败：{ex.Message}", ex);
            }
        }

        return instance;
    }

    /// <summary>把表还原成字典。</summary>
    private static object ConvertTomlTableToDictionary(TomlTable table, Type dictionaryType, Type keyType, Type valueType)
    {
        var dictionary = (IDictionary)Activator.CreateInstance(dictionaryType)!;

        foreach (var pair in table)
        {
            var key = Convert.ChangeType(pair.Key, keyType);
            var value = ConvertFromTomlValue(pair.Value, valueType);

            dictionary.Add(key, value);
        }

        return dictionary;
    }

    /// <summary>把数组还原成集合或数组。</summary>
    private static object ConvertTomlArrayToEnumerable(TomlArray array, Type targetType)
    {
        var elementType = GetElementType(targetType)
                          ?? throw new PreferenceConversionException($"无法获取集合类型 '{targetType.Name}' 的元素类型");

        var listType = typeof(List<>).MakeGenericType(elementType);
        var list = (IList)Activator.CreateInstance(listType)!;

        foreach (var item in array)
            list.Add(ConvertFromTomlValue(item, elementType));

        return ConvertListToTarget(list, listType, targetType, elementType);
    }

    /// <summary>把表数组还原成集合或数组。</summary>
    private static object ConvertTomlTableArrayToEnumerable(TomlTableArray tableArray, Type targetType)
    {
        var elementType = GetElementType(targetType)
                          ?? throw new PreferenceConversionException($"无法获取集合类型 '{targetType.Name}' 的元素类型");

        var listType = typeof(List<>).MakeGenericType(elementType);
        var list = (IList)Activator.CreateInstance(listType)!;

        foreach (var item in tableArray)
        {
            if (item is TomlTable table)
                list.Add(ConvertTomlTableToObject(table, elementType));
            else
                list.Add(ConvertFromTomlValue(item, elementType));
        }

        return ConvertListToTarget(list, listType, targetType, elementType);
    }

    /// <summary>把装满元素的列表收成目标集合类型：数组直接复制，其他集合走 <see cref="IEnumerable{T}"/> 构造函数。</summary>
    private static object ConvertListToTarget(IList list, Type listType, Type targetType, Type elementType)
    {
        if (targetType.IsArray)
        {
            var array = Array.CreateInstance(elementType, list.Count);
            list.CopyTo(array, 0);

            return array;
        }

        if (targetType != listType)
        {
            var constructor = targetType.GetConstructor([typeof(IEnumerable<>).MakeGenericType(elementType)]);

            if (constructor != null)
                return constructor.Invoke([list]);
        }

        return list;
    }

    #endregion
}
