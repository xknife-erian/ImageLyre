using System.Text;
using Cangming.Logs;
using ImageLyre.Contracts.Keyboard;
using ImageLyre.Shell.Contracts.Keybinding;
using Microsoft.Extensions.Logging;
using Tomlyn;
using Tomlyn.Model;

namespace ImageLyre.Module.Keybindings.Internal;

/// <summary><c>shortcuts.toml</c> 文件存储：结构化解析、语义校验、只读降级与原子替换。</summary>
/// <remarks>
/// <para>
/// 文件 schema 为 <c>version</c>、<c>current_preset</c> 与 <c>[[overrides]]</c> 数组；覆盖记录以键与修饰键的枚举名、scope 与
/// Bound/Unbound 状态表达，不使用 <see cref="KeyCombination.ToString"/>。任何解析、版本、语义或读取错误都整份降级，不部分装载。
/// </para>
/// <para>
/// 写入先落到同目录临时文件并刷新到磁盘，再原子替换目标文件；失败由调用方映射为 <see cref="KeybindingStoreException"/>，
/// 本类自身只负责文件与序列化，不保存内存状态。
/// </para>
/// </remarks>
internal sealed class FileKeybindingStore : IKeybindingStore
{
    private const long CurrentSchemaVersion = 1;

    private readonly string _filePath;
    private readonly KeybindingPresetCatalog _presets;
    private readonly ILogger _logger;

    /// <summary>在指定路径读写快捷键存储。</summary>
    /// <param name="filePath">快捷键文件完整路径，不可为空白。</param>
    /// <param name="presets">用于校验预设与解析默认键的预设目录，不可为 <see langword="null"/>。</param>
    /// <param name="logger">日志记录器；为 <see langword="null"/> 时使用 <c>LogHub</c> 门面。</param>
    /// <exception cref="ArgumentException"><paramref name="filePath"/> 为空白。</exception>
    /// <exception cref="ArgumentNullException"><paramref name="presets"/> 为 <see langword="null"/>。</exception>
    public FileKeybindingStore(string filePath, KeybindingPresetCatalog presets, ILogger? logger = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        ArgumentNullException.ThrowIfNull(presets);
        _filePath = filePath;
        _presets = presets;
        _logger = logger ?? LogHub.For(typeof(FileKeybindingStore));
        FilePath = filePath;
    }

    /// <summary>快捷键文件的完整路径。</summary>
    public string FilePath { get; }

