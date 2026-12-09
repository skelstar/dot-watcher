using System.Collections.Concurrent;
using Npgsql;

namespace DotWatcher.Server;

// Server notifications (see .ai/plans/server-notifications.md). The server decides who should hear about something
// and writes one row per person. A reply the phone already gets (the Go POST /location, GET /casual/live, GET /me)
// then carries a count, the phone takes them with POST /me/alerts/take and shows them as local notifications. No
// push service. Settings stay on the phone, which drops the kinds it has switched off; group_joined is the
// exception, turned on per group by its organiser (app_sessions.alert_on_join).
public partial class SessionStore
{
    public const string CrewJoinedKind = "crew_joined";
    public const string GroupJoinedKind = "group_joined";
    public const string GroupNearbyKind = "group_nearby";

    /// <summary>How long a crew_joined or group_nearby alert is news. The phone asks within seconds while out.</summary>
    public static readonly TimeSpan ShortAlertLifetime = TimeSpan.FromMinutes(10);

    /// <summary>The same kind about the same person isn't repeated within this (a signal drop-out, a quick rejoin).</summary>
    public static readonly TimeSpan AlertRepeatWindow = TimeSpan.FromMinutes(30);

    /// <summary>How often a runner's position is checked against groups' join zones.</summary>
    public static readonly TimeSpan GroupNearbyCheckInterval = TimeSpan.FromMinutes(1);

    private readonly ConcurrentDictionary<string, DateTimeOffset> _groupNearbyCheckedAt = new();

    private static void InitializeNotifications(NpgsqlConnection conn)
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            CREATE TABLE IF NOT EXISTS notifications (
                id          TEXT PRIMARY KEY,
                user_id     TEXT NOT NULL REFERENCES users(id) ON DELETE CASCADE,
                kind        TEXT NOT NULL,
                title       TEXT NOT NULL,
                body        TEXT NOT NULL,
                tap         TEXT,
                -- Who it's about (for "not again within 30 minutes"), and the group it's about, if any. No foreign
                -- keys: a row outlives neither for long, and deleting a group or account mustn't fail on them.
                subject_id  TEXT,
                group_id    TEXT,
                -- group_joined only: who joined and the group's name, so several waiting joins can be shown as one.
                lead_name   TEXT,
                group_name  TEXT,
                created_at  TEXT NOT NULL,
                expires_at  TEXT NOT NULL,
                taken_at    TEXT,
                shown_at    TEXT,
                tapped_at   TEXT
            );
            CREATE INDEX IF NOT EXISTS idx_notifications_waiting ON notifications(user_id) WHERE taken_at IS NULL;
            CREATE INDEX IF NOT EXISTS idx_notifications_about ON notifications(user_id, kind, subject_id);
            CREATE INDEX IF NOT EXISTS idx_notifications_created ON notifications(created_at);

            -- The organiser's "Get a notification when someone joins (in app)", per group. Off unless they choose it.
            ALTER TABLE app_sessions ADD COLUMN IF NOT EXISTS alert_on_join BOOLEAN NOT NULL DEFAULT FALSE;
            """;
        cmd.ExecuteNonQuery();
    }

    // ---- Reading and taking --------------------------------------------------------------------------

    /// <summary>How many alerts are waiting for this person; null when none, so a reply leaves the field out.</summary>
    public int? WaitingAlertCount(string userId, DateTimeOffset now)
    {
        using var conn = Connect();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT COUNT(1) FROM notifications WHERE user_id = @userId AND taken_at IS NULL AND expires_at > @now";
        cmd.Parameters.AddWithValue("@userId", userId);
        cmd.Parameters.AddWithValue("@now", ToIso(now));
        var count = Convert.ToInt32(cmd.ExecuteScalar() ?? 0);
        return count > 0 ? count : null;
    }

    /// <summary>
    /// The waiting alerts, oldest first, marked taken so they aren't returned again. Expired ones are never
    /// returned. Several group_joined alerts for the same group become one: "Aroha and 2 others joined Hill reps".
    /// </summary>
    public IReadOnlyList<ServerAlert> TakeAlerts(string userId, DateTimeOffset now)
    {
        using var conn = Connect();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            UPDATE notifications SET taken_at = @now
            WHERE user_id = @userId AND taken_at IS NULL AND expires_at > @now
            RETURNING id, kind, title, body, tap, created_at, group_id, lead_name, group_name
            """;
        cmd.Parameters.AddWithValue("@userId", userId);
        cmd.Parameters.AddWithValue("@now", ToIso(now));
        var rows = new List<(ServerAlert Alert, string? GroupId, string? Lead, string? GroupName)>();
        using (var reader = cmd.ExecuteReader())
        {
            while (reader.Read())
            {
                rows.Add((
                    new ServerAlert(
                        reader.GetString(0), reader.GetString(1), reader.GetString(2), reader.GetString(3),
                        reader.IsDBNull(4) ? null : reader.GetString(4), reader.GetString(5)),
                    reader.IsDBNull(6) ? null : reader.GetString(6),
                    reader.IsDBNull(7) ? null : reader.GetString(7),
                    reader.IsDBNull(8) ? null : reader.GetString(8)));
            }
        }

