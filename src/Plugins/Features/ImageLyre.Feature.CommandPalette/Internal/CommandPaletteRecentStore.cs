using Cangming.Logs;
using ImageLyre.Contracts.Habits;
using Microsoft.Extensions.Logging;

namespace ImageLyre.Feature.CommandPalette.Internal;

/// <summary>命令面板最近命令的存储：按 CommandId 去重、最多十条，可选经 <see cref="IHabitService"/> 持久化。</summary>
/// <remarks>
/// 所有成员只允许在 UI 线程调用；服务缺席时只保留内存列表。读取、写入与刷盘失败只记录日志，不向调用方抛出，
/// 且内存列表照常更新。停止与释放后的续体通过 <see cref="Detach"/> 切断对习惯服务的引用，之后的调用安全无操作。</remarks>
internal sealed class CommandPaletteRecentStore
{
    private static readonly ILogger s_logger = LogHub.For(typeof(CommandPaletteRecentStore));

    /// <summary>最近命令的最大条目数。</summary>
    public const int MaxEntries = 10;

    /// <summary>最近命令在习惯服务里的键，对应 TOML 表 <c>[commandpalette.recent]</c>。</summary>
    public static HabitKey RecentKey { get; } = new("recent", "commandpalette");

    private readonly Lock _gate = new();
    private readonly List<string> _recent = [];
    private IHabitService? _habits;
    private bool _detached;

    /// <summary>创建最近命令存储。</summary>
    /// <param name="habits">可选的习惯服务；为 <see langword="null"/> 时只保留内存列表。</param>
    public CommandPaletteRecentStore(IHabitService? habits)
    {
        _habits = habits;
    }

    /// <summary>最近命令 Id 的只读副本，按最近使用倒序排列。</summary>
    public IReadOnlyList<string> Recent
    {
        get
        {
            lock (_gate)
                return _recent.ToArray();
        }
    }

    /// <summary>存储是否仍可读写；<see cref="Detach"/> 之后为 <see langword="false"/>。</summary>
    public bool IsActive
    {
        get
        {
            lock (_gate)
                return !_detached;
        }
    }

    /// <summary>从习惯服务读取最近命令；服务缺席时保留内存列表，读取失败时也保留内存列表。</summary>
    public void Reload()
    {
        lock (_gate)
        {
            if (_detached || _habits is null)
                return;

            string[]? values;
            try
            {
                values = _habits.GetValue(RecentKey, Array.Empty<string>());
            }
            catch (Exception ex)
            {
                s_logger.LogWarning(ex, "读取命令面板最近命令失败，保留内存列表。");
                return;
            }

            _recent.Clear();
            HashSet<string> seen = new(StringComparer.Ordinal);
            foreach (string value in values ?? [])
            {
                if (string.IsNullOrWhiteSpace(value)
                    || !seen.Add(value)
                    || _recent.Count >= MaxEntries)
                {
                    continue;
                }

                _recent.Add(value);
            }
        }
    }

    /// <summary>记录一次成功执行的命令：去重后插到最前并裁剪到十条，同时尝试写入习惯服务。</summary>
    /// <param name="commandId">成功执行的命令 Id。</param>
    public void Record(string commandId)
    {
        if (string.IsNullOrWhiteSpace(commandId))
            return;

        lock (_gate)
        {
            if (_detached)
                return;

            _recent.RemoveAll(existing => string.Equals(existing, commandId, StringComparison.Ordinal));
            _recent.Insert(0, commandId);
            if (_recent.Count > MaxEntries)
                _recent.RemoveRange(MaxEntries, _recent.Count - MaxEntries);

            if (_habits is null)
                return;

            try
            {
                _habits.RecordValue(RecentKey, _recent.ToArray());
            }
            catch (Exception ex)
            {
                s_logger.LogWarning(ex, "写入命令面板最近命令失败。");
            }
        }
    }

    /// <summary>请求习惯服务刷盘；服务缺席、已分离或刷盘失败时安全无操作。</summary>
    public void Flush()
    {
        lock (_gate)
        {
            if (_detached || _habits is null)
                return;

            try
            {
                _habits.Flush();
            }
            catch (Exception ex)
            {
                s_logger.LogWarning(ex, "刷盘命令面板最近命令失败。");
            }
        }
    }

    /// <summary>切断习惯服务引用并标记停止；之后所有读取、写入与刷盘安全无操作。</summary>
    public void Detach()
    {
        lock (_gate)
        {
            _detached = true;
            _habits = null;
        }
    }
}
