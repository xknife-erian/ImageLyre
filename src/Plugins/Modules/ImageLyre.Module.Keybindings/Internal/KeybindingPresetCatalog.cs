using ImageLyre.Contracts.Commands;
using ImageLyre.Contracts.Keyboard;
using ImageLyre.Shell.Contracts.Keybinding;

namespace ImageLyre.Module.Keybindings.Internal;

/// <summary>内建键表预设目录：预设身份、标题键与预设默认键的解析规则。</summary>
internal sealed class KeybindingPresetCatalog
{
    public const string DefaultPresetId = "lyre.default";
    public const string ImageJPresetId = "lyre.imagej";
    public const string DefaultPresetTitleKey = "lyre.keybindings.preset.default";
    public const string ImageJPresetTitleKey = "lyre.keybindings.preset.imagej";

    private readonly IReadOnlyDictionary<string, KeyCombination> _imageJMappings;
    private readonly IReadOnlyList<KeybindingPreset> _presets;

    /// <summary>使用空的 ImageJ 映射表创建目录。</summary>
    public KeybindingPresetCatalog(IReadOnlyDictionary<string, KeyCombination>? imageJMappings = null)
    {
        var mappings = new Dictionary<string, KeyCombination>(StringComparer.Ordinal);
        if (imageJMappings is not null)
        {
            foreach (KeyValuePair<string, KeyCombination> pair in imageJMappings)
            {
                if (string.IsNullOrWhiteSpace(pair.Key))
                {
                    throw new ArgumentException("ImageJ 映射的命令 Id 不能为空白。", nameof(imageJMappings));
                }

                mappings[pair.Key] = pair.Value;
            }
        }

        _imageJMappings = mappings;
        _presets = Array.AsReadOnly(new KeybindingPreset[]
        {
            new(DefaultPresetId, DefaultPresetTitleKey, true),
            new(ImageJPresetId, ImageJPresetTitleKey, true),
        });
    }

    /// <summary>列出内建预设。</summary>
    public IReadOnlyList<KeybindingPreset> Presets => _presets;

    /// <summary>判断预设 Id 是否为已知内建预设。</summary>
    public bool Contains(string? presetId)
        => string.Equals(presetId, DefaultPresetId, StringComparison.Ordinal)
            || string.Equals(presetId, ImageJPresetId, StringComparison.Ordinal);

    /// <summary>取指定预设下命令的默认绑定。</summary>
    public KeyCombination? GetDefaultShortcut(string presetId, CommandDescriptor descriptor)
    {
        ArgumentNullException.ThrowIfNull(descriptor);

        if (string.Equals(presetId, DefaultPresetId, StringComparison.Ordinal))
        {
            return Normalize(descriptor.DefaultShortcut);
        }

        if (string.Equals(presetId, ImageJPresetId, StringComparison.Ordinal))
        {
            if (_imageJMappings.TryGetValue(descriptor.CommandId, out KeyCombination mapped))
            {
                return Normalize(mapped);
            }

            return Normalize(descriptor.DefaultShortcut);
        }

        return null;
    }

    private static KeyCombination? Normalize(KeyCombination? shortcut)
    {
        if (shortcut is { } value && value.Key != KeyCode.None)
        {
            return value;
        }

        return null;
    }
}
