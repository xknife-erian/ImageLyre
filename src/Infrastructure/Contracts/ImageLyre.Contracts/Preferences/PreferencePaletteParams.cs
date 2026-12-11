namespace ImageLyre.Contracts.Preferences;

/// <summary>首选项的选项板信息：是否进入选项板、标题与控件排布。</summary>
/// <param name="Key">首选项键。</param>
/// <param name="IsPaletteOriented">是否进入选项板；只有进入选项板的项才会被首选项界面列出。</param>
/// <param name="PaletteTitle">选项板标题，界面上显示的条目名。</param>
/// <remarks>
/// 本类型族只描述「用什么控件、标题是什么、边界是多少」，不含任何 UI 框架类型；界面层按运行时类型选择编辑器，
/// 认不出来时降级为只读文本。默认值里的数字是像素建议值，界面层可忽略。
/// </remarks>
public abstract record PreferencePaletteParams(PreferenceKey Key,
                                               bool IsPaletteOriented = false,
                                               string PaletteTitle = "");

/// <summary>不指定控件、也不进入选项板的默认选项板信息。</summary>
/// <param name="Key">首选项键。</param>
/// <param name="IsPaletteOriented">是否进入选项板。</param>
/// <param name="PaletteTitle">选项板标题。</param>
public record DefaultPreferencePaletteParams(PreferenceKey Key,
                                             bool IsPaletteOriented = false,
                                             string PaletteTitle = "")
    : PreferencePaletteParams(Key, IsPaletteOriented, PaletteTitle);

/// <summary>带统一排布参数的选项板信息，进入选项板且可指定内容宽度、标题宽度与排序。</summary>
/// <param name="Key">首选项键。</param>
/// <param name="PaletteTitle">选项板标题。</param>
/// <param name="ContentWidth">控件内容宽度建议值。</param>
/// <param name="TextWidth">标题宽度建议值。</param>
/// <param name="AlignmentOrientation">标题与控件的排布方向。</param>
/// <param name="Order">同组内的排序权重，小的在前。</param>
public record PreferencePaletteLayoutParams(PreferenceKey Key,
                                            string PaletteTitle = "",
                                            double ContentWidth = 180,
                                            double TextWidth = 165,
                                            AlignmentOrientation AlignmentOrientation = AlignmentOrientation.Horizontal,
                                            int Order = 0)
    : PreferencePaletteParams(Key, true, PaletteTitle);

/// <summary>布尔类型选项板信息，界面用开关或复选框编辑。</summary>
/// <param name="Key">首选项键。</param>
/// <param name="PaletteTitle">选项板标题。</param>
/// <param name="ContentWidth">控件内容宽度建议值。</param>
/// <param name="TextWidth">标题宽度建议值。</param>
/// <param name="AlignmentOrientation">标题与控件的排布方向。</param>
/// <param name="Order">同组内的排序权重，小的在前。</param>
public record BoolPreferencePaletteParams(PreferenceKey Key,
                                          string PaletteTitle,
                                          double ContentWidth = 180,
                                          double TextWidth = 165,
                                          AlignmentOrientation AlignmentOrientation = AlignmentOrientation.Horizontal,
                                          int Order = 0)
    : PreferencePaletteLayoutParams(Key, PaletteTitle, ContentWidth, TextWidth, AlignmentOrientation, Order);

/// <summary>数值类型选项板信息，界面用带边界与单位的数值输入框编辑。</summary>
/// <remarks>
/// <see cref="Digit"/> 是显示用的小数位数，不改变存储精度；<see cref="MinValue"/> 与 <see cref="MaxValue"/>
/// 只是界面约束，服务不做范围校验，越界值仍可写入。
/// </remarks>
public record NumericPreferencePaletteParams : PreferencePaletteLayoutParams
{
    /// <summary>创建一个数值类型选项板信息。</summary>
    /// <param name="Key">首选项键。</param>
    /// <param name="PaletteTitle">选项板标题。</param>
    /// <param name="digit">显示用的小数位数。</param>
    /// <param name="units">数值单位，可为空。</param>
    /// <param name="minValue">界面允许的最小值。</param>
    /// <param name="maxValue">界面允许的最大值。</param>
    /// <param name="contentWidth">控件内容宽度建议值。</param>
    /// <param name="textWidth">标题宽度建议值。</param>
    /// <param name="alignmentOrientation">标题与控件的排布方向。</param>
    /// <param name="Order">同组内的排序权重，小的在前。</param>
    public NumericPreferencePaletteParams(PreferenceKey Key,
                                          string PaletteTitle,
                                          ushort digit,
                                          string units = "",
                                          double minValue = -999999d,
                                          double maxValue = 999999d,
                                          double contentWidth = 180,
                                          double textWidth = 165,
                                          AlignmentOrientation alignmentOrientation = AlignmentOrientation.Horizontal,
                                          int Order = 0)
        : base(Key, PaletteTitle, contentWidth, textWidth, alignmentOrientation, Order)
    {
        Digit    = digit;
        Units    = units;
        MinValue = minValue;
        MaxValue = maxValue;
    }

