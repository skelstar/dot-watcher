using Npgsql;
using NpgsqlTypes;

namespace DotWatcher.Server;

// Scan and Run, step 7 (see .ai/plans/scan-and-run.md): the organiser's screen. Everyone in a group (not its organiser),
// with whether they've started, are sharing or have stopped, and when the server last heard from them. Members go out
// on Go, so this reads their Go positions since the group was made. Only the organiser and admins see it; the
// controllers check that.
public partial class SessionStore
{
    /// <summary>How long a runner can be sharing without a position before they go to the top as "Not seen".</summary>
    public static readonly TimeSpan EntrantNotSeenAfter = TimeSpan.FromMinutes(15);

    /// <summary>
    /// The group's entrants, Not seen first (longest first), then Sharing, Not started and Stopped, each by race number
    /// or name. Null when there's no such group, or it's the casual or demo session.
    /// </summary>
    public IReadOnlyList<Entrant>? GetEntrants(string sessionId, DateTimeOffset now)
    {
        if (sessionId == CasualSessionId || sessionId == DemoSessionId)
            return null;

        using var conn = Connect();
        using (var exists = conn.CreateCommand())
        {
            exists.CommandText = "SELECT 1 FROM app_sessions WHERE id = @sessionId";
            exists.Parameters.AddWithValue("@sessionId", sessionId);
            if (exists.ExecuteScalar() is null)
                return null;
        }

        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT m.user_id, m.race_number, m.member_name, m.display_name, m.joined_at,
                   EXISTS (SELECT 1 FROM casual_runs r WHERE r.user_id = m.user_id AND r.ended_at IS NULL),
                   last.received_at, last.latitude, last.longitude
            FROM session_members m
            JOIN app_sessions s ON s.id = m.session_id
            LEFT JOIN LATERAL (
                SELECT l.received_at, l.latitude, l.longitude
                FROM location_updates l
                WHERE l.runner_user_id = m.user_id
                  AND l.session_id = @casualSessionId
                  AND l.received_at IS NOT NULL
                  AND l.received_at >= s.created_at
                ORDER BY l.received_at DESC
                LIMIT 1
            ) last ON TRUE
            WHERE m.session_id = @sessionId AND m.left_at IS NULL AND m.user_id <> s.owner_user_id
            """;
        cmd.Parameters.AddWithValue("@sessionId", sessionId);
        cmd.Parameters.AddWithValue("@casualSessionId", CasualSessionId);

        var entrants = new List<Entrant>();
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            var isOut = reader.GetBoolean(5);
            DateTimeOffset? lastSeen = reader.IsDBNull(6) ? null : DateTimeOffset.Parse(reader.GetString(6));
            var (state, notSeen) = EntrantStatus(isOut, lastSeen, now);
            entrants.Add(new Entrant(
                UserId: reader.GetString(0),
                RaceNumber: reader.IsDBNull(1) ? null : reader.GetString(1),
                Name: reader.IsDBNull(2) ? null : reader.GetString(2),
                DisplayName: reader.GetString(3),
                JoinedAt: reader.GetString(4),
                State: state,
                NotSeen: notSeen,
                LastSeenAt: lastSeen?.ToString("O"),
                Latitude: reader.IsDBNull(7) ? null : reader.GetDouble(7),
                Longitude: reader.IsDBNull(8) ? null : reader.GetDouble(8)));
        }

        return entrants
            .OrderBy(e => e.NotSeen ? 0 : e.State switch
            {
                EntrantState.Sharing => 1,
                EntrantState.NotStarted => 2,
                _ => 3,
            })
            // Not seen: the longest silence first. Everyone else by number (numbers as numbers where they are), then name.
            .ThenBy(e => e.NotSeen ? e.LastSeenAt ?? "" : "")
            .ThenBy(e => int.TryParse(e.RaceNumber, out var n) ? n : int.MaxValue)
            .ThenBy(e => e.RaceNumber ?? e.DisplayName, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    /// <summary>
    /// An entrant's state from whether they're out on Go now and when they were last heard from since the group began.
    /// Out on Go but nothing heard for 15 minutes or more (or nothing yet) is "not seen": no signal, or a flat phone.
    /// </summary>
    public static (string State, bool NotSeen) EntrantStatus(bool isOut, DateTimeOffset? lastSeen, DateTimeOffset now)
    {
        var state = isOut ? EntrantState.Sharing : lastSeen is null ? EntrantState.NotStarted : EntrantState.Stopped;
        var notSeen = isOut && (lastSeen is not { } seen || now - seen >= EntrantNotSeenAfter);
        return (state, notSeen);
    }

    /// <summary>
    /// The group-admin page's header (see .ai/plans/group-admin.md): the group behind an invite code, when the user
    /// organises it. Null when there's no such code, it's the casual or demo session, or the user isn't the owner, so
    /// the caller can't tell those apart. A null <paramref name="userId"/> is the admin: any group.
    /// </summary>
    public GroupAdminInfo? GetGroupAdminInfo(string inviteCode, string? userId)
    {
        using var conn = Connect();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT id, session_name, shown_by
            FROM app_sessions
            WHERE invite_code = @inviteCode AND (@userId IS NULL OR owner_user_id = @userId) AND archived_at IS NULL
            """;
        cmd.Parameters.AddWithValue("@inviteCode", inviteCode);
        cmd.Parameters.Add(new NpgsqlParameter("userId", NpgsqlDbType.Text) { Value = (object?)userId ?? DBNull.Value });
        using var reader = cmd.ExecuteReader();
        if (!reader.Read())
            return null;

        var sessionId = reader.GetString(0);
        if (sessionId == CasualSessionId || sessionId == DemoSessionId)
            return null;

        var name = reader.GetString(1);
        var shownBy = GroupShownBy.FromStored(reader.IsDBNull(2) ? null : reader.GetString(2));
        reader.Close();
        return new GroupAdminInfo(sessionId, name, shownBy, HasRoute(sessionId));
    }

