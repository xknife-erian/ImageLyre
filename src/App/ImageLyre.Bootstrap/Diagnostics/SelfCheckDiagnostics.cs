using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using ImageLyre.Bootstrap.Startup;
using ImageLyre.Contracts.Diagnostics;

namespace ImageLyre.Bootstrap.Diagnostics;

/// <summary>宿主共享自检实现：投影启动报告并读取宿主实际日志目录。</summary>
/// <remarks>
/// <para>
/// 服务只负责采集与有界读取，不注册 IoC、不写入报告文件；组合根负责注册并把实际日志目录、
/// 启动报告和启动关联信息传入。自检结果不进入治理诊断。
/// </para>
/// <para>
/// 实例把启动标识与首次采集的环境事实固定在构造期，多次采集只在 <see cref="SelfCheckSnapshot.CapturedAt"/>、
/// 启动耗时与文件系统结果上更新。
/// </para>
/// </remarks>
public sealed class SelfCheckDiagnostics : ISelfCheckDiagnostics
{
    private readonly StartupReport? _startupReport;
    private readonly SelfCheckDiagnosticsOptions _options;
    private readonly TimeProvider _timeProvider;
    private readonly string _launchId;
    private readonly string _appVersion;
    private readonly string _buildConfig;
    private readonly string? _buildHash;
    private readonly string? _gitCommit;
    private readonly string? _gitBranch;
    private readonly string? _gitUnavailableReason;
    private readonly string? _executablePath;
    private readonly DateTimeOffset? _processStartTime;
    private readonly int _processId;
    private readonly string _osDescription;
    private readonly string _runtimeVersion;
    private readonly string _processArchitecture;
    private readonly long _workingSetBytes;
    private readonly int _threadCount;
    private readonly string? _logDirectory;
    private readonly string? _logDirectoryUnavailableReason;
    private readonly string? _startupReportPath;

    /// <summary>创建自检服务。</summary>
    /// <param name="startupReport">启动报告；为 <see langword="null"/> 时快照标记启动报告不可用。</param>
    /// <param name="options">真实环境与关联信息，不得为 <see langword="null"/>。</param>
    /// <param name="timeProvider">时间来源；为 <see langword="null"/> 时使用系统时间。</param>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> 为 <see langword="null"/>。</exception>
    public SelfCheckDiagnostics(
        StartupReport? startupReport,
        SelfCheckDiagnosticsOptions options,
        TimeProvider? timeProvider = null)
    {
        ArgumentNullException.ThrowIfNull(options);

        _startupReport = startupReport;
        _options = options;
        _timeProvider = timeProvider ?? TimeProvider.System;
        _launchId = string.IsNullOrWhiteSpace(options.LaunchId)
            ? Guid.NewGuid().ToString("N")
            : options.LaunchId;
        _gitCommit = NullIfWhiteSpace(options.GitCommit);
        _gitBranch = NullIfWhiteSpace(options.GitBranch);
        _gitUnavailableReason = NullIfWhiteSpace(options.GitUnavailableReason);
        _logDirectory = NullIfWhiteSpace(options.LogDirectory);
        _logDirectoryUnavailableReason = NullIfWhiteSpace(options.LogDirectoryUnavailableReason);
        _startupReportPath = NullIfWhiteSpace(options.StartupReportPath);

        Assembly? entryAssembly = Assembly.GetEntryAssembly() ?? typeof(SelfCheckDiagnostics).Assembly;
        _appVersion = NullIfWhiteSpace(options.AppVersion)
            ?? entryAssembly.GetName().Version?.ToString()
            ?? "Unknown";
        _buildConfig = NullIfWhiteSpace(options.BuildConfig)
            ?? entryAssembly.GetCustomAttribute<AssemblyConfigurationAttribute>()?.Configuration
            ?? "Unknown";
        _executablePath = NullIfWhiteSpace(options.ExecutablePath) ?? NullIfWhiteSpace(Environment.ProcessPath);
        _buildHash = NullIfWhiteSpace(options.BuildHash) ?? TryComputeBuildHash(_executablePath);
        _processId = options.ProcessId ?? Environment.ProcessId;
        _osDescription = NullIfWhiteSpace(options.OperatingSystem) ?? RuntimeInformation.OSDescription;
        _runtimeVersion = NullIfWhiteSpace(options.RuntimeVersion) ?? RuntimeInformation.FrameworkDescription;
        _processArchitecture = NullIfWhiteSpace(options.ProcessArchitecture)
            ?? RuntimeInformation.ProcessArchitecture.ToString();

        Process? process = null;
        try
        {
            process = Process.GetCurrentProcess();
            _processStartTime = options.ProcessStartTime ?? ToUtcOffset(process.StartTime);
            _workingSetBytes = options.WorkingSetBytes ?? process.WorkingSet64;
            _threadCount = options.ThreadCount ?? process.Threads.Count;
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception
                                       or NotSupportedException or IOException)
        {
            _processStartTime = options.ProcessStartTime;
            _workingSetBytes = options.WorkingSetBytes ?? 0;
            _threadCount = options.ThreadCount ?? 0;
        }
        finally
        {
            process?.Dispose();
        }
    }

