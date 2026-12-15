namespace DotWatcher.Server;

// A group's web watch page (/code/{code}, see .ai/plans/scan-and-run.md, step 4). Members go out on Go, whose positions
// are stored for Go only, so a group's own feed was empty. Watchers now get each current member's live Go position
// while the group is active, labelled as the group sees them, under the group's rule: everyone by name (or race
// number); No names, a dot with no name (the organiser by name); Organiser only, nobody, as only the organiser sees
// members.
public partial class SessionStore
{
    /// <summary>
    /// The live Go positions of the group's current members, for watchers. Empty for a group that has ended or run
    /// out of time, under Organiser only, and for the casual and demo sessions.
    /// </summary>
    public IReadOnlyList<RunnerPosition[]> GetGroupWatchPositions(string sessionId, DateTimeOffset now)
    {
        if (!IsAdminGroupId(sessionId))
            return [];

        using var conn = Connect();
        string rule, shownBy, ownerId;
        using (var group = conn.CreateCommand())
        {
            group.CommandText = """
                SELECT created_at, max_length_hours, archived_at, visibility, shown_by, owner_user_id
                FROM app_sessions WHERE id = @sessionId
                """;
            group.Parameters.AddWithValue("@sessionId", sessionId);
            using var reader = group.ExecuteReader();
            if (!reader.Read() || !reader.IsDBNull(2))
                return [];
            int? maxLengthHours = reader.IsDBNull(1) ? null : reader.GetInt16(1);
            if (!IsGroupActive(DateTimeOffset.Parse(reader.GetString(0)), maxLengthHours, now))
                return [];
            rule = GroupVisibility.FromStored(reader.IsDBNull(3) ? null : reader.GetString(3));
            shownBy = GroupShownBy.FromStored(reader.GetString(4));
            ownerId = reader.GetString(5);
        }

        if (rule == GroupVisibility.OrganiserOnly)
            return [];

        var members = new List<(string UserId, string Label, string? RaceNumber)>();
        using (var cmd = conn.CreateCommand())
        {
            cmd.CommandText = """
                SELECT user_id, display_name, race_number
                FROM session_members
                WHERE session_id = @sessionId AND left_at IS NULL
                ORDER BY joined_at
                """;
            cmd.Parameters.AddWithValue("@sessionId", sessionId);
            using var reader = cmd.ExecuteReader();
            while (reader.Read())
                members.Add((reader.GetString(0), reader.GetString(1), reader.IsDBNull(2) ? null : reader.GetString(2)));
        }

        var live = GetCasualSnapshot(now)
            .Where(entry => CasualVisibility.IsLive(entry, now))
            .ToDictionary(entry => entry.UserId);

        var positions = new List<RunnerPosition[]>();
        var nameless = 0;
        foreach (var member in members)
        {
            if (!live.TryGetValue(member.UserId, out var entry))
                continue;

            if (rule == GroupVisibility.NoNames && member.UserId != ownerId)
            {
                // A dot with no name: a stand-in key that says nothing about who it is.
                nameless++;
                positions.Add([entry.Position with { RunnerName = $"dot-{nameless}", DisplayName = "", NoName = true }]);
                continue;
            }

            positions.Add([entry.Position with
            {
                RunnerName = member.Label,
                DisplayName = member.Label,
                RaceNumber = shownBy == GroupShownBy.Number ? member.RaceNumber : null,
            }]);
        }
        return positions;
    }
}
