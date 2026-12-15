using ImageLyre.Contracts.Preferences;

namespace ImageLyre.Feature.Preference.Internal;

/// <summary>验收示例清单：覆盖六种编辑器与一条只读降级项，分组为「示例」与「示例/子分组」。</summary>
/// <remarks>
/// 只由 <see cref="PreferenceFeature"/> 在 <c>LYRE_PREFERENCES_DEMO=1</c> 时暴露给首选项服务；
/// 记录内容与默认值是固定夹具，不代表任何产品设置。
/// </remarks>
// ponytail: 验收示例清单；真实插件清单落地后删除，见 PreferenceDemoOptions 的说明。
internal sealed class PreferenceDemoManifest : BaseModulePreference
{
    private static readonly string[] s_nestedGroupNames = ["示例", "子分组"];

    /// <inheritdoc />
    public override string[] GroupNames => ["示例"];

    /// <summary>布尔示例项。</summary>
    public DefaultPreferenceRecord DemoSwitch =>
        CreateRecord("demoSwitch", false, new BoolPreferencePaletteParams(KeyOf("demoSwitch"), "演示开关", Order: 10));

    /// <summary>数值示例项，0 到 100 的整数。</summary>
    public DefaultPreferenceRecord DemoCount =>
        CreateRecord("demoCount",
                     4,
                     new NumericPreferencePaletteParams(KeyOf("demoCount"), "演示数值", 0, "个",
                                                        minValue: 0, maxValue: 100, Order: 20));

    /// <summary>字符串示例项。</summary>
    public DefaultPreferenceRecord DemoText =>
        CreateRecord("demoText",
                     "示例文本",
                     new StringControlPreferencePaletteParams(KeyOf("demoText"), "演示文本", Order: 30));

    /// <summary>文件夹路径示例项。</summary>
    public DefaultPreferenceRecord DemoFolder =>
        CreateRecord("demoFolder", "", new PathPreferencePaletteParams(KeyOf("demoFolder"), "演示文件夹", Order: 40));

    /// <summary>文件路径示例项。</summary>
    public DefaultPreferenceRecord DemoFile =>
        CreateRecord("demoFile",
                     "",
                     new FilePathPreferencePaletteParams(KeyOf("demoFile"), "演示文件", "*.toml", Order: 50));

    /// <summary>候选项示例项，存选中项的 <c>Value</c> 字段。</summary>
    public DefaultPreferenceRecord DemoChoice =>
        CreateRecord("demoChoice",
                     "beta",
                     new CandidatePreferencePaletteParams(
                         KeyOf("demoChoice"),
                         "演示候选项",
                         () => new object[]
                         {
                             new PreferenceDemoChoice("甲", "alpha"),
                             new PreferenceDemoChoice("乙", "beta"),
                         },
                         nameof(PreferenceDemoChoice.Label),
                         SelectionType.SelectedValue,
                         nameof(PreferenceDemoChoice.Value),
                         Order: 60));

    /// <summary>速度示例项；没有速度编辑器，用来演示只读降级。</summary>
    public DefaultPreferenceRecord DemoSpeed =>
        CreateRecord("demoSpeed", 1.5, new SpeedPreferencePaletteParams(KeyOf("demoSpeed"), "演示速度", Order: 70));

    /// <summary>子分组下的示例项，用来演示树的两级结构。</summary>
    public DefaultPreferenceRecord NestedSwitch
    {
        get
        {
            var key = new PreferenceKey("nestedSwitch", s_nestedGroupNames);

            return CreateRecord(key, false, new BoolPreferencePaletteParams(key, "子分组开关", Order: 10));
        }
    }

    private PreferenceKey KeyOf(string key) => new(key, GroupNames);
}

/// <summary>候选项示例项的候选项：显示 <see cref="Label"/>，存 <see cref="Value"/>。</summary>
internal sealed record PreferenceDemoChoice(string Label, string Value);