    /// <inheritdoc />
    public Task<SelfCheckSnapshot> CaptureAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var issues = new List<SelfCheckIssue>();
        var availability = new List<SelfCheckAvailability>();

        AddAvailability(availability, "Git",
            _gitCommit is not null || _gitBranch is not null,
            _gitUnavailableReason ?? "Git 信息未提供。");
        if (_gitCommit is null && _gitBranch is null)
            issues.Add(new SelfCheckIssue(SelfCheckDiagnosticCodes.FieldUnavailable, "Git 信息不可用。", "Git"));

        AddAvailability(availability, "BuildHash", _buildHash is not null, "构建哈希不可用。");
        if (_buildHash is null)
            issues.Add(new SelfCheckIssue(SelfCheckDiagnosticCodes.FieldUnavailable, "构建哈希不可用。", "BuildHash"));

        AddAvailability(availability, "ExecutablePath", _executablePath is not null, "可执行文件路径不可用。");
        if (_executablePath is null)
            issues.Add(new SelfCheckIssue(
                SelfCheckDiagnosticCodes.FieldUnavailable,
                "可执行文件路径不可用。",
                "ExecutablePath"));

        AddAvailability(availability, "ProcessStartTime", _processStartTime is not null, "进程启动时间不可用。");
        if (_processStartTime is null)
            issues.Add(new SelfCheckIssue(
                SelfCheckDiagnosticCodes.FieldUnavailable,
                "进程启动时间不可用。",
                "ProcessStartTime"));

        if (string.IsNullOrWhiteSpace(_options.SessionId))
        {
            availability.Add(_options.WelcomeSessionAssociated
                ? new SelfCheckAvailability(
                    "WelcomeSession",
                    SelfCheckAvailabilityState.Unavailable,
                    "Welcome 会话已关联但缺少会话标识。")
                : new SelfCheckAvailability(
                    "WelcomeSession",
                    SelfCheckAvailabilityState.NotApplicable,
                    "非 Welcome 会话启动。"));
        }
        else
        {
            availability.Add(new SelfCheckAvailability(
                "WelcomeSession",
                SelfCheckAvailabilityState.Available));
        }

        SelfCheckAvailability logAvailability;
        string? recentLogFile = null;
        if (_logDirectory is null)
        {
            logAvailability = new SelfCheckAvailability(
                "LogDirectory",
                SelfCheckAvailabilityState.Unavailable,
                _logDirectoryUnavailableReason ?? "宿主未提供实际日志目录。");
            availability.Add(logAvailability);
            issues.Add(new SelfCheckIssue(
                SelfCheckDiagnosticCodes.LogUnavailable,
                logAvailability.Reason ?? "日志目录不可用。",
                "LogDirectory"));
        }
        else if (!Directory.Exists(_logDirectory))
        {
            availability.Add(new SelfCheckAvailability(
                "LogDirectory",
                SelfCheckAvailabilityState.Available));
            availability.Add(new SelfCheckAvailability(
                "RecentLogFile",
                SelfCheckAvailabilityState.Unavailable,
                "实际日志目录不存在。"));
            issues.Add(new SelfCheckIssue(
                SelfCheckDiagnosticCodes.LogUnavailable,
                "实际日志目录不存在。",
                "LogDirectory"));
        }
        else
        {
            availability.Add(new SelfCheckAvailability(
                "LogDirectory",
                SelfCheckAvailabilityState.Available));
            (recentLogFile, string? findError) = TryFindRecentLogFile(_logDirectory);
            if (findError is not null)
            {
                availability.Add(new SelfCheckAvailability(
                    "RecentLogFile",
                    SelfCheckAvailabilityState.Unavailable,
                    findError));
                issues.Add(new SelfCheckIssue(
                    SelfCheckDiagnosticCodes.LogUnavailable,
                    findError,
                    "RecentLogFile"));
            }
            else if (recentLogFile is null)
            {
                availability.Add(new SelfCheckAvailability(
                    "RecentLogFile",
                    SelfCheckAvailabilityState.Unavailable,
                    "实际日志目录中尚无日志文件。"));
            }
            else
            {
                availability.Add(new SelfCheckAvailability(
                    "RecentLogFile",
                    SelfCheckAvailabilityState.Available));
            }
        }

