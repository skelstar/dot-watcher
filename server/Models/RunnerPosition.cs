namespace DotWatcher.Server;

public record RunnerPosition(
    string RunnerName,
    double Latitude,
    double Longitude,
    double? Heading,
    DateTimeOffset Timestamp,
    // Self-reported heartbeat from the client's POST — when it expects to post next. Null for
    // older clients, the demo runner, or any pre-2026-08-12 row (persisted since then; see
    // AddPosition). Additive field: see .ai/plans/POST-nextExpectedAt.md.
    DateTimeOffset? NextExpectedAt = null,
    // Self-reported NWPath.isUltraConstrained from the client's POST — see LocationUpdate.cs for
    // why this isn't called IsSatellite. False for older clients, the demo runner, or any
    // pre-2026-08-12 row (persisted since then; see AddPosition).
    bool IsUltraConstrained = false,
    // Self-reported UIDevice.batteryLevel (0-100) from the client's POST. Null for older clients,
    // Android, the demo runner, or any pre-2026-09 row, and whenever the reporting device's
    // battery monitoring is unavailable — never inferred as a dead battery. See
    // .ai/plans/battery-level-reporting.md.
    int? BatteryLevel = null,
    // Set only on casual positions (GET /casual/live and the POST /location reply for casual), so
    // one shape serves named and casual sessions; see .ai/plans/unify-position-model.md.
    // InSession is the lock: out in a named session rather than casually. IsSelf marks the caller's
    // own dot. DisplayName is the account's display name (its initials), for the letters on the dot, because
    // RunnerName can be a crew nickname ("Sean" would be cut down to "SE"). In a group shown by number it's the number
    // instead, so the group never gets the account's initials (.ai/plans/scan-and-run.md).
    bool InSession = false,
    bool IsSelf = false,
    string? DisplayName = null,
    // Casual only: shown because the viewer shares an active group with them, not because they are crew.
    // Phones draw these dots in a faint version of the colour. Left out when false.
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    bool InGroup = false,
    // Casual only: the account behind a named dot that isn't the viewer's own (crew and group members), so
    // the Go map can offer to block or report them. Left out when null.
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    string? UserId = null,
    // Casual only: shown because of a group shown by number (.ai/plans/scan-and-run.md), so phones draw a small dot
    // with this number on a tag instead of an initials dot. RunnerName is the same number. Left out otherwise
    // (crew, who see initials, and initials groups).
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    string? RaceNumber = null,
    // A group's watch page only, under No names: a dot with no name. RunnerName is then a stand-in key. Left out when
    // false.
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    bool NoName = false
);
