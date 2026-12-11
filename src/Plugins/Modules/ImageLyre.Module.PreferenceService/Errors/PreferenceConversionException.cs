namespace ImageLyre.Module.PreferenceService.Errors;

/// <summary>首选项值与可存储表示之间的转换失败。</summary>
/// <remarks>
/// <para>
/// 本类型是 <see cref="InvalidOperationException"/> 的子类：对契约消费方而言「转换失败」与「键不存在」同属
/// 「当前状态下取不到这个值」，按 <see cref="InvalidOperationException"/> 一并捕获即可；需要区分时再捕本类型。
/// </para>
/// <para>
/// 抛出点有两处：把任意对象写成 TOML 值时遇到不支持的类型，以及把 TOML 值反解成目标类型时失败；
/// 已保存值反解失败属可恢复情形，服务记警告并回落默认值，不向外抛。
/// </para>
/// </remarks>
public sealed class PreferenceConversionException : InvalidOperationException
{
    /// <summary>用一条说明创建异常。</summary>
    /// <param name="message">异常说明。</param>
    public PreferenceConversionException(string message) : base(message)
    {
    }

    /// <summary>用一条说明与内层异常创建异常。</summary>
    /// <param name="message">异常说明。</param>
    /// <param name="innerException">导致转换失败的原始异常。</param>
    public PreferenceConversionException(string message, Exception innerException) : base(message, innerException)
    {
    }
}
