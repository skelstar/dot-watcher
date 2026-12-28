using Npgsql;

namespace DotWatcher.Server;

// The organiser's route on the Go map is the group's (session_routes), so it outlasts their run: it stays
// until they remove it or the group ends. Members get it in GET /casual/live's routes, as a ref whose id
// is the group's rather than a run's. A route put on the group from the web shows the same way.
public partial class SessionStore
{
    private const string GroupRouteIdPrefix = "group-";

    /// <summary>
    /// Saves a route added on the Go map: on the caller's open run and on each group they organise, except
    /// an Organiser only group, whose route isn't theirs to see on the phones. The run's id, or null (and
    /// nothing saved) when they have no open run.
    /// </summary>
    public string? SaveGoRoute(string userId, string gpxContent, DateTimeOffset now)
    {
        using (var conn = Connect())
        {
            if (FindOpenCasualRun(conn, userId) is null)
                return null;
        }

        // Groups first: replacing a group's route also removes the old route's copy on the run.
        foreach (var group in GetOrganisedGroups(userId, now))
            if (group.Rule != GroupVisibility.OrganiserOnly)
                SaveRoute(group.SessionId, gpxContent, now);

        return SaveCasualRoute(userId, gpxContent, now);
    }

    /// <summary>
    /// Removes the route from the caller's open run and from every group they organise. Whether there was
    /// anything to remove, and the run's id when the run had a route. Safe to repeat.
    /// </summary>
    public (bool Removed, string? RunId) DeleteGoRoute(string userId, DateTimeOffset now)
    {
        var runId = DeleteCasualRoute(userId);
        var removed = runId is not null;
        foreach (var group in GetOrganisedGroups(userId, now))
            removed |= DeleteRoute(group.SessionId);
        return (removed, runId);
    }

    private List<(string SessionId, string Rule)> GetOrganisedGroups(string userId, DateTimeOffset now)
    {
        using var conn = Connect();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT id, created_at, max_length_hours, visibility
            FROM app_sessions
            WHERE owner_user_id = @userId
              AND archived_at IS NULL
              AND id <> @casualSessionId
              AND id <> @demoSessionId
            """;
        cmd.Parameters.AddWithValue("@userId", userId);
        cmd.Parameters.AddWithValue("@casualSessionId", CasualSessionId);
        cmd.Parameters.AddWithValue("@demoSessionId", DemoSessionId ?? "");

        var groups = new List<(string, string)>();
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            int? maxLengthHours = reader.IsDBNull(2) ? null : reader.GetInt16(2);
            if (IsGroupActive(DateTimeOffset.Parse(reader.GetString(1)), maxLengthHours, now))
                groups.Add((reader.GetString(0), GroupVisibility.FromStored(reader.IsDBNull(3) ? null : reader.GetString(3))));
        }
        return groups;
    }

    /// <summary>
    /// Adds the routes of the viewer's active groups to their live view: their own groups', and those whose
    /// organiser they see by name (so not under Organiser only, and not when blocked). The organiser's run
    /// copy of the same route is left out, so it isn't drawn twice.
    /// </summary>
    private CasualLiveResponse WithGroupRoutes(
        NpgsqlConnection conn,
        CasualLiveResponse live,
        string viewerId,
        IReadOnlyDictionary<string, GroupTie> groupTies,
        IReadOnlySet<string> blockedUserIds,
        DateTimeOffset now)
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT s.id, s.owner_user_id, s.created_at, s.max_length_hours, r.uploaded_at
            FROM session_members me
            JOIN app_sessions s ON s.id = me.session_id
            JOIN session_routes r ON r.session_id = s.id
            WHERE me.user_id = @viewerId
              AND me.left_at IS NULL
              AND s.archived_at IS NULL
              AND s.id <> @casualSessionId
              AND s.id <> @demoSessionId
            """;
        cmd.Parameters.AddWithValue("@viewerId", viewerId);
        cmd.Parameters.AddWithValue("@casualSessionId", CasualSessionId);
        cmd.Parameters.AddWithValue("@demoSessionId", DemoSessionId ?? "");

        // The phones take a ref under the viewer's own name to mean "you can replace or remove this".
        var selfName = live.Positions.Select(p => p[0]).FirstOrDefault(p => p.IsSelf == true)?.RunnerName;
        var groupRoutes = new List<CasualRouteRef>();
        using (var reader = cmd.ExecuteReader())
        {
            while (reader.Read())
            {
                int? maxLengthHours = reader.IsDBNull(3) ? null : reader.GetInt16(3);
                if (!IsGroupActive(DateTimeOffset.Parse(reader.GetString(2)), maxLengthHours, now))
                    continue;

                var sessionId = reader.GetString(0);
                var ownerId = reader.GetString(1);
                var organising = ownerId == viewerId;
                if (!organising && (blockedUserIds.Contains(ownerId)
                    || !groupTies.TryGetValue(ownerId, out var tie) || tie.Look != GroupLook.Named))
                    continue;

                var name = organising && selfName is not null ? selfName : $"group:{sessionId}";
                groupRoutes.Add(new CasualRouteRef(name, GroupRouteIdPrefix + sessionId, DateTimeOffset.Parse(reader.GetString(4))));
            }
        }

        if (groupRoutes.Count == 0)
            return live;

        var copies = groupRoutes.Select(r => r.UploadedAt).ToHashSet();
        return live with
        {
            Routes = (live.Routes ?? []).Where(r => !copies.Contains(r.UploadedAt)).Concat(groupRoutes).ToList(),
        };
    }
}
