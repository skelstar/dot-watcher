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

            -- A username that is already an email address is the account's email (everyone who has signed up since
            -- email became the username), counted as confirmed. Guests and bots have no email. Safe to run on every
            -- start: it only fills accounts that have none.
            UPDATE users
            SET email = lower(username), email_confirmed_at = created_at
            WHERE email IS NULL AND NOT is_guest AND NOT is_bot
              AND username ~ '^[^@[:space:]]+@[^@[:space:]]+\.[^@[:space:]]+$'
              AND NOT EXISTS (
                  SELECT 1 FROM users other
                  WHERE other.id <> users.id AND other.email_confirmed_at IS NOT NULL AND lower(other.email) = lower(users.username))
              -- Two usernames that differ only in case would collide on the index (the server has always lowercased
              -- them, so this is belt and braces): the earlier id gets it. A collision must never stop the server starting.
              AND NOT EXISTS (
                  SELECT 1 FROM users other
                  WHERE other.id < users.id AND NOT other.is_guest AND NOT other.is_bot AND lower(other.username) = lower(users.username));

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
}

public enum EmailConfirmOutcome { Confirmed, Invalid, Taken }
