using Npgsql;

namespace DotWatcher.Server;

// Groups, step 1 (see .ai/plans/go-and-groups.md): people who share an active named session see each
// other by name in casual, the way crew do, without anyone switching what they track against. Each group's
// rule (see .ai/plans/group-rules.md) can name them less or hide them. Nothing here is stored: the labels
// are worked out on each live read and simply stop once the session ends.
public partial class SessionStore
{
    /// <summary>
    /// Whether a named session still counts as a group: created less than its event length ago
    /// (max_length_hours, default 24 h). Archiving is checked separately, in the query.
    /// </summary>
    public static bool IsGroupActive(DateTimeOffset createdAt, int? maxLengthHours, DateTimeOffset now) =>
        GroupEndsAt(createdAt, maxLengthHours) > now;

    /// <summary>When a named session (a group) ends: created plus its event length, default 24 h. In UTC.</summary>
    public static DateTimeOffset GroupEndsAt(DateTimeOffset createdAt, int? maxLengthHours) =>
        createdAt.AddHours(maxLengthHours ?? DefaultMaxLengthHours).ToUniversalTime();

    /// <summary>
    /// <see cref="GroupEndsAt"/> as ISO-8601, read from a row's created_at and max_length_hours columns.
    /// </summary>
    private static string EndsAtIso(NpgsqlDataReader reader, int createdAtColumn, int maxLengthColumn)
    {
        int? maxLengthHours = reader.IsDBNull(maxLengthColumn) ? null : reader.GetInt16(maxLengthColumn);
        return GroupEndsAt(DateTimeOffset.Parse(reader.GetString(createdAtColumn)), maxLengthHours).ToString("O");
    }

