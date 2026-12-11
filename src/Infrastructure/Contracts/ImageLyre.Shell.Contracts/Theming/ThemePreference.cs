namespace ImageLyre.Shell.Contracts.Theming;

/// <summary>用户对明暗的意愿，不是解析后的结果。</summary>
/// <remarks>
/// 持久化时必须保存 <see cref="System"/> 本身而不是当次解析出的 Light/Dark，否则跟随系统会在第一次启动后
/// 冻结成固定明暗；解析由主题管理器在首帧前完成，契约层不读系统设置。
/// </remarks>
public enum ThemePreference
{
    /// <summary>跟随系统；用户没有显式选择明暗。</summary>
    System,

    /// <summary>固定亮色。</summary>
    Light,

    /// <summary>固定暗色。</summary>
    Dark,
}
