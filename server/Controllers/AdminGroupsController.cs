using Microsoft.AspNetCore.Mvc;

namespace DotWatcher.Server.Controllers;

/// <summary>
/// The admin page's Groups tab (see .ai/plans/go-and-groups.md): list every group and change it without
/// being its organiser: name, length, nearby area, entry code, members, ending and reopening. Deleting a
/// group is the Sessions tab's DELETE /admin/sessions/{id}.
/// </summary>
[ApiController]
public class AdminGroupsController(SessionStore store, BearerTokenAuth auth) : ControllerBase
{
    /// <summary>The most hours a group can last, as when creating one.</summary>
    public const int MaxLengthHours = 240;

    [HttpGet("/admin/groups")]
    [ProducesResponseType(typeof(IReadOnlyList<AdminGroupSummary>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public IActionResult GetGroups()
    {
        if (!auth.IsAuthorized(Request))
            return Unauthorized();

        return Ok(store.GetAdminGroups(DateTimeOffset.UtcNow));
    }

    /// <summary>
    /// Makes a race (see .ai/plans/scan-and-run.md, step 3): a group shown by number that guests may join, with a join
    /// code for the poster and a separate watch code. Only admins can make one during the first trial: a group's
    /// owner can't let guests in, so this is the only way a race is made.
    /// </summary>
    [HttpPost("/admin/groups")]
    [ProducesResponseType(typeof(AdminGroupSummary), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public IActionResult CreateRace([FromBody] AdminCreateRaceRequest? request)
    {
        if (!auth.IsAuthorized(Request))
            return Unauthorized();

        var username = request?.OwnerUsername?.Trim().ToLowerInvariant();
        if (string.IsNullOrEmpty(username))
            return BadRequest(new { error = "Give the organiser's username." });

        if (NearbyJoin.NormalizeTitle(request!.SessionName) is not { } name)
            return BadRequest(new { error = $"A race's name must be 1-{NearbyJoin.MaxTitleLength} characters." });

        if (request.LengthHours is int length && length is < 1 or > MaxLengthHours)
            return BadRequest(new { error = $"A race lasts 1-{MaxLengthHours} hours from when it was created." });

        var visibility = request.Visibility is null ? GroupVisibility.Everyone : GroupVisibility.Normalize(request.Visibility);
        if (visibility is null)
            return BadRequest(new { error = "Visibility must be everyone, anon or organiser." });

        var displayName = string.IsNullOrWhiteSpace(request.DisplayName) ? null : request.DisplayName.Trim();
        if (displayName is { Length: > 80 })
            return BadRequest(new { error = "Display name must be 1-80 characters." });

        if (store.GetUserByUsername(username) is not { } owner)
            return NotFound(new { error = $"No account called {username}." });

        var race = store.CreateSessionForUser(owner.Id, displayName ?? owner.DisplayName, name, request.LengthHours,
            visibility: visibility, shownBy: GroupShownBy.Number);
        store.UpdateAdminGroup(race.SessionId, new AdminGroupChanges(AllowGuests: true));
        return Ok(store.GetAdminGroup(race.SessionId, DateTimeOffset.UtcNow));
    }

    /// <summary>
    /// Replaces the group's join code (<c>join</c>, its invite code) or watch code (<c>watch</c>) when one has leaked.
    /// The old code stops working at once. A group without a watch code gets one, after which its invite code no
    /// longer shows positions. Returns the group as it is now.
    /// </summary>
    [HttpPost("/admin/groups/{sessionId}/codes/{kind}")]
    [ProducesResponseType(typeof(AdminGroupSummary), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public IActionResult ReplaceCode(string sessionId, string kind)
    {
        if (!auth.IsAuthorized(Request))
            return Unauthorized();

        SessionCodeKind? codeKind = kind.ToLowerInvariant() switch
        {
            "join" => SessionCodeKind.Join,
            "watch" => SessionCodeKind.Watch,
            _ => null,
        };
        if (codeKind is null)
            return BadRequest(new { error = "Replace the join code or the watch code." });

        return store.ReplaceSessionCode(sessionId, codeKind.Value) is null
            ? NotFound()
            : Ok(store.GetAdminGroup(sessionId, DateTimeOffset.UtcNow));
    }

    [HttpGet("/admin/groups/{sessionId}/members")]
    [ProducesResponseType(typeof(IReadOnlyList<AdminGroupMember>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public IActionResult GetMembers(string sessionId)
    {
        if (!auth.IsAuthorized(Request))
            return Unauthorized();

        if (store.GetAdminGroup(sessionId, DateTimeOffset.UtcNow) is null)
            return NotFound();

        return Ok(store.GetAdminGroupMembers(sessionId));
    }

    /// <summary>The organiser's screen for an admin (see .ai/plans/scan-and-run.md, step 7): as GET /sessions/{id}/entrants.</summary>
    [HttpGet("/admin/groups/{sessionId}/entrants")]
    [ProducesResponseType(typeof(IReadOnlyList<Entrant>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public IActionResult GetEntrants(string sessionId)
    {
        if (!auth.IsAuthorized(Request))
            return Unauthorized();

        return store.GetEntrants(sessionId, DateTimeOffset.UtcNow) is { } entrants ? Ok(entrants) : NotFound();
    }

    /// <summary>Changes the fields given and returns the group as it is now.</summary>
    [HttpPatch("/admin/groups/{sessionId}")]
    [ProducesResponseType(typeof(AdminGroupSummary), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public IActionResult UpdateGroup(string sessionId, [FromBody] AdminUpdateGroupRequest? request)
    {
        if (!auth.IsAuthorized(Request))
            return Unauthorized();

        if (request is null)
            return BadRequest(new { error = "Nothing to change." });

        string? name = null;
        if (request.SessionName is not null && (name = NearbyJoin.NormalizeTitle(request.SessionName)) is null)
            return BadRequest(new { error = $"A group's name must be 1-{NearbyJoin.MaxTitleLength} characters." });

        if (request.LengthHours is int length && length is < 1 or > MaxLengthHours)
            return BadRequest(new { error = $"A group lasts 1-{MaxLengthHours} hours from when it was created." });

        if (request.NearbyRadiusMeters is int radius && !NearbyJoin.IsAllowedRadius(radius))
            return BadRequest(new { error = "The join area must be 50, 100, 250 or 500 metres." });

        if ((request.JoinLatitude is null) != (request.JoinLongitude is null)
            || (request.JoinLatitude is not null && !NearbyJoin.IsValidPosition(request.JoinLatitude, request.JoinLongitude, null)))
            return BadRequest(new { error = "A join location needs a valid latitude and longitude." });

        string? code = null;
        var clearCode = request.EntryCode is not null && request.EntryCode.Trim().Length == 0;
        if (request.EntryCode is not null && !clearCode && (code = EntryCode.Normalize(request.EntryCode)) is null)
            return BadRequest(new { error = $"An entry code is {EntryCode.MinLength}-{EntryCode.MaxLength} letters or numbers." });

        var changes = new AdminGroupChanges(name, request.LengthHours, request.Nearby, request.NearbyRadiusMeters,
            request.JoinLatitude, request.JoinLongitude, code, clearCode, request.AllowGuests);
        return store.UpdateAdminGroup(sessionId, changes) switch
        {
            AdminGroupUpdateOutcome.NotFound => NotFound(),
            AdminGroupUpdateOutcome.NeedsJoinLocation =>
                BadRequest(new { error = "Set a join location before showing the group to people nearby." }),
            _ => Ok(store.GetAdminGroup(sessionId, DateTimeOffset.UtcNow)),
        };
    }

    /// <summary>
    /// A race poster's QR code (.ai/plans/scan-and-run.md, step 5): an SVG of the group's join link, for the admin page's
    /// printable poster. Only the join link, never the watch code: anyone who scans the poster lands on the join page.
    /// </summary>
    [HttpGet("/admin/groups/{sessionId}/poster-qr")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public IActionResult GetPosterQr(string sessionId, [FromQuery] string? webBaseUrl)
    {
        if (!auth.IsAuthorized(Request))
            return Unauthorized();

        if (store.GetAdminGroup(sessionId, DateTimeOffset.UtcNow) is not { } group)
            return NotFound();

        // The web host the link points at is the admin page's own (the server can't know which web host fronts it).
        if (!Uri.TryCreate(webBaseUrl, UriKind.Absolute, out var web) || web.Scheme is not ("https" or "http"))
            return BadRequest(new { error = "webBaseUrl must be the web page's address." });

        var link = $"{web.GetLeftPart(UriPartial.Authority)}/join/{group.InviteCode}";
        using var generator = new QRCoder.QRCodeGenerator();
        using var data = generator.CreateQrCode(link, QRCoder.QRCodeGenerator.ECCLevel.M);
        var svg = new QRCoder.SvgQRCode(data).GetGraphic(8);
        return Content(svg, "image/svg+xml");
    }

    /// <summary>Ends the group for everyone, as its organiser's End group does.</summary>
    [HttpPost("/admin/groups/{sessionId}/end")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public IActionResult EndGroup(string sessionId)
    {
        if (!auth.IsAuthorized(Request))
            return Unauthorized();

        return store.AdminEndGroup(sessionId) ? NoContent() : NotFound();
    }

    /// <summary>Undoes an end, so people can join again. Members who left stay out.</summary>
    [HttpPost("/admin/groups/{sessionId}/reopen")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public IActionResult ReopenGroup(string sessionId)
    {
        if (!auth.IsAuthorized(Request))
            return Unauthorized();

        return store.AdminReopenGroup(sessionId) ? NoContent() : NotFound();
    }

    /// <summary>Puts an account in the group, with no distance or entry code check.</summary>
    [HttpPost("/admin/groups/{sessionId}/members")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public IActionResult AddMember(string sessionId, [FromBody] AdminAddGroupMemberRequest? request)
    {
        if (!auth.IsAuthorized(Request))
            return Unauthorized();

        var username = request?.Username?.Trim().ToLowerInvariant();
        if (string.IsNullOrEmpty(username))
            return BadRequest(new { error = "Give a username." });

        var displayName = string.IsNullOrWhiteSpace(request!.DisplayName) ? null : request.DisplayName.Trim();
        return store.AdminAddGroupMember(sessionId, username, displayName) switch
        {
            AdminAddMemberOutcome.NoGroup => NotFound(new { error = "No such group." }),
            AdminAddMemberOutcome.NoUser => NotFound(new { error = $"No account called {username}." }),
            AdminAddMemberOutcome.Ended => Conflict(new { error = "The group has ended. Reopen it first." }),
            _ => NoContent(),
        };
    }

    /// <summary>Takes someone out of the group, as if they'd left. A group with no runners left ends.</summary>
    [HttpDelete("/admin/groups/{sessionId}/members/{userId}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public IActionResult RemoveMember(string sessionId, string userId)
    {
        if (!auth.IsAuthorized(Request))
            return Unauthorized();

        if (store.GetAdminGroup(sessionId, DateTimeOffset.UtcNow) is null)
            return NotFound();

        return store.LeaveSession(sessionId, userId) ? NoContent() : NotFound();
    }
}
