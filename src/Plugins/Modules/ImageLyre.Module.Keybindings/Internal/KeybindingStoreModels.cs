using ImageLyre.Contracts.Keyboard;
using ImageLyre.Shell.Contracts.Keybinding;

namespace ImageLyre.Module.Keybindings.Internal;

/// <summary>存储中一条用户覆盖的状态。</summary>
internal enum StoredBindingStatus
{
    /// <summary>用户绑定了目标组合键。</summary>
    Bound,

    /// <summary>用户显式解绑。</summary>
    Unbound,
}

/// <summary>存储与内存共用的一条用户覆盖记录。</summary>
internal sealed record StoredUserBinding(
    string PresetId,
    string CommandId,
    KeyCombination? Shortcut,
    KeybindingScope Scope,
    StoredBindingStatus Status);

/// <summary>整份快捷键存储快照：当前预设与按预设隔离的用户覆盖。</summary>
internal sealed record KeybindingStoreSnapshot(
    string CurrentPresetId,
    IReadOnlyDictionary<string, IReadOnlyDictionary<string, StoredUserBinding>> OverridesByPreset);

/// <summary>一次存储装载的结果；只读降级时不带任何部分覆盖。</summary>
internal sealed record KeybindingStoreLoadResult(
    KeybindingStoreState State,
    KeybindingStoreSnapshot? Snapshot,
    string? DiagnosticCode,
    string? BackupPath,
    string? ErrorMessage)
{
    /// <summary>构造一份可写且无错误的装载结果。</summary>
    public static KeybindingStoreLoadResult Loaded(KeybindingStoreSnapshot snapshot)
        => new(KeybindingStoreState.Writable, snapshot, null, null, null);

    /// <summary>构造一份只读降级且无用户覆盖的装载结果。</summary>
    public static KeybindingStoreLoadResult Failed(string diagnosticCode, string? backupPath, string? errorMessage)
        => new(KeybindingStoreState.ReadOnly, null, diagnosticCode, backupPath, errorMessage);
}
