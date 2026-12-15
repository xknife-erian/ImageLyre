namespace ImageLyre.Feature.Preference;

/// <summary>验收示例清单的开关。</summary>
/// <remarks>
/// 示例记录只为让首选项窗口在没有真实插件清单时有可演示的编辑器内容，产品默认不出现：
/// 只有环境变量 <c>LYRE_PREFERENCES_DEMO</c> 的值恰好为 <c>1</c> 时才启用。
/// </remarks>
// ponytail: 验收示例开关；PLAN-0007 T06 E 的真实示例 manifest 落地后，连同 PreferenceDemoManifest 一起删除。
internal static class PreferenceDemoOptions
{
    /// <summary>控制示例清单的环境变量名。</summary>
    public const string EnvironmentVariable = "LYRE_PREFERENCES_DEMO";

    /// <summary>判断给定的环境变量值是否启用示例清单。</summary>
    /// <param name="rawValue">环境变量值，可为 <see langword="null"/>。</param>
    /// <returns>值恰好为 <c>1</c> 时返回 <see langword="true"/>。</returns>
    public static bool IsEnabled(string? rawValue) => string.Equals(rawValue, "1", StringComparison.Ordinal);

    /// <summary>从进程环境变量读取示例清单开关。</summary>
    /// <returns>环境变量值为 <c>1</c> 时返回 <see langword="true"/>。</returns>
    public static bool IsEnabledFromEnvironment() =>
        IsEnabled(Environment.GetEnvironmentVariable(EnvironmentVariable));
}
