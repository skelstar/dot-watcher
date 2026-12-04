namespace DotWatcher.Server;

// How long named sessions' recordings are kept. Go runs have their own cleanup (PurgeCasualData).
public partial class SessionStore
{
    /// <summary>
    /// Deletes the positions and route of sessions that have been over for longer than
    /// <paramref name="retention"/>. Over means ended (archived) or past their end time, whichever came first;
    /// a session that anyone has sent a position to since the cutoff is left alone, because going past the end
    /// time doesn't stop tracking.
    /// Imported recordings are never deleted: their rows have no account (runner_user_id is NULL), so those rows
    /// stay, and so does the route of a session that has any. The casual and demo sessions, and rows without a
    /// session, are never touched. Safe to run from both servers at once.
    /// </summary>
    public (int DeletedPositions, int DeletedRoutes) PurgeSessionData(DateTimeOffset now, TimeSpan retention)
    {
        var cutoff = now - retention;
        var finished = new List<string>();

        using var conn = Connect();
        using (var cmd = conn.CreateCommand())
        {
            cmd.CommandText = """
                SELECT s.id, s.created_at, s.max_length_hours, s.archived_at
                FROM app_sessions s
                WHERE s.id <> @casualSessionId AND s.id <> @demoSessionId
                  AND NOT EXISTS (
                      SELECT 1 FROM location_updates l
                      WHERE l.session_id = s.id AND l.runner_user_id IS NOT NULL AND l.timestamp >= @cutoff)
                  AND (EXISTS (
                           SELECT 1 FROM location_updates l
                           WHERE l.session_id = s.id AND l.runner_user_id IS NOT NULL)
                       OR EXISTS (SELECT 1 FROM session_routes r WHERE r.session_id = s.id))
                """;
            cmd.Parameters.AddWithValue("@casualSessionId", CasualSessionId);
            cmd.Parameters.AddWithValue("@demoSessionId", DemoSessionId ?? "");
            cmd.Parameters.AddWithValue("@cutoff", ToIso(cutoff));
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

        int deletedPositions = 0, deletedRoutes = 0;
        foreach (var sessionId in finished)
        {
            using (var cmd = conn.CreateCommand())
            {
                // The cutoff again, so a position that arrives while this runs is kept.
                cmd.CommandText = """
                    DELETE FROM location_updates
                    WHERE session_id = @sessionId AND runner_user_id IS NOT NULL AND timestamp < @cutoff
                    """;
                cmd.Parameters.AddWithValue("@sessionId", sessionId);
                cmd.Parameters.AddWithValue("@cutoff", ToIso(cutoff));
                deletedPositions += cmd.ExecuteNonQuery();
            }

            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = """
                    DELETE FROM session_routes
                    WHERE session_id = @sessionId
                      AND NOT EXISTS (SELECT 1 FROM location_updates l WHERE l.session_id = @sessionId)
                    """;
                cmd.Parameters.AddWithValue("@sessionId", sessionId);
                deletedRoutes += cmd.ExecuteNonQuery();
            }

            // The live view reads this first, so it would go on showing the last positions.
            _sessions.TryRemove(sessionId, out _);
        }

        return (deletedPositions, deletedRoutes);
    }
}
