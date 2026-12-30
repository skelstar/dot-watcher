using Microsoft.AspNetCore.Mvc;

namespace DotWatcher.Server.Controllers;

/// <summary>
/// Casual tracking: start tracking without creating or joining a session. Crew see you by name,
/// others nearby as anonymous dots. See .ai/plans/casual-tracking.md.
/// </summary>
[ApiController]
public class CasualController(
    SessionStore store,
    UserTokenAuth userAuth,
    TimeProvider timeProvider,
    FeatureFlags features) : ControllerBase
{
    /// <summary>
    /// Starts the caller's casual run (or continues the one they have) and returns the session id to
    /// post positions to with POST /location. Safe to call on every launch.
    /// </summary>
    [HttpPost("/casual/start")]
    [ProducesResponseType(typeof(CasualStartResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public IActionResult Start()
    {
        if (Gate(out var user) is { } denied)
            return denied;

        var started = store.StartCasualRun(user.UserId, timeProvider.GetUtcNow());
        // Start is called again to continue a run; the dedupe key keeps that to one event per run.
        HttpContext.SetActivity(runId: started.RunId, dedupeKey: started.RunId);
        return Ok(started);
    }

    /// <summary>Ends the caller's casual run. They leave everyone's map at once. Safe to repeat.</summary>
    [HttpPost("/casual/stop")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public IActionResult Stop()
    {
        if (Gate(out var user) is { } denied)
            return denied;

        var now = timeProvider.GetUtcNow();
        if (store.StopCasualRun(user.UserId, now) is { } stopped)
            HttpContext.SetActivity(
                runId: stopped.RunId,
                dedupeKey: stopped.RunId,
                detail: new { durationSeconds = (int)Math.Round((now - stopped.StartedAt).TotalSeconds) });
        else
            HttpContext.SkipActivity();
        return NoContent();
    }

    /// <summary>
    /// Who the caller can see: themselves and their crew by name, plus, only while the caller is out
    /// themselves, anonymous dots within 5 km of where the server last placed them. Someone not
    /// tracking (just watching) gets their crew only; the caller cannot supply a position to look
    /// around, so the map can't be scanned for strangers.
    /// </summary>
    [HttpGet("/casual/live")]
    [ProducesResponseType(typeof(CasualLiveResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public IActionResult GetLive()
    {
        if (Gate(out var user) is { } denied)
            return denied;

        var account = store.GetCasualAccount(user.UserId);
        var now = timeProvider.GetUtcNow();
        var live = store.GetCasualLive(
            user.UserId,
            account.VisibleToNonCrew,
            account.VisibleToCrew,
            self: null,
            now,
            viewerIsGuest: user.IsGuest,
            viewerSeesBots: features.ForUser(user.UserId).Contains(Features.SeeBots));
        return Ok(live with { Alerts = store.WaitingAlertCount(user.UserId, now) });
    }

    /// <summary>
    /// Makes a secret link that lets someone with no account watch the caller on the web. Each call makes a new
    /// link. Without <paramref name="days"/> it is for the current run and stops working when the run ends; 409 when
    /// the caller isn't out. With <paramref name="days"/> (3, 7 or 14) it is a trip link: it shows every run until
    /// it expires, and can be made when not out; 409 when the caller has too many already.
    /// </summary>
    [HttpPost("/casual/watch-link")]
    [ProducesResponseType(typeof(CasualWatchLinkResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public IActionResult CreateWatchLink([FromQuery] int? days = null)
    {
        if (Gate(out var user) is { } denied)
            return denied;

        if (days is { } tripDays)
        {
            if (!SessionStore.TripLinkDays.Contains(tripDays))
                return BadRequest(new { error = $"A trip link lasts {string.Join(", ", SessionStore.TripLinkDays)} days." });

            var link = store.CreateTripLink(user.UserId, tripDays, timeProvider.GetUtcNow(), out var openRunId);
            if (link is null)
                return Conflict(new { error = $"You already have {SessionStore.MaxTripLinks} trip links. Turn off links to make a new one." });
            HttpContext.SetActivity(runId: openRunId, detail: new { days = tripDays });
            return Ok(link);
        }

        var token = store.CreateCasualWatchLink(user.UserId, timeProvider.GetUtcNow(), out var runId);
        HttpContext.SetActivity(runId: runId);
        return token is null
            ? Conflict(new { error = "Start tracking before sharing a link." })
            : Ok(new CasualWatchLinkResponse(token, $"/watch/{token}"));
    }

    /// <summary>The caller's trip links that still work, for showing that one is on. The links themselves aren't returned.</summary>
    [HttpGet("/casual/watch-links")]
    [ProducesResponseType(typeof(IReadOnlyList<TripLink>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public IActionResult GetTripLinks()
    {
        if (Gate(out var user) is { } denied)
            return denied;

        return Ok(store.GetTripLinks(user.UserId, timeProvider.GetUtcNow()));
    }

    /// <summary>Ends every watch link for the caller's current run, and all their trip links, now. Safe to repeat.</summary>
    [HttpDelete("/casual/watch-link")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public IActionResult RevokeWatchLinks()
    {
        if (Gate(out var user) is { } denied)
            return denied;

        store.RevokeCasualWatchLinks(user.UserId);
        return NoContent();
    }

    /// <summary>
    /// Sets the GPX route for the caller's current run (raw XML in the body), replacing any they have.
    /// The caller, their crew and anyone with a watch link then see it on the map. It is deleted when the run ends.
    /// When the caller organises a group (other than Organiser only) it is also saved as the group's route, which
    /// members see until it is removed or the group ends. 409 when the caller isn't out; 400 for an invalid or oversized body.
    /// </summary>
    [HttpPost("/casual/route")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> SetRoute()
    {
        if (Gate(out var user) is { } denied)
            return denied;

        using var reader = new StreamReader(Request.Body);
        var content = await reader.ReadToEndAsync();
        if (string.IsNullOrWhiteSpace(content) || content.Length > SessionStore.CasualRouteMaxLength)
            return BadRequest(new { error = "Invalid GPX route." });

        if (store.SaveGoRoute(user.UserId, content, timeProvider.GetUtcNow()) is not { } runId)
            return Conflict(new { error = "Start tracking before adding a route." });

        HttpContext.SetActivity(runId: runId);
        return NoContent();
    }

    /// <summary>Removes the route from the caller's current run and from any group they organise. Safe to repeat.</summary>
    [HttpDelete("/casual/route")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public IActionResult DeleteRoute()
    {
        if (Gate(out var user) is { } denied)
            return denied;

        var (removed, runId) = store.DeleteGoRoute(user.UserId, timeProvider.GetUtcNow());
        if (runId is not null)
            HttpContext.SetActivity(runId: runId);
        else if (!removed)
            HttpContext.SkipActivity();
        return NoContent();
    }

    /// <summary>
    /// The GPX route for an id listed in GET /casual/live's <c>routes</c>: a run's, or a group's. 404 unless it
    /// is in the caller's own list right now.
    /// </summary>
    [HttpGet("/casual/runs/{runId}/route")]
    [ProducesResponseType(typeof(string), StatusCodes.Status200OK, "application/gpx+xml")]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public IActionResult GetRoute(string runId)
    {
        if (Gate(out var user) is { } denied)
            return denied;

        var gpx = store.GetCasualRouteForViewer(
            user.UserId, runId, store.GetCasualAccount(user.UserId), timeProvider.GetUtcNow());
        return gpx is null ? NotFound() : Content(gpx, "application/gpx+xml");
    }

    /// <summary>
    /// Drops a message pin for the caller, who must be out. In a group it is the group's: only people in it
    /// see it (in GET /casual/live's <c>pins</c>). Otherwise crew see it, unless they are in a group, as does
    /// anyone with a watch link while the run lasts. It outlasts the
    /// run, and is deleted once neither the caller nor anyone in their crew or groups has been tracking for
    /// 30 minutes.
    /// 403 without the "map-pins" feature. 409 when the caller isn't out or already has the most pins
    /// allowed; 400 for a bad position or message.
    /// </summary>
    [HttpPost("/casual/pins")]
    [ProducesResponseType(typeof(MapMessagePin), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public IActionResult CreatePin([FromBody] CreateMapPinRequest? request)
    {
        if (Gate(out var user) is { } denied)
            return denied;

        if (!features.ForUser(user.UserId).Contains(Features.MapPins))
            return StatusCode(StatusCodes.Status403Forbidden);

        var (message, error) = MapPinRules.Validate(request);
        if (message is null)
            return BadRequest(new { error });

        var result = store.CreateCasualPin(user.UserId, request!.Latitude!.Value, request.Longitude!.Value, message, timeProvider.GetUtcNow());
        // Puts the pin on its run, so marking the run as test covers it.
        HttpContext.SetActivity(runId: result.RunId);
        return result.Outcome switch
        {
            MapPinCreateOutcome.Created => Ok(result.Pin),
            MapPinCreateOutcome.OutOfPins => Conflict(new { error = "You have no pins left. Delete one to drop another." }),
            MapPinCreateOutcome.Full => Conflict(new { error = $"This group already has {MapPinRules.MaxPinsPerSession} pins." }),
            _ => Conflict(new { error = "Start tracking before dropping a pin." }),
        };
    }

    /// <summary>Deletes one of the caller's pins, whether or not they are out. 404 when they have no such pin.</summary>
    [HttpDelete("/casual/pins/{pinId}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public IActionResult DeletePin(string pinId)
    {
        if (Gate(out var user) is { } denied)
            return denied;

        return store.DeleteCasualPin(user.UserId, pinId) ? NoContent() : NotFound();
    }

    /// <summary>
    /// Gets who can see the caller: people who aren't in their crew (off by default), and their crew
    /// (on by default).
    /// </summary>
    [HttpGet("/me/casual/settings")]
    [ProducesResponseType(typeof(CasualSettings), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public IActionResult GetSettings()
    {
        if (Gate(out var user) is { } denied)
            return denied;

        return Ok(SettingsFor(user.UserId));
    }

    private CasualSettings SettingsFor(string userId)
    {
        var account = store.GetCasualAccount(userId);
        return new CasualSettings(account.VisibleToNonCrew, account.HideStartArea, account.VisibleToCrew);
    }

    /// <summary>
    /// Sets whether people who aren't in the caller's crew can see them, whether they stay hidden
    /// from non-crew until 300 m from where the run began (on by default; crew are never affected),
    /// and whether their crew can see them (on by default). With both visibility settings off nobody
    /// sees them, though their watch links still work. Omitted fields are left alone.
    /// </summary>
    [HttpPut("/me/casual/settings")]
    [ProducesResponseType(typeof(CasualSettings), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public IActionResult UpdateSettings([FromBody] UpdateCasualSettingsRequest? request)
    {
        if (Gate(out var user) is { } denied)
            return denied;

        // A guest is never shown to anyone outside their group (see .ai/plans/scan-and-run.md).
        if (user.IsGuest && request?.VisibleToNonCrew == true)
            return StatusCode(StatusCodes.Status403Forbidden, new { error = "This needs an account.", reason = "guest" });

        if (request?.VisibleToNonCrew is { } visible)
            store.SetCasualVisibleToNonCrew(user.UserId, visible);
        if (request?.HideStartArea is { } hide)
            store.SetCasualHideStartArea(user.UserId, hide);
        if (request?.VisibleToCrew is { } crewVisible)
            store.SetCasualVisibleToCrew(user.UserId, crewVisible);

        return Ok(SettingsFor(user.UserId));
    }

    // 401 when not signed in.
    private IActionResult? Gate(out AuthenticatedUser user) =>
        userAuth.TryAuthenticate(Request, out user) ? null : Unauthorized();
}
