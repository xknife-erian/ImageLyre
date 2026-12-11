namespace ImageLyre.Shell.Contracts.Theming;

/// <summary>主题目录中的一项只读元数据，供设置界面枚举，不承载取值。</summary>
/// <param name="Id">主题的稳定身份；空字符串或 <see langword="null"/> 不出现，语言默认条目用 <c>$</c> 前缀标识。</param>
/// <param name="DisplayName">面向用户的名称，来自主题定义。</param>
/// <param name="IsDefault">是否为应用默认主题；同一目录至多一个。</param>
public sealed record ThemeOption(string Id, string DisplayName, bool IsDefault);
