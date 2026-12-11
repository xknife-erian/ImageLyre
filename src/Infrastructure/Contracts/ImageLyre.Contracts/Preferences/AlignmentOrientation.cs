using System.ComponentModel.DataAnnotations;

namespace ImageLyre.Contracts.Preferences;

/// <summary>首选项控件的排布方向。</summary>
/// <remarks>
/// 取值只描述「标题与控件横排还是竖排」，具体像素由界面层决定；本枚举带 <see cref="DisplayAttribute"/>，
/// 供界面层直接取本地化前的显示名，因此它不含任何 UI 框架类型。
/// </remarks>
public enum AlignmentOrientation
{
    /// <summary>横向：标题与控件左右排布。</summary>
    [Display(Name = "横向")]
    Horizontal,

    /// <summary>纵向：标题与控件上下排布。</summary>
    [Display(Name = "纵向")]
    Vertical,
}