        List<StartupStepSnapshot> steps = [];
        if (_startupReport is null)
        {
            availability.Add(new SelfCheckAvailability(
                "StartupReport",
                SelfCheckAvailabilityState.Unavailable,
                "启动报告不可用。"));
            issues.Add(new SelfCheckIssue(
                SelfCheckDiagnosticCodes.StartupReportUnavailable,
                "启动报告不可用。",
                "StartupReport"));
        }
        else
        {
            availability.Add(new SelfCheckAvailability(
                "StartupReport",
                SelfCheckAvailabilityState.Available));
            foreach (StepRecord record in _startupReport.Records)
            {
                cancellationToken.ThrowIfCancellationRequested();
                steps.Add(new StartupStepSnapshot(
                    record.Id,
                    record.Group,
                    record.Phase.ToString(),
                    record.Outcome.ToString(),
                    record.Elapsed.TotalMilliseconds,
                    record.ErrorType,
                    record.RolledBack,
                    record.Diagnostics?.Select(diagnostic =>
                        new StartupStepDiagnostic(diagnostic.Module, diagnostic.Message)).ToArray() ?? []));
            }
        }

        return Task.FromResult(new SelfCheckSnapshot
        {
            SchemaVersion = SelfCheckSchema.Version,
            CapturedAt = _timeProvider.GetUtcNow(),
            LaunchId = _launchId,
            SessionId = NullIfWhiteSpace(_options.SessionId),
            WelcomeSessionAssociated = _options.WelcomeSessionAssociated,
            AppVersion = _appVersion,
            BuildConfig = _buildConfig,
            BuildHash = _buildHash,
            GitCommit = _gitCommit,
            GitBranch = _gitBranch,
            OsDescription = _osDescription,
            RuntimeVersion = _runtimeVersion,
            ProcessArchitecture = _processArchitecture,
            ProcessId = _processId,
            ProcessStartTime = _processStartTime,
            ExecutablePath = _executablePath,
            ModeSwitches = SelfCheckReportFormatter.FilterModeSwitches(_options.RawArguments),
            StartupSteps = steps,
            StartupElapsedMs = _options.StartupElapsedMs ?? StartupTiming.MillisecondsSinceProcessEntry(),
            WorkingSetBytes = _workingSetBytes,
            ThreadCount = _threadCount,
            LogDirectory = _logDirectory,
            RecentLogFile = recentLogFile,
            StartupReportPath = _startupReportPath,
            Issues = issues,
            Availability = availability,
        });
    }

    /// <summary>计算当前进程可执行文件的构建哈希，供组合根与自检快照使用同一来源。</summary>
    /// <param name="executablePath">可执行文件路径；为 <see langword="null"/> 时读取当前进程路径。</param>
    /// <returns>文件存在且可读时为小写 SHA-256；否则为 <see langword="null"/>。</returns>
    /// <remarks>
    /// 组合根可以先调用本方法把哈希写入 <see cref="SelfCheckDiagnosticsOptions.BuildHash"/>，避免启动载荷与
    /// <see cref="SelfCheckDiagnostics"/> 各自计算时出现空值或口径差异；无法读取时仍返回 <see langword="null"/>，
    /// 由快照的可用性与问题列表标明原因。
    /// </remarks>
    public static string? ComputeBuildHash(string? executablePath = null) =>
        TryComputeBuildHash(NullIfWhiteSpace(executablePath) ?? NullIfWhiteSpace(Environment.ProcessPath));

    /// <inheritdoc />
    public async Task<LogTailResult> ReadRecentLogAsync(
        int maxLines,
        int maxBytes,
        CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(maxLines);
        ArgumentOutOfRangeException.ThrowIfNegative(maxBytes);
        cancellationToken.ThrowIfCancellationRequested();

        if (_logDirectory is null)
        {
            return UnavailableLog(
                _logDirectoryUnavailableReason ?? "宿主未提供实际日志目录。");
        }

        if (!Directory.Exists(_logDirectory))
        {
            return UnavailableLog("实际日志目录不存在。");
        }

        (string? logFile, string? findError) = TryFindRecentLogFile(_logDirectory);
        if (findError is not null)
            return UnavailableLog(findError);
        if (logFile is null)
            return UnavailableLog("实际日志目录中尚无日志文件。");

        try
        {
            await using var stream = new FileStream(
                logFile,
                new FileStreamOptions
                {
                    Mode = FileMode.Open,
                    Access = FileAccess.Read,
                    Share = FileShare.ReadWrite | FileShare.Delete,
                    Options = FileOptions.Asynchronous | FileOptions.SequentialScan,
                });
            long length = stream.Length;
            if (length == 0)
                return new LogTailResult(true, logFile, 0, [], false, null, null);

            bool truncated = length > maxBytes;
            long bytesToRead = Math.Min(length, maxBytes);
            byte[] buffer = new byte[(int)bytesToRead];
            if (bytesToRead > 0)
            {
                stream.Seek(length - bytesToRead, SeekOrigin.Begin);
                int totalRead = 0;
                while (totalRead < buffer.Length)
                {
                    int read = await stream.ReadAsync(
                        buffer.AsMemory(totalRead, buffer.Length - totalRead),
                        cancellationToken).ConfigureAwait(false);
                    if (read == 0)
                        break;

                    totalRead += read;
                }

                string text = Encoding.UTF8.GetString(buffer, 0, totalRead);
                if (truncated)
                {
                    int firstLineBreak = text.IndexOf('\n');
                    text = firstLineBreak >= 0 ? text[(firstLineBreak + 1)..] : string.Empty;
                }

                List<string> lines = text
                    .Split('\n')
                    .Select(line => line.TrimEnd('\r'))
                    .ToList();
                if (lines.Count > 0 && lines[^1].Length == 0)
                    lines.RemoveAt(lines.Count - 1);
                if (lines.Count > maxLines)
                {
                    lines = lines.Skip(lines.Count - maxLines).ToList();
                    truncated = true;
                }

                return new LogTailResult(
                    true,
                    logFile,
                    totalRead,
                    lines,
                    truncated,
                    truncated ? SelfCheckDiagnosticCodes.LogUnavailable : null,
                    truncated ? "日志尾已按行数或字节上限截断。" : null);
            }

            return new LogTailResult(
                true,
                logFile,
                0,
                [],
                truncated,
                truncated ? SelfCheckDiagnosticCodes.LogUnavailable : null,
                truncated ? "日志尾已按字节上限截断。" : null);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new LogTailResult(
                false,
                logFile,
                0,
                [],
                false,
                SelfCheckDiagnosticCodes.LogUnavailable,
                $"读取实际日志文件失败：{ex.Message}");
        }
    }

    private static void AddAvailability(
        List<SelfCheckAvailability> availability,
        string field,
        bool isAvailable,
        string unavailableReason)
    {
        availability.Add(isAvailable
            ? new SelfCheckAvailability(field, SelfCheckAvailabilityState.Available)
            : new SelfCheckAvailability(field, SelfCheckAvailabilityState.Unavailable, unavailableReason));
    }

    private static string? NullIfWhiteSpace(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value;

    private static DateTimeOffset ToUtcOffset(DateTime value) =>
        new(DateTime.SpecifyKind(value, DateTimeKind.Local).ToUniversalTime());

    private static string? TryComputeBuildHash(string? executablePath)
    {
        if (executablePath is null || !File.Exists(executablePath))
            return null;

        try
        {
            using var stream = new FileStream(
                executablePath,
                FileMode.Open,
                FileAccess.Read,
                FileShare.ReadWrite | FileShare.Delete);
            return Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            return null;
        }
    }

    private static (string? LogFile, string? Error) TryFindRecentLogFile(string logDirectory)
    {
        try
        {
            var candidates = new List<FileInfo>();
            foreach (string path in Directory.EnumerateFiles(logDirectory))
            {
                string extension = Path.GetExtension(path);
                if (!string.Equals(extension, ".csv", StringComparison.OrdinalIgnoreCase) &&
                    !string.Equals(extension, ".log", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                candidates.Add(new FileInfo(path));
            }

            if (candidates.Count == 0)
                return (null, null);

            FileInfo newest = candidates
                .OrderByDescending(file => file.LastWriteTimeUtc)
                .ThenByDescending(file => file.FullName, StringComparer.Ordinal)
                .First();
            return (newest.FullName, null);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or DirectoryNotFoundException)
        {
            return (null, $"枚举实际日志目录失败：{ex.Message}");
        }
    }

    private static LogTailResult UnavailableLog(string reason) =>
        new(
            false,
            null,
            0,
            [],
            false,
            SelfCheckDiagnosticCodes.LogUnavailable,
            reason);
}
