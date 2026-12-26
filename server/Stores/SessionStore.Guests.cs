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
            -- Step 6: when a guest's account and data are deleted, 30 days after the last group they joined ends. Kept
            -- on the account because finished groups (and their memberships) are deleted sooner.
            ALTER TABLE users ADD COLUMN IF NOT EXISTS guest_delete_after TEXT;
            -- Bot-dots (see .ai/plans/bot-dot-army.md, revision 6): a guest made by the bot service. An ordinary guest in
            -- every way, except that it's left out of admin counts and is deleted soon after it stops.
            ALTER TABLE users ADD COLUMN IF NOT EXISTS is_bot BOOLEAN NOT NULL DEFAULT FALSE;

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
    /// Whether the account is a guest, whether it is a bot-dot, and the time (Unix seconds) before which its access
    /// tokens are refused, which a password reset sets. Null when there's no such account.
    /// </summary>
    public (bool IsGuest, bool IsBot, long TokensValidAfter)? GetGuestAndBot(string userId)
    {
        using var conn = Connect();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT is_guest, is_bot, tokens_valid_after FROM users WHERE id = @userId";
        cmd.Parameters.AddWithValue("@userId", userId);
        using var reader = cmd.ExecuteReader();
        return reader.Read() ? (reader.GetBoolean(0), reader.GetBoolean(1), reader.GetInt64(2)) : null;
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

    /// <summary>
    /// The organiser's "Let people without an account join" for a group; null when it isn't theirs. A group shown by
    /// number is a race, set up by an admin, so its owner can't change this and it reads as not theirs too.
    /// </summary>
    public bool? GetAllowGuests(string sessionId, string userId)
    {
        using var conn = Connect();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT allow_guests FROM app_sessions WHERE id = @id AND owner_user_id = @userId AND shown_by <> @number";
        cmd.Parameters.AddWithValue("@id", sessionId);
        cmd.Parameters.AddWithValue("@userId", userId);
        cmd.Parameters.AddWithValue("@number", GroupShownBy.Number);
        return cmd.ExecuteScalar() is bool on ? on : null;
    }

    /// <summary>
    /// Lets people without an account join the organiser's group with its invite code, or stops it. Nobody already in
    /// leaves; only joins from now on change. False when it isn't theirs. The invite code keeps both joining and
    /// watching: unlike a race, no separate watch code is made.
    /// </summary>
    public bool SetAllowGuests(string sessionId, string userId, bool enabled)
    {
        using var conn = Connect();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "UPDATE app_sessions SET allow_guests = @on WHERE id = @id AND owner_user_id = @userId AND shown_by <> @number";
        cmd.Parameters.AddWithValue("@on", enabled);
        cmd.Parameters.AddWithValue("@id", sessionId);
        cmd.Parameters.AddWithValue("@userId", userId);
        cmd.Parameters.AddWithValue("@number", GroupShownBy.Number);
        return cmd.ExecuteNonQuery() > 0;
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
    public (UserAccount Account, bool Created) CreateGuest(string requestId, string displayName, bool isBot = false)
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
                INSERT INTO users (id, username, display_name, password_hash, created_at, is_guest, guest_request_id, is_bot)
                VALUES (@id, @username, @displayName, '', @createdAt, TRUE, @requestId, @isBot)
                ON CONFLICT DO NOTHING
                """;
            cmd.Parameters.AddWithValue("@id", account.Id);
            cmd.Parameters.AddWithValue("@username", account.Username);
            cmd.Parameters.AddWithValue("@displayName", account.DisplayName);
            cmd.Parameters.AddWithValue("@createdAt", DateTimeOffset.UtcNow.ToString("O"));
            cmd.Parameters.AddWithValue("@requestId", requestId);
            cmd.Parameters.AddWithValue("@isBot", isBot);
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

// Scan and Run, step 6 (see .ai/plans/scan-and-run.md): keep or delete the guest account.
public partial class SessionStore
{
    /// <summary>How long a guest's account and data are kept after the last group they joined ends.</summary>
    public static readonly TimeSpan GuestKeptAfterGroupEnds = TimeSpan.FromDays(30);

    /// <summary>
    /// A guest who joined before deletion dates were kept, or whose join went wrong, has none: they go this long after
    /// the account was made (the longest a group lasts, ten days, plus the 30).
    /// </summary>
    public static readonly TimeSpan GuestKeptWithoutDate = TimeSpan.FromDays(40);

    /// <summary>
    /// Moves a guest's deletion date to 30 days after <paramref name="groupEndsAt"/>, unless it's already later (they
    /// joined a longer group too). Nothing for a full account.
    /// </summary>
    public void KeepGuestUntilAfter(string userId, DateTimeOffset groupEndsAt)
    {
        using var conn = Connect();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            UPDATE users
            SET guest_delete_after = GREATEST(COALESCE(guest_delete_after, ''), @deleteAfter)
            WHERE id = @userId AND is_guest
            """;
        cmd.Parameters.AddWithValue("@deleteAfter", ToIso(groupEndsAt + GuestKeptAfterGroupEnds));
        cmd.Parameters.AddWithValue("@userId", userId);
        cmd.ExecuteNonQuery();
    }

    /// <summary>When a guest's account and data are deleted; null for a full account or an unknown one.</summary>
    public DateTimeOffset? GetGuestDeleteAfter(string userId)
    {
        using var conn = Connect();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT guest_delete_after, created_at FROM users WHERE id = @userId AND is_guest";
        cmd.Parameters.AddWithValue("@userId", userId);
        using var reader = cmd.ExecuteReader();
        if (!reader.Read())
            return null;
        return reader.IsDBNull(0)
            ? DateTimeOffset.Parse(reader.GetString(1)) + GuestKeptWithoutDate
            : DateTimeOffset.Parse(reader.GetString(0));
    }

    /// <summary>
    /// Deletes every guest account past its deletion date, with all its data (as DELETE /me does). A guest who made a
    /// full account is no longer a guest, so is never deleted here. Returns how many went.
    /// </summary>
    public int PurgeExpiredGuests(DateTimeOffset now)
    {
        var expired = new List<string>();
        using (var conn = Connect())
        using (var cmd = conn.CreateCommand())
        {
            cmd.CommandText = "SELECT id, guest_delete_after, created_at FROM users WHERE is_guest";
            using var reader = cmd.ExecuteReader();
            while (reader.Read())
            {
                var deleteAfter = reader.IsDBNull(1)
                    ? DateTimeOffset.Parse(reader.GetString(2)) + GuestKeptWithoutDate
                    : DateTimeOffset.Parse(reader.GetString(1));
                if (deleteAfter <= now)
                    expired.Add(reader.GetString(0));
            }
        }

        var deleted = 0;
        foreach (var userId in expired)
        {
            if (DeleteUserAccount(userId))
                deleted++;
        }
        return deleted;
    }

    /// <summary>How long a bot-dot can be quiet, with no run open, before it is deleted.</summary>
    public static readonly TimeSpan BotKeptAfterQuiet = TimeSpan.FromMinutes(15);

    /// <summary>The longest a bot-dot's account is kept, whatever it is doing (the longest route plus a margin).</summary>
    public static readonly TimeSpan BotKeptAtMost = TimeSpan.FromHours(48);

    /// <summary>
    /// Deletes bot-dot accounts, with all their data (as DELETE /me does), once they have no open run and have been
    /// quiet for <see cref="BotKeptAfterQuiet"/>, or are older than <see cref="BotKeptAtMost"/>. A bot that has only
    /// just joined is not quiet yet, because joining counts as activity. Returns how many went.
    /// </summary>
    public int PurgeFinishedBots(DateTimeOffset now)
    {
        var finished = new List<string>();
        using (var conn = Connect())
        using (var cmd = conn.CreateCommand())
        {
            cmd.CommandText = """
                SELECT u.id, u.created_at, u.last_seen_at,
                       EXISTS (SELECT 1 FROM casual_runs r WHERE r.user_id = u.id AND r.ended_at IS NULL)
                FROM users u
                WHERE u.is_bot
                """;
            using var reader = cmd.ExecuteReader();
            while (reader.Read())
            {
                var created = DateTimeOffset.Parse(reader.GetString(1));
                var lastActive = reader.IsDBNull(2) ? created : DateTimeOffset.Parse(reader.GetString(2));
                var runOpen = reader.GetBoolean(3);
                if (created + BotKeptAtMost <= now || (!runOpen && lastActive + BotKeptAfterQuiet <= now))
                    finished.Add(reader.GetString(0));
            }
        }

        var deleted = 0;
        foreach (var userId in finished)
        {
            if (DeleteUserAccount(userId))
                deleted++;
        }
        return deleted;
    }

    /// <summary>
    /// A guest makes a full account: an email (as the username), a password and initials. The account id stays the
    /// same, so their group and what they sent stay theirs, and it's no longer deleted. Taken is a username someone
    /// already has; NotGuest is an account that isn't a guest.
    /// </summary>
    public GuestUpgradeOutcome UpgradeGuest(string userId, string username, string displayName, string passwordHash, string? email = null)
    {
        using var conn = Connect();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            UPDATE users
            SET username = @username, display_name = @displayName, password_hash = @passwordHash,
                is_guest = FALSE, guest_request_id = NULL, guest_delete_after = NULL,
                email = @email, email_confirmed_at = NULL
            WHERE id = @userId AND is_guest
            """;
        cmd.Parameters.AddWithValue("@email", (object?)email ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@username", username);
        cmd.Parameters.AddWithValue("@displayName", displayName);
        cmd.Parameters.AddWithValue("@passwordHash", passwordHash);
        cmd.Parameters.AddWithValue("@userId", userId);
        try
        {
            return cmd.ExecuteNonQuery() == 1 ? GuestUpgradeOutcome.Ok : GuestUpgradeOutcome.NotGuest;
        }
        catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.UniqueViolation)
        {
            return GuestUpgradeOutcome.Taken;
        }
    }
}

public enum GuestUpgradeOutcome { Ok, NotGuest, Taken }
