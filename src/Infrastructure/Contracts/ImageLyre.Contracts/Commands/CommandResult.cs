namespace ImageLyre.Contracts.Commands;

/// <summary>一次命令执行的结果分类与载荷。</summary>
/// <remarks>
/// <para>
/// 结果分类决定反馈路径：调用方令牌引起的取消表现为抛出的 <see cref="OperationCanceledException"/>，不走本类型；
/// 用户发起的取消使用 <see cref="Canceled"/>，不按错误弹窗；内部超时使用 <see cref="TimedOut"/>，按失败反馈展示原因与重试提示；
/// 其他内部取消或失败使用 <see cref="Failed"/>。失败、取消与超时消息是执行时刻的当前语言文本，语言切换后不重算。
/// </para>
/// <para>
/// 本记录不可变；用工厂方法构造时成功、取消、超时三个终态标志互斥。异常详情只进日志，不作为消息文本透出给用户。
/// </para>
/// </remarks>
public sealed record CommandResult
{
    /// <summary>命令是否成功完成。</summary>
    public bool IsSuccess { get; init; }

    /// <summary>命令是否因用户主动取消而结束。</summary>
    public bool IsCanceled { get; init; }

    /// <summary>命令是否因内部超时而结束。</summary>
    public bool IsTimedOut { get; init; }

    /// <summary>成功时的返回值；无返回值或非成功结果时为 <see langword="null"/>。</summary>
    public object? ReturnValue { get; init; }

    /// <summary>失败、取消或超时的原因消息；成功时为 <see langword="null"/>。</summary>
    public string? ErrorMessage { get; init; }

    /// <summary>构造一个成功结果。</summary>
    /// <param name="returnValue">成功时回传的值，可为 <see langword="null"/>。</param>
    /// <returns>只有 <see cref="IsSuccess"/> 为真的结果。</returns>
    public static CommandResult Success(object? returnValue = null) => new() { IsSuccess = true, ReturnValue = returnValue };

    /// <summary>构造一个失败结果。</summary>
    /// <param name="errorMessage">失败原因，原样存入 <see cref="ErrorMessage"/>，工厂不校验空串。</param>
    /// <returns>三个终态标志全为假、只带错误消息的结果。</returns>
    public static CommandResult Failed(string errorMessage) => new() { ErrorMessage = errorMessage };

    /// <summary>构造一个用户主动取消的结果。</summary>
    /// <param name="message">可选原因，原样存入 <see cref="ErrorMessage"/>；为 <see langword="null"/> 时表示没有附加说明。</param>
    /// <returns>只有 <see cref="IsCanceled"/> 为真的结果。</returns>
    public static CommandResult Canceled(string? message = null) => new() { IsCanceled = true, ErrorMessage = message };

    /// <summary>构造一个内部超时的结果。</summary>
    /// <param name="message">超时原因，原样存入 <see cref="ErrorMessage"/>。</param>
    /// <returns>只有 <see cref="IsTimedOut"/> 为真的结果。</returns>
    public static CommandResult TimedOut(string message) => new() { IsTimedOut = true, ErrorMessage = message };
}
