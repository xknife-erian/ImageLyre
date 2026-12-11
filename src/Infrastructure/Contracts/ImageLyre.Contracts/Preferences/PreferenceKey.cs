using System.Text;

namespace ImageLyre.Contracts.Preferences;

/// <summary>首选项的键：一个键名加一组分组名，分组名决定它落在 TOML 的哪一层表里。</summary>
/// <remarks>
/// <para>
/// 键名与分组名都不允许含 <c>.</c>，因为 <c>.</c> 在首选项的展平路径与 TOML 表头里是层级分隔符；
/// 允许它就会出现「同一个键有两种写法」，读取方按路径拼出来的键与写入方存下的键对不上。
/// </para>
/// <para>
/// 相等性由记录的自动实现按 <see cref="Key"/> 与 <see cref="GroupNames"/> 判定，而 <see cref="GroupNames"/>
/// 是数组、按引用比较，因此两个逻辑相同的键实例不一定相等；首选项服务内部一律用 <see cref="ToString"/>
/// 的结果作字典键，不依赖记录相等性。<see cref="Equals(PreferenceKey?, PreferenceKey?)"/> 是为兼容上游语义
/// 保留的静态比较入口，不参与记录相等性，调用方如需按值比较请自行调用它。
/// </para>
/// </remarks>
public record PreferenceKey
{
    /// <summary>创建一个首选项键。</summary>
    /// <param name="key">键名，不可为空且不可含 <c>.</c>。</param>
    /// <param name="groupNames">分组名，从最外层到最内层排列；每项不可含 <c>.</c>。</param>
    /// <exception cref="ArgumentException"><paramref name="key"/> 为空或含 <c>.</c>，或任一分组名含 <c>.</c>。</exception>
    public PreferenceKey(string key, params string[] groupNames)
    {
        ArgumentException.ThrowIfNullOrEmpty(key, nameof(key));

        if (key.Contains('.'))
            throw new ArgumentException("Key cannot contain '.' character.", nameof(key));

        foreach (var groupName in groupNames)
        {
            if (groupName.Contains('.'))
                throw new ArgumentException("GroupNames cannot contain '.' character.", nameof(groupNames));
        }

        this.Key        = key;
        this.GroupNames = groupNames;
    }

    /// <summary>首选项键名。</summary>
    public string Key { get; init; }

    /// <summary>首选项层级，从最外层到最内层。</summary>
    public string[] GroupNames { get; init; }

    /// <summary>把键格式化为 <c>[group1.group2.key]</c> 形式，首选项服务以此字符串作字典键。</summary>
    /// <returns>带方括号的展平文本。</returns>
    public override string ToString()
    {
        var builder = new StringBuilder("[");

        foreach (var groupName in GroupNames)
            builder.Append(groupName).Append('.');
        builder.Append(Key).Append(']');

        return builder.ToString();
    }

    /// <summary>按值比较两个键的键名与分组名；仅作兼容入口，不参与记录的相等性判定。</summary>
    /// <param name="left">左操作数，可为 <see langword="null"/>。</param>
    /// <param name="right">右操作数，可为 <see langword="null"/>。</param>
    /// <returns>两侧都非空且键名与分组名逐项相同返回 <see langword="true"/>。</returns>
    // ponytail: 上游以静态 Equals 提供值比较，本仓暂不改变这个入口；确认无调用方后改为重写记录的相等性更合理。
    public static bool Equals(PreferenceKey? left, PreferenceKey? right)
    {
        if (ReferenceEquals(left, right))
            return true;
        if (left is null || right is null)
            return false;
        return left.Key == right.Key && left.GroupNames.SequenceEqual(right.GroupNames);
    }
}
