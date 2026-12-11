using System.Diagnostics.CodeAnalysis;

namespace ImageLyre.Contracts.Preferences;

/// <summary>一条默认首选项记录：默认值加上可选的来源信息与选项板信息。</summary>
/// <param name="PreferenceKey">首选项键。</param>
/// <param name="DefaultValue">首选项默认值，不可为 <see langword="null"/>。</param>
/// <param name="ForceResetToDefaultValue">是否在注册时丢弃已保存值、强制使用默认值。</param>
/// <param name="PreferenceSource">首选项来源信息；为空时服务补一个空来源。</param>
/// <param name="PreferencePalette">首选项选项板信息；为空时服务补一个不进入选项板的默认项。</param>
public record DefaultPreferenceRecord(PreferenceKey PreferenceKey,
                                      [NotNull] object DefaultValue,
                                      bool ForceResetToDefaultValue = false,
                                      PreferenceSourceParams? PreferenceSource = null,
                                      PreferencePaletteParams? PreferencePalette = null);