    public string? GetGroupOwnerId(string sessionId)
    {
        using var conn = Connect();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT owner_user_id FROM app_sessions WHERE id = @id";
        cmd.Parameters.AddWithValue("@id", sessionId);
        return cmd.ExecuteScalar() as string;
    }

    /// <summary>Whether the user organises the group (owns the session).</summary>
    public bool IsGroupOwner(string sessionId, string userId)
    {
        using var conn = Connect();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT 1 FROM app_sessions WHERE id = @sessionId AND owner_user_id = @userId";
        cmd.Parameters.AddWithValue("@sessionId", sessionId);
        cmd.Parameters.AddWithValue("@userId", userId);
        return cmd.ExecuteScalar() is not null;
    }

    /// <summary>
    /// The organiser takes someone out of their group, as if they'd left, and frees their race number. Never the
    /// organiser themselves. False when they weren't in it.
    /// </summary>
    public bool RemoveEntrant(string sessionId, string ownerUserId, string userId)
    {
        if (userId == ownerUserId)
            return false;

        using var conn = Connect();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            UPDATE session_members
            SET left_at = @now, race_number = NULL
            WHERE session_id = @sessionId AND user_id = @userId AND left_at IS NULL
              AND EXISTS (SELECT 1 FROM app_sessions s WHERE s.id = @sessionId AND s.owner_user_id = @ownerUserId)
            """;
        cmd.Parameters.AddWithValue("@now", DateTimeOffset.UtcNow.ToString("O"));
        cmd.Parameters.AddWithValue("@sessionId", sessionId);
        cmd.Parameters.AddWithValue("@userId", userId);
        cmd.Parameters.AddWithValue("@ownerUserId", ownerUserId);
        return cmd.ExecuteNonQuery() > 0;
    }
}

/// <summary>Where an entrant stands: not out on Go since the group began, out now, or out and back. Sent as this text.</summary>
public static class EntrantState
{
    public const string NotStarted = "not_started";
    public const string Sharing = "sharing";
    public const string Stopped = "stopped";
}

/// <summary>
/// Someone in a group, for its organiser's screen (.ai/plans/scan-and-run.md, step 7). <c>NotSeen</c>: sharing, but
/// nothing heard for 15 minutes or more, which may just mean no signal. The position is their last one since the
/// group began, if any.
/// </summary>
public record Entrant(
    string UserId,
    string? RaceNumber,
    string? Name,
    string DisplayName,
    string JoinedAt,
    string State,
    bool NotSeen,
    string? LastSeenAt,
    double? Latitude,
    double? Longitude);

/// <summary>What the group-admin page needs to know about a group: its id (for the other owner-only calls), name, how it shows members, and whether it has a route.</summary>
public record GroupAdminInfo(string SessionId, string Name, string ShownBy, bool HasRoute);