    /// <inheritdoc />
    public KeybindingStoreLoadResult Load()
    {
        if (Directory.Exists(_filePath))
        {
            return Fail("快捷键存储路径被目录占用，无法读取。", null, semanticInvalid: false);
        }

        if (!File.Exists(_filePath))
        {
            return KeybindingStoreLoadResult.Loaded(new KeybindingStoreSnapshot(
                KeybindingPresetCatalog.DefaultPresetId,
                new Dictionary<string, IReadOnlyDictionary<string, StoredUserBinding>>(StringComparer.Ordinal)));
        }

        string text;
        try
        {
            text = File.ReadAllText(_filePath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or System.Security.SecurityException)
        {
            return Fail($"读取快捷键存储失败：{ex.Message}", ex, semanticInvalid: false);
        }

        TomlTable table;
        try
        {
            table = TomlSerializer.Deserialize<TomlTable>(text) ?? new TomlTable();
        }
        catch (Exception ex)
        {
            return Fail($"快捷键存储不是合法 TOML：{ex.Message}", ex, semanticInvalid: false);
        }

        if (!table.TryGetValue("version", out object? versionValue) || versionValue is not long version)
        {
            return Fail("快捷键存储缺少有效的 version。", null, semanticInvalid: false);
        }

        if (version != CurrentSchemaVersion)
        {
            return Fail($"不支持的快捷键存储版本：{version}。", null, semanticInvalid: false);
        }

        if (!table.TryGetValue("current_preset", out object? presetValue)
            || presetValue is not string currentPreset
            || string.IsNullOrWhiteSpace(currentPreset)
            || !_presets.Contains(currentPreset))
        {
            return Fail("快捷键存储的 current_preset 缺失或不是已知预设。", null, semanticInvalid: true);
        }

        var overridesByPreset = new Dictionary<string, IReadOnlyDictionary<string, StoredUserBinding>>(StringComparer.Ordinal);
        if (table.TryGetValue("overrides", out object? overridesValue)
            && overridesValue is not null)
        {
            if (!TryEnumerateOverrideTables(overridesValue, out List<TomlTable>? tables))
            {
                return Fail("快捷键存储的 overrides 必须是表数组。", null, semanticInvalid: true);
            }

            var seenCommands = new HashSet<(string Preset, string Command)>();
            var seenChords = new HashSet<(string Preset, KeybindingScope Scope, KeyCombination Shortcut)>();
            foreach (TomlTable overrideTable in tables!)
            {
                if (!TryParseOverride(overrideTable, out StoredUserBinding? binding, out string? error))
                {
                    return Fail(error!, null, semanticInvalid: true);
                }

                if (!seenCommands.Add((binding!.PresetId, binding.CommandId)))
                {
                    return Fail(
                        $"快捷键存储存在重复覆盖记录：{binding.PresetId}/{binding.CommandId}。",
                        null,
                        semanticInvalid: true);
                }

                if (binding.Status == StoredBindingStatus.Bound
                    && !seenChords.Add((binding.PresetId, binding.Scope, binding.Shortcut!.Value)))
                {
                    return Fail(
                        $"快捷键存储同一预设同一范围存在重复 Chord 的用户覆盖：{binding.PresetId}/{binding.Scope}。",
                        null,
                        semanticInvalid: true);
                }

                if (!overridesByPreset.TryGetValue(binding.PresetId, out IReadOnlyDictionary<string, StoredUserBinding>? map))
                {
                    var created = new Dictionary<string, StoredUserBinding>(StringComparer.Ordinal);
                    overridesByPreset.Add(binding.PresetId, created);
                    map = created;
                }

                ((Dictionary<string, StoredUserBinding>)map).Add(binding.CommandId, binding);
            }
        }

        return KeybindingStoreLoadResult.Loaded(new KeybindingStoreSnapshot(currentPreset, overridesByPreset));
    }

    /// <inheritdoc />
    public void Save(KeybindingStoreSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        try
        {
            TomlTable root = BuildToml(snapshot);
            string text = TomlSerializer.Serialize(root);
            WriteAtomically(text);
        }
        catch (KeybindingStoreException)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "LYRE-KEY-006 快捷键存储写入失败：{FilePath}。", _filePath);
            throw new KeybindingStoreException($"写盘失败：{_filePath}。", "LYRE-KEY-006", ex);
        }
    }

    private static TomlTable BuildToml(KeybindingStoreSnapshot snapshot)
    {
        var root = new TomlTable
        {
            ["version"] = CurrentSchemaVersion,
            ["current_preset"] = snapshot.CurrentPresetId,
        };
        var overrides = new TomlTableArray();

        foreach (string presetId in snapshot.OverridesByPreset.Keys.OrderBy(key => key, StringComparer.Ordinal))
        {
            IReadOnlyDictionary<string, StoredUserBinding> map = snapshot.OverridesByPreset[presetId];
            foreach (StoredUserBinding binding in map.Values.OrderBy(item => item.CommandId, StringComparer.Ordinal))
            {
                var row = new TomlTable
                {
                    ["preset"] = binding.PresetId,
                    ["command_id"] = binding.CommandId,
                    ["status"] = binding.Status == StoredBindingStatus.Bound ? "Bound" : "Unbound",
                    ["scope"] = binding.Scope.ToString(),
                };

                if (binding.Status == StoredBindingStatus.Bound)
                {
                    KeyCombination shortcut = binding.Shortcut
                        ?? throw new KeybindingStoreException("快捷键 Bound 覆盖缺少组合键。", "LYRE-KEY-006");
                    row["key"] = shortcut.Key.ToString();
                    row["modifiers"] = CreateModifiersArray(shortcut.Modifiers);
                }

                overrides.Add(row);
            }
        }

        root["overrides"] = overrides;
        return root;
    }

    private static TomlArray CreateModifiersArray(ModifierKeys modifiers)
    {
        var array = new TomlArray();
        if (modifiers.HasFlag(ModifierKeys.Control))
        {
            array.Add(nameof(ModifierKeys.Control));
        }

        if (modifiers.HasFlag(ModifierKeys.Shift))
        {
            array.Add(nameof(ModifierKeys.Shift));
        }

        if (modifiers.HasFlag(ModifierKeys.Alt))
        {
            array.Add(nameof(ModifierKeys.Alt));
        }

        if (modifiers.HasFlag(ModifierKeys.Windows))
        {
            array.Add(nameof(ModifierKeys.Windows));
        }

        return array;
    }

    private void WriteAtomically(string text)
    {
        string? directory = Path.GetDirectoryName(_filePath);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        string tempPath = _filePath + ".tmp-" + Guid.NewGuid().ToString("N");
        try
        {
            byte[] bytes = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false).GetBytes(text);
            using (var stream = new FileStream(tempPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                stream.Write(bytes, 0, bytes.Length);
                stream.Flush(flushToDisk: true);
            }

            File.Move(tempPath, _filePath, overwrite: true);
        }
        finally
        {
            try
            {
                if (File.Exists(tempPath))
                {
                    File.Delete(tempPath);
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
            }
        }
    }

    private static bool TryEnumerateOverrideTables(object value, out List<TomlTable>? tables)
    {
        if (value is TomlTableArray tableArray)
        {
            tables = [.. tableArray];
            return true;
        }

        if (value is TomlArray array)
        {
            var items = new List<TomlTable>(array.Count);
            foreach (object? item in array)
            {
                if (item is not TomlTable table)
                {
                    tables = null;
                    return false;
                }

                items.Add(table);
            }

            tables = items;
            return true;
        }

        tables = null;
        return false;
    }

    private bool TryParseOverride(TomlTable table, out StoredUserBinding? binding, out string? error)
    {
        binding = null;
        error = null;

        if (!TryGetNonBlankString(table, "preset", out string presetId))
        {
            error = "快捷键覆盖记录的 preset 缺失或为空白。";
            return false;
        }

        if (!_presets.Contains(presetId))
        {
            error = $"快捷键覆盖记录引用了未知预设：{presetId}。";
            return false;
        }

        if (!TryGetNonBlankString(table, "command_id", out string commandId))
        {
            error = "快捷键覆盖记录的 command_id 缺失或为空白。";
            return false;
        }

        if (!table.TryGetValue("status", out object? statusValue)
            || statusValue is not string statusText
            || !TryParseStatus(statusText, out StoredBindingStatus status))
        {
            error = $"快捷键覆盖记录的状态非法：{commandId}。";
            return false;
        }

        if (!table.TryGetValue("scope", out object? scopeValue)
            || scopeValue is not string scopeText
            || !TryParseScope(scopeText, out KeybindingScope scope))
        {
            error = $"快捷键覆盖记录的 scope 非法：{commandId}。";
            return false;
        }

        KeyCombination? shortcut = null;
        if (status == StoredBindingStatus.Bound)
        {
            if (!table.TryGetValue("key", out object? keyValue)
                || keyValue is not string keyText
                || !TryParseKey(keyText, out KeyCode key))
            {
                error = $"快捷键覆盖记录的 key 非法：{commandId}。";
                return false;
            }

            if (!table.TryGetValue("modifiers", out object? modifiersValue)
                || !TryParseModifiers(modifiersValue, out ModifierKeys modifiers))
            {
                error = $"快捷键覆盖记录的 modifiers 非法：{commandId}。";
                return false;
            }

            shortcut = new KeyCombination(key, modifiers);
        }

        binding = new StoredUserBinding(presetId, commandId, shortcut, scope, status);
        return true;
    }

    private static bool TryGetNonBlankString(TomlTable table, string key, out string value)
    {
        if (table.TryGetValue(key, out object? raw) && raw is string text && !string.IsNullOrWhiteSpace(text))
        {
            value = text;
            return true;
        }

        value = string.Empty;
        return false;
    }

    private static bool TryParseStatus(string text, out StoredBindingStatus status)
    {
        if (string.Equals(text, nameof(StoredBindingStatus.Bound), StringComparison.OrdinalIgnoreCase))
        {
            status = StoredBindingStatus.Bound;
            return true;
        }

        if (string.Equals(text, nameof(StoredBindingStatus.Unbound), StringComparison.OrdinalIgnoreCase))
        {
            status = StoredBindingStatus.Unbound;
            return true;
        }

        status = default;
        return false;
    }

    private static bool TryParseScope(string text, out KeybindingScope scope)
    {
        if (Enum.TryParse(text, ignoreCase: false, out scope)
            && Enum.IsDefined(scope)
            && string.Equals(Enum.GetName(scope), text, StringComparison.Ordinal))
        {
            return true;
        }

        scope = default;
        return false;
    }

    private static bool TryParseKey(string text, out KeyCode key)
    {
        if (Enum.TryParse(text, ignoreCase: false, out key)
            && Enum.IsDefined(key)
            && key != KeyCode.None
            && string.Equals(Enum.GetName(key), text, StringComparison.Ordinal))
        {
            return true;
        }

        key = default;
        return false;
    }

    private static bool TryParseModifiers(object value, out ModifierKeys modifiers)
    {
        if (value is string text)
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                modifiers = ModifierKeys.None;
                return false;
            }

            return TryParseModifierNames(text.Split(',', StringSplitOptions.TrimEntries), out modifiers);
        }

        if (value is TomlArray array)
        {
            var names = new List<string>(array.Count);
            foreach (object? item in array)
            {
                if (item is not string name)
                {
                    modifiers = ModifierKeys.None;
                    return false;
                }

                names.Add(name);
            }

            return TryParseModifierNames(names, out modifiers);
        }

        modifiers = ModifierKeys.None;
        return false;
    }

    private static bool TryParseModifierNames(IEnumerable<string> names, out ModifierKeys modifiers)
    {
        ModifierKeys result = ModifierKeys.None;
        bool sawNone = false;
        foreach (string rawName in names)
        {
            string name = rawName.Trim();
            switch (name)
            {
                case nameof(ModifierKeys.None):
                    sawNone = true;
                    break;
                case nameof(ModifierKeys.Control):
                    result |= ModifierKeys.Control;
                    break;
                case nameof(ModifierKeys.Shift):
                    result |= ModifierKeys.Shift;
                    break;
                case nameof(ModifierKeys.Alt):
                    result |= ModifierKeys.Alt;
                    break;
                case nameof(ModifierKeys.Windows):
                    result |= ModifierKeys.Windows;
                    break;
                case nameof(ModifierKeys.All):
                    result |= ModifierKeys.All;
                    break;
                default:
                    modifiers = ModifierKeys.None;
                    return false;
            }
        }

        if (sawNone && result != ModifierKeys.None)
        {
            modifiers = ModifierKeys.None;
            return false;
        }

        modifiers = result;
        return true;
    }

    private KeybindingStoreLoadResult Fail(string message, Exception? exception, bool semanticInvalid)
    {
        string? backupPath = TryCreateBackup();
        string codes = semanticInvalid ? "LYRE-KEY-005 LYRE-KEY-008" : "LYRE-KEY-005";
        if (exception is not null)
        {
            _logger.LogError(exception, "{Codes} {Message}", codes, message);
        }
        else
        {
            _logger.LogWarning("{Codes} {Message}", codes, message);
        }

        return KeybindingStoreLoadResult.Failed("LYRE-KEY-005", backupPath, message);
    }

    private string? TryCreateBackup()
    {
        try
        {
            if (!File.Exists(_filePath))
            {
                return null;
            }

            string backupPath = _filePath + ".backup-" + Guid.NewGuid().ToString("N");
            File.Copy(_filePath, backupPath, overwrite: false);
            return backupPath;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or System.Security.SecurityException)
        {
            _logger.LogWarning(ex, "LYRE-KEY-005 无法备份快捷键文件：{FilePath}，原文件保持只读。", _filePath);
            return null;
        }
    }
}
