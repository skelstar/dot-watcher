using Microsoft.AspNetCore.Mvc;

namespace DotWatcher.Server.Controllers;

/// <summary>
/// The public side of a casual watch link: anyone holding the link can see one runner's current
/// position, and nothing else. No sign-in; the secret in the path is the whole credential. See
/// .ai/plans/casual-tracking.md.
/// </summary>
[ApiController]
public class WatchController(
    SessionStore store,
    WatchLinkLimiter limiter,
    WatchViewingTracker viewings,
    TimeProvider timeProvider) : ControllerBase
{
    /// <summary>Where the runner behind a watch link is now, by initials. 404 for a link that doesn't exist, was revoked or has expired.</summary>
    [HttpGet("/watch/{token}")]
    [ProducesResponseType(typeof(CasualWatchView), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status429TooManyRequests)]
    public IActionResult Get(string token)
    {
        // The response is a live position and must never be served from a cache.
        Response.Headers.CacheControl = "no-store";

        var key = HttpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown";
        string? runId = null;
        string? ownerUserId = null;
        var view = SessionStore.LooksLikeWatchToken(token)
            ? store.GetCasualWatchView(token, timeProvider.GetUtcNow(), out runId, out ownerUserId)
            : null;

        if (view is not null)
        {
            // "Someone watched", on the runner's line: one event per viewing, a run of polls from one
            // browser (see WatchViewingTracker). Polls after the run ended, or of a
            // trip link between runs, aren't watching it. Only a
            // hash of the browser id (or, without one, the IP) is kept.
            var viewer = Request.Headers.TryGetValue("X-Browser-Id", out var browserId) && !string.IsNullOrWhiteSpace(browserId)
                ? browserId.ToString()
                : "ip:" + key;
            var newViewing = view.Ended || runId is null ? null : viewings.Poll(runId, ActivityContext.ViewerKey(viewer), timeProvider.GetUtcNow());
            if (newViewing is null)
                HttpContext.SkipActivity();
            else
                HttpContext.SetActivity(userId: ownerUserId, runId: runId, dedupeKey: newViewing);
            return Ok(view);
        }

        if (limiter.IsLimited(key))
            return StatusCode(StatusCodes.Status429TooManyRequests, new { error = "Too many attempts. Try again later." });

        limiter.RecordMiss(key);
        return NotFound();
    }

    /// <summary>The GPX route the runner behind a watch link loaded, if any. 404 for a bad or revoked link, an ended run, or no route.</summary>
    [HttpGet("/watch/{token}/route")]
    [ProducesResponseType(typeof(string), StatusCodes.Status200OK, "application/gpx+xml")]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status429TooManyRequests)]
    public IActionResult GetRoute(string token)
    {
        Response.Headers.CacheControl = "no-store";

        var key = HttpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown";
        var gpx = SessionStore.LooksLikeWatchToken(token) ? store.GetCasualWatchRoute(token, timeProvider.GetUtcNow()) : null;
        if (gpx is not null)
            return Content(gpx, "application/gpx+xml");

        // A link with no route yet is a normal state, not a guess, so only a malformed or unknown
        // token counts towards the rate limit.
        if (!SessionStore.LooksLikeWatchToken(token) || store.GetCasualWatchView(token, timeProvider.GetUtcNow()) is null)
        {
            if (limiter.IsLimited(key))
                return StatusCode(StatusCodes.Status429TooManyRequests, new { error = "Too many attempts. Try again later." });
            limiter.RecordMiss(key);
        }
        return NotFound();
    }
}
