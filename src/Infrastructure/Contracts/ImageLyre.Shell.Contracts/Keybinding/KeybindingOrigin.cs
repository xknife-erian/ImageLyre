namespace ImageLyre.Shell.Contracts.Keybinding;

/// <summary>键表条目当前值的来源。</summary>
public enum KeybindingOrigin
{
    /// <summary>来自当前预设的命令默认值或预设映射，且未被用户覆盖或解绑。</summary>
    Default,

    /// <summary>来自当前预设的用户覆盖绑定，优先于预设默认。</summary>
    UserBound,

    /// <summary>用户在当前预设下显式解绑，优先于预设默认且不会因默认值更新而解除。</summary>
    UserUnbound,
}
