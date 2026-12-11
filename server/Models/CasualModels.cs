namespace DotWatcher.Server;

// Casual tracking (see .ai/plans/casual-tracking.md). Every shape here is new and only reached by
// accounts with the "casual" feature, so none of it changes what an installed build already sees.

// HideStartArea: people who aren't in the runner's crew don't see them until they are
// CasualVisibility.StartFuzzMeters from where the run began. On unless the runner turns it off; crew
// are never affected.
//
// VisibleToCrew: whether the runner and their crew see each other. On unless the runner turns it off
// (reciprocal, like VisibleToNonCrew); with both off, nobody sees them in casual and they see nobody
// else. Watch links still work either way.
public record CasualSettings(
    bool VisibleToNonCrew,
    bool HideStartArea = true,
    bool VisibleToCrew = true
);

public record UpdateCasualSettingsRequest(
    bool? VisibleToNonCrew = null,
    bool? HideStartArea = null,
    bool? VisibleToCrew = null
);

public record CasualStartResponse(
    string SessionId,
    string RunId
);

/// <summary>
/// Someone who isn't crew. Deliberately has no name, no id and no timestamp: nothing here lets a
/// client tell two polls' dots are the same person or build a track from them.
/// <c>InGroup</c> marks a member of a "No names" group the viewer is in (see .ai/plans/group-rules.md),
/// shown at any distance; phones draw it as a "?" dot. Left out when false, so a stranger's dot is unchanged.
/// </summary>
public record NearbyDot(
    double Latitude,
    double Longitude,
    double? Heading,
    bool InSession,
    // A bot-dot (see .ai/plans/bot-dot-army.md). Omitted from the JSON when false, so a poll with no
    // bot-dots in it is byte-for-byte what it was before bot-dots existed.
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    bool IsBot = false,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    bool InGroup = false
);

/// <summary>
/// One roughly 1 km geohash cell with people out in it, for the bot-dots service (GET /admin/casual/cells).
/// Deliberately coarse: a cell centre, never a user id or an exact position.
/// </summary>
public record CasualCell(
    string Cell,
    double Latitude,
    double Longitude,
    int RealCount,
    int BotDotCount
);

/// <summary>Participants and positions use the same shape as POST /location (positions are one-element arrays).</summary>
public record CasualLiveResponse(
    IReadOnlyList<string> Participants,
    IReadOnlyList<RunnerPosition[]> Positions,
    IReadOnlyList<NearbyDot> Nearby,
    // Which of the people above (the viewer and their visible crew, never anonymous dots) have loaded a
    // route. Only a reference: the GPX itself is fetched from GET /casual/runs/{runId}/route when
    // UploadedAt changes, so a poll stays small. Absent from older servers.
    IReadOnlyList<CasualRouteRef>? Routes = null,
    // Message pins dropped by the same people (the viewer and visible crew) on their current runs,
    // oldest first. Sent whole: at most MapPinRules.MaxPins short messages per run. Absent from older servers.
    IReadOnlyList<MapMessagePin>? Pins = null,
    // Join areas of groups near the viewer that ask for an entry code (see .ai/plans/go-and-groups.md).
    // A coded group can't be joined without the organiser's code, so its meeting point isn't secret:
    // phones draw it as a yellow circle. Only sent to "groups" accounts while they are out; absent otherwise.
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    IReadOnlyList<GroupArea>? GroupAreas = null,
    // How many server notifications are waiting (see .ai/plans/server-notifications.md); the phone takes them with
    // POST /me/alerts/take. Absent when none, so a normal reply doesn't grow.
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    int? Alerts = null
);

/// <summary>A coded group's join area: its name, the join location and the radius in metres.</summary>
public record GroupArea(string SessionId, string Name, double Latitude, double Longitude, int RadiusMeters);

/// <summary>A route loaded by someone the viewer can see. <see cref="RunnerName"/> matches that person's
/// entry in <see cref="CasualLiveResponse.Participants"/>.</summary>
public record CasualRouteRef(string RunnerName, string RunId, DateTimeOffset UploadedAt);

/// <summary>One person currently out, as held in the store's live snapshot.</summary>
public record CasualLiveEntry(
    string UserId,
    RunnerPosition Position,
    bool InSession,
    bool VisibleToNonCrew,
    double? StartLatitude,
    double? StartLongitude,
    // When the server received the position. "Out" is judged from this, never from the phone's
    // own clock (Position.Timestamp), which can be wrong.
    DateTimeOffset ReceivedAt,
    // The runner's own setting: when true, non-crew don't see them near where the run began.
    bool HideStartArea = true,
    // The runner's own setting: when false, their crew don't see them.
    bool VisibleToCrew = true,
    // The account is a bot-dot (username starts with BotDots.UsernamePrefix).
    bool IsBot = false,
    // The run this position belongs to; null where it isn't known (a watch-link check).
    string? RunId = null
);

public enum CasualPostOutcome
{
    // No open run (never started, stopped, or closed as abandoned). The client should start again.
    NoRun,
    // Stored and now shown as the runner's current position.
    Live,
    // Stored, but older than the stale window (a queued position flushed late), so it is kept for
    // replay and doesn't change where the runner is shown.
    Historical,
}

public record CasualPostResult(CasualPostOutcome Outcome, CasualLiveEntry? Self = null);

/// <summary>What the casual endpoints need to know about an account, read in one query.</summary>
public record CasualAccount(
    bool VisibleToNonCrew,
    IReadOnlyList<string> GrantedFeatures,
    bool HideStartArea = true,
    bool VisibleToCrew = true);

/// <summary>A new watch link for the caller's current run. <see cref="Path"/> is relative to the web
/// site (<c>/watch/{token}</c>); each client builds the full link with its own web base URL.</summary>
public record CasualWatchLinkResponse(string Token, string Path);

/// <summary>Where the watched runner was last heard from, on the server's clock.</summary>
public record WatchPosition(
    double Latitude,
    double Longitude,
    double? Heading,
    DateTimeOffset Timestamp,
    DateTimeOffset ReceivedAt
);

/// <summary>
/// What someone with a watch link sees: one runner, by initials, and nothing else. <see cref="Ended"/>
/// once the run has stopped (no position is returned then); <see cref="Live"/> while the server has
/// heard from the runner recently enough to call them out.
/// </summary>
public record CasualWatchView(
    string Label,
    bool Ended,
    bool Live,
    WatchPosition? Position,
    // True while the runner has a route loaded; fetch it from GET /watch/{token}/route.
    bool HasRoute = false,
    // The runner's message pins on this run, oldest first; empty once the run has ended.
    IReadOnlyList<MapMessagePin>? Pins = null
);

/// <summary>Admin: one casual ("Go") run, for picking one to replay. Times are ISO 8601. The position
/// bounds are on the phone's clock, as the recording is.</summary>
public record AdminCasualRun(
    string RunId,
    string UserId,
    string Username,
    string DisplayName,
    DateTimeOffset StartedAt,
    DateTimeOffset? EndedAt,
    bool StoppedByUser,
    int PositionCount,
    DateTimeOffset? FirstPositionAt,
    DateTimeOffset? LastPositionAt
);
