using System.Text.Json;
using Npgsql;
using NpgsqlTypes;

namespace DotWatcher.Server;

// The owner's replay of their group (/group/replay/{invite}, see .ai/plans/group-admin.md, "Replay"). Members track
// on Go, whose positions are stored for Go only, so the group's replay is put together when asked: each member's Go
// positions from while they were in the group, plus anything sent to the group itself. Only the owner and the
// admin get it, so everyone is in it under every "who can see whom" rule. Positions are purged on the usual schedules.
public partial class SessionStore
{
    // Shared by the meta and recording queries. @createdAt and @overAt bound the group's life; a member's Go positions
    // count only from when they joined until they left. Anyone blocked either way with the owner is left out.
    private const string GroupReplayRows = """
        FROM location_updates l
        LEFT JOIN session_members m ON m.session_id = @sessionId AND m.user_id = l.runner_user_id
        WHERE (l.session_id = @sessionId
               OR (l.session_id = @casualSessionId
                   AND m.user_id IS NOT NULL
                   AND l.timestamp::timestamptz >= GREATEST(m.joined_at::timestamptz, @createdAt)
                   AND l.timestamp::timestamptz <= LEAST(m.left_at::timestamptz, @overAt)))
          AND NOT EXISTS (
              SELECT 1 FROM blocked_users b
              WHERE (b.blocker_user_id = @ownerId AND b.blocked_user_id = l.runner_user_id)
                 OR (b.blocked_user_id = @ownerId AND b.blocker_user_id = l.runner_user_id))
        """;

    /// <summary>
    /// The group behind an invite code with its replay's time range, when the user owns it, ended or not. Null when
    /// there's no such code, it's the casual or demo session, or the user isn't the owner. A null
    /// <paramref name="ownerId"/> is the admin: any group, as its owner would see it.
    /// </summary>
    public GroupReplayInfo? GetGroupReplayInfo(string inviteCode, string? ownerId)
    {
        if (FindReplayGroup(inviteCode, ownerId) is not { } group)
            return null;

        DateTimeOffset? first = null, last = null;
        using (var conn = Connect())
        using (var cmd = conn.CreateCommand())
        {
            cmd.CommandText = $"SELECT MIN(l.timestamp::timestamptz), MAX(l.timestamp::timestamptz) {GroupReplayRows}";
            AddGroupReplayParameters(cmd, group);
            using var reader = cmd.ExecuteReader();
            if (reader.Read() && !reader.IsDBNull(0))
            {
                first = reader.GetFieldValue<DateTimeOffset>(0);
                last = reader.GetFieldValue<DateTimeOffset>(1);
            }
        }

        return new GroupReplayInfo(group.SessionId, group.Name, first, last);
    }

    /// <summary>
    /// The replay's positions as NDJSON, optionally windowed and capped like any recording fetch. Each is labelled
    /// as the group shows the member (initials, and race number in a numbered group). Null as for the info.
    /// </summary>
    public (string Ndjson, bool Truncated)? GetGroupReplayAsNdjson(
        string inviteCode, string? ownerId, DateTimeOffset? since, DateTimeOffset? until)
    {
        if (FindReplayGroup(inviteCode, ownerId) is not { } group)
            return null;

        using var conn = Connect();
        var labels = GroupReplayLabels(conn, group);

        using var cmd = conn.CreateCommand();
        cmd.CommandText = $"""
            SELECT l.runner_user_id, l.runner_name, l.latitude, l.longitude, l.heading, l.timestamp,
                   l.next_expected_at, l.is_ultra_constrained, l.battery_level
            {GroupReplayRows}
              AND (@since IS NULL OR l.timestamp::timestamptz >= @since)
              AND (@until IS NULL OR l.timestamp::timestamptz <= @until)
            ORDER BY l.timestamp::timestamptz
            LIMIT @limit
            """;
        AddGroupReplayParameters(cmd, group);
        cmd.Parameters.Add(new NpgsqlParameter("since", NpgsqlDbType.TimestampTz)
        {
            Value = (object?)since?.ToUniversalTime() ?? DBNull.Value
        });
        cmd.Parameters.Add(new NpgsqlParameter("until", NpgsqlDbType.TimestampTz)
        {
            Value = (object?)until?.ToUniversalTime() ?? DBNull.Value
        });
        cmd.Parameters.AddWithValue("@limit", MaxRecordingRows + 1);

        var positions = new List<GroupReplayPosition>();
        using (var reader = cmd.ExecuteReader())
        {
            while (reader.Read())
            {
                var (name, raceNumber) = !reader.IsDBNull(0) && labels.TryGetValue(reader.GetString(0), out var label)
                    ? label
                    : (reader.GetString(1), null);
                positions.Add(new GroupReplayPosition(
                    RunnerName: name,
                    Latitude: reader.GetDouble(2),
                    Longitude: reader.GetDouble(3),
                    Heading: reader.IsDBNull(4) ? null : reader.GetDouble(4),
                    Timestamp: DateTimeOffset.Parse(reader.GetString(5)),
                    NextExpectedAt: reader.IsDBNull(6) ? null : DateTimeOffset.Parse(reader.GetString(6)),
                    IsUltraConstrained: reader.GetBoolean(7),
                    BatteryLevel: reader.IsDBNull(8) ? null : reader.GetInt16(8),
                    RaceNumber: raceNumber));
            }
        }

        var truncated = positions.Count > MaxRecordingRows;
        if (truncated)
            positions.RemoveRange(MaxRecordingRows, positions.Count - MaxRecordingRows);

        return (string.Join("\n", positions.Select(p => JsonSerializer.Serialize(p, _jsonOptions))), truncated);
    }

