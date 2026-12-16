namespace ImageLyre.Shell.Contracts.Keybinding;

/// <summary>一次按键同步解析的分类。</summary>
public enum KeybindingResolutionStatus
{
    /// <summary>分发器未对按键作出结论（例如分发器已停止），不消费按键，也不执行命令。</summary>
    NotHandled,

    /// <summary>窗口失活，或文本输入与 IME 组合期间命中被抑制的文本与编辑类无命令修饰键；不消费按键。</summary>
    Suppressed,

    /// <summary>按焦点范围查找后没有生效的绑定条目；不消费按键。</summary>
    NoBinding,

    /// <summary>命中条目的组合键在同一范围存在默认冲突，无法唯一确定命令；不消费按键，冲突由 <see cref="KeybindingResolution.Conflict"/> 携带。</summary>
    Ambiguous,

    /// <summary>命中唯一绑定条目但其命令当前不可执行；不消费按键，不回退其他范围。</summary>
    CommandUnavailable,

    /// <summary>命中唯一绑定条目且命令当前可执行；这是唯一会消费按键并由 Shell 启动执行的状态。</summary>
    Ready,
}
