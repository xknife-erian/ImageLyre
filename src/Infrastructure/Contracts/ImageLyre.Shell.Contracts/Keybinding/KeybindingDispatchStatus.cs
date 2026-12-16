namespace ImageLyre.Shell.Contracts.Keybinding;

/// <summary>一次快捷键分发执行的结果分类。</summary>
public enum KeybindingDispatchStatus
{
    /// <summary>命令已被调用并完成，<see cref="KeybindingDispatchResult.Result"/> 携带命令返回的结果。</summary>
    Executed,

    /// <summary>执行时命令已不可用、已停止或已注销，未进入命令执行体。</summary>
    CommandUnavailable,

    /// <summary>执行入口捕获到非取消异常，未获得命令结果。</summary>
    ExecutionFailed,

    /// <summary>调用方令牌取消导致执行未完成。</summary>
    Canceled,
}