    private ReplayGroup? FindReplayGroup(string inviteCode, string? ownerId)
    {
        using var conn = Connect();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT id, session_name, created_at, max_length_hours, archived_at, shown_by, owner_user_id
            FROM app_sessions
            WHERE invite_code = @inviteCode AND (@ownerId IS NULL OR owner_user_id = @ownerId)
            """;
        cmd.Parameters.AddWithValue("@inviteCode", inviteCode);
        cmd.Parameters.Add(new NpgsqlParameter("ownerId", NpgsqlDbType.Text) { Value = (object?)ownerId ?? DBNull.Value });
        using var reader = cmd.ExecuteReader();
        if (!reader.Read())
            return null;

        var sessionId = reader.GetString(0);
        if (sessionId == CasualSessionId || sessionId == DemoSessionId)
            return null;

        var createdAt = DateTimeOffset.Parse(reader.GetString(2)).ToUniversalTime();
        int? maxLengthHours = reader.IsDBNull(3) ? null : reader.GetInt16(3);
        var overAt = GroupEndsAt(createdAt, maxLengthHours);
        if (!reader.IsDBNull(4))
        {
            var archivedAt = DateTimeOffset.Parse(reader.GetString(4)).ToUniversalTime();
            if (archivedAt < overAt)
                overAt = archivedAt;
        }

        return new ReplayGroup(
            sessionId, reader.GetString(1), reader.GetString(6), createdAt, overAt,
            GroupShownBy.FromStored(reader.IsDBNull(5) ? null : reader.GetString(5)));
    }

    // A name is what tells one dot from another in the player, so members sharing initials are numbered apart.
    private static Dictionary<string, (string Name, string? RaceNumber)> GroupReplayLabels(NpgsqlConnection conn, ReplayGroup group)
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT user_id, display_name, race_number
            FROM session_members
            WHERE session_id = @sessionId
            ORDER BY joined_at, user_id
            """;
        cmd.Parameters.AddWithValue("@sessionId", group.SessionId);

        var labels = new Dictionary<string, (string, string?)>();
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            var displayName = reader.GetString(1);
            var name = displayName;
            for (var n = 2; !used.Add(name); n++)
                name = $"{displayName} {n}";

            var raceNumber = group.ShownBy == GroupShownBy.Number && !reader.IsDBNull(2) ? reader.GetString(2) : null;
            labels[reader.GetString(0)] = (name, raceNumber);
        }
        return labels;
    }

    private void AddGroupReplayParameters(NpgsqlCommand cmd, ReplayGroup group)
    {
        cmd.Parameters.AddWithValue("@sessionId", group.SessionId);
        cmd.Parameters.AddWithValue("@casualSessionId", CasualSessionId);
        cmd.Parameters.AddWithValue("@ownerId", group.OwnerId);
        cmd.Parameters.AddWithValue("@createdAt", group.CreatedAt);
        cmd.Parameters.AddWithValue("@overAt", group.OverAt);
    }

    private sealed record ReplayGroup(
        string SessionId, string Name, string OwnerId, DateTimeOffset CreatedAt, DateTimeOffset OverAt, string ShownBy);
}

/// <summary>The owner's replay of a group: its id, name and the time its positions cover (null when none are left).</summary>
public record GroupReplayInfo(string SessionId, string Name, DateTimeOffset? RunStartTimestamp, DateTimeOffset? LatestTimestamp);

/// <summary>One line of a group replay's NDJSON.</summary>
public record GroupReplayPosition(
    string RunnerName,
    double Latitude,
    double Longitude,
    double? Heading,
    DateTimeOffset Timestamp,
    DateTimeOffset? NextExpectedAt,
    bool IsUltraConstrained,
    int? BatteryLevel,
    string? RaceNumber);
