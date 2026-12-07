using Microsoft.AspNetCore.Mvc;

namespace DotWatcher.Server.Controllers;

/// <summary>
/// Server notifications for the signed-in person (see .ai/plans/server-notifications.md). A reply the phone already
/// gets carries an "alerts" count; the phone then takes them here and shows them as local notifications.
/// </summary>
[ApiController]
public class AlertsController(SessionStore store, UserTokenAuth userAuth, TimeProvider timeProvider) : ControllerBase
{
    /// <summary>The waiting notifications, oldest first. They are marked taken, so they aren't returned again.</summary>
    [HttpPost("/me/alerts/take")]
    [ProducesResponseType(typeof(TakeAlertsResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public IActionResult Take()
    {
        if (!userAuth.TryAuthenticate(Request, out var user))
            return Unauthorized();

        return Ok(new TakeAlertsResponse(store.TakeAlerts(user.UserId, timeProvider.GetUtcNow())));
    }

    /// <summary>The phone showed a notification ("shown") or the person tapped it ("tapped").</summary>
    [HttpPost("/me/alerts/{id}/seen")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public IActionResult Seen(string id, [FromBody] AlertSeenRequest? request)
    {
        if (!userAuth.TryAuthenticate(Request, out var user))
            return Unauthorized();

        var seen = request?.Seen?.Trim().ToLowerInvariant();
        if (seen is not ("shown" or "tapped"))
            return BadRequest(new { error = "seen must be \"shown\" or \"tapped\"." });

        return store.MarkAlertSeen(user.UserId, id, seen == "tapped", timeProvider.GetUtcNow()) ? NoContent() : NotFound();
    }
}
