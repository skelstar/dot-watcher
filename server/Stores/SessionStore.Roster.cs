using Npgsql;

namespace DotWatcher.Server;

// The group-admin page's name list (see .ai/plans/group-admin.md): a name against a bib, typed in by the organiser.
// It only labels runners. It never decides who can join, and a runner's own name still wins in the entrants list.
public partial class SessionStore
{
    /// <summary>The longest short name, for a label on the map.</summary>
    public const int MaxShortNameLength = 12;

    /// <summary>The longest roster the organiser can keep for one group. A guard, not a promise.</summary>
    public const int MaxRosterEntries = 2000;

    /// <summary>The group's roster by bib, or null when there's no such group (or it's the casual or demo session).</summary>
    public IReadOnlyList<RosterEntry>? GetRoster(string sessionId)
    {
        if (sessionId == CasualSessionId || sessionId == DemoSessionId)
            return null;

        using var conn = Connect();
        using var exists = conn.CreateCommand();
        exists.CommandText = "SELECT 1 FROM app_sessions WHERE id = @sessionId";
        exists.Parameters.AddWithValue("@sessionId", sessionId);
        if (exists.ExecuteScalar() is null)
            return null;

        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT race_number, name, short_name FROM group_roster WHERE session_id = @sessionId ORDER BY race_number";
        cmd.Parameters.AddWithValue("@sessionId", sessionId);
        using var reader = cmd.ExecuteReader();
        var entries = new List<RosterEntry>();
        while (reader.Read())
            entries.Add(new RosterEntry(reader.GetString(0), reader.GetString(1), reader.IsDBNull(2) ? null : reader.GetString(2)));
        return entries;
    }

    /// <summary>Adds a name against a bib, or replaces the one already there. False when the roster is full.</summary>
    public bool SetRosterEntry(string sessionId, string raceNumber, string name, string? shortName)
    {
        using var conn = Connect();
        using (var count = conn.CreateCommand())
        {
            count.CommandText = "SELECT COUNT(1) FROM group_roster WHERE session_id = @sessionId AND race_number <> @number";
            count.Parameters.AddWithValue("@sessionId", sessionId);
            count.Parameters.AddWithValue("@number", raceNumber);
            if ((long)(count.ExecuteScalar() ?? 0L) >= MaxRosterEntries)
                return false;
        }

        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO group_roster (session_id, race_number, name, short_name) VALUES (@sessionId, @number, @name, @shortName)
            ON CONFLICT (session_id, race_number) DO UPDATE SET name = EXCLUDED.name, short_name = EXCLUDED.short_name
            """;
        cmd.Parameters.AddWithValue("@sessionId", sessionId);
        cmd.Parameters.AddWithValue("@number", raceNumber);
        cmd.Parameters.AddWithValue("@name", name);
        cmd.Parameters.AddWithValue("@shortName", (object?)shortName ?? DBNull.Value);
        cmd.ExecuteNonQuery();
        return true;
    }

    /// <summary>Removes a bib's name. False when it wasn't there.</summary>
    public bool DeleteRosterEntry(string sessionId, string raceNumber)
    {
        using var conn = Connect();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "DELETE FROM group_roster WHERE session_id = @sessionId AND race_number = @number";
        cmd.Parameters.AddWithValue("@sessionId", sessionId);
        cmd.Parameters.AddWithValue("@number", raceNumber);
        return cmd.ExecuteNonQuery() > 0;
    }
}

/// <summary>One line of a group's roster: a bib, the name the organiser gave it, and an optional short name for the map.</summary>
public record RosterEntry(string RaceNumber, string Name, string? ShortName = null);

/// <summary>The body of PUT /sessions/{id}/roster/{number}.</summary>
public record RosterEntryRequest(string? Name, string? ShortName = null);
