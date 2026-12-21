using Npgsql;

namespace DotWatcher.Server;

// Email addresses on accounts, and the emailed links that confirm them (see .ai/plans/password-reset.md, step 2).
// users.email is the address on file; users.email_confirmed_at is set once its owner has opened the link we sent.
// Only a confirmed address can sign in or (step 3) be sent a reset link, and only one account can hold a given
// confirmed address, so an unconfirmed (or mistyped) one never blocks its real owner.
public partial class SessionStore
{
    /// <summary>Expired links are deleted this long after they expire.</summary>
    public static readonly TimeSpan AccountLinkRetention = TimeSpan.FromDays(1);

    private static void InitializeAccountEmail(NpgsqlConnection conn)
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            ALTER TABLE users ADD COLUMN IF NOT EXISTS email TEXT;
            ALTER TABLE users ADD COLUMN IF NOT EXISTS email_confirmed_at TEXT;
            -- One account per confirmed address, ignoring case. Unconfirmed ones can repeat.
            CREATE UNIQUE INDEX IF NOT EXISTS idx_users_confirmed_email
                ON users (lower(email)) WHERE email_confirmed_at IS NOT NULL;

            -- A username that is already an email address is the address on file (everyone who has signed up since
            -- email became the username), but NOT confirmed: nobody has proved it's theirs, and a typo would send
            -- someone else a reset link. They're asked to confirm it once. Guests and bots have no email. Safe to run on
            -- every start: it only fills accounts that have none, and unconfirmed addresses can repeat.
            UPDATE users
            SET email = lower(username)
            WHERE email IS NULL AND NOT is_guest AND NOT is_bot
              AND username ~ '^[^@[:space:]]+@[^@[:space:]]+\.[^@[:space:]]+$';

            CREATE TABLE IF NOT EXISTS account_links (
                -- SHA-256 of the token in the emailed link. The token itself is never stored.
                token_hash TEXT PRIMARY KEY,
                user_id    TEXT NOT NULL REFERENCES users(id) ON DELETE CASCADE,
                -- "confirm_email" (and later "reset").
                purpose    TEXT NOT NULL,
                -- The address the link was sent to.
                email      TEXT NOT NULL,
                created_at TEXT NOT NULL,
                expires_at TEXT NOT NULL,
                used_at    TEXT
            );
            CREATE INDEX IF NOT EXISTS idx_account_links_user ON account_links(user_id, purpose);

            -- Reset links: the page on our own site to go back to after the new password is saved (a path, checked
            -- before it's stored), kept here rather than in the link so a link can't be made to point anywhere else.
            ALTER TABLE account_links ADD COLUMN IF NOT EXISTS return_to TEXT;

            -- A password reset signs every other device out: access tokens made before this time (Unix seconds) are
            -- refused. Zero for an account that has never reset.
            ALTER TABLE users ADD COLUMN IF NOT EXISTS tokens_valid_after BIGINT NOT NULL DEFAULT 0;
            """;
        cmd.ExecuteNonQuery();
    }

    /// <summary>The address on file (confirmed or not) and whether it's confirmed. Null address when there is none.</summary>
    public (string? Email, bool Confirmed) GetAccountEmail(string userId)
    {
        using var conn = Connect();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT email, email_confirmed_at IS NOT NULL FROM users WHERE id = @userId";
        cmd.Parameters.AddWithValue("@userId", userId);
        using var reader = cmd.ExecuteReader();
        return reader.Read() ? (reader.IsDBNull(0) ? null : reader.GetString(0), reader.GetBoolean(1)) : (null, false);
    }

    /// <summary>
    /// Signing in: the account with this username, else the one whose confirmed email this is. A username always wins,
    /// so no one can take another's sign-in by putting their username in an email field.
    /// </summary>
    public UserAccount? GetUserByLogin(string login)
    {
        if (GetUserByUsername(login) is { } byUsername)
            return byUsername;

        if (!EmailSettings.IsValidAddress(login))
            return null;

        using var conn = Connect();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT id, username, display_name, password_hash, is_guest
            FROM users
            WHERE email_confirmed_at IS NOT NULL AND lower(email) = lower(@email)
            """;
        cmd.Parameters.AddWithValue("@email", login);
        using var reader = cmd.ExecuteReader();
        return reader.Read()
            ? new UserAccount(reader.GetString(0), reader.GetString(1), reader.GetString(2), reader.GetString(3), reader.GetBoolean(4))
            : null;
    }

