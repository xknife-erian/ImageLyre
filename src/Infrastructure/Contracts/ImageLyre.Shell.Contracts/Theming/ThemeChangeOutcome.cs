namespace ImageLyre.Shell.Contracts.Theming;

/// <summary>一次主题切换的提交结果。</summary>
public enum ThemeChangeOutcome
{
    /// <summary>视觉已切换到新主题，或已在目标主题上并确认无需变更。</summary>
    Committed,

    /// <summary>目标选择与当前一致，没有发生视觉变化。</summary>
    NoOp,

    /// <summary>视觉没有变化；主题 Id 不存在、编译失败或提交被拒绝时返回。</summary>
    Failed,
}
