namespace ImageLyre.Contracts.Commands;

/// <summary>命令展示文本的本地化回退：标题、分类与描述按各自资源键优先、非本地化文本兜底的顺序解析。</summary>
/// <remarks>
/// <para>
/// 回退链分别为 <c>TitleKey → DisplayName</c>、<c>CategoryKey → Category</c> 与 <c>DescriptionKey → Description</c>；
/// 资源键为空、本地化服务未命中或返回空白时继续尝试回退文本，回退文本也为空白时返回 <see langword="false"/>，绝不把资源键当作返回值。
/// </para>
/// <para>
/// 本类不依赖界面类型、不缓存解析结果、不改变命令描述符；缺翻译诊断由传入的 <see cref="ILocalizationService.TryGet"/> 记录，
/// 因此一次解析只产生该服务口径下的一次诊断。
/// </para>
/// </remarks>
public static class CommandDisplayText
{
    /// <summary>解析命令标题：优先本地化 <c>TitleKey</c>，缺失时回退 <c>DisplayName</c>。</summary>
    /// <param name="localization">本地化服务，不可为 <see langword="null"/>。</param>
    /// <param name="descriptor">命令描述符，不可为 <see langword="null"/>。</param>
    /// <param name="text">可展示的标题；解析失败时为 <see cref="string.Empty"/>。</param>
    /// <returns>取得非空白标题时为 <see langword="true"/>；标题键与回退文本均不可用时为 <see langword="false"/>。</returns>
    /// <exception cref="ArgumentNullException"><paramref name="localization"/> 或 <paramref name="descriptor"/> 为 <see langword="null"/>。</exception>
    /// <remarks>
    /// 标题键为空白时不查询本地化服务；本地化服务返回空白文本时继续使用 <c>DisplayName</c>。本方法不返回资源键，
    /// 也不决定界面布局或隐藏策略，消费者据返回值决定是否展示该命令标题。
    /// </remarks>
    public static bool TryResolveTitle(ILocalizationService localization, CommandDescriptor descriptor, out string text)
    {
        ArgumentNullException.ThrowIfNull(localization);
        ArgumentNullException.ThrowIfNull(descriptor);

        return TryResolve(localization, descriptor.TitleKey, descriptor.DisplayName, out text);
    }

    /// <summary>解析命令分类：优先本地化 <c>CategoryKey</c>，缺失时回退 <c>Category</c>。</summary>
    /// <param name="localization">本地化服务，不可为 <see langword="null"/>。</param>
    /// <param name="descriptor">命令描述符，不可为 <see langword="null"/>。</param>
    /// <param name="text">可展示的分类；解析失败时为 <see cref="string.Empty"/>。</param>
    /// <returns>取得非空白分类时为 <see langword="true"/>；分类键与回退文本均不可用时为 <see langword="false"/>。</returns>
    /// <exception cref="ArgumentNullException"><paramref name="localization"/> 或 <paramref name="descriptor"/> 为 <see langword="null"/>。</exception>
    /// <remarks>分类键为空白时不查询本地化服务；本地化服务返回空白文本时继续使用 <c>Category</c>，不回退到命令标题或显示名。</remarks>
    public static bool TryResolveCategory(ILocalizationService localization, CommandDescriptor descriptor, out string text)
    {
        ArgumentNullException.ThrowIfNull(localization);
        ArgumentNullException.ThrowIfNull(descriptor);

        return TryResolve(localization, descriptor.CategoryKey, descriptor.Category, out text);
    }

    /// <summary>解析命令描述：优先本地化 <c>DescriptionKey</c>，缺失时回退 <c>Description</c>。</summary>
    /// <param name="localization">本地化服务，不可为 <see langword="null"/>。</param>
    /// <param name="descriptor">命令描述符，不可为 <see langword="null"/>。</param>
    /// <param name="text">可展示的描述；解析失败时为 <see cref="string.Empty"/>。</param>
    /// <returns>取得非空白描述时为 <see langword="true"/>；描述键与回退文本均不可用时为 <see langword="false"/>。</returns>
    /// <exception cref="ArgumentNullException"><paramref name="localization"/> 或 <paramref name="descriptor"/> 为 <see langword="null"/>。</exception>
    /// <remarks>描述键为空白时不查询本地化服务；本地化服务返回空白文本时继续使用 <c>Description</c>，不用 <c>DisplayName</c> 充当描述。</remarks>
    public static bool TryResolveDescription(ILocalizationService localization, CommandDescriptor descriptor, out string text)
    {
        ArgumentNullException.ThrowIfNull(localization);
        ArgumentNullException.ThrowIfNull(descriptor);

        return TryResolve(localization, descriptor.DescriptionKey, descriptor.Description, out text);
    }

    /// <summary>按键优先、回退文本其次的顺序解析，空白文本视为不可用。</summary>
    private static bool TryResolve(ILocalizationService localization, string? key, string? fallback, out string text)
    {
        if (!string.IsNullOrWhiteSpace(key)
            && localization.TryGet(key, out var localized)
            && !string.IsNullOrWhiteSpace(localized))
        {
            text = localized;
            return true;
        }

        if (!string.IsNullOrWhiteSpace(fallback))
        {
            text = fallback;
            return true;
        }

        text = string.Empty;
        return false;
    }
}