    /// <summary>The full account (never a guest or bot) that has this address confirmed, for a reset link. Null when none.</summary>
    public UserAccount? GetUserByConfirmedEmail(string email)
    {
        using var conn = Connect();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT id, username, display_name, password_hash, is_guest
            FROM users
            WHERE email_confirmed_at IS NOT NULL AND lower(email) = lower(@email) AND NOT is_guest AND NOT is_bot
            """;
        cmd.Parameters.AddWithValue("@email", email);
        using var reader = cmd.ExecuteReader();
        return reader.Read()
            ? new UserAccount(reader.GetString(0), reader.GetString(1), reader.GetString(2), reader.GetString(3), reader.GetBoolean(4))
            : null;
    }

    /// <summary>True when a different account has this address confirmed.</summary>
    public bool EmailConfirmedByAnother(string email, string userId)
    {
        using var conn = Connect();
        return EmailConfirmedByAnother(conn, null, email, userId);
    }

    private static bool EmailConfirmedByAnother(NpgsqlConnection conn, NpgsqlTransaction? tx, string email, string userId)
    {
        using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = """
            SELECT EXISTS (SELECT 1 FROM users WHERE id <> @userId AND email_confirmed_at IS NOT NULL AND lower(email) = lower(@email))
            """;
        cmd.Parameters.AddWithValue("@userId", userId);
        cmd.Parameters.AddWithValue("@email", email);
        return (bool)cmd.ExecuteScalar()!;
    }

    /// <summary>
    /// Puts an address on the account, unconfirmed, and makes the link that confirms it. Any earlier confirmation link
    /// for the account stops working. False (and nothing changed) when another account already has this address confirmed.
    /// </summary>
    public bool StartEmailConfirmation(string userId, string email, string tokenHash, DateTimeOffset now, DateTimeOffset expiresAt)
    {
        using var conn = Connect();
        using var tx = conn.BeginTransaction();
        if (EmailConfirmedByAnother(conn, tx, email, userId))
            return false;

        using (var update = conn.CreateCommand())
        {
            update.Transaction = tx;
            // Asking again for the address that's already confirmed changes nothing; any other address replaces it.
            update.CommandText = """
                UPDATE users SET email = @email, email_confirmed_at = NULL
                WHERE id = @userId AND NOT (email_confirmed_at IS NOT NULL AND lower(email) = lower(@email))
                """;
            update.Parameters.AddWithValue("@email", email);
            update.Parameters.AddWithValue("@userId", userId);
            update.ExecuteNonQuery();
        }

        using (var links = conn.CreateCommand())
        {
            links.Transaction = tx;
            links.CommandText = """
                DELETE FROM account_links WHERE user_id = @userId AND purpose = @purpose;
                DELETE FROM account_links WHERE expires_at < @cutoff;
                INSERT INTO account_links (token_hash, user_id, purpose, email, created_at, expires_at)
                VALUES (@tokenHash, @userId, @purpose, @email, @now, @expiresAt);
                """;
            links.Parameters.AddWithValue("@userId", userId);
            links.Parameters.AddWithValue("@purpose", AccountLinks.ConfirmEmail);
            links.Parameters.AddWithValue("@cutoff", ToIso(now - AccountLinkRetention));
            links.Parameters.AddWithValue("@tokenHash", tokenHash);
            links.Parameters.AddWithValue("@email", email);
            links.Parameters.AddWithValue("@now", ToIso(now));
            links.Parameters.AddWithValue("@expiresAt", ToIso(expiresAt));
            links.ExecuteNonQuery();
        }

        tx.Commit();
        return true;
    }

    /// <summary>
    /// Uses a confirmation link: the address becomes the account's confirmed one. Invalid covers a link that's unknown,
    /// used, expired, replaced by a newer one, or for an address the account no longer has; they look the same to the
    /// caller. Taken is an address another account confirmed in the meantime.
    /// </summary>
    public (EmailConfirmOutcome Outcome, string? Email) ConfirmEmailLink(string tokenHash, DateTimeOffset now)
    {
        using var conn = Connect();
        using var tx = conn.BeginTransaction();

        string userId, email;
        using (var find = conn.CreateCommand())
        {
            find.Transaction = tx;
            find.CommandText = """
                SELECT user_id, email, expires_at, used_at FROM account_links
                WHERE token_hash = @tokenHash AND purpose = @purpose
                FOR UPDATE
                """;
            find.Parameters.AddWithValue("@tokenHash", tokenHash);
            find.Parameters.AddWithValue("@purpose", AccountLinks.ConfirmEmail);
            using var reader = find.ExecuteReader();
            if (!reader.Read() || !reader.IsDBNull(3) || DateTimeOffset.Parse(reader.GetString(2)) <= now)
                return (EmailConfirmOutcome.Invalid, null);

            userId = reader.GetString(0);
            email = reader.GetString(1);
        }

        // The account may have asked for a different address since this link was sent.
        using (var current = conn.CreateCommand())
        {
            current.Transaction = tx;
            current.CommandText = "SELECT lower(email) = lower(@email) FROM users WHERE id = @userId";
            current.Parameters.AddWithValue("@email", email);
            current.Parameters.AddWithValue("@userId", userId);
            if (current.ExecuteScalar() is not true)
                return (EmailConfirmOutcome.Invalid, null);
        }

        if (EmailConfirmedByAnother(conn, tx, email, userId))
            return (EmailConfirmOutcome.Taken, null);

        using (var confirm = conn.CreateCommand())
        {
            confirm.Transaction = tx;
            confirm.CommandText = """
                UPDATE users SET email_confirmed_at = COALESCE(email_confirmed_at, @now) WHERE id = @userId;
                UPDATE account_links SET used_at = @now WHERE token_hash = @tokenHash;
                """;
            confirm.Parameters.AddWithValue("@now", ToIso(now));
            confirm.Parameters.AddWithValue("@userId", userId);
            confirm.Parameters.AddWithValue("@tokenHash", tokenHash);
            try
            {
                confirm.ExecuteNonQuery();
            }
            catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.UniqueViolation)
            {
                return (EmailConfirmOutcome.Taken, null); // another account confirmed it between the check and here
            }
        }

        tx.Commit();
        return (EmailConfirmOutcome.Confirmed, email);
    }

    /// <summary>
    /// Makes a password reset link for the account. Any earlier reset link for it stops working. <paramref name="returnTo"/>
    /// must already be checked (<see cref="AccountLinks.SafeReturnTo"/>).
    /// </summary>
    public void StartPasswordReset(string userId, string email, string? returnTo, string tokenHash, DateTimeOffset now, DateTimeOffset expiresAt)
    {
        using var conn = Connect();
        using var tx = conn.BeginTransaction();
        using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = """
            DELETE FROM account_links WHERE user_id = @userId AND purpose = @purpose;
            DELETE FROM account_links WHERE expires_at < @cutoff;
            INSERT INTO account_links (token_hash, user_id, purpose, email, return_to, created_at, expires_at)
            VALUES (@tokenHash, @userId, @purpose, @email, @returnTo, @now, @expiresAt);
            """;
        cmd.Parameters.AddWithValue("@userId", userId);
        cmd.Parameters.AddWithValue("@purpose", AccountLinks.ResetPassword);
        cmd.Parameters.AddWithValue("@cutoff", ToIso(now - AccountLinkRetention));
        cmd.Parameters.AddWithValue("@tokenHash", tokenHash);
        cmd.Parameters.AddWithValue("@email", email);
        cmd.Parameters.AddWithValue("@returnTo", (object?)returnTo ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@now", ToIso(now));
        cmd.Parameters.AddWithValue("@expiresAt", ToIso(expiresAt));
        cmd.ExecuteNonQuery();
        tx.Commit();
    }

    /// <summary>
    /// The address a reset link was sent to, when the link would still work: not used, not expired, not replaced, and its
    /// account still a full account with that very address confirmed. Null otherwise. Changes nothing, so the page can
    /// look before it asks for a password.
    /// </summary>
    public string? GetPasswordResetEmail(string tokenHash, DateTimeOffset now)
    {
        using var conn = Connect();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT l.email, l.expires_at
            FROM account_links l
            JOIN users u ON u.id = l.user_id
            WHERE l.token_hash = @tokenHash AND l.purpose = @purpose AND l.used_at IS NULL
              AND NOT u.is_guest AND NOT u.is_bot AND u.email_confirmed_at IS NOT NULL AND lower(u.email) = lower(l.email)
            """;
        cmd.Parameters.AddWithValue("@tokenHash", tokenHash);
        cmd.Parameters.AddWithValue("@purpose", AccountLinks.ResetPassword);
        using var reader = cmd.ExecuteReader();
        return reader.Read() && DateTimeOffset.Parse(reader.GetString(1)) > now ? reader.GetString(0) : null;
    }

