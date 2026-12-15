using System.Text;

namespace ImageLyre.Contracts.Habits;

/// <summary>习惯的键：一个键名加一组分组名，分组名决定它落在 TOML 的哪一层表里。</summary>
/// <remarks>
/// <para>
/// 本类型与首选项键同形但互相独立，存在只为让习惯契约不引用首选项命名空间；
/// 键名与分组名都不允许含 <c>.</c>，因为 <c>.</c> 在展平路径与 TOML 表头里是层级分隔符。
/// </para>
/// <para>
/// 与首选项键相同，相等性由记录的自动实现按 <see cref="Key"/> 与 <see cref="GroupNames"/> 判定，
/// 而 <see cref="GroupNames"/> 是数组、按引用比较；习惯服务内部用 <see cref="ToString"/> 的结果作字典键，
/// 不依赖记录相等性。<see cref="Equals(HabitKey?, HabitKey?)"/> 是按值比较的静态入口，不参与记录相等性。
/// </para>
/// </remarks>
public record HabitKey
{
    /// <summary>创建一个习惯键。</summary>
    /// <param name="key">键名，不可为空且不可含 <c>.</c>。</param>
    /// <param name="groupNames">分组名，从最外层到最内层排列；每项不可含 <c>.</c>。</param>
    /// <exception cref="ArgumentException"><paramref name="key"/> 为空或含 <c>.</c>，或任一分组名含 <c>.</c>。</exception>
    public HabitKey(string key, params string[] groupNames)
    {
        ArgumentException.ThrowIfNullOrEmpty(key, nameof(key));

        if (key.Contains('.'))
            throw new ArgumentException("Key cannot contain '.' character.", nameof(key));

        foreach (string groupName in groupNames)
        {
            if (groupName.Contains('.'))
                throw new ArgumentException("GroupNames cannot contain '.' character.", nameof(groupNames));
        }

        this.Key = key;
        this.GroupNames = groupNames;
    }

    /// <summary>习惯键名。</summary>
    public string Key { get; init; }

    /// <summary>习惯层级，从最外层到最内层。</summary>
    public string[] GroupNames { get; init; }

    /// <summary>把键格式化为 <c>[group1.group2.key]</c> 形式，习惯服务以此字符串作字典键。</summary>
    /// <returns>带方括号的展平文本。</returns>
    public override string ToString()
    {
        var builder = new StringBuilder("[");

        foreach (string groupName in GroupNames)
            builder.Append(groupName).Append('.');
        builder.Append(Key).Append(']');

        return builder.ToString();
    }

    /// <summary>按值比较两个键的键名与分组名；不参与记录的相等性判定。</summary>
    /// <param name="left">左操作数，可为 <see langword="null"/>。</param>
    /// <param name="right">右操作数，可为 <see langword="null"/>。</param>
    /// <returns>两侧都非空且键名与分组名逐项相同返回 <see langword="true"/>。</returns>
    public static bool Equals(HabitKey? left, HabitKey? right)
    {
        if (ReferenceEquals(left, right))
            return true;
        if (left is null || right is null)
            return false;

        return left.Key == right.Key && left.GroupNames.SequenceEqual(right.GroupNames);
    }
}
