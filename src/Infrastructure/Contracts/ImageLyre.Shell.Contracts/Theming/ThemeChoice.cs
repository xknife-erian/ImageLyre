namespace ImageLyre.Shell.Contracts.Theming;

/// <summary>一次主题切换意图：主题 Id（可为语言默认）与明暗意愿。</summary>
/// <param name="ThemeId">目标主题 Id；<see langword="null"/> 表示当前设计语言的默认条目。</param>
/// <param name="Preference">明暗意愿；主题固定了明暗轴时由实现返回 <see cref="ThemeChangeOutcome.NoOp"/> 或忽略该轴。</param>
/// <remarks>两个字段各自持久化：换主题不重置明暗偏好，换明暗也不把主题退回默认。</remarks>
public readonly record struct ThemeChoice(string? ThemeId, ThemePreference Preference);
