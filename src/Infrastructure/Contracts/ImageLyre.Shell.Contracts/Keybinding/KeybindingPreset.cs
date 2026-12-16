namespace ImageLyre.Shell.Contracts.Keybinding;

/// <summary>键表预设的身份与展示元数据。</summary>
/// <param name="Id">预设稳定 Id；第一期内建值为 <c>lyre.default</c> 与 <c>lyre.imagej</c>。</param>
/// <param name="TitleKey">预设标题的本地化资源键，由 UI 解析为显示文本，键表不保存本地化字符串。</param>
/// <param name="IsBuiltIn">是否为内建预设；内建预设不可删除，其内容随版本更新。</param>
/// <remarks>
/// <para>
/// 预设决定默认绑定的来源，用户覆盖按预设隔离保存；<c>lyre.imagej</c> 的映射是覆盖式默认，无映射的命令回退命令默认值。
/// </para>
/// <para>本期没有匹配模式字段，<c>lyre.imagej</c> 使用精确 <c>KeyCombination</c> 匹配。</para>
/// </remarks>
public sealed record KeybindingPreset(string Id, string TitleKey, bool IsBuiltIn);