    /// <summary>
    /// Uses a reset link: sets the new password, refuses every access token made before <paramref name="tokensValidAfter"/>
    /// (Unix seconds), and uses up the link and any other reset link the account has. Invalid covers a link that's
    /// unknown, used, expired, replaced, or for an account that no longer has that address confirmed (or is gone);
    /// they look the same to the caller.
    /// </summary>
    public (PasswordResetOutcome Outcome, UserAccount? Account, string? ReturnTo, string? Email) CompletePasswordReset(
        string tokenHash, string passwordHash, DateTimeOffset now, long tokensValidAfter)
    {
        using var conn = Connect();
        using var tx = conn.BeginTransaction();

        string userId, email;
        string? returnTo;
        using (var find = conn.CreateCommand())
        {
            find.Transaction = tx;
            find.CommandText = """
                SELECT user_id, email, return_to, expires_at, used_at FROM account_links
                WHERE token_hash = @tokenHash AND purpose = @purpose
                FOR UPDATE
                """;
            find.Parameters.AddWithValue("@tokenHash", tokenHash);
            find.Parameters.AddWithValue("@purpose", AccountLinks.ResetPassword);
            using var reader = find.ExecuteReader();
            if (!reader.Read() || !reader.IsDBNull(4) || DateTimeOffset.Parse(reader.GetString(3)) <= now)
                return (PasswordResetOutcome.Invalid, null, null, null);

            userId = reader.GetString(0);
            email = reader.GetString(1);
            returnTo = reader.IsDBNull(2) ? null : reader.GetString(2);
        }

        UserAccount account;
        using (var current = conn.CreateCommand())
        {
            current.Transaction = tx;
            // Still a full account with this very address confirmed.
            current.CommandText = """
                SELECT id, username, display_name FROM users
                WHERE id = @userId AND NOT is_guest AND NOT is_bot
                  AND email_confirmed_at IS NOT NULL AND lower(email) = lower(@email)
                """;
            current.Parameters.AddWithValue("@userId", userId);
            current.Parameters.AddWithValue("@email", email);
            using var reader = current.ExecuteReader();
            if (!reader.Read())
                return (PasswordResetOutcome.Invalid, null, null, null);
            account = new UserAccount(reader.GetString(0), reader.GetString(1), reader.GetString(2), passwordHash);
        }

        using (var reset = conn.CreateCommand())
        {
            reset.Transaction = tx;
            reset.CommandText = """
                UPDATE users SET password_hash = @passwordHash, tokens_valid_after = GREATEST(tokens_valid_after, @validAfter)
                WHERE id = @userId;
                UPDATE account_links SET used_at = @now WHERE token_hash = @tokenHash;
                DELETE FROM account_links WHERE user_id = @userId AND purpose = @purpose AND token_hash <> @tokenHash;
                """;
            reset.Parameters.AddWithValue("@passwordHash", passwordHash);
            reset.Parameters.AddWithValue("@validAfter", tokensValidAfter);
            reset.Parameters.AddWithValue("@userId", userId);
            reset.Parameters.AddWithValue("@now", ToIso(now));
            reset.Parameters.AddWithValue("@tokenHash", tokenHash);
            reset.Parameters.AddWithValue("@purpose", AccountLinks.ResetPassword);
            reset.ExecuteNonQuery();
        }

        tx.Commit();
        return (PasswordResetOutcome.Reset, account, returnTo, email);
    }
}

public enum EmailConfirmOutcome { Confirmed, Invalid, Taken }

public enum PasswordResetOutcome { Reset, Invalid }
