using ImageLyre.Contracts.Preferences;

namespace ImageLyre.Feature.Preference.Internal;

/// <summary>首选项窗口能渲染的编辑器种类。</summary>
internal enum PreferenceEditorKind
{
    /// <summary>只读文本：不支持的选项板类型或缺失选项板参数。</summary>
    ReadOnly,

    /// <summary>布尔复选框。</summary>
    Bool,

    /// <summary>数值输入框。</summary>
    Numeric,

    /// <summary>字符串输入框。</summary>
    Text,

    /// <summary>文件夹路径输入框。</summary>
    Path,

    /// <summary>文件路径输入框。</summary>
    FilePath,

    /// <summary>候选项下拉框。</summary>
    Candidate,
}

/// <summary>把选项板参数映射成编辑器种类。</summary>
/// <remarks>
/// 映射按运行时类型逐个精确匹配，不用继承链推断：<see cref="PreferencePaletteLayoutParams"/> 是
/// 所有具体布局参数的基类，按基类匹配会把裸布局参数与未知子类都误判成某种编辑器，
/// 而这些情况应当降级只读。未列出的类型一律返回 <see cref="PreferenceEditorKind.ReadOnly"/>，不抛异常。
/// </remarks>
internal static class PreferenceEditorKindResolver
{
    /// <summary>按运行时类型解析编辑器种类。</summary>
    /// <param name="paletteParams">选项板参数，可为 <see langword="null"/>。</param>
    /// <returns>编辑器种类；不认识的类型返回 <see cref="PreferenceEditorKind.ReadOnly"/>。</returns>
    public static PreferenceEditorKind Resolve(PreferencePaletteParams? paletteParams) =>
        paletteParams switch
        {
            BoolPreferencePaletteParams => PreferenceEditorKind.Bool,
            NumericPreferencePaletteParams => PreferenceEditorKind.Numeric,
            StringControlPreferencePaletteParams => PreferenceEditorKind.Text,
            FilePathPreferencePaletteParams => PreferenceEditorKind.FilePath,
            PathPreferencePaletteParams => PreferenceEditorKind.Path,
            CandidatePreferencePaletteParams => PreferenceEditorKind.Candidate,
            _ => PreferenceEditorKind.ReadOnly,
        };
}