    /// <summary>显示用的小数位数。</summary>
    public ushort Digit { get; init; }

    /// <summary>数值单位，可为空。</summary>
    public string Units { get; init; }

    /// <summary>界面允许的最大值。</summary>
    public double MaxValue { get; init; }

    /// <summary>界面允许的最小值。</summary>
    public double MinValue { get; init; }
}

/// <summary>文件夹路径类型选项板信息，界面用目录选择器编辑。</summary>
/// <param name="Key">首选项键。</param>
/// <param name="PaletteTitle">选项板标题。</param>
/// <param name="ContentWidth">控件内容宽度建议值。</param>
/// <param name="TextWidth">标题宽度建议值。</param>
/// <param name="AlignmentOrientation">标题与控件的排布方向。</param>
/// <param name="Order">同组内的排序权重，小的在前。</param>
public record PathPreferencePaletteParams(PreferenceKey Key,
                                          string PaletteTitle,
                                          double ContentWidth = 180,
                                          double TextWidth = 165,
                                          AlignmentOrientation AlignmentOrientation = AlignmentOrientation.Horizontal,
                                          int Order = 0)
    : PreferencePaletteLayoutParams(Key, PaletteTitle, ContentWidth, TextWidth, AlignmentOrientation, Order);

/// <summary>文件路径类型选项板信息，界面用文件选择器编辑。</summary>
/// <remarks><see cref="ExtensionName"/> 是文件对话框的过滤串，写法由界面层决定。</remarks>
public record FilePathPreferencePaletteParams : PreferencePaletteLayoutParams
{
    /// <summary>创建一个文件路径类型选项板信息。</summary>
    /// <param name="Key">首选项键。</param>
    /// <param name="PaletteTitle">选项板标题。</param>
    /// <param name="ExtensionName">文件对话框过滤串。</param>
    /// <param name="contentWidth">控件内容宽度建议值。</param>
    /// <param name="textWidth">标题宽度建议值。</param>
    /// <param name="alignmentOrientation">标题与控件的排布方向。</param>
    /// <param name="Order">同组内的排序权重，小的在前。</param>
    public FilePathPreferencePaletteParams(PreferenceKey Key,
                                           string PaletteTitle,
                                           string ExtensionName,
                                           double contentWidth = 180,
                                           double textWidth = 165,
                                           AlignmentOrientation alignmentOrientation = AlignmentOrientation.Horizontal,
                                           int Order = 0)
        : base(Key, PaletteTitle, contentWidth, textWidth, alignmentOrientation, Order)
    {
        this.ExtensionName = ExtensionName;
    }

    /// <summary>文件对话框过滤串。</summary>
    public string ExtensionName { get; init; }
}

/// <summary>字符串类型选项板信息，界面用单行文本框编辑。</summary>
/// <param name="Key">首选项键。</param>
/// <param name="PaletteTitle">选项板标题。</param>
/// <param name="ContentWidth">控件内容宽度建议值。</param>
/// <param name="TextWidth">标题宽度建议值。</param>
/// <param name="AlignmentOrientation">标题与控件的排布方向。</param>
/// <param name="Order">同组内的排序权重，小的在前。</param>
public record StringControlPreferencePaletteParams(PreferenceKey Key,
                                                   string PaletteTitle,
                                                   double ContentWidth = 180,
                                                   double TextWidth = 165,
                                                   AlignmentOrientation AlignmentOrientation = AlignmentOrientation.Horizontal,
                                                   int Order = 0)
    : PreferencePaletteLayoutParams(Key, PaletteTitle, ContentWidth, TextWidth, AlignmentOrientation, Order);

/// <summary>密码类型选项板信息，界面用掩码输入框编辑。</summary>
/// <remarks>
/// 首选项文件是明文 TOML，密码不得经本类型落盘：`app-preferences.toml` 只允许存放非敏感的显示偏好，
/// 真正的密码必须交给凭据服务（后续任务），本类型与它的编辑器只作为界面形状占位保留。
/// </remarks>
public record PasswordControlPreferencePaletteParams(PreferenceKey Key,
                                                     string PaletteTitle,
                                                     double ContentWidth = 180,
                                                     double TextWidth = 165,
                                                     AlignmentOrientation AlignmentOrientation = AlignmentOrientation.Horizontal,
                                                     int Order = 0)
    : PreferencePaletteLayoutParams(Key, PaletteTitle, ContentWidth, TextWidth, AlignmentOrientation, Order);

