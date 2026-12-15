using ImageLyre.Contracts.Preferences;

namespace ImageLyre.Contracts.Habits;

/// <summary>用户习惯服务：记录软件自动产生的隐式状态（窗口几何、面板宽度、MRU 等），在内存里聚合，由调用方显式刷盘。</summary>
/// <remarks>
/// <para>
/// 习惯与首选项是两份数据：首选项由插件声明默认记录、有选项板与更新事件，习惯没有清单、没有默认值也没有事件；
/// 本契约复用 <see cref="PreferenceKey"/> 只为复用分组路径与 TOML 分组形状，两份数据落在不同的文件里。
/// </para>
/// <para>
/// 线程与生命周期：实现不保证线程安全，调用方须串行调用（壳在 UI 线程读写）；实例由习惯服务插件创建并在
/// 插件释放时刷盘，调用方不得在释放之后继续使用。
/// </para>
/// <para>
/// 异常隔离：缺键与类型不符不抛异常，按默认值或 <see langword="false"/> 返回；<see cref="Flush"/> 与
/// <see cref="Reset"/> 的读写失败只记日志、不向调用方抛，内存值保留；空或非法键在构造
/// <see cref="PreferenceKey"/> 时已经抛出 <see cref="ArgumentException"/>，服务对 <see langword="null"/> 键
/// 抛 <see cref="ArgumentNullException"/>。
/// </para>
/// </remarks>
public interface IHabitService
{
    /// <summary>读取一个习惯值；键不存在或存储类型与目标类型不符时返回默认值。</summary>
    /// <typeparam name="T">目标类型，支持 bool、sbyte/byte/short/ushort/int/uint/long、float/double/decimal、string、枚举与 string[]。</typeparam>
    /// <param name="key">习惯键，不可为 <see langword="null"/>。</param>
    /// <param name="defaultValue">读取不到时返回的默认值。</param>
    /// <returns>命中且类型相符时为存储值，否则为 <paramref name="defaultValue"/>。</returns>
    /// <exception cref="ArgumentNullException"><paramref name="key"/> 为 <see langword="null"/>。</exception>
    /// <remarks>本方法只读内存，不触碰磁盘；类型判定按 TOML 的存储形态逐类精确匹配，整数不会跨类转成浮点。</remarks>
    T GetValue<T>(PreferenceKey key, T defaultValue);

    /// <summary>尝试读取一个习惯值。</summary>
    /// <typeparam name="T">目标类型，支持范围同 <see cref="GetValue{T}"/>。</typeparam>
    /// <param name="key">习惯键，不可为 <see langword="null"/>。</param>
    /// <param name="value">命中时为存储值；未命中或类型不符时为 <c>default(T)</c>。</param>
    /// <returns>键存在且存储值能按 <typeparamref name="T"/> 解释时为 <see langword="true"/>。</returns>
    /// <exception cref="ArgumentNullException"><paramref name="key"/> 为 <see langword="null"/>。</exception>
    bool TryGetValue<T>(PreferenceKey key, out T value);

    /// <summary>记录一个习惯值：只写内存并标记待刷盘，直到调用 <see cref="Flush"/> 才触碰磁盘。</summary>
    /// <typeparam name="T">值类型，支持 bool、sbyte/byte/short/ushort/int/uint/long、float/double/decimal、string、枚举与 string[]。</typeparam>
    /// <param name="key">习惯键，不可为 <see langword="null"/>。</param>
    /// <param name="value">新值，不可为 <see langword="null"/>。</param>
    /// <exception cref="ArgumentNullException"><paramref name="key"/> 或 <paramref name="value"/> 为 <see langword="null"/>。</exception>
    /// <exception cref="NotSupportedException"><typeparamref name="T"/> 不在支持范围内，或整数超出自 TOML 有符号 64 位整数的范围。</exception>
    /// <remarks>
    /// 覆盖同名键，不改动文件或内存里其他键。枚举存成员名、string[] 存字符串数组、整数存有符号 64 位整数
    /// （ulong 超出 TOML 整数范围，不支持）、float/double/decimal 存浮点，因此跨进程读取时按同一形态解释。
    /// </remarks>
    void RecordValue<T>(PreferenceKey key, T value);

    /// <summary>把内存里的习惯写回文件。</summary>
    /// <remarks>
    /// 没有待刷盘改动时直接返回；有改动时写同目录临时文件后原子替换目标文件。读写失败只记日志、不抛异常，
    /// 内存值保留且仍标记为待刷盘，下一次 <see cref="Flush"/> 会重试。文件不存在且没有改动时不创建文件。
    /// </remarks>
    void Flush();

    /// <summary>清空内存里的全部习惯，并把文件改写为空文件。</summary>
    /// <remarks>
    /// 固定写空文件而不是删除文件，便于调用方确认清空已经落盘。写文件失败只记日志、不抛异常；
    /// 内存已清空不回滚，下次 <see cref="Flush"/> 会重试写空文件。文件不存在时也会创建空文件。
    /// </remarks>
    void Reset();
}