    /// <summary>
    /// The people <paramref name="viewerId"/> shares an active group with, keyed by user id: the display name
    /// they use in that group, and how the group's rule (see .ai/plans/group-rules.md) lets the viewer see them.
    /// Both the viewer and the other person must still be members (not left), the session must not be
    /// archived, and the casual and demo sessions never count. Sharing more than one group, see
    /// <see cref="CasualVisibility.CombineTies"/>: Organiser only hides, else the newest group that names them
    /// wins. Blocks are applied later, by <see cref="CasualVisibility.ForViewer"/>, as they are for crew.
    /// </summary>
    private Dictionary<string, GroupTie> GetGroupTies(NpgsqlConnection conn, string viewerId, DateTimeOffset now)
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT other.user_id, other.display_name, s.created_at, s.max_length_hours, s.visibility, s.owner_user_id,
                   CASE WHEN s.shown_by = 'number' THEN other.race_number END
            FROM session_members me
            JOIN app_sessions s ON s.id = me.session_id
            JOIN session_members other
              ON other.session_id = s.id AND other.user_id <> me.user_id AND other.left_at IS NULL
            WHERE me.user_id = @viewerId
              AND me.left_at IS NULL
              AND s.archived_at IS NULL
              AND s.id <> @casualSessionId
              AND s.id <> @demoSessionId
            ORDER BY s.created_at DESC
            """;
        cmd.Parameters.AddWithValue("@viewerId", viewerId);
        cmd.Parameters.AddWithValue("@casualSessionId", CasualSessionId);
        cmd.Parameters.AddWithValue("@demoSessionId", DemoSessionId ?? "");

        var shared = new Dictionary<string, List<GroupTie>>();
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            int? maxLengthHours = reader.IsDBNull(3) ? null : reader.GetInt16(3);
            if (!IsGroupActive(DateTimeOffset.Parse(reader.GetString(2)), maxLengthHours, now))
                continue;
            var otherId = reader.GetString(0);
            var rule = GroupVisibility.FromStored(reader.IsDBNull(4) ? null : reader.GetString(4));
            var ownerId = reader.GetString(5);
            var look = CasualVisibility.LookInGroup(rule, viewerIsOrganiser: ownerId == viewerId, otherIsOrganiser: ownerId == otherId);
            if (!shared.TryGetValue(otherId, out var ties))
                shared[otherId] = ties = [];
            ties.Add(new GroupTie(
                reader.GetString(1), look, reader.IsDBNull(6) ? null : reader.GetString(6), SharesRoute: ownerId == otherId));
        }

        return shared.ToDictionary(pair => pair.Key, pair => CasualVisibility.CombineTies(pair.Value)!);
    }

    /// <summary>
    /// Of <paramref name="userIds"/>, everyone who is in an active Organiser only group without being its organiser,
    /// each with the organisers who may still see them (usually one). Everyone else is hidden from them: see
    /// <see cref="CasualVisibility.ForViewer"/>. Blocks don't matter here; they only ever hide more.
    /// </summary>
    private Dictionary<string, IReadOnlySet<string>> GetOrganiserOnlyMembers(
        NpgsqlConnection conn, IReadOnlyCollection<string> userIds, DateTimeOffset now)
    {
        var hidden = new Dictionary<string, HashSet<string>>();
        if (userIds.Count == 0)
            return new Dictionary<string, IReadOnlySet<string>>();

        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT m.user_id, s.owner_user_id, s.created_at, s.max_length_hours
            FROM session_members m
            JOIN app_sessions s ON s.id = m.session_id
            WHERE m.user_id = ANY(@userIds)
              AND m.left_at IS NULL
              AND m.user_id <> s.owner_user_id
              AND s.visibility = @organiserOnly
              AND s.archived_at IS NULL
              AND s.id <> @casualSessionId
              AND s.id <> @demoSessionId
            """;
        cmd.Parameters.AddWithValue("@userIds", userIds.ToArray());
        cmd.Parameters.AddWithValue("@organiserOnly", GroupVisibility.OrganiserOnly);
        cmd.Parameters.AddWithValue("@casualSessionId", CasualSessionId);
        cmd.Parameters.AddWithValue("@demoSessionId", DemoSessionId ?? "");

        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            int? maxLengthHours = reader.IsDBNull(3) ? null : reader.GetInt16(3);
            if (!IsGroupActive(DateTimeOffset.Parse(reader.GetString(2)), maxLengthHours, now))
                continue;
            var userId = reader.GetString(0);
            if (!hidden.TryGetValue(userId, out var organisers))
                hidden[userId] = organisers = [];
            organisers.Add(reader.GetString(1));
        }

        return hidden.ToDictionary(pair => pair.Key, pair => (IReadOnlySet<string>)pair.Value);
    }

    /// <summary>
    /// The owner changes their group's rule (see .ai/plans/group-rules.md). Only towards stricter, or the same:
    /// anything looser reports <c>Looser</c> with the current rule. Someone else's session, an unknown id or the
    /// casual session report NotOwner, so ids can't be probed; an ended session can't be changed.
    /// </summary>
    public (VisibilityOutcome Outcome, string? Current) SetVisibility(string sessionId, string userId, string visibility)
    {
        if (IsCasualSession(sessionId))
            return (VisibilityOutcome.NotOwner, null);

        using var conn = Connect();
        string current;
        using (var read = conn.CreateCommand())
        {
            read.CommandText = "SELECT owner_user_id, archived_at, visibility FROM app_sessions WHERE id = @sessionId";
            read.Parameters.AddWithValue("@sessionId", sessionId);
            using var reader = read.ExecuteReader();
            if (!reader.Read() || reader.GetString(0) != userId)
                return (VisibilityOutcome.NotOwner, null);
            if (!reader.IsDBNull(1))
                return (VisibilityOutcome.Archived, null);
            current = GroupVisibility.FromStored(reader.GetString(2));
        }

        if (GroupVisibility.Strictness(visibility) < GroupVisibility.Strictness(current))
            return (VisibilityOutcome.Looser, current);

        using var update = conn.CreateCommand();
        update.CommandText = "UPDATE app_sessions SET visibility = @visibility WHERE id = @sessionId";
        update.Parameters.AddWithValue("@visibility", visibility);
        update.Parameters.AddWithValue("@sessionId", sessionId);
        update.ExecuteNonQuery();
        return (VisibilityOutcome.Ok, visibility);
    }

    /// <summary>Whether someone is in an active Organiser only group without being its organiser.</summary>
    private bool IsInOrganiserOnlyGroup(NpgsqlConnection conn, string userId, DateTimeOffset now) =>
        GetOrganiserOnlyMembers(conn, [userId], now).ContainsKey(userId);

    /// <summary>
    /// Join areas of active groups within <see cref="CasualVisibility.NearbyRadiusMeters"/> of the viewer that
    /// let people nearby join and ask for an entry code, nearest first. A coded group can't be joined without
    /// the organiser's code, so its meeting point is shown to anyone nearby with a "groups" account; groups
    /// without a code keep it secret (their tile only shows once you're inside). Leaves out the viewer's own
    /// groups (the phone already draws those) and groups whose organiser and viewer have blocked each other.
    /// </summary>
    private IReadOnlyList<GroupArea> FindCodedGroupAreas(
        NpgsqlConnection conn, string viewerId, double latitude, double longitude, DateTimeOffset now)
    {
        // A cheap latitude band before measuring: 5 km is about 0.045 degrees of latitude.
        const double LatitudeBand = 0.05;
        const int MaxShown = 20;

        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT s.id, s.session_name, s.anchor_lat, s.anchor_lon, s.nearby_radius_m, s.created_at, s.max_length_hours
            FROM app_sessions s
            WHERE s.nearby
              AND s.entry_code IS NOT NULL
              AND s.archived_at IS NULL
              AND s.anchor_lat BETWEEN @minLat AND @maxLat
              AND s.anchor_lon IS NOT NULL
              AND s.owner_user_id <> @viewerId
              AND NOT EXISTS (
                  SELECT 1 FROM blocked_users b
                  WHERE (b.blocker_user_id = @viewerId AND b.blocked_user_id = s.owner_user_id)
                     OR (b.blocker_user_id = s.owner_user_id AND b.blocked_user_id = @viewerId)
              )
            """;
        cmd.Parameters.AddWithValue("@viewerId", viewerId);
        cmd.Parameters.AddWithValue("@minLat", latitude - LatitudeBand);
        cmd.Parameters.AddWithValue("@maxLat", latitude + LatitudeBand);

        var areas = new List<(double Distance, GroupArea Area)>();
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            int? maxLengthHours = reader.IsDBNull(6) ? null : reader.GetInt16(6);
            if (!IsGroupActive(DateTimeOffset.Parse(reader.GetString(5)), maxLengthHours, now))
                continue;
            var lat = reader.GetDouble(2);
            var lon = reader.GetDouble(3);
            var distance = GeoMath.DistanceMeters(latitude, longitude, lat, lon);
            if (distance > CasualVisibility.NearbyRadiusMeters)
                continue;
            var radius = reader.IsDBNull(4) ? NearbyJoin.DefaultRadiusMeters : reader.GetInt16(4);
            areas.Add((distance, new GroupArea(reader.GetString(0), reader.GetString(1), lat, lon, radius)));
        }

        return areas.OrderBy(a => a.Distance).Take(MaxShown).Select(a => a.Area).ToList();
    }
    /// <summary>
    /// Deletes groups that have been over for longer than <paramref name="retention"/>, with their members:
    /// over means ended (archived) or past their end time, whichever came first. Sessions with recorded
    /// positions or a route are kept: <see cref="PurgeSessionData"/> clears those first, so what's left is an
    /// imported recording. The casual and demo sessions are never touched. Returns how many went.
    /// Safe to run from both servers at once.
    /// </summary>
    public int PurgeFinishedGroups(DateTimeOffset now, TimeSpan retention)
    {
        var cutoff = now - retention;
        var finished = new List<string>();
        using (var conn = Connect())
        using (var cmd = conn.CreateCommand())
        {
            cmd.CommandText = """
                SELECT s.id, s.created_at, s.max_length_hours, s.archived_at
                FROM app_sessions s
                WHERE s.id <> @casualSessionId AND s.id <> @demoSessionId
                  AND NOT EXISTS (SELECT 1 FROM location_updates l WHERE l.session_id = s.id)
                  AND NOT EXISTS (SELECT 1 FROM session_routes r WHERE r.session_id = s.id)
                """;
            cmd.Parameters.AddWithValue("@casualSessionId", CasualSessionId);
            cmd.Parameters.AddWithValue("@demoSessionId", DemoSessionId ?? "");
            using var reader = cmd.ExecuteReader();
            while (reader.Read())
            {
                int? maxLengthHours = reader.IsDBNull(2) ? null : reader.GetInt16(2);
                var overAt = GroupEndsAt(DateTimeOffset.Parse(reader.GetString(1)), maxLengthHours);
                if (!reader.IsDBNull(3))
                {
                    var archivedAt = DateTimeOffset.Parse(reader.GetString(3));
                    if (archivedAt < overAt)
                        overAt = archivedAt;
                }
                if (overAt < cutoff)
                    finished.Add(reader.GetString(0));
            }
        }

        var deleted = 0;
        foreach (var sessionId in finished)
        {
            if (DeleteSession(sessionId))
                deleted++;
        }

        return deleted;
    }
}
