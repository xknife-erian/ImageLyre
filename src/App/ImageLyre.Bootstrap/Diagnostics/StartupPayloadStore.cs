using System.Text.Json;
using ImageLyre.Contracts.Diagnostics;

namespace ImageLyre.Bootstrap.Diagnostics;

/// <summary>启动载荷读取结果。</summary>
/// <param name="Success">是否成功读取并校验 schema。</param>
/// <param name="Payload">读取到的载荷；失败时为 <see langword="null"/>。</param>
/// <param name="ErrorCode">失败时的封闭诊断码。</param>
/// <param name="Reason">失败原因。</param>
public sealed record StartupPayloadReadResult(
    bool Success,
    StartupPayload? Payload,
    string? ErrorCode,
    string? Reason);

/// <summary>启动载荷写入结果。</summary>
/// <param name="Success">是否成功原子写出。</param>
/// <param name="FilePath">固定文件路径。</param>
/// <param name="ErrorCode">失败时的封闭诊断码，取 <c>LYRE-SELF-005</c>。</param>
/// <param name="Reason">失败原因。</param>
public sealed record StartupPayloadWriteResult(
    bool Success,
    string? FilePath,
    string? ErrorCode,
    string? Reason);

/// <summary>固定 <c>startup-last.json</c> 的原子写入器与读取器。</summary>
/// <remarks>
/// <para>
/// 文件位于宿主状态目录，默认 <c>%LOCALAPPDATA%\\ImageLyre\\startup-last.json</c>，状态目录可由组合根注入。
/// 写入先落同目录临时文件再原子替换，失败返回结果而不抛出；读取校验 <c>lyre.startup/v1</c>。
/// </para>
/// <para>
/// 本类不计算日志目录、不写日志；实际日志目录与回退原因由调用方放进载荷。
/// </para>
/// </remarks>
public sealed class StartupPayloadStore
{
    private static readonly JsonSerializerOptions s_jsonOptions = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
    };

    /// <summary>固定文件名。</summary>
    public const string FileName = "startup-last.json";

    /// <summary>创建存储；状态目录为 <see langword="null"/> 或空白时使用默认状态目录。</summary>
    /// <param name="stateDirectory">宿主状态目录，可由测试注入。</param>
    public StartupPayloadStore(string? stateDirectory = null)
    {
        StateDirectory = string.IsNullOrWhiteSpace(stateDirectory)
            ? DefaultStateDirectory
            : stateDirectory;
    }

    /// <summary>默认宿主状态目录。</summary>
    public static string DefaultStateDirectory =>
        Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "ImageLyre");

    /// <summary>实际使用的宿主状态目录。</summary>
    public string StateDirectory { get; }

    /// <summary>固定载荷文件的完整路径。</summary>
    public string FilePath => Path.Combine(StateDirectory, FileName);

    /// <summary>读取固定启动载荷。</summary>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>读取结果；缺失、损坏或 schema 不匹配时返回失败结果。</returns>
    public async Task<StartupPayloadReadResult> ReadAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            if (!File.Exists(FilePath))
                return Failure("启动载荷不存在。");

            byte[] bytes = await File.ReadAllBytesAsync(FilePath, cancellationToken).ConfigureAwait(false);
            StartupPayload? payload = JsonSerializer.Deserialize<StartupPayload>(bytes, s_jsonOptions);
            if (payload is null)
                return Failure("启动载荷为空。");
            if (!string.Equals(payload.Schema, StartupPayloadSchema.Version, StringComparison.Ordinal))
                return Failure($"启动载荷 schema 不是 {StartupPayloadSchema.Version}。");

            return new StartupPayloadReadResult(true, payload, null, null);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException
                                       or NotSupportedException)
        {
            return Failure($"读取启动载荷失败：{ex.Message}");
        }
    }

    /// <summary>原子写入固定启动载荷。</summary>
    /// <param name="payload">启动载荷，不得为 <see langword="null"/>。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>写入结果；目录不可写、临时文件写入或替换失败时返回失败结果。</returns>
    public async Task<StartupPayloadWriteResult> WriteAsync(
        StartupPayload payload,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(payload);
        cancellationToken.ThrowIfCancellationRequested();

        string? temporaryPath = null;
        try
        {
            Directory.CreateDirectory(StateDirectory);
            temporaryPath = Path.Combine(
                StateDirectory,
                $"{FileName}.{Guid.NewGuid():N}.tmp");
            byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(payload, s_jsonOptions);
            await using (var stream = new FileStream(
                             temporaryPath,
                             FileMode.CreateNew,
                             FileAccess.Write,
                             FileShare.None,
                             4096,
                             FileOptions.Asynchronous | FileOptions.WriteThrough))
            {
                await stream.WriteAsync(bytes, cancellationToken).ConfigureAwait(false);
                await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
                stream.Flush(flushToDisk: true);
            }

            File.Move(temporaryPath, FilePath, overwrite: true);
            temporaryPath = null;
            return new StartupPayloadWriteResult(true, FilePath, null, null);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            return new StartupPayloadWriteResult(
                false,
                FilePath,
                SelfCheckDiagnosticCodes.ReportWriteFailed,
                $"写出启动载荷失败：{ex.Message}");
        }
        finally
        {
            if (temporaryPath is not null)
            {
                try
                {
                    File.Delete(temporaryPath);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    // 临时文件清理失败不覆盖原始错误。
                }
            }
        }
    }

    private static StartupPayloadReadResult Failure(string reason) =>
        new(false, null, SelfCheckDiagnosticCodes.StartupReportUnavailable, reason);
}
