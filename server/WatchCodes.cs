using Microsoft.AspNetCore.Mvc;

namespace DotWatcher.Server;

/// <summary>
/// Refusals for a race's two codes (see .ai/plans/scan-and-run.md, step 3): its join code can't be used to watch and
/// its watch code can't be used to join. The reasons let a phone or the web page say what to do instead.
/// </summary>
public static class SessionCodeRefusal
{
    public static ObjectResult JoinCodeCantWatch() => new(new
    {
        error = "This code is for joining. To watch, ask a runner for the watch link.",
        reason = "join_code",
    })
    { StatusCode = StatusCodes.Status403Forbidden };

    public static ObjectResult WatchCodeCantJoin() => new(new
    {
        error = "This code is for watching. To join, use the code on the race poster.",
        reason = "watch_code",
    })
    { StatusCode = StatusCodes.Status403Forbidden };
}
