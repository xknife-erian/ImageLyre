namespace ImageLyre.Contracts.Preferences;

/// <summary>首选项层的类别，用于按层级归类与比较分组路径。</summary>
/// <param name="GroupNames">从最外层到最内层的分组名。</param>
/// <remarks>
/// 与 <see cref="PreferenceKey"/> 同理，静态 <see cref="Equals(PreferenceClassLevel?, PreferenceClassLevel?)"/>
/// 是兼容上游语义的按值比较入口，不参与记录的相等性判定。
/// </remarks>
public record PreferenceClassLevel(IEnumerable<string> GroupNames)
{
    /// <summary>按值比较两个层级的分组名序列。</summary>
    /// <param name="left">左操作数，可为 <see langword="null"/>。</param>
    /// <param name="right">右操作数，可为 <see langword="null"/>。</param>
    /// <returns>两侧都非空且分组名逐项相同返回 <see langword="true"/>。</returns>
    public static bool Equals(PreferenceClassLevel? left, PreferenceClassLevel? right)
    {
        if (ReferenceEquals(left, right))
            return true;
        if (left is null || right is null)
            return false;
        return left.GroupNames.SequenceEqual(right.GroupNames);
    }
}
