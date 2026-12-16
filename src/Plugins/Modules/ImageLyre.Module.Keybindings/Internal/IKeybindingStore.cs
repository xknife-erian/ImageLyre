namespace ImageLyre.Module.Keybindings.Internal;

/// <summary>快捷键用户覆盖的专用存储接口。</summary>
internal interface IKeybindingStore
{
    /// <summary>读取整份存储；失败时返回只读降级结果而不是抛出或部分装载。</summary>
    KeybindingStoreLoadResult Load();

    /// <summary>把整份快照原子写入存储；失败时抛 <see cref="ImageLyre.Shell.Contracts.Keybinding.KeybindingStoreException"/>。</summary>
    void Save(KeybindingStoreSnapshot snapshot);
}
