using ImageLyre.Bootstrap.Welcome;

namespace ImageLyre.App.Startup;

/// <summary>从进程参数中剥离 Welcome 的会话与 splash 进程 Id，其余参数原样交给 StartupOptions。</summary>
/// <remarks>
/// Welcome 只在自己拉起 App 时附加这两个参数；调试直连不带它们。参数非法时仍剥离，避免 `--session` 落到
/// <see cref="StartupOptions"/> 的严格白名单里被误判为桌面参数错误。
/// </remarks>
internal sealed record WelcomeLaunchArguments(
    string[] Remaining,
    Guid? Session,
    int? SplashPid)
{
    /// <summary>解析进程参数并移除 Welcome 专用项。</summary>
    /// <param name="args">原始进程参数，不得为 <see langword="null"/>。</param>
    /// <returns>剩余参数、会话与 splash 进程 Id。</returns>
    public static WelcomeLaunchArguments Parse(string[] args)
    {
        ArgumentNullException.ThrowIfNull(args);

        var remaining = new List<string>(args.Length);
        Guid? session = null;
        int? splashPid = null;

        for (int index = 0; index < args.Length; index++)
        {
            if (string.Equals(args[index], WelcomeProtocol.SessionOption, StringComparison.Ordinal))
            {
                if (index + 1 < args.Length && Guid.TryParse(args[index + 1], out Guid parsedSession))
                    session = parsedSession;

                index++;
                continue;
            }

            if (string.Equals(args[index], WelcomeProtocol.SplashPidOption, StringComparison.Ordinal))
            {
                if (index + 1 < args.Length &&
                    int.TryParse(args[index + 1], out int parsedPid) &&
                    parsedPid > 0)
                {
                    splashPid = parsedPid;
                }

                index++;
                continue;
            }

            remaining.Add(args[index]);
        }

        return new WelcomeLaunchArguments([.. remaining], session, splashPid);
    }
}
