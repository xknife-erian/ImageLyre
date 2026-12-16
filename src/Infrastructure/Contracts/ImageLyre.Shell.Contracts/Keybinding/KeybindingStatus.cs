namespace ImageLyre.Shell.Contracts.Keybinding;

/// <summary>键表条目在派生后的状态。</summary>
public enum KeybindingStatus
{
    /// <summary>绑定实际生效且可被快捷键解析返回；菜单与命令面板只应展示此状态的快捷键手势。</summary>
    Effective,

    /// <summary>用户显式解绑，当前预设下该命令无生效绑定。</summary>
    Unbound,

    /// <summary>默认绑定被同范围其他命令的用户绑定压制，不参与执行。</summary>
    Shadowed,

    /// <summary>同范围同组合键的默认绑定相互冲突，不参与执行，可由冲突查询取得详情。</summary>
    Conflict,
}