/// <summary>速度类型选项板信息，界面用带单位的数值输入框编辑。</summary>
/// <param name="Key">首选项键。</param>
/// <param name="PaletteTitle">选项板标题。</param>
/// <param name="ContentWidth">控件内容宽度建议值。</param>
/// <param name="TextWidth">标题宽度建议值。</param>
/// <param name="AlignmentOrientation">标题与控件的排布方向。</param>
/// <param name="Order">同组内的排序权重，小的在前。</param>
/// <param name="MinValue">界面允许的最小值。</param>
/// <param name="MaxValue">界面允许的最大值。</param>
/// <param name="Digit">显示用的小数位数。</param>
/// <remarks>
/// 照搬上游时 <paramref name="MinValue"/>、<paramref name="MaxValue"/> 与 <paramref name="Digit"/> 只进构造函数，
/// 没有落到本记录的属性上，因此界面取不到它们；这是移植前就存在的缺陷，本任务不修，只登记在服务插件 README。
/// </remarks>
public record SpeedPreferencePaletteParams(PreferenceKey Key,
                                           string PaletteTitle,
                                           double ContentWidth = 180,
                                           double TextWidth = 165,
                                           AlignmentOrientation AlignmentOrientation = AlignmentOrientation.Horizontal,
                                           int Order = 0,
                                           double MinValue = -999999d,
                                           double MaxValue = 999999d,
                                           ushort Digit = 2)
    : PreferencePaletteLayoutParams(Key, PaletteTitle, ContentWidth, TextWidth, AlignmentOrientation, Order);

/// <summary>候选项类型选项板信息，界面用下拉框编辑。</summary>
/// <remarks>
/// <see cref="CandidatesLoader"/> 返回的是任意对象，界面层按 <see cref="DisplayMemberPath"/> 取显示文本，
/// 按 <see cref="SelectedValuePath"/> 取要存进首选项的值；加载器在界面打开时才调用，不应有副作用。
/// </remarks>
public record CandidatePreferencePaletteParams : PreferencePaletteLayoutParams
{
    /// <summary>创建一个候选项类型选项板信息。</summary>
    /// <param name="Key">首选项键。</param>
    /// <param name="PaletteTitle">选项板标题。</param>
    /// <param name="CandidatesLoader">候选项加载器。</param>
    /// <param name="DisplayMemberPath">候选项里用于显示的字段名。</param>
    /// <param name="SelectionType">选中项的语义。</param>
    /// <param name="SelectedValuePath">选中项语义为 <see cref="SelectionType.SelectedValue"/> 时用于取值的字段名。</param>
    /// <param name="contentWidth">控件内容宽度建议值。</param>
    /// <param name="textWidth">标题宽度建议值。</param>
    /// <param name="alignmentOrientation">标题与控件的排布方向。</param>
    /// <param name="Order">同组内的排序权重，小的在前。</param>
    /// <exception cref="ArgumentException">选中项语义为 <see cref="SelectionType.SelectedValue"/> 却没有给字段名。</exception>
    public CandidatePreferencePaletteParams(PreferenceKey Key,
                                            string PaletteTitle,
                                            Func<IEnumerable<object>> CandidatesLoader,
                                            string DisplayMemberPath,
                                            SelectionType SelectionType,
                                            string SelectedValuePath = "",
                                            double contentWidth = 180,
                                            double textWidth = 165,
                                            AlignmentOrientation alignmentOrientation = AlignmentOrientation.Horizontal,
                                            int Order = 0)
        : base(Key, PaletteTitle, contentWidth, textWidth, alignmentOrientation, Order)
    {
        this.CandidatesLoader  = CandidatesLoader;
        this.DisplayMemberPath = DisplayMemberPath;
        this.SelectionType     = SelectionType;
        this.SelectedValuePath = SelectedValuePath;

        if (SelectionType == SelectionType.SelectedValue && string.IsNullOrEmpty(SelectedValuePath))
            throw new ArgumentException("若选中项类型为SelectedValue，则需要指定选中项的字段名称");
    }

    /// <summary>候选项加载器，在界面打开时调用。</summary>
    public Func<IEnumerable<object>> CandidatesLoader { get; init; }

    /// <summary>候选项里用于显示的字段名。</summary>
    public string DisplayMemberPath { get; init; }

    /// <summary>选中项的语义。</summary>
    public SelectionType SelectionType { get; init; }

    /// <summary>选中项语义为 <see cref="SelectionType.SelectedValue"/> 时用于取值的字段名。</summary>
    public string SelectedValuePath { get; init; }
}

/// <summary>候选项的选中语义，供界面组织下拉框数据源时使用。</summary>
public enum SelectionType
{
    /// <summary>按选中对象本身取值。</summary>
    SelectedItem,

    /// <summary>按选中对象的某个字段取值。</summary>
    SelectedValue,

    /// <summary>按选中项的下标取值。</summary>
    SelectedIndex,
}
