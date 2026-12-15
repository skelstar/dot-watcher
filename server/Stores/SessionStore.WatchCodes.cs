using System.Security.Cryptography;
using Npgsql;
using NpgsqlTypes;

namespace DotWatcher.Server;

// Scan and Run, step 3 (see .ai/plans/scan-and-run.md): a race has two codes. Its join code (the invite code) is on
// the poster for anyone to join with, so it mustn't show where anyone is. Its watch code is for family and friends
// to follow and replay the race, and can't join. A group without a watch code works as before: its invite code does
// both. Additive with a null default, so older builds sharing the database never see a difference.
public partial class SessionStore
{
    /// <summary>
    /// A watch code is 8 letters from the invite-code letters. Invite codes are 6 long (and older ones hex), so the
    /// two can't be confused, and they're drawn so that no code is ever both.
    /// </summary>
    internal const int WatchCodeLength = 8;

    private static void InitializeWatchCodes(NpgsqlConnection conn)
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            ALTER TABLE app_sessions ADD COLUMN IF NOT EXISTS watch_code TEXT;
            CREATE UNIQUE INDEX IF NOT EXISTS idx_app_sessions_watch_code ON app_sessions(watch_code)
                WHERE watch_code IS NOT NULL;
            """;
        cmd.ExecuteNonQuery();
    }

    /// <summary>
    /// The session a code names and what that code may do, or null when no session has it. The invite code is looked
    /// up first, though no code is ever both.
    /// </summary>
    public SessionCode? ResolveSessionCode(string code)
    {
        var normalized = NormalizeSessionName(code);
        if (normalized is null)
            return null;

        using var conn = Connect();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT id, invite_code = @code, watch_code IS NOT NULL
            FROM app_sessions
            WHERE invite_code = @code OR watch_code = @code
            ORDER BY invite_code = @code DESC
            LIMIT 1
            """;
        cmd.Parameters.AddWithValue("@code", normalized);
        using var reader = cmd.ExecuteReader();
        if (!reader.Read())
            return null;

        var isInvite = reader.GetBoolean(1);
        var hasWatchCode = reader.GetBoolean(2);
        return new SessionCode(
            reader.GetString(0),
            isInvite ? SessionCodeKind.Join : SessionCodeKind.Watch,
            // A group without a watch code is watched by its invite code, as before.
            CanWatch: !isInvite || !hasWatchCode);
    }

    /// <summary>The group's watch code, or null when it has none (it's watched by its invite code).</summary>
    public string? GetWatchCode(string sessionId)
    {
        using var conn = Connect();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT watch_code FROM app_sessions WHERE id = @sessionId";
        cmd.Parameters.AddWithValue("@sessionId", sessionId);
        return cmd.ExecuteScalar() as string;
    }

    /// <summary>
    /// Gives the group a watch code if it has none yet, and returns its watch code. Null when there's no such group.
    /// </summary>
    public string? EnsureWatchCode(string sessionId)
    {
        if (!IsAdminGroupId(sessionId))
            return null;

        using var conn = Connect();
        return SetCode(conn, sessionId, "watch_code", WatchCodeLength, onlyIfMissing: true) ?? GetWatchCode(sessionId);
    }

    /// <summary>
    /// Draws a new join code (invite code) or watch code for the group, when the old one has leaked. The old code
    /// stops working at once. Null when there's no such group; a group without a watch code gets one.
    /// </summary>
    public string? ReplaceSessionCode(string sessionId, SessionCodeKind kind)
    {
        if (!IsAdminGroupId(sessionId))
            return null;

        using var conn = Connect();
        return kind == SessionCodeKind.Join
            ? SetCode(conn, sessionId, "invite_code", InviteCodeLength, onlyIfMissing: false)
            : SetCode(conn, sessionId, "watch_code", WatchCodeLength, onlyIfMissing: false);
    }

    /// <summary>
    /// Sets one of the group's codes to a newly drawn one that no group uses as either code, and returns it. Null when
    /// nothing changed: no such group, or <paramref name="onlyIfMissing"/> and it has one already.
    /// </summary>
    private static string? SetCode(NpgsqlConnection conn, string sessionId, string column, int length, bool onlyIfMissing)
    {
        // The column name is one of two constants above, never input.
        var condition = onlyIfMissing ? $" AND {column} IS NULL" : "";
        using var cmd = conn.CreateCommand();
        cmd.CommandText = $"""
            UPDATE app_sessions SET {column} = @code
            WHERE id = @sessionId{condition}
              AND NOT EXISTS (SELECT 1 FROM app_sessions o WHERE o.invite_code = @code OR o.watch_code = @code)
            """;
        cmd.Parameters.AddWithValue("@sessionId", sessionId);
        var codeParameter = cmd.Parameters.Add("@code", NpgsqlDbType.Text);

        // On the rare clash with a code in use (the NOT EXISTS, or two draws racing to the unique index), draw again.
        for (var attempt = 1; attempt <= 5; attempt++)
        {
            var code = GenerateCode(length);
            codeParameter.Value = code;
            try
            {
                if (cmd.ExecuteNonQuery() > 0)
                    return code;
            }
            catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.UniqueViolation)
            {
                continue;
            }

            if (!CodeInUse(conn, code))
                return null; // No clash, so the group is missing or already has a code.
        }

        throw new InvalidOperationException("Couldn't draw an unused code.");
    }

    private static bool CodeInUse(NpgsqlConnection conn, string code)
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT 1 FROM app_sessions WHERE invite_code = @code OR watch_code = @code";
        cmd.Parameters.AddWithValue("@code", code);
        return cmd.ExecuteScalar() is not null;
    }

    private static string GenerateCode(int length) =>
        new(Enumerable.Range(0, length)
            .Select(_ => InviteCodeLetters[RandomNumberGenerator.GetInt32(InviteCodeLetters.Length)])
            .ToArray());
}

/// <summary>What a code given to a <c>/session-invites/{code}</c> route is.</summary>
public enum SessionCodeKind
{
    /// <summary>The invite code: shows the group's details and joins it.</summary>
    Join,

    /// <summary>A race's watch code: shows where everyone is and the replay. Can't join.</summary>
    Watch,
}

/// <summary>
/// The session a code names. <paramref name="CanWatch"/> is false only for the join code of a group that has a watch
/// code (a race), which mustn't show positions; a watch code can never join.
/// </summary>
public record SessionCode(string SessionId, SessionCodeKind Kind, bool CanWatch)
{
    public bool CanJoin => Kind == SessionCodeKind.Join;
}