        rows.Sort((a, b) => string.CompareOrdinal(a.Alert.CreatedAt, b.Alert.CreatedAt));
        var alerts = new List<ServerAlert>();
        foreach (var group in rows.GroupBy(r => r.Alert.Kind == GroupJoinedKind && r.GroupId is not null ? r.GroupId : r.Alert.Id))
        {
            var first = group.First();
            var count = group.Count();
            alerts.Add(count == 1 || first.Lead is null || first.GroupName is null
                ? first.Alert
                : first.Alert with { Title = $"{first.Lead} and {count - 1} {(count == 2 ? "other" : "others")} joined {first.GroupName}" });
        }
        return alerts;
    }

    /// <summary>The phone showed an alert, or the person tapped it. False when it isn't this person's.</summary>
    public bool MarkAlertSeen(string userId, string alertId, bool tapped, DateTimeOffset now)
    {
        using var conn = Connect();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            UPDATE notifications
            SET shown_at = COALESCE(shown_at, @now),
                tapped_at = CASE WHEN @tapped THEN COALESCE(tapped_at, @now) ELSE tapped_at END
            WHERE id = @id AND user_id = @userId
            """;
        cmd.Parameters.AddWithValue("@now", ToIso(now));
        cmd.Parameters.AddWithValue("@tapped", tapped);
        cmd.Parameters.AddWithValue("@id", alertId);
        cmd.Parameters.AddWithValue("@userId", userId);
        return cmd.ExecuteNonQuery() > 0;
    }

    /// <summary>Deletes notifications created before <paramref name="before"/>. Returns how many went.</summary>
    public int PurgeNotifications(DateTimeOffset before)
    {
        using var conn = Connect();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "DELETE FROM notifications WHERE created_at < @before";
        cmd.Parameters.AddWithValue("@before", ToIso(before));
        return cmd.ExecuteNonQuery();
    }

    // ---- crew_joined ------------------------------------------------------------------------------------

    /// <summary>
    /// A crew member just started tracking on Go (the run's first live position): each of their crew who is out on Go now hears
    /// about it, unless either has their crew visibility off, they've blocked each other, or they heard about this
    /// person within the last 30 minutes. Group members who aren't crew never do. Nobody hears about someone in an
    /// Organiser only group (see .ai/plans/group-rules.md): their crew can't see them, and shouldn't learn they're out.
    /// </summary>
    public void NotifyCrewStartedRun(string runnerId, DateTimeOffset now)
    {
        if (!GetCasualAccount(runnerId).VisibleToCrew)
            return;

        using var conn = Connect();
        if (IsInOrganiserOnlyGroup(conn, runnerId, now))
            return;
        var crew = GetCrewOverview(conn, runnerId).Crew;
        if (crew.Count == 0)
            return;

        var outNow = GetCasualSnapshot(now)
            .Where(e => e.UserId != runnerId && CasualVisibility.IsLive(e, now))
            .Select(e => e.UserId)
            .ToHashSet();
        var blocked = GetBlockedPartyIds(conn, runnerId);
        var name = CrewName(conn, runnerId);
        if (name is null)
            return;

        foreach (var member in crew)
        {
            if (!outNow.Contains(member.UserId) || blocked.Contains(member.UserId))
                continue;
            if (!GetCasualAccount(member.UserId).VisibleToCrew)
                continue;
            if (NotifiedRecently(conn, member.UserId, CrewJoinedKind, runnerId, now - AlertRepeatWindow))
                continue;

            InsertNotification(conn, member.UserId, CrewJoinedKind, $"DW: {name} started tracking", "Tap to see them on the map", "go_map",
                subjectId: runnerId, groupId: null, leadName: null, groupName: null, now, now + ShortAlertLifetime);
        }
    }

    // The name a person's crew sees for them: their crew nickname, else their display name.
    private static string? CrewName(NpgsqlConnection conn, string userId)
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT nickname, display_name FROM users WHERE id = @id";
        cmd.Parameters.AddWithValue("@id", userId);
        using var reader = cmd.ExecuteReader();
        if (!reader.Read())
            return null;
        var nickname = reader.IsDBNull(0) ? null : reader.GetString(0);
        return string.IsNullOrWhiteSpace(nickname) ? reader.GetString(1) : nickname;
    }

    // ---- group_joined -----------------------------------------------------------------------------------

    /// <summary>
    /// Someone joined a group (by invite code or from nearby): its organiser hears, if they turned "Get a notification
    /// when someone joins (in app)" on for it. Not for the organiser joining their own group, an ended group, or someone
    /// who rejoins within 30 minutes. The alert lasts until the group ends, since an organiser is often not
    /// tracking and may only see it next time they open the app.
    /// </summary>
    public void NotifyGroupJoined(string sessionId, string joinerId, string joinerName, DateTimeOffset now)
    {
        if (IsCasualSession(sessionId) || IsDemoSession(sessionId))
            return;

        using var conn = Connect();
        string ownerId, groupName;
        DateTimeOffset endsAt;
        using (var cmd = conn.CreateCommand())
        {
            cmd.CommandText = """
                SELECT owner_user_id, session_name, alert_on_join, created_at, max_length_hours, archived_at
                FROM app_sessions WHERE id = @id
                """;
            cmd.Parameters.AddWithValue("@id", sessionId);
            using var reader = cmd.ExecuteReader();
            if (!reader.Read() || !reader.GetBoolean(2) || !reader.IsDBNull(5))
                return;
            ownerId = reader.GetString(0);
            groupName = reader.GetString(1);
            int? maxLengthHours = reader.IsDBNull(4) ? null : reader.GetInt16(4);
            endsAt = GroupEndsAt(DateTimeOffset.Parse(reader.GetString(3)), maxLengthHours);
        }

        if (ownerId == joinerId || endsAt <= now)
            return;
        if (NotifiedRecently(conn, ownerId, GroupJoinedKind, joinerId, now - AlertRepeatWindow, sessionId))
            return;

        InsertNotification(conn, ownerId, GroupJoinedKind, $"{joinerName} joined {groupName}", "Tap to see the group",
            $"group:{sessionId}", subjectId: joinerId, groupId: sessionId, leadName: joinerName, groupName: groupName,
            now, endsAt);
    }

    /// <summary>The organiser's "Get a notification when someone joins (in app)" for a group; null when it isn't theirs.</summary>
    public bool? GetAlertOnJoin(string sessionId, string userId)
    {
        using var conn = Connect();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT alert_on_join FROM app_sessions WHERE id = @id AND owner_user_id = @userId";
        cmd.Parameters.AddWithValue("@id", sessionId);
        cmd.Parameters.AddWithValue("@userId", userId);
        return cmd.ExecuteScalar() is bool on ? on : null;
    }

    /// <summary>Turns "Get a notification when someone joins (in app)" on or off for the organiser's group. False when it isn't theirs.</summary>
    public bool SetAlertOnJoin(string sessionId, string userId, bool enabled)
    {
        using var conn = Connect();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "UPDATE app_sessions SET alert_on_join = @on WHERE id = @id AND owner_user_id = @userId";
        cmd.Parameters.AddWithValue("@on", enabled);
        cmd.Parameters.AddWithValue("@id", sessionId);
        cmd.Parameters.AddWithValue("@userId", userId);
        return cmd.ExecuteNonQuery() > 0;
    }

    // ---- group_nearby -----------------------------------------------------------------------------------

    /// <summary>
    /// A runner's live Go position: tell them about each group whose join zone they're inside, once per group. The
    /// same groups the nearby list would show them there (<see cref="FindNearbySessions"/>: on, not ended, not
    /// already in it, not blocked with the organiser). Checked at most once a minute per person. The alert never
    /// says where the zone is or how big it is.
    /// </summary>
    public void CheckGroupsNearby(string userId, double latitude, double longitude, DateTimeOffset now)
    {
        if (_groupNearbyCheckedAt.TryGetValue(userId, out var last) && now - last < GroupNearbyCheckInterval)
            return;
        _groupNearbyCheckedAt[userId] = now;
        // Bounded, like the other per-person caches: far more people than are out at once just starts again.
        if (_groupNearbyCheckedAt.Count > 10_000)
            _groupNearbyCheckedAt.Clear();

        var matches = FindNearbySessions(userId, latitude, longitude, accuracy: null, now);
        if (matches.Count == 0)
            return;

        using var conn = Connect();
        foreach (var match in matches)
        {
            if (NotifiedRecently(conn, userId, GroupNearbyKind, match.SessionId, DateTimeOffset.MinValue, match.SessionId))
                continue;
            var body = match.NeedsCode ? "Tap to join with the organiser's code" : "Tap to join";
            InsertNotification(conn, userId, GroupNearbyKind, $"{match.Title} is starting here", body, $"join:{match.SessionId}",
                subjectId: match.SessionId, groupId: match.SessionId, leadName: null, groupName: match.Title,
                now, now + ShortAlertLifetime);
        }
    }

    // ---- shared -----------------------------------------------------------------------------------------

    private static bool NotifiedRecently(
        NpgsqlConnection conn, string userId, string kind, string subjectId, DateTimeOffset since, string? groupId = null)
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT 1 FROM notifications
            WHERE user_id = @userId AND kind = @kind AND subject_id = @subjectId AND created_at >= @since
              AND (@groupId IS NULL OR group_id = @groupId)
            LIMIT 1
            """;
        cmd.Parameters.AddWithValue("@userId", userId);
        cmd.Parameters.AddWithValue("@kind", kind);
        cmd.Parameters.AddWithValue("@subjectId", subjectId);
        cmd.Parameters.AddWithValue("@since", since == DateTimeOffset.MinValue ? "" : ToIso(since));
        cmd.Parameters.Add(new NpgsqlParameter("groupId", NpgsqlTypes.NpgsqlDbType.Text) { Value = (object?)groupId ?? DBNull.Value });
        return cmd.ExecuteScalar() is not null;
    }

    private static void InsertNotification(
        NpgsqlConnection conn, string userId, string kind, string title, string body, string? tap,
        string? subjectId, string? groupId, string? leadName, string? groupName, DateTimeOffset now, DateTimeOffset expiresAt)
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO notifications (id, user_id, kind, title, body, tap, subject_id, group_id, lead_name, group_name, created_at, expires_at)
            VALUES (@id, @userId, @kind, @title, @body, @tap, @subjectId, @groupId, @leadName, @groupName, @createdAt, @expiresAt)
            """;
        cmd.Parameters.AddWithValue("@id", Guid.NewGuid().ToString());
        cmd.Parameters.AddWithValue("@userId", userId);
        cmd.Parameters.AddWithValue("@kind", kind);
        cmd.Parameters.AddWithValue("@title", title);
        cmd.Parameters.AddWithValue("@body", body);
        foreach (var (key, value) in new[] { ("tap", tap), ("subjectId", subjectId), ("groupId", groupId), ("leadName", leadName), ("groupName", groupName) })
            cmd.Parameters.Add(new NpgsqlParameter(key, NpgsqlTypes.NpgsqlDbType.Text) { Value = (object?)value ?? DBNull.Value });
        cmd.Parameters.AddWithValue("@createdAt", ToIso(now));
        cmd.Parameters.AddWithValue("@expiresAt", ToIso(expiresAt));
        cmd.ExecuteNonQuery();
    }
}
