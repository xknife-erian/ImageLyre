namespace ImageLyre.Shell.Contracts.Theming;

/// <summary>一次主题切换的提交结果。</summary>
public enum ThemeChangeOutcome
{
    /// <summary>视觉已切换到新主题，或已在目标主题上并确认无需变更。</summary>
    Committed,

    /// <summary>视觉没有变化；意图可能已更新并持久化（例如视觉同色时切到跟随系统）。</summary>
    NoOp,

    /// <summary>视觉没有变化；主题 Id 不存在、编译失败或提交被拒绝时返回。</summary>
    Failed,
}
