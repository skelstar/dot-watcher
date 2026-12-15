using Npgsql;

namespace DotWatcher.Server;

// Scan and Run, step 2 (see .ai/plans/scan-and-run.md): race numbers. A group is shown by initials (as before) or by
// number. In a number group each member's number is their name in the group, so everyone in it sees the number,
// while crew still see each other's initials (crew labels come first, see CasualVisibility). The number is unique
// among the group's current members; the organiser can free one for a runner who comes back on a new phone.
public partial class SessionStore
{
    /// <summary>How a group shows people, or null when there's no such group.</summary>
    public string? GetShownBy(string sessionId)
    {
        using var conn = Connect();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT shown_by FROM app_sessions WHERE id = @sessionId";
        cmd.Parameters.AddWithValue("@sessionId", sessionId);
        return cmd.ExecuteScalar() is string stored ? GroupShownBy.FromStored(stored) : null;
    }

    /// <summary>
    /// Works out a join's race number, before joining. Not a number group (or the caller organises it): nothing to do.
    /// No number given: a current member keeps theirs, anyone else must give one. Otherwise the number must be valid
    /// and not held by another current member. The unique index still has the last word if two joins race.
    /// </summary>
    public RaceJoin PrepareRaceJoin(string sessionId, string? userId, string? rawNumber, string? rawName)
    {
        using var conn = Connect();
        string ownerUserId;
        using (var cmd = conn.CreateCommand())
        {
            cmd.CommandText = "SELECT shown_by, owner_user_id FROM app_sessions WHERE id = @sessionId";
            cmd.Parameters.AddWithValue("@sessionId", sessionId);
            using var reader = cmd.ExecuteReader();
            if (!reader.Read() || GroupShownBy.FromStored(reader.GetString(0)) != GroupShownBy.Number)
                return new RaceJoin(RaceJoinOutcome.NotNumberGroup);
            ownerUserId = reader.GetString(1);
        }

        if (userId == ownerUserId)
            return new RaceJoin(RaceJoinOutcome.NotNumberGroup);

        if (string.IsNullOrWhiteSpace(rawNumber))
        {
            var existing = userId is null ? null : GetCurrentRaceNumber(conn, sessionId, userId);
            return existing is null
                ? new RaceJoin(RaceJoinOutcome.Required)
                : new RaceJoin(RaceJoinOutcome.Ok, Label: existing);
        }

        if (RaceNumber.Normalize(rawNumber) is not { } number)
            return new RaceJoin(RaceJoinOutcome.Invalid);

        if (!RaceNumber.IsValidName(rawName))
            return new RaceJoin(RaceJoinOutcome.InvalidName);

        using (var taken = conn.CreateCommand())
        {
            taken.CommandText = """
                SELECT 1 FROM session_members
                WHERE session_id = @sessionId AND race_number = @number AND left_at IS NULL AND user_id <> @userId
                """;
            taken.Parameters.AddWithValue("@sessionId", sessionId);
            taken.Parameters.AddWithValue("@number", number);
            taken.Parameters.AddWithValue("@userId", userId ?? "");
            if (taken.ExecuteScalar() is not null)
                return new RaceJoin(RaceJoinOutcome.Taken, Label: number);
        }

        return new RaceJoin(RaceJoinOutcome.Ok, new RaceEntry(number, RaceNumber.NormalizeName(rawName)), number);
    }

    private static string? GetCurrentRaceNumber(NpgsqlConnection conn, string sessionId, string userId)
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT race_number FROM session_members
            WHERE session_id = @sessionId AND user_id = @userId AND left_at IS NULL
            """;
        cmd.Parameters.AddWithValue("@sessionId", sessionId);
        cmd.Parameters.AddWithValue("@userId", userId);
        return cmd.ExecuteScalar() as string;
    }

    /// <summary>
    /// The organiser frees a race number: whoever holds it is taken out of the group, so the runner can join again (on a
    /// new phone, say) with the same number. Anyone but the organiser, or an unknown group, is NotOwner, so ids can't be
    /// probed.
    /// </summary>
    public FreeRaceNumberOutcome FreeRaceNumber(string sessionId, string ownerUserId, string rawNumber)
    {
        if (RaceNumber.Normalize(rawNumber) is not { } number)
            return FreeRaceNumberOutcome.NotFound;

        using var conn = Connect();
        using (var owner = conn.CreateCommand())
        {
            owner.CommandText = "SELECT 1 FROM app_sessions WHERE id = @sessionId AND owner_user_id = @ownerUserId";
            owner.Parameters.AddWithValue("@sessionId", sessionId);
            owner.Parameters.AddWithValue("@ownerUserId", ownerUserId);
            if (owner.ExecuteScalar() is null)
                return FreeRaceNumberOutcome.NotOwner;
        }

        using var free = conn.CreateCommand();
        free.CommandText = """
            UPDATE session_members
            SET left_at = @now, race_number = NULL
            WHERE session_id = @sessionId AND race_number = @number AND left_at IS NULL AND user_id <> @ownerUserId
            """;
        free.Parameters.AddWithValue("@now", DateTimeOffset.UtcNow.ToString("O"));
        free.Parameters.AddWithValue("@sessionId", sessionId);
        free.Parameters.AddWithValue("@number", number);
        free.Parameters.AddWithValue("@ownerUserId", ownerUserId);
        return free.ExecuteNonQuery() > 0 ? FreeRaceNumberOutcome.Ok : FreeRaceNumberOutcome.NotFound;
    }
}

/// <summary>What a join's race number comes to: see <see cref="SessionStore.PrepareRaceJoin"/>.</summary>
public enum RaceJoinOutcome { NotNumberGroup, Ok, Required, Invalid, InvalidName, Taken }

/// <summary>
/// <c>Entry</c> is the number (and name) to store, null to keep what's stored. <c>Label</c> is the name to show in the
/// group (the number), or for Taken the number that was taken.
/// </summary>
public record RaceJoin(RaceJoinOutcome Outcome, RaceEntry? Entry = null, string? Label = null);

public enum FreeRaceNumberOutcome { Ok, NotOwner, NotFound }
