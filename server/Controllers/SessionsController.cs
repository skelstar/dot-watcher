using System.Text.Json;
using Microsoft.AspNetCore.Mvc;

namespace DotWatcher.Server.Controllers;

[ApiController]
public class SessionsController(
    SessionStore store,
    BearerTokenAuth auth,
    UserTokenAuth userAuth,
    RouteUploadTokenAuth routeUploadAuth,
    NearbyLimiter nearbyLimiter,
    TimeProvider timeProvider,
    FeatureFlags features,
    ILogger<SessionsController> logger) : ControllerBase
{
    /// <summary>Lists the caller's active session memberships: none that have ended or are past their end time.</summary>
    [HttpGet("/me/sessions")]
    [ProducesResponseType(typeof(IReadOnlyList<SessionMembership>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public IActionResult GetMySessions()
    {
        if (!userAuth.TryAuthenticate(Request, out var user))
            return Unauthorized();

        return Ok(store.GetSessionsForUser(user.UserId, timeProvider.GetUtcNow()));
    }

    /// <summary>Lists sessions the caller recently left, most recent first.</summary>
    [HttpGet("/me/sessions/recent")]
    [ProducesResponseType(typeof(IReadOnlyList<SessionMembership>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public IActionResult GetMyRecentSessions()
    {
        if (!userAuth.TryAuthenticate(Request, out var user))
            return Unauthorized();

        return Ok(store.GetRecentLeftSessions(user.UserId));
    }

    /// <summary>Admin/ops: lists IDs of all sessions with a saved recording, newest first.</summary>
    [HttpGet("/sessions")]
    [ProducesResponseType(typeof(IReadOnlyList<string>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public IActionResult GetSessions()
    {
        if (!auth.IsAuthorized(Request))
            return Unauthorized();

        return Ok(store.GetRecordedSessions());
    }

    /// <summary>Creates a session and returns the caller's runner membership for it.</summary>
    [HttpPost("/sessions")]
    [ProducesResponseType(typeof(SessionMembership), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public IActionResult CreateSession([FromBody] CreateSessionRequest? request)
    {
        if (!userAuth.TryAuthenticate(Request, out var user))
            return Unauthorized();

        if (user.IsGuest)
            return GuestRefused();

        request ??= new CreateSessionRequest();

        var wantsNearby = request.Nearby == true;
        NearbySettings? nearby = null;

        if (wantsNearby)
        {
            if (NearbyJoin.NormalizeTitle(request.SessionName) is null)
                return BadRequest(new { error = $"A nearby session needs a title of 1-{NearbyJoin.MaxTitleLength} characters." });

            var radius = request.NearbyRadiusMeters ?? NearbyJoin.DefaultRadiusMeters;
            if (!NearbyJoin.IsAllowedRadius(radius))
                return BadRequest(new { error = "Nearby radius must be 50, 100, 250 or 500 metres." });

            if (request.Latitude is not double latitude || request.Longitude is not double longitude
                || !NearbyJoin.IsValidPosition(latitude, longitude, request.Accuracy))
                return BadRequest(new { error = "A nearby session needs a valid position (accuracy 100 m or better)." });

            nearby = new NearbySettings(radius, latitude, longitude, request.Accuracy);
        }
        // Any group name of 1-30 characters, kept as typed (the New group sheet). Older phones send a 4-8 character
        // code in capitals, which still fits.
        else if (request.SessionName is not null && NearbyJoin.NormalizeTitle(request.SessionName) is null)
        {
            return BadRequest(new { error = $"A group name is 1-{NearbyJoin.MaxTitleLength} characters." });
        }

        var displayName = string.IsNullOrWhiteSpace(request.DisplayName)
            ? user.DisplayName
            : request.DisplayName.Trim();

        if (displayName.Length is < 1 or > 80)
            return BadRequest(new { error = "Display name must be 1-80 characters." });

        if (request.MaxLengthHours is int maxLengthHours && (maxLengthHours < 1 || maxLengthHours > 240))
            return BadRequest(new { error = "Max length must be between 1 and 240 hours." });

        string? entryCode = null;
        if (request.EntryCode is not null)
        {
            if (nearby is null)
                return BadRequest(new { error = "An entry code needs a session people nearby can join." });

            entryCode = EntryCode.Normalize(request.EntryCode);
            if (entryCode is null)
                return BadRequest(new { error = $"Entry code must be {EntryCode.MinLength}-{EntryCode.MaxLength} letters or numbers." });
        }

        var visibility = GroupVisibility.Everyone;
        if (request.Visibility is not null)
        {
            if (GroupVisibility.Normalize(request.Visibility) is not { } rule)
                return BadRequest(new { error = "Visibility must be everyone, anon or organiser." });
            visibility = rule;
        }

        var shownBy = GroupShownBy.Initials;
        if (request.ShownBy is not null)
        {
            if (GroupShownBy.Normalize(request.ShownBy) is not { } choice)
                return BadRequest(new { error = "shownBy must be initials or number." });
            shownBy = choice;
        }

        // One active session per organiser. Best-effort: Staging and Production share a database and
        // an older Production build can still create a second session.
        if (store.FindActiveOwnedSessionId(user.UserId, timeProvider.GetUtcNow()) is { } activeSessionId)
            return Conflict(new { error = "You already have an active session. End it to create another.", sessionId = activeSessionId });

        var membership = store.CreateSessionForUser(
            user.UserId, displayName, request.SessionName, request.MaxLengthHours, nearby, entryCode, request.AlertOnJoin == true,
            visibility, shownBy, allowGuests: request.AllowGuests == true);
        HttpContext.SetActivity(sessionId: membership.SessionId);
        return Ok(membership);
    }

    // What a guest account (see .ai/plans/scan-and-run.md) can't do: make groups, or join ones that need an account.
    private ObjectResult GuestRefused() =>
        StatusCode(StatusCodes.Status403Forbidden, new { error = "This needs an account.", reason = "guest" });

    // "Get a notification when someone joins (in app)": tell the organiser, if they chose it. A notification must never fail a join.
    private void NotifyOrganiser(string sessionId, string joinerId, string joinerName)
    {
        try { store.NotifyGroupJoined(sessionId, joinerId, joinerName, timeProvider.GetUtcNow()); }
        catch (Exception ex) { logger.LogWarning(ex, "Could not alert a group's organiser about a join"); }
    }

    // The joiner's line, and the organiser's when there is one to tell apart from them.
    private void RecordJoin(string sessionId, string joinerId, bool wasMember, string via)
    {
        if (wasMember)
        {
            HttpContext.SkipActivity();
            return;
        }

        var ownerId = store.GetGroupOwnerId(sessionId);
        if (ownerId is null || ownerId == joinerId)
            HttpContext.SetActivity(sessionId: sessionId, detail: new { via }, omitKind: "group_member_joined");
        else
            HttpContext.SetActivity(
                sessionId: sessionId, detail: new { via }, otherUserId: ownerId, otherLineKind: "group_member_joined");
    }

    /// <summary>Owner only. Whether the organiser is alerted when someone joins (see .ai/plans/server-notifications.md).</summary>
    [HttpGet("/sessions/{sessionId}/alert-on-join")]
    [ProducesResponseType(typeof(AlertOnJoinStatus), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public IActionResult GetAlertOnJoin(string sessionId)
    {
        if (!userAuth.TryAuthenticate(Request, out var user))
            return Unauthorized();

        return store.GetAlertOnJoin(sessionId, user.UserId) is { } on
            ? Ok(new AlertOnJoinStatus(on))
            : StatusCode(StatusCodes.Status403Forbidden);
    }

    /// <summary>Owner only. Turns "Get a notification when someone joins (in app)" on or off for the group.</summary>
    [HttpPut("/sessions/{sessionId}/alert-on-join")]
    [ProducesResponseType(typeof(AlertOnJoinStatus), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public IActionResult SetAlertOnJoin(string sessionId, [FromBody] AlertOnJoinRequest? request)
    {
        if (!userAuth.TryAuthenticate(Request, out var user))
            return Unauthorized();

        if (request?.Enabled is not bool enabled)
            return BadRequest(new { error = "enabled is required." });

        return store.SetAlertOnJoin(sessionId, user.UserId, enabled)
            ? Ok(new AlertOnJoinStatus(enabled))
            : StatusCode(StatusCodes.Status403Forbidden);
    }

    /// <summary>Owner only. Whether people without an account can join the group with its invite code (see .ai/plans/scan-and-run.md).</summary>
    [HttpGet("/sessions/{sessionId}/allow-guests")]
    [ProducesResponseType(typeof(AllowGuestsStatus), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public IActionResult GetAllowGuests(string sessionId)
    {
        if (!userAuth.TryAuthenticate(Request, out var user))
            return Unauthorized();

        return store.GetAllowGuests(sessionId, user.UserId) is { } on
            ? Ok(new AllowGuestsStatus(on))
            : StatusCode(StatusCodes.Status403Forbidden);
    }

    /// <summary>Owner only. Lets people without an account join the group with its invite code, or stops it. Nobody already in is removed.</summary>
    [HttpPut("/sessions/{sessionId}/allow-guests")]
    [ProducesResponseType(typeof(AllowGuestsStatus), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public IActionResult SetAllowGuests(string sessionId, [FromBody] AllowGuestsRequest? request)
    {
        if (!userAuth.TryAuthenticate(Request, out var user))
            return Unauthorized();

        if (request?.Enabled is not bool enabled)
            return BadRequest(new { error = "enabled is required." });

        return store.SetAllowGuests(sessionId, user.UserId, enabled)
            ? Ok(new AllowGuestsStatus(enabled))
            : StatusCode(StatusCodes.Status403Forbidden);
    }

    /// <summary>
    /// Owner only. Changes the group's rule for who sees whom (see .ai/plans/group-rules.md). It can only get
    /// stricter: people joined under the old rule never end up seen more than they agreed to.
    /// </summary>
    [HttpPut("/sessions/{sessionId}/visibility")]
    [ProducesResponseType(typeof(VisibilityStatus), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    [ProducesResponseType(StatusCodes.Status410Gone)]
    public IActionResult SetVisibility(string sessionId, [FromBody] VisibilityRequest? request)
    {
        if (!userAuth.TryAuthenticate(Request, out var user))
            return Unauthorized();

        if (GroupVisibility.Normalize(request?.Visibility) is not { } visibility)
            return BadRequest(new { error = "Visibility must be everyone, anon or organiser." });

        var (outcome, current) = store.SetVisibility(sessionId, user.UserId, visibility);
        return outcome switch
        {
            VisibilityOutcome.NotOwner => StatusCode(StatusCodes.Status403Forbidden),
            VisibilityOutcome.Archived => StatusCode(StatusCodes.Status410Gone, new { error = "This session has ended." }),
            VisibilityOutcome.Looser => Conflict(new { error = "A group's rule can only get stricter.", visibility = current }),
            _ => Ok(new VisibilityStatus(visibility)),
        };
    }

    /// <summary>
    /// Owner only. The group's entry code (see .ai/plans/go-and-groups.md), or null when it has none.
    /// </summary>
    [HttpGet("/sessions/{sessionId}/entry-code")]
    [ProducesResponseType(typeof(EntryCodeStatus), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public IActionResult GetEntryCode(string sessionId)
    {
        if (!userAuth.TryAuthenticate(Request, out var user))
            return Unauthorized();

        var (outcome, code) = store.GetEntryCode(sessionId, user.UserId);
        return outcome == EntryCodeOutcome.Ok ? Ok(new EntryCodeStatus(code)) : StatusCode(StatusCodes.Status403Forbidden);
    }

    /// <summary>
    /// Owner only. Sets, changes or (with a null code) clears the group's entry code. People already
    /// in stay in; only joins from now on need the new code.
    /// </summary>
    [HttpPut("/sessions/{sessionId}/entry-code")]
    [ProducesResponseType(typeof(EntryCodeStatus), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status410Gone)]
    public IActionResult SetEntryCode(string sessionId, [FromBody] EntryCodeRequest? request)
    {
        if (!userAuth.TryAuthenticate(Request, out var user))
            return Unauthorized();

        string? code = null;
        if (request?.EntryCode is not null)
        {
            code = EntryCode.Normalize(request.EntryCode);
            if (code is null)
                return BadRequest(new { error = $"Entry code must be {EntryCode.MinLength}-{EntryCode.MaxLength} letters or numbers." });
        }

        return store.SetEntryCode(sessionId, user.UserId, code) switch
        {
            EntryCodeOutcome.NotOwner => StatusCode(StatusCodes.Status403Forbidden),
            EntryCodeOutcome.Archived => StatusCode(StatusCodes.Status410Gone, new { error = "This session has ended." }),
            _ => Ok(new EntryCodeStatus(code)),
        };
    }

    /// <summary>
    /// Owner or admin (see .ai/plans/group-admin.md): the group behind an invite code, for the group-admin web page.
    /// Not signed in gets 401. Anyone but the organiser or the admin, or an unknown code, gets 404, so codes can't be
    /// probed.
    /// </summary>
    [HttpGet("/group-admin/{inviteCode}")]
    [ProducesResponseType(typeof(GroupAdminInfo), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public IActionResult GetGroupAdmin(string inviteCode)
    {
        if (!TryAuthorizeOwnerOrAdmin(out var ownerId))
            return Unauthorized();

        return store.GetGroupAdminInfo(inviteCode.Trim().ToUpperInvariant(), ownerId) is { } info ? Ok(info) : NotFound();
    }

    /// <summary>
    /// Owner only (see .ai/plans/group-admin.md, "Replay"): the group's name and the time range of its replay, ended or
    /// not. The admin may see any group's. Otherwise not signed in gets 401, and anyone but the owner, or an unknown
    /// code, gets 404.
    /// </summary>
    [HttpGet("/group-admin/{inviteCode}/recording/meta")]
    [ProducesResponseType(typeof(GroupReplayInfo), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public IActionResult GetGroupReplayMeta(string inviteCode)
    {
        if (!TryAuthorizeOwnerOrAdmin(out var ownerId))
            return Unauthorized();

        return store.GetGroupReplayInfo(inviteCode.Trim().ToUpperInvariant(), ownerId) is { } info ? Ok(info) : NotFound();
    }

    /// <summary>
    /// Owner or admin: everyone's positions from while they were in the group, as NDJSON, optionally windowed.
    /// </summary>
    [HttpGet("/group-admin/{inviteCode}/recording")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public IActionResult GetGroupReplay(string inviteCode, DateTimeOffset? since, DateTimeOffset? until)
    {
        if (!TryAuthorizeOwnerOrAdmin(out var ownerId))
            return Unauthorized();

        if (store.GetGroupReplayAsNdjson(inviteCode.Trim().ToUpperInvariant(), ownerId, since, until) is not { } replay)
            return NotFound();

        if (replay.Truncated)
            Response.Headers.Append("X-Truncated", "true");
        return Content(replay.Ndjson, "application/x-ndjson");
    }

    // Who may open a group's web pages: the admin (ownerId null, meaning any group), or a signed-in user as its owner.
    private bool TryAuthorizeOwnerOrAdmin(out string? ownerId)
    {
        ownerId = null;
        if (auth.IsAuthorized(Request))
            return true;

        if (!userAuth.TryAuthenticate(Request, out var user))
            return false;

        ownerId = user.UserId;
        return true;
    }

    // The organiser's calls for one group, which the admin may also make for any group. Null to carry on; anyone else
    // gets 404, so group ids can't be probed.
    private IActionResult? RefuseUnlessOwnerOrAdmin(string sessionId)
    {
        if (!TryAuthorizeOwnerOrAdmin(out var ownerId))
            return Unauthorized();

        return ownerId is null || store.IsGroupOwner(sessionId, ownerId) ? null : NotFound();
    }

    /// <summary>
    /// Owner only (see .ai/plans/scan-and-run.md, step 7): everyone in the group, with whether they've started, are
    /// sharing or have stopped, and when they were last heard from. Sharing but not heard from for 15 minutes is
    /// "not seen", first. Anyone else gets 404, so group ids can't be probed.
    /// </summary>
    [HttpGet("/sessions/{sessionId}/entrants")]
    [ProducesResponseType(typeof(IReadOnlyList<Entrant>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public IActionResult GetEntrants(string sessionId)
    {
        if (RefuseUnlessOwnerOrAdmin(sessionId) is { } refused)
            return refused;

        if (store.GetEntrants(sessionId, timeProvider.GetUtcNow()) is not { } entrants)
            return NotFound();

        return Ok(entrants);
    }

    /// <summary>
    /// Owner only (see .ai/plans/group-admin.md): the organiser's name list for the group, a name against each bib. It
    /// only labels runners; it never decides who can join. Anyone else gets 404.
    /// </summary>
    [HttpGet("/sessions/{sessionId}/roster")]
    [ProducesResponseType(typeof(IReadOnlyList<RosterEntry>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public IActionResult GetRoster(string sessionId)
    {
        if (RefuseUnlessOwnerOrAdmin(sessionId) is { } refused)
            return refused;

        if (store.GetRoster(sessionId) is not { } roster)
            return NotFound();

        return Ok(roster);
    }

    /// <summary>Owner only: puts a name (and an optional short name for the map) against a bib, or replaces what is there. The bib is tidied as joins are (capitals, no spaces).</summary>
    [HttpPut("/sessions/{sessionId}/roster/{number}")]
    [ProducesResponseType(typeof(RosterEntry), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public IActionResult SetRosterEntry(string sessionId, string number, [FromBody] RosterEntryRequest body)
    {
        if (RefuseUnlessOwnerOrAdmin(sessionId) is { } refused)
            return refused;

        if (store.GetRoster(sessionId) is null)
            return NotFound();

        if (RaceNumber.Normalize(number) is not { } raceNumber)
            return BadRequest(new { error = "That isn't a valid number. Use letters and digits, up to 6." });

        if (RaceNumber.NormalizeName(body?.Name) is not { } name || !RaceNumber.IsValidName(name))
            return BadRequest(new { error = $"Enter a name, up to {RaceNumber.MaxNameLength} characters." });

        var shortName = RaceNumber.NormalizeName(body?.ShortName);
        if (shortName is not null && (shortName.Length > SessionStore.MaxShortNameLength || shortName.Any(char.IsControl)))
            return BadRequest(new { error = $"The short name can be up to {SessionStore.MaxShortNameLength} characters." });

        if (!store.SetRosterEntry(sessionId, raceNumber, name, shortName))
            return BadRequest(new { error = "The list is full." });

        return Ok(new RosterEntry(raceNumber, name, shortName));
    }

    /// <summary>Owner only: removes a bib's name. 404 when there is none (or for anyone but the organiser).</summary>
    [HttpDelete("/sessions/{sessionId}/roster/{number}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public IActionResult DeleteRosterEntry(string sessionId, string number)
    {
        if (RefuseUnlessOwnerOrAdmin(sessionId) is { } refused)
            return refused;

        if (RaceNumber.Normalize(number) is not { } raceNumber)
            return NotFound();

        return store.DeleteRosterEntry(sessionId, raceNumber) ? NoContent() : NotFound();
    }

    /// <summary>
    /// Owner only (see .ai/plans/scan-and-run.md, step 7): takes someone out of the group, as if they'd left, and frees
    /// their race number. Anyone else, or someone not in it, gets 404.
    /// </summary>
    [HttpDelete("/sessions/{sessionId}/members/{userId}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public IActionResult RemoveEntrant(string sessionId, string userId)
    {
        if (!userAuth.TryAuthenticate(Request, out var user))
            return Unauthorized();

        if (!store.RemoveEntrant(sessionId, user.UserId, userId))
            return NotFound(new { error = "They aren't in this group." });

        HttpContext.SetActivity(otherUserId: userId);
        return NoContent();
    }

    /// <summary>
    /// Owner only, in a group shown by number (see .ai/plans/scan-and-run.md): frees a race number by taking whoever
    /// holds it out of the group, so the runner can join again with it (on a new phone, say). Anyone else gets 404, so
    /// group ids can't be probed.
    /// </summary>
    [HttpDelete("/sessions/{sessionId}/numbers/{number}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public IActionResult FreeRaceNumber(string sessionId, string number)
    {
        if (!userAuth.TryAuthenticate(Request, out var user))
            return Unauthorized();

        return store.FreeRaceNumber(sessionId, user.UserId, number) == FreeRaceNumberOutcome.Ok
            ? NoContent()
            : NotFound(new { error = "Nobody in this group has that number." });
    }

    /// <summary>
    /// Owner only. Ends the session for everyone: it is archived, so nobody can join or rejoin and it
    /// stops appearing nearby, and every member is marked as having left. Replay and the recording stay.
    /// </summary>
    [HttpPost("/sessions/{sessionId}/end")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public IActionResult EndSession(string sessionId)
    {
        if (!userAuth.TryAuthenticate(Request, out var user))
            return Unauthorized();

        return store.EndSession(sessionId, user.UserId) ? NoContent() : StatusCode(StatusCodes.Status403Forbidden);
    }

    /// <summary>
    /// Owner only. Sets the session's nearby-join meeting point from a fresh fix (the "Ping") and/or
    /// changes whether people nearby can find it and how far away they can be. Needs no tracking.
    /// </summary>
    [HttpPut("/sessions/{sessionId}/nearby")]
    [ProducesResponseType(typeof(NearbyStatus), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status410Gone)]
    public IActionResult UpdateNearby(string sessionId, [FromBody] UpdateNearbyRequest? request)
    {
        if (!userAuth.TryAuthenticate(Request, out var user))
            return Unauthorized();

        request ??= new UpdateNearbyRequest();

        if (request.RadiusMeters is int radius && !NearbyJoin.IsAllowedRadius(radius))
            return BadRequest(new { error = "Nearby radius must be 50, 100, 250 or 500 metres." });

        // Two updates may go without a fix: switching off, and a new radius on its own (the area grows or
        // shrinks around the join location it already has). Anything else (a Ping, switching on) carries
        // the organiser's position.
        var radiusOnly = request.Enabled is null && request.RadiusMeters is not null;
        MeetingPoint? point = null;
        if (request.Latitude is not null || request.Longitude is not null || (request.Enabled != false && !radiusOnly))
        {
            if (request.Latitude is not double latitude || request.Longitude is not double longitude
                || !NearbyJoin.IsValidPosition(latitude, longitude, request.Accuracy))
                return BadRequest(new { error = "A valid position (accuracy 100 m or better) is needed." });

            point = new MeetingPoint(latitude, longitude, request.Accuracy);
        }

        var (outcome, status) = store.UpdateNearby(sessionId, user.UserId, request.Enabled, request.RadiusMeters, point);
        return outcome switch
        {
            NearbyUpdateOutcome.NotOwner => StatusCode(StatusCodes.Status403Forbidden),
            NearbyUpdateOutcome.Archived => StatusCode(StatusCodes.Status410Gone, new { error = "This session has ended." }),
            NearbyUpdateOutcome.NeedsPosition => BadRequest(new { error = "A valid position (accuracy 100 m or better) is needed." }),
            _ => Ok(status),
        };
    }

    /// <summary>
    /// Joins a session by invite code and returns the membership, plus a Participants array
    /// (session-joined runners, not just currently-tracking ones) as an additive field.
    /// </summary>
    [HttpPost("/session-invites/{inviteCode}/join")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status410Gone)]
    public IActionResult JoinSession(string inviteCode, [FromBody] JoinSessionRequest? request)
    {
        if (!userAuth.TryAuthenticate(Request, out var user))
            return Unauthorized();

        request ??= new JoinSessionRequest();

        // A race's watch code is for watching only (see .ai/plans/scan-and-run.md, step 3).
        if (store.ResolveSessionCode(inviteCode) is { CanJoin: false })
            return SessionCodeRefusal.WatchCodeCantJoin();

        // A guest joins only groups that take guests (see .ai/plans/scan-and-run.md). One that doesn't exist is the
        // ordinary 404 below.
        if (user.IsGuest && store.GetGuestJoinTarget(inviteCode, timeProvider.GetUtcNow()) is { AllowGuests: false })
            return GuestRefused();

        var displayName = string.IsNullOrWhiteSpace(request.DisplayName)
            ? user.DisplayName
            : request.DisplayName.Trim();

        if (displayName.Length is < 1 or > 80)
            return BadRequest(new { error = "Display name must be 1-80 characters." });

        var role = request?.Role?.Trim().ToLowerInvariant() == "runner" ? "runner" : "viewer";
        var existingId = store.GetSessionIdByInviteCode(inviteCode);
        // Already in it: joining again is a no-op, and doesn't alert the organiser.
        var wasMember = existingId is not null && store.GetMembership(existingId, user.UserId) is not null;

        // A group shown by number (see .ai/plans/scan-and-run.md): the number is their name in it.
        RaceEntry? entry = null;
        if (existingId is not null)
        {
            var race = store.PrepareRaceJoin(existingId, user.UserId, request?.RaceNumber, request?.Name);
            if (RaceJoinRefusal.For(race) is { } refused)
                return refused;
            entry = race.Entry;
            displayName = race.Label ?? displayName;
        }

        (SessionMembership? membership, bool archived, bool blocked) joined;
        try
        {
            joined = store.JoinSessionByInvite(inviteCode, user.UserId, displayName, role, entry);
        }
        catch (Exception ex) when (RaceJoinRefusal.IsTakenRace(ex))
        {
            return RaceJoinRefusal.Taken(entry?.Number);
        }
        var (membership, archived, blocked) = joined;

        if (archived)
            return StatusCode(StatusCodes.Status410Gone, new { error = "This session has ended and can no longer be joined." });

        if (blocked)
            return StatusCode(StatusCodes.Status403Forbidden, new { error = "You can't join this session." });

        if (membership is null)
            return NotFound(new { error = "Invite not found." });

        if (!wasMember)
            NotifyOrganiser(membership.SessionId, user.UserId, membership.DisplayName);
        RecordJoin(membership.SessionId, user.UserId, wasMember, "invite");

        // A guest joining another group (see .ai/plans/scan-and-run.md, step 6): they're kept until 30 days after it ends.
        if (user.IsGuest && membership.EndsAt is { } endsAt)
            store.KeepGuestUntilAfter(user.UserId, DateTimeOffset.Parse(endsAt));

        // Additive field alongside the existing SessionMembership shape (not a replacement) so
        // older clients that decode a fixed SessionMembership struct are unaffected. Uses the
        // joined-runners roster (GetSessionRunners, userId + displayName), not GetParticipants
        // (who's actively posting) — the point is for a new joiner to immediately see everyone
        // already in the session, even ones who haven't started tracking yet.
        var participants = store.GetSessionRunners(membership.SessionId, user.UserId);
        return Ok(new
        {
            membership.SessionId,
            membership.SessionName,
            membership.InviteCode,
            membership.Role,
            membership.DisplayName,
            membership.OwnerDisplayName,
            membership.CreatedAt,
            membership.EndsAt,
            membership.IsOwner,
            membership.Visibility,
            membership.ShownBy,
            membership.RaceNumber,
            membership.WatchCode,
            Participants = participants,
        });
    }

    /// <summary>
    /// Joins a session found in the nearby list, as a runner, with no invite code. The server re-checks
    /// the caller's position against the session's radius. Every refusal is the same 404, so it can't
    /// be used to find out whether a session exists, is nearby or why it said no. Returns the same shape
    /// as the invite join.
    /// </summary>
    [HttpPost("/nearby/sessions/{sessionId}/join")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status429TooManyRequests)]
    public IActionResult JoinNearbySession(string sessionId, [FromBody] JoinNearbyRequest? request)
    {
        if (!userAuth.TryAuthenticate(Request, out var user))
            return Unauthorized();

        // Guests only see their own group, so they're never offered nearby ones; refused like every other no here.
        if (user.IsGuest)
            return NotFound(new { error = "This session isn't available." });

        if (!nearbyLimiter.TryAcceptJoin(user.UserId))
            return StatusCode(StatusCodes.Status429TooManyRequests, new { error = "Too many attempts. Try again later." });

        request ??= new JoinNearbyRequest();

        if (request.Latitude is not double latitude || request.Longitude is not double longitude
            || !NearbyJoin.IsValidPosition(latitude, longitude, null) || request.Accuracy is < 0)
            return BadRequest(new { error = "A valid position is needed to join." });

        var displayName = string.IsNullOrWhiteSpace(request.DisplayName)
            ? user.DisplayName
            : request.DisplayName.Trim();

        if (displayName.Length is < 1 or > 80)
            return BadRequest(new { error = "Display name must be 1-80 characters." });

        var wasMember = store.GetMembership(sessionId, user.UserId) is not null;

        // A group shown by number (see .ai/plans/scan-and-run.md). Checked before the distance and code: the id is only
        // ever learnt from the nearby list, and saying a group wants a number tells nothing about where it is.
        var race = store.PrepareRaceJoin(sessionId, user.UserId, request.RaceNumber, request.Name);
        if (RaceJoinRefusal.For(race) is { } refused)
            return refused;
        displayName = race.Label ?? displayName;

        NearbyJoinResult result;
        try
        {
            result = store.JoinNearbySession(
                sessionId, user.UserId, displayName, latitude, longitude, request.Accuracy, timeProvider.GetUtcNow(), request.EntryCode,
                race.Entry);
        }
        catch (Exception ex) when (RaceJoinRefusal.IsTakenRace(ex))
        {
            return RaceJoinRefusal.Taken(race.Entry?.Number);
        }
        if (result.Membership is { } joined && !wasMember)
            NotifyOrganiser(joined.SessionId, user.UserId, joined.DisplayName);

        // Only reported once everything else would have let the caller in (see JoinNearbySession).
        if (result.WrongCode)
            return StatusCode(StatusCodes.Status403Forbidden, new { error = "That code doesn't match. Check with the organiser.", reason = "entry_code" });

        if (result.Membership is not { } membership)
            return NotFound(new { error = "This session isn't available." });

        RecordJoin(membership.SessionId, user.UserId, wasMember, "nearby");
        var participants = store.GetSessionRunners(membership.SessionId, user.UserId);
        return Ok(new
        {
            membership.SessionId,
            membership.SessionName,
            membership.InviteCode,
            membership.Role,
            membership.DisplayName,
            membership.OwnerDisplayName,
            membership.CreatedAt,
            membership.EndsAt,
            membership.IsOwner,
            membership.Visibility,
            membership.ShownBy,
            membership.RaceNumber,
            membership.WatchCode,
            Participants = participants,
        });
    }

    /// <summary>Gets basic public info (session name, creator) for a session, by invite code. No auth required.</summary>
    [HttpGet("/session-invites/{inviteCode}")]
    [ProducesResponseType(typeof(SessionInfo), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public IActionResult GetSessionInfoByInviteCode(string inviteCode)
    {
        // A race's join code and its watch code both show its details (see .ai/plans/scan-and-run.md, step 3), and
        // say what the code given can do. Neither code is ever in the reply.
        if (store.ResolveSessionCode(inviteCode) is not { } code || store.GetSessionInfo(code.SessionId) is not { } info)
            return NotFound(new { error = "Invite not found." });

        return Ok(info with
        {
            Ended = store.IsSessionOver(code.SessionId, timeProvider.GetUtcNow()),
            AllowGuests = info.AllowGuests && code.CanJoin,
            CanJoin = code.CanJoin,
            CanWatch = code.CanWatch,
        });
    }

    /// <summary>
    /// The session a watcher's code names: an invite code, or a race's watch code. A race's join code is refused, as
    /// it's on the poster for anyone to see (see .ai/plans/scan-and-run.md, step 3).
    /// </summary>
    private bool TryResolveForWatching(string code, out string sessionId, out IActionResult refusal)
    {
        sessionId = "";
        refusal = NotFound(new { error = "Invite not found." });
        if (store.ResolveSessionCode(code) is not { } resolved)
            return false;

        if (!resolved.CanWatch)
        {
            refusal = SessionCodeRefusal.JoinCodeCantWatch();
            return false;
        }

        sessionId = resolved.SessionId;
        return true;
    }

    /// <summary>Gets the latest live position per runner for a session, by invite code. No auth required.</summary>
    [HttpGet("/session-invites/{inviteCode}/locations")]
    [ProducesResponseType(typeof(IReadOnlyList<RunnerPosition[]>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public IActionResult GetLocationsByInviteCode(string inviteCode)
    {
        if (!TryResolveForWatching(inviteCode, out var sessionId, out var refusal))
            return refusal;

        // Watchers only see a session live, so one that is over has nothing to show.
        var now = timeProvider.GetUtcNow();
        if (store.IsSessionOver(sessionId, now))
            return Ok(Array.Empty<RunnerPosition[]>());

        // A group's members are out on Go, whose positions aren't the group's own: add each one's live Go position,
        // as the group's rule lets a watcher see it (see SessionStore.GroupWatch.cs). Anyone who sent to the session
        // itself (the session map) is shown from that, as before.
        var own = store.GetLatestPositions(sessionId);
        var named = own.Select(p => p[0].RunnerName).ToHashSet();
        var fromGo = store.GetGroupWatchPositions(sessionId, now).Where(p => !named.Contains(p[0].RunnerName));
        return Ok(own.Concat(fromGo).ToList());
    }

    /// <summary>
    /// The last 30 minutes of a live session's positions as NDJSON, by invite code, for the trails a watcher
    /// can turn on. Empty once the session is over. No auth required, so the limit is fixed here.
    /// </summary>
    [HttpGet("/session-invites/{inviteCode}/trail")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public IActionResult GetTrailByInviteCode(string inviteCode)
    {
        if (!TryResolveForWatching(inviteCode, out var sessionId, out var refusal))
            return refusal;

        var now = timeProvider.GetUtcNow();
        if (store.IsSessionOver(sessionId, now))
            return Content("", "application/x-ndjson");

        var (ndjson, _) = store.GetRecordingWindowAsNdjson(sessionId, now - SessionStore.TrailLength, null);
        return Content(ndjson, "application/x-ndjson");
    }

    /// <summary>Admin/ops: downloads the session's recording as NDJSON (application/x-ndjson), by invite code.</summary>
    [HttpGet("/session-invites/{inviteCode}/recording")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public IActionResult GetRecordingByInviteCode(string inviteCode, DateTimeOffset? since, DateTimeOffset? until)
    {
        if (!auth.IsAuthorized(Request))
            return Unauthorized();

        // The admin may use either of a race's codes.
        if (store.ResolveSessionCode(inviteCode)?.SessionId is not { } sessionId)
            return NotFound(new { error = "Invite not found." });

        if (!store.HasRecording(sessionId))
            return NotFound();

        return RecordingResult(sessionId, since, until);
    }

    /// <summary>Admin/ops: gets recording start/latest timestamps for a session, by invite code.</summary>
    [HttpGet("/session-invites/{inviteCode}/recording/meta")]
    [ProducesResponseType(typeof(RecordingMeta), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public IActionResult GetRecordingMetaByInviteCode(string inviteCode)
    {
        if (!auth.IsAuthorized(Request))
            return Unauthorized();

        // The admin may use either of a race's codes.
        if (store.ResolveSessionCode(inviteCode)?.SessionId is not { } sessionId)
            return NotFound(new { error = "Invite not found." });

        var meta = store.GetRecordingMeta(sessionId);
        return meta is null ? NotFound() : Ok(meta);
    }

    /// <summary>Downloads the session's GPX route (application/gpx+xml), by invite code. No auth required.</summary>
    [HttpGet("/session-invites/{inviteCode}/route")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public IActionResult GetRouteByInviteCode(string inviteCode)
    {
        if (!TryResolveForWatching(inviteCode, out var sessionId, out var refusal))
            return refusal;

        var gpx = store.GetRoute(sessionId);
        return gpx is null ? NotFound() : Content(gpx, "application/gpx+xml");
    }

    /// <summary>The session's message pins, by invite code, for the web viewer. No auth required.</summary>
    [HttpGet("/session-invites/{inviteCode}/pins")]
    [ProducesResponseType(typeof(IReadOnlyList<MapMessagePin>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public IActionResult GetPinsByInviteCode(string inviteCode)
    {
        return TryResolveForWatching(inviteCode, out var sessionId, out var refusal)
            ? Ok(store.GetSessionPins(sessionId, viewerId: null))
            : refusal;
    }

    /// <summary>
    /// The session's message pins, oldest first, without anyone the caller has blocked or been blocked
    /// by. Each says whether the caller wrote it and whether they may delete it.
    /// </summary>
    [HttpGet("/sessions/{sessionId}/pins")]
    [ProducesResponseType(typeof(IReadOnlyList<MapMessagePin>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public IActionResult GetPins(string sessionId)
    {
        if (!userAuth.TryAuthenticate(Request, out var user))
            return Unauthorized();

        if (!store.CanReadSession(sessionId, user.UserId))
            return StatusCode(StatusCodes.Status403Forbidden);

        return Ok(store.GetSessionPins(sessionId, user.UserId));
    }

    /// <summary>
    /// Drops a message pin in the session, labelled with the caller's session name. Runners with the "map-pins"
    /// feature only (403 otherwise). 409
    /// when the caller or the session already has the most pins allowed (see <see cref="MapPinRules"/>);
    /// 400 for a bad position or message.
    /// </summary>
    [HttpPost("/sessions/{sessionId}/pins")]
    [ProducesResponseType(typeof(MapMessagePin), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public IActionResult CreatePin(string sessionId, [FromBody] CreateMapPinRequest? request)
    {
        if (!userAuth.TryAuthenticate(Request, out var user))
            return Unauthorized();

        if (!store.CanWriteLocation(sessionId, user.UserId) || !features.ForUser(user.UserId).Contains(Features.MapPins))
            return StatusCode(StatusCodes.Status403Forbidden);

        var (message, error) = MapPinRules.Validate(request);
        if (message is null)
            return BadRequest(new { error });

        var result = store.CreateSessionPin(sessionId, user.UserId, request!.Latitude!.Value, request.Longitude!.Value, message, timeProvider.GetUtcNow());
        return result.Outcome switch
        {
            MapPinCreateOutcome.Created => Ok(result.Pin),
            MapPinCreateOutcome.Full => Conflict(new { error = $"This session already has {MapPinRules.MaxPinsPerSession} pins." }),
            MapPinCreateOutcome.OutOfPins => Conflict(new { error = "You've used all your pins. Delete one to drop another." }),
            _ => StatusCode(StatusCodes.Status403Forbidden),
        };
    }

    /// <summary>Deletes a session pin. Only its author or the session's owner may; 404 when there is no such pin.</summary>
    [HttpDelete("/sessions/{sessionId}/pins/{pinId}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public IActionResult DeletePin(string sessionId, string pinId)
    {
        if (!userAuth.TryAuthenticate(Request, out var user))
            return Unauthorized();

        if (!store.CanReadSession(sessionId, user.UserId))
            return StatusCode(StatusCodes.Status403Forbidden);

        return store.DeleteSessionPin(sessionId, pinId, user.UserId) switch
        {
            null => NotFound(),
            false => StatusCode(StatusCodes.Status403Forbidden),
            true => NoContent(),
        };
    }

    /// <summary>Lists runners who have joined the session (not just those actively tracking).</summary>
    [HttpGet("/sessions/{sessionId}/runners")]
    [ProducesResponseType(typeof(IReadOnlyList<SessionRunner>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public IActionResult GetSessionRunners(string sessionId)
    {
        if (!userAuth.TryAuthenticate(Request, out var user))
            return Unauthorized();

        if (!store.CanReadSession(sessionId, user.UserId))
            return StatusCode(StatusCodes.Status403Forbidden);

        return Ok(store.GetSessionRunners(sessionId, user.UserId));
    }

    /// <summary>Removes the caller's own membership from a session.</summary>
    [HttpDelete("/me/sessions/{sessionId}/membership")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public IActionResult LeaveSession(string sessionId)
    {
        if (!userAuth.TryAuthenticate(Request, out var user))
            return Unauthorized();

        return store.LeaveSession(sessionId, user.UserId) ? NoContent() : NotFound();
    }

    /// <summary>Lists users the caller has blocked, most recently blocked first.</summary>
    [HttpGet("/me/blocks")]
    [ProducesResponseType(typeof(IReadOnlyList<BlockedUser>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public IActionResult GetBlockedUsers()
    {
        if (!userAuth.TryAuthenticate(Request, out var user))
            return Unauthorized();

        return Ok(store.GetBlockedUsers(user.UserId));
    }

    /// <summary>
    /// Blocks a user account-level, cross-session. Immediately ends any session membership
    /// the blocked user shares with the caller; the block also prevents the blocked user from
    /// joining any session the caller owns in the future.
    /// </summary>
    [HttpPost("/me/blocks/{userId}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public IActionResult BlockUser(string userId)
    {
        if (!userAuth.TryAuthenticate(Request, out var user))
            return Unauthorized();

        if (string.IsNullOrWhiteSpace(userId))
            return BadRequest(new { error = "Invalid user ID." });

        if (userId == user.UserId)
            return BadRequest(new { error = "You can't block yourself." });

        store.BlockUser(user.UserId, userId);
        return NoContent();
    }

    /// <summary>Unblocks a user. Does not restore any session membership the block ended.</summary>
    [HttpDelete("/me/blocks/{userId}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public IActionResult UnblockUser(string userId)
    {
        if (!userAuth.TryAuthenticate(Request, out var user))
            return Unauthorized();

        return store.UnblockUser(user.UserId, userId) ? NoContent() : NotFound();
    }

    /// <summary>Admin/ops: replaces a session's saved recording with an uploaded NDJSON body (any Content-Type; the body is read raw).</summary>
    [HttpPost("/sessions/{sessionId}/recording")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> UploadRecording(string sessionId)
    {
        if (!auth.IsAuthorized(Request))
            return Unauthorized();

        if (string.IsNullOrWhiteSpace(sessionId))
            return BadRequest(new { error = "Invalid session ID." });

        using var reader = new StreamReader(Request.Body);
        var content = await reader.ReadToEndAsync();

        try
        {
            store.SaveRecording(sessionId, content);
        }
        catch (JsonException)
        {
            return BadRequest(new { error = "Invalid NDJSON recording." });
        }
        catch (LocationUpdateValidationException ex)
        {
            return BadRequest(new { error = "Invalid NDJSON recording.", details = ex.Errors });
        }

        logger.LogInformation("Uploaded recording for {Session} ({Bytes} bytes)", sessionId, content.Length);
        return Ok(new { sessionId = sessionId });
    }

    /// <summary>Admin/ops: downloads a session's recording as NDJSON (application/x-ndjson).</summary>
    [HttpGet("/sessions/{sessionId}/recording")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public IActionResult DownloadRecording(string sessionId, DateTimeOffset? since, DateTimeOffset? until)
    {
        if (!auth.IsAuthorized(Request))
            return Unauthorized();

        if (string.IsNullOrWhiteSpace(sessionId))
            return BadRequest(new { error = "Invalid session ID." });

        if (!store.HasRecording(sessionId))
            return NotFound();

        return RecordingResult(sessionId, since, until);
    }

    /// <summary>Admin/ops: deletes a session's saved recording.</summary>
    [HttpDelete("/sessions/{sessionId}/recording")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public IActionResult DeleteRecording(string sessionId)
    {
        if (!auth.IsAuthorized(Request))
            return Unauthorized();

        if (string.IsNullOrWhiteSpace(sessionId))
            return BadRequest(new { error = "Invalid session ID." });

        if (!store.DeleteRecording(sessionId))
            return NotFound();

        logger.LogInformation("Deleted recording for {Session}", sessionId);
        return NoContent();
    }

    /// <summary>Issues a short-lived token that lets the web route-upload page add a route to this session. Organiser only.</summary>
    [HttpPost("/sessions/{sessionId}/route-upload-token")]
    [ProducesResponseType(typeof(IssuedRouteUploadToken), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public IActionResult CreateRouteUploadToken(string sessionId)
    {
        if (!userAuth.TryAuthenticate(Request, out var user))
            return Unauthorized();

        if (string.IsNullOrWhiteSpace(sessionId))
            return BadRequest(new { error = "Invalid session ID." });

        if (!store.IsGroupOwner(sessionId, user.UserId))
            return RouteChangeRefused();

        return Ok(routeUploadAuth.CreateToken(sessionId));
    }

    /// <summary>
    /// The session's GPX route (application/gpx+xml) for a member of it, or the admin, by session id. The group-admin page uses this:
    /// the by-invite-code download refuses a join code once the group has a watch code.
    /// </summary>
    [HttpGet("/sessions/{sessionId}/route")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public IActionResult GetRoute(string sessionId)
    {
        if (!auth.IsAuthorized(Request))
        {
            if (!userAuth.TryAuthenticate(Request, out var user))
                return Unauthorized();

            if (!store.CanReadSession(sessionId, user.UserId))
                return NotFound();
        }

        var gpx = store.GetRoute(sessionId);
        return gpx is null ? NotFound() : Content(gpx, "application/gpx+xml");
    }

    // Everyone in a group sees its route, so only its organiser may change it.
    private ObjectResult RouteChangeRefused() =>
        StatusCode(StatusCodes.Status403Forbidden, new { error = "Only the organiser can change the group's route." });

    /// <summary>Replaces a session's GPX route with an uploaded body (raw XML text). Accepts the admin bearer token, the organiser's user token, or a route-upload token for this session.</summary>
    [HttpPost("/sessions/{sessionId}/route")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> UploadRoute(string sessionId)
    {
        if (!auth.IsAuthorized(Request) && routeUploadAuth.IsAuthorized(Request, sessionId))
        {
            // Authorized by a route-upload token scoped to this session; nothing more to check.
        }
        else if (!auth.IsAuthorized(Request))
        {
            if (!userAuth.TryAuthenticate(Request, out var user))
                return Unauthorized();

            if (string.IsNullOrWhiteSpace(sessionId))
                return BadRequest(new { error = "Invalid session ID." });

            if (!store.IsGroupOwner(sessionId, user.UserId))
                return RouteChangeRefused();
        }
        else if (string.IsNullOrWhiteSpace(sessionId))
        {
            return BadRequest(new { error = "Invalid session ID." });
        }

        using var reader = new StreamReader(Request.Body);
        var content = await reader.ReadToEndAsync();

        try
        {
            store.SaveRoute(sessionId, content);
        }
        catch (ArgumentException)
        {
            return BadRequest(new { error = "Invalid GPX route." });
        }

        logger.LogInformation("Uploaded route for {Session} ({Bytes} bytes)", sessionId, content.Length);
        return Ok(new { sessionId = sessionId });
    }

    /// <summary>Deletes a session's saved GPX route. Accepts either the admin bearer token or the organiser's user token.</summary>
    [HttpDelete("/sessions/{sessionId}/route")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public IActionResult DeleteRoute(string sessionId)
    {
        if (!auth.IsAuthorized(Request))
        {
            if (!userAuth.TryAuthenticate(Request, out var user))
                return Unauthorized();

            if (string.IsNullOrWhiteSpace(sessionId))
                return BadRequest(new { error = "Invalid session ID." });

            if (!store.IsGroupOwner(sessionId, user.UserId))
                return RouteChangeRefused();
        }
        else if (string.IsNullOrWhiteSpace(sessionId))
        {
            return BadRequest(new { error = "Invalid session ID." });
        }

        if (!store.DeleteRoute(sessionId))
            return NotFound();

        logger.LogInformation("Deleted route for {Session}", sessionId);
        return NoContent();
    }

    /// <summary>Admin/ops: clears live positions for a session. The saved recording is untouched.</summary>
    [HttpDelete("/sessions/{sessionId}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public IActionResult ClearSession(string sessionId)
    {
        if (!auth.IsAuthorized(Request))
            return Unauthorized();

        if (string.IsNullOrWhiteSpace(sessionId))
            return BadRequest(new { error = "Invalid session ID." });

        store.ClearSession(sessionId);
        return NoContent();
    }

    /// <summary>Admin/ops: merges a source session's recorded records into a target session, then removes the source recording.</summary>
    [HttpPost("/sessions/{targetId}/merge-from/{sourceId}")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public IActionResult MergeSession(string targetId, string sourceId)
    {
        if (!auth.IsAuthorized(Request))
            return Unauthorized();

        if (string.IsNullOrWhiteSpace(targetId) || string.IsNullOrWhiteSpace(sourceId))
            return BadRequest(new { error = "Invalid session ID." });

        if (!store.HasRecording(sourceId))
            return NotFound(new { error = $"Source session '{sourceId}' not found" });

        var rows = store.MergeSession(sourceId, targetId);
        logger.LogInformation("Merged session {Source} into {Target} ({Rows} records)", sourceId, targetId, rows);
        return Ok(new { sourceId = sourceId, targetId = targetId, recordsMerged = rows });
    }

    // Omitting since/until preserves the original "whole latest run" behavior; passing either
    // switches to the windowed, run-clamped query used by the live scrubber.
    private IActionResult RecordingResult(string sessionId, DateTimeOffset? since, DateTimeOffset? until)
    {
        if (since is null && until is null)
        {
            var ndjson = store.GetRecordingAsNdjson(sessionId);
            return Content(ndjson, "application/x-ndjson");
        }

        var (windowNdjson, truncated) = store.GetRecordingWindowAsNdjson(sessionId, since, until);
        if (truncated)
            Response.Headers.Append("X-Truncated", "true");
        return Content(windowNdjson, "application/x-ndjson");
    }

}
