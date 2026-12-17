using Microsoft.AspNetCore.Mvc;

namespace DotWatcher.Server.Controllers;

/// <summary>
/// The admin page's Crew tab: look at anyone's crew and make or remove crew links by hand, for when an
/// account was deleted and its crew went with it. A link made here skips the code a person would normally
/// send, but still refuses blocked pairs and full crews.
/// </summary>
[ApiController]
public class AdminCrewController(SessionStore store, BearerTokenAuth auth, TimeProvider timeProvider) : ControllerBase
{
    [HttpGet("/admin/users/{userId}/crew")]
    [ProducesResponseType(typeof(CrewOverview), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public IActionResult GetCrew(string userId)
    {
        if (!auth.IsAuthorized(Request))
            return Unauthorized();

        return store.GetCrewIdentity(userId) is null ? NotFound() : Ok(store.GetCrewOverview(userId));
    }

    /// <summary>Makes two accounts crew, by username. Already crew is fine.</summary>
    [HttpPost("/admin/crew")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public IActionResult AddLink([FromBody] AdminCrewLinkRequest? request)
    {
        if (!auth.IsAuthorized(Request))
            return Unauthorized();

        var a = request?.UsernameA?.Trim().ToLowerInvariant();
        var b = request?.UsernameB?.Trim().ToLowerInvariant();
        if (string.IsNullOrEmpty(a) || string.IsNullOrEmpty(b))
            return BadRequest(new { error = "Give two usernames." });
        if (a == b)
            return BadRequest(new { error = "Pick two different people." });

        if (store.GetUserByUsername(a) is not { } userA)
            return NotFound(new { error = $"No account called {a}." });
        if (store.GetUserByUsername(b) is not { } userB)
            return NotFound(new { error = $"No account called {b}." });

        var (outcome, _, _) = store.AddCrewLink(userA.Id, userB.Id, timeProvider.GetUtcNow());
        return outcome switch
        {
            CrewLinkOutcome.Ok => NoContent(),
            CrewLinkOutcome.CrewFull => Conflict(new { error = "One of them has a full crew." }),
            _ => Conflict(new { error = "One of them has blocked the other, so they can't be crew." }),
        };
    }

    /// <summary>Removes the link between two accounts, for both of them.</summary>
    [HttpDelete("/admin/crew/{userIdA}/{userIdB}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public IActionResult RemoveLink(string userIdA, string userIdB)
    {
        if (!auth.IsAuthorized(Request))
            return Unauthorized();

        return store.RemoveCrewMember(userIdA, userIdB) ? NoContent() : NotFound();
    }
}
