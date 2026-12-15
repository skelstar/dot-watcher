using Microsoft.AspNetCore.Mvc;

namespace DotWatcher.Server.Controllers;

/// <summary>
/// Events near you: the sessions people nearby can join (see .ai/plans/nearby-join.md). Without a
/// position there is nothing to look up, so the list is empty.
/// </summary>
[ApiController]
public class EventsController(UserTokenAuth userAuth, SessionStore store, NearbyLimiter limiter, TimeProvider timeProvider)
    : ControllerBase
{
    /// <summary>The events near the caller, nearest first.</summary>
    [HttpGet("/me/events/nearby")]
    [ProducesResponseType(typeof(IReadOnlyList<NearbyEvent>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status429TooManyRequests)]
    public IActionResult GetNearby([FromQuery] double? lat, [FromQuery] double? lon, [FromQuery] double? accuracy)
    {
        if (!userAuth.TryAuthenticate(Request, out var user))
            return Unauthorized();

        // Older builds ask without a position; there is nothing to look up, and it is never rate limited.
        if (lat is null && lon is null)
            return Ok(Array.Empty<NearbyEvent>());

        // Only real lookups count.
        if (!limiter.TryAcceptList(user.UserId))
            return StatusCode(StatusCodes.Status429TooManyRequests, new { error = "Too many requests. Try again later." });

        if (lat is not double latitude || lon is not double longitude
            || !NearbyJoin.IsValidPosition(latitude, longitude, null) || accuracy is < 0)
            return BadRequest(new { error = "lat and lon must be a valid position, and accuracy cannot be negative." });

        var sessions = store.FindNearbySessions(user.UserId, latitude, longitude, accuracy, timeProvider.GetUtcNow());
        var events = sessions.Select(match =>
        {
            var rounded = NearbyJoin.RoundDistance(match.DistanceMeters);
            var away = rounded == 0 ? "here" : $"{rounded} m";
            return new NearbyEvent(
                $"session-{match.SessionId}",
                $"Happening near you · {away}",
                match.Title,
                $"Organised by {match.OrganiserName}",
                match.SessionId,
                match.OrganiserName,
                match.NeedsCode,
                match.EndsAt?.ToString("O"),
                match.Visibility,
                match.ShownBy);
        }).ToList();

        return Ok(events);
    }
}
