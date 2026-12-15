using Npgsql;

namespace DotWatcher.Server;

// Scan and Run, step 1 (see .ai/plans/scan-and-run.md): joining a group without an account. A guest is an
// ordinary user row marked is_guest, with no password, made the moment they tap Join. Only groups an admin has
// marked allow_guests take them. Everything here is additive with constant defaults, so older builds sharing
// the database never see a difference.
public partial class SessionStore
{
    private static void InitializeGuests(NpgsqlConnection conn)
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            ALTER TABLE users ADD COLUMN IF NOT EXISTS is_guest BOOLEAN NOT NULL DEFAULT FALSE;
            -- The phone's random id for the Join tap that made this guest, so a retry finds the same account.
            ALTER TABLE users ADD COLUMN IF NOT EXISTS guest_request_id TEXT;
            CREATE UNIQUE INDEX IF NOT EXISTS idx_users_guest_request ON users(guest_request_id)
                WHERE guest_request_id IS NOT NULL;
            ALTER TABLE app_sessions ADD COLUMN IF NOT EXISTS allow_guests BOOLEAN NOT NULL DEFAULT FALSE;

            -- Step 2, race numbers: how the group shows people (initials or number), and each member's number with an
            -- optional name for the organiser's list. A number is unique among the group's current members only, so
            -- one freed by the organiser (or by leaving) can be used again.
            ALTER TABLE app_sessions ADD COLUMN IF NOT EXISTS shown_by TEXT NOT NULL DEFAULT 'initials';
            ALTER TABLE session_members ADD COLUMN IF NOT EXISTS race_number TEXT;
            ALTER TABLE session_members ADD COLUMN IF NOT EXISTS member_name TEXT;
            CREATE UNIQUE INDEX IF NOT EXISTS idx_session_members_race_number ON session_members(session_id, race_number)
                WHERE race_number IS NOT NULL AND left_at IS NULL;
            """;
        cmd.ExecuteNonQuery();
    }

    /// <summary>Whether the account is a guest; null when there's no such account (deleted, say).</summary>
    public bool? IsGuest(string userId)
    {
        using var conn = Connect();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT is_guest FROM users WHERE id = @userId";
        cmd.Parameters.AddWithValue("@userId", userId);
        return cmd.ExecuteScalar() is bool isGuest ? isGuest : null;
    }

    /// <summary>
    /// The group an invite code names, as a guest would join it: whether it's still open (not ended and not past its
    /// end time) and whether guests may join. Null when no group has that code, or it's the casual or demo session.
    /// </summary>
    public GuestJoinTarget? GetGuestJoinTarget(string inviteCode, DateTimeOffset now)
    {
        var normalizedInvite = NormalizeSessionName(inviteCode);
        if (normalizedInvite is null)
            return null;

        using var conn = Connect();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT id, created_at, max_length_hours, archived_at, allow_guests
            FROM app_sessions
            WHERE invite_code = @inviteCode
            """;
        cmd.Parameters.AddWithValue("@inviteCode", normalizedInvite);
        using var reader = cmd.ExecuteReader();
        if (!reader.Read())
            return null;

        var sessionId = reader.GetString(0);
        if (sessionId == CasualSessionId || sessionId == DemoSessionId)
            return null;

        int? maxLengthHours = reader.IsDBNull(2) ? null : reader.GetInt16(2);
        var open = reader.IsDBNull(3) && IsGroupActive(DateTimeOffset.Parse(reader.GetString(1)), maxLengthHours, now);
        return new GuestJoinTarget(sessionId, open, reader.GetBoolean(4));
    }

    /// <summary>The guest made by an earlier Join tap with this request id, if there was one.</summary>
    public UserAccount? GetGuestByRequestId(string requestId)
    {
        using var conn = Connect();
        return GetGuestByRequestId(conn, requestId);
    }

    private static UserAccount? GetGuestByRequestId(NpgsqlConnection conn, string requestId)
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT id, username, display_name, password_hash
            FROM users
            WHERE guest_request_id = @requestId AND is_guest
            """;
        cmd.Parameters.AddWithValue("@requestId", requestId);
        using var reader = cmd.ExecuteReader();
        return reader.Read()
            ? new UserAccount(reader.GetString(0), reader.GetString(1), reader.GetString(2), reader.GetString(3), IsGuest: true)
            : null;
    }

    /// <summary>
    /// Makes a guest account: a random id and username (never the initials or number they typed), no password.
    /// If two taps with the same request id race, both get the one account. Created is false when it already existed.
    /// </summary>
    public (UserAccount Account, bool Created) CreateGuest(string requestId, string displayName)
    {
        var account = new UserAccount(
            Id: Guid.NewGuid().ToString("N"),
            Username: "guest-" + Guid.NewGuid().ToString("N"),
            DisplayName: displayName,
            PasswordHash: "",
            IsGuest: true);

        using var conn = Connect();
        using (var cmd = conn.CreateCommand())
        {
            cmd.CommandText = """
                INSERT INTO users (id, username, display_name, password_hash, created_at, is_guest, guest_request_id)
                VALUES (@id, @username, @displayName, '', @createdAt, TRUE, @requestId)
                ON CONFLICT DO NOTHING
                """;
            cmd.Parameters.AddWithValue("@id", account.Id);
            cmd.Parameters.AddWithValue("@username", account.Username);
            cmd.Parameters.AddWithValue("@displayName", account.DisplayName);
            cmd.Parameters.AddWithValue("@createdAt", DateTimeOffset.UtcNow.ToString("O"));
            cmd.Parameters.AddWithValue("@requestId", requestId);
            if (cmd.ExecuteNonQuery() == 1)
                return (account, true);
        }

        // Lost the race to another tap with the same request id.
        return (GetGuestByRequestId(conn, requestId)
            ?? throw new InvalidOperationException("A guest insert conflicted, but no guest has that request id."), false);
    }
}

/// <summary>A group as a guest would join it: see <see cref="SessionStore.GetGuestJoinTarget"/>.</summary>
public record GuestJoinTarget(string SessionId, bool Open, bool AllowGuests);
