using Npgsql;

namespace DotWatcher.Server;

// Apple and Google sign-ins linked to accounts (see .ai/plans/sso-sign-in.md). An identity is found by the provider's
// own id for the person, never by email. An account can have several, and no password.
public partial class SessionStore
{
    /// <summary>
    /// The start of the usernames the server makes for accounts created by Apple or Google. The email can't be the
    /// username: an older account that never confirmed it may already have it.
    /// </summary>
    public const string SsoUsernamePrefix = "sso-";

    private static void InitializeIdentities(NpgsqlConnection conn)
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            CREATE TABLE IF NOT EXISTS user_identities (
                -- "apple" or "google".
                provider         TEXT NOT NULL,
                -- The provider's id for the person (the token's "sub").
                provider_user_id TEXT NOT NULL,
                user_id          TEXT NOT NULL REFERENCES users(id) ON DELETE CASCADE,
                -- As the provider gave it, for support. Not used to sign in.
                email            TEXT,
                -- Apple only: kept to revoke it when the account goes, with the client id it was made for.
                client_id        TEXT,
                refresh_token    TEXT,
                created_at       TEXT NOT NULL,
                PRIMARY KEY (provider, provider_user_id)
            );
            CREATE INDEX IF NOT EXISTS idx_user_identities_user ON user_identities(user_id);
            """;
        cmd.ExecuteNonQuery();
    }

    /// <summary>The account this sign-in is linked to. Null when it isn't linked to any.</summary>
    public UserAccount? GetUserByIdentity(string provider, string subject)
    {
        using var conn = Connect();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT u.id, u.username, u.display_name, u.password_hash, u.is_guest
            FROM user_identities i
            JOIN users u ON u.id = i.user_id
            WHERE i.provider = @provider AND i.provider_user_id = @subject
            """;
        cmd.Parameters.AddWithValue("@provider", provider);
        cmd.Parameters.AddWithValue("@subject", subject);
        using var reader = cmd.ExecuteReader();
        return reader.Read()
            ? new UserAccount(reader.GetString(0), reader.GetString(1), reader.GetString(2), reader.GetString(3), reader.GetBoolean(4))
            : null;
    }

    /// <summary>The providers linked to the account, in order, each once.</summary>
    public IReadOnlyList<string> GetIdentityProviders(string userId)
    {
        using var conn = Connect();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT DISTINCT provider FROM user_identities WHERE user_id = @userId ORDER BY provider";
        cmd.Parameters.AddWithValue("@userId", userId);
        using var reader = cmd.ExecuteReader();
        var providers = new List<string>();
        while (reader.Read())
            providers.Add(reader.GetString(0));
        return providers;
    }

    /// <summary>
    /// Whether any full account has this address, confirmed or not. Only for telling someone the provider has verified
    /// the address for that they may already have an account; it's no proof that the account is theirs.
    /// </summary>
    public bool AnyAccountHasEmail(string email)
    {
        using var conn = Connect();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT EXISTS (SELECT 1 FROM users WHERE lower(email) = lower(@email) AND NOT is_guest AND NOT is_bot)";
        cmd.Parameters.AddWithValue("@email", email);
        return (bool)cmd.ExecuteScalar()!;
    }

    /// <summary>
    /// Makes an account for someone signing in with a provider for the first time: no password, and a username made up
    /// by the server. If two calls for the same person race, both get the one account.
    /// </summary>
    public UserAccount CreateUserWithIdentity(SsoIdentity identity, string displayName, DateTimeOffset now)
    {
        try
        {
            return CreateUserWithIdentity(identity, displayName, now, keepEmail: true);
        }
        catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.UniqueViolation)
        {
            // Another account confirmed the address between the check and here, so make this one without it.
            return CreateUserWithIdentity(identity, displayName, now, keepEmail: false);
        }
    }

    private UserAccount CreateUserWithIdentity(SsoIdentity identity, string displayName, DateTimeOffset now, bool keepEmail)
    {
        var account = new UserAccount(
            Id: Guid.NewGuid().ToString("N"),
            Username: NewSsoUsername(),
            DisplayName: displayName,
            PasswordHash: "");

        using (var conn = Connect())
        using (var tx = conn.BeginTransaction())
        {
            var (email, confirmed) = keepEmail ? EmailToKeep(conn, tx, identity, account.Id) : (null, false);
            using (var user = conn.CreateCommand())
            {
                user.Transaction = tx;
                user.CommandText = """
                    INSERT INTO users (id, username, display_name, password_hash, created_at, email, email_confirmed_at)
                    VALUES (@id, @username, @displayName, '', @now, @email, @confirmedAt)
                    """;
                user.Parameters.AddWithValue("@id", account.Id);
                user.Parameters.AddWithValue("@username", account.Username);
                user.Parameters.AddWithValue("@displayName", displayName);
                user.Parameters.AddWithValue("@now", ToIso(now));
                user.Parameters.AddWithValue("@email", (object?)email ?? DBNull.Value);
                user.Parameters.AddWithValue("@confirmedAt", confirmed ? ToIso(now) : (object)DBNull.Value);
                user.ExecuteNonQuery();
            }

            if (InsertIdentity(conn, tx, identity, account.Id, now))
            {
                tx.Commit();
                return account;
            }

            tx.Rollback();
        }

        // Lost the race to another call for the same person.
        return GetUserByIdentity(identity.Provider, identity.Subject)
            ?? throw new InvalidOperationException("An identity insert conflicted, but no account has that identity.");
    }

    /// <summary>
    /// Links a sign-in to an account. Linking one it already has changes nothing. When the provider can vouch for the
    /// address and the account has that one unconfirmed, or none, it becomes the account's confirmed address: they're
    /// signed in to the account and have proved the address, which is what a confirmation link shows.
    /// </summary>
    public IdentityLinkOutcome LinkIdentity(string userId, SsoIdentity identity, DateTimeOffset now)
    {
        using var conn = Connect();
        if (!InsertIdentity(conn, null, identity, userId, now)
            && GetUserByIdentity(identity.Provider, identity.Subject)?.Id != userId)
            return IdentityLinkOutcome.OnAnotherAccount;

        if (!identity.EmailIsProven || EmailConfirmedByAnother(conn, null, identity.Email!, userId))
            return IdentityLinkOutcome.Linked;

        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            UPDATE users SET email = @email, email_confirmed_at = @now
            WHERE id = @userId AND email_confirmed_at IS NULL AND (email IS NULL OR lower(email) = lower(@email))
            """;
        cmd.Parameters.AddWithValue("@email", identity.Email!);
        cmd.Parameters.AddWithValue("@now", ToIso(now));
        cmd.Parameters.AddWithValue("@userId", userId);
        try
        {
            cmd.ExecuteNonQuery();
        }
        catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.UniqueViolation)
        {
            // Another account confirmed it between the check and here. The link still stands.
        }
        return IdentityLinkOutcome.Linked;
    }

    /// <summary>
    /// A guest makes a full account with a provider, as <see cref="UpgradeGuest"/> does with a password: the same
    /// account id, so their group and what they sent stay theirs, and it's no longer deleted.
    /// </summary>
    public (GuestUpgradeOutcome Outcome, UserAccount? Account) UpgradeGuestWithIdentity(
        string userId, SsoIdentity identity, string displayName, DateTimeOffset now)
    {
        try
        {
            return UpgradeGuestWithIdentity(userId, identity, displayName, now, keepEmail: true);
        }
        catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.UniqueViolation)
        {
            return UpgradeGuestWithIdentity(userId, identity, displayName, now, keepEmail: false);
        }
    }

    private (GuestUpgradeOutcome Outcome, UserAccount? Account) UpgradeGuestWithIdentity(
        string userId, SsoIdentity identity, string displayName, DateTimeOffset now, bool keepEmail)
    {
        var username = NewSsoUsername();
        using var conn = Connect();
        using var tx = conn.BeginTransaction();
        var (email, confirmed) = keepEmail ? EmailToKeep(conn, tx, identity, userId) : (null, false);
        using (var cmd = conn.CreateCommand())
        {
            cmd.Transaction = tx;
            cmd.CommandText = """
                UPDATE users
                SET username = @username, display_name = @displayName,
                    is_guest = FALSE, guest_request_id = NULL, guest_delete_after = NULL,
                    email = @email, email_confirmed_at = @confirmedAt
                WHERE id = @userId AND is_guest
                """;
            cmd.Parameters.AddWithValue("@username", username);
            cmd.Parameters.AddWithValue("@displayName", displayName);
            cmd.Parameters.AddWithValue("@email", (object?)email ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@confirmedAt", confirmed ? ToIso(now) : (object)DBNull.Value);
            cmd.Parameters.AddWithValue("@userId", userId);
            if (cmd.ExecuteNonQuery() != 1)
                return (GuestUpgradeOutcome.NotGuest, null);
        }

        // Leaving without a commit undoes the update, so they're still a guest.
        if (!InsertIdentity(conn, tx, identity, userId, now))
            return (GuestUpgradeOutcome.Taken, null);

        tx.Commit();
        return (GuestUpgradeOutcome.Ok, new UserAccount(userId, username, displayName, PasswordHash: ""));
    }

    /// <summary>
    /// Unlinks a provider, unless it's the only way into the account (no password and no other provider). Gives back
    /// what's needed to tell Apple.
    /// </summary>
    public (IdentityUnlinkOutcome Outcome, IReadOnlyList<AppleGrant> Grants) UnlinkIdentity(string userId, string provider)
    {
        using var conn = Connect();
        using var tx = conn.BeginTransaction();

        bool hasPassword;
        using (var user = conn.CreateCommand())
        {
            user.Transaction = tx;
            // Locked, so unlinking both providers at once can't leave the account with neither.
            user.CommandText = "SELECT password_hash <> '' FROM users WHERE id = @userId FOR UPDATE";
            user.Parameters.AddWithValue("@userId", userId);
            hasPassword = user.ExecuteScalar() is true;
        }

        bool linked, hasOther;
        using (var has = conn.CreateCommand())
        {
            has.Transaction = tx;
            has.CommandText = """
                SELECT COUNT(*) FILTER (WHERE provider = @provider) > 0, COUNT(*) FILTER (WHERE provider <> @provider) > 0
                FROM user_identities WHERE user_id = @userId
                """;
            has.Parameters.AddWithValue("@provider", provider);
            has.Parameters.AddWithValue("@userId", userId);
            using var reader = has.ExecuteReader();
            reader.Read();
            (linked, hasOther) = (reader.GetBoolean(0), reader.GetBoolean(1));
        }

        if (!linked)
            return (IdentityUnlinkOutcome.NotLinked, []);
        if (!hasPassword && !hasOther)
            return (IdentityUnlinkOutcome.OnlySignIn, []);

        var grants = GetAppleGrants(conn, tx, userId, provider);
        using (var delete = conn.CreateCommand())
        {
            delete.Transaction = tx;
            delete.CommandText = "DELETE FROM user_identities WHERE user_id = @userId AND provider = @provider";
            delete.Parameters.AddWithValue("@userId", userId);
            delete.Parameters.AddWithValue("@provider", provider);
            delete.ExecuteNonQuery();
        }

        tx.Commit();
        return (IdentityUnlinkOutcome.Unlinked, grants);
    }

    /// <summary>Whether Apple's refresh token still has to be fetched for this sign-in.</summary>
    public bool NeedsAppleGrant(string subject)
    {
        using var conn = Connect();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT EXISTS (SELECT 1 FROM user_identities
                           WHERE provider = 'apple' AND provider_user_id = @subject AND refresh_token IS NULL)
            """;
        cmd.Parameters.AddWithValue("@subject", subject);
        return (bool)cmd.ExecuteScalar()!;
    }

    public void SaveAppleGrant(string subject, AppleGrant grant)
    {
        using var conn = Connect();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            UPDATE user_identities SET client_id = @clientId, refresh_token = @token
            WHERE provider = 'apple' AND provider_user_id = @subject
            """;
        cmd.Parameters.AddWithValue("@clientId", grant.ClientId);
        cmd.Parameters.AddWithValue("@token", grant.RefreshToken);
        cmd.Parameters.AddWithValue("@subject", subject);
        cmd.ExecuteNonQuery();
    }

    /// <summary>What to tell Apple when the account is deleted. Read it before deleting: it goes with the account.</summary>
    public IReadOnlyList<AppleGrant> GetAppleGrants(string userId)
    {
        using var conn = Connect();
        return GetAppleGrants(conn, null, userId, SsoProviders.Apple);
    }

    private static List<AppleGrant> GetAppleGrants(NpgsqlConnection conn, NpgsqlTransaction? tx, string userId, string provider)
    {
        using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = """
            SELECT client_id, refresh_token FROM user_identities
            WHERE user_id = @userId AND provider = @provider AND client_id IS NOT NULL AND refresh_token IS NOT NULL
            """;
        cmd.Parameters.AddWithValue("@userId", userId);
        cmd.Parameters.AddWithValue("@provider", provider);
        using var reader = cmd.ExecuteReader();
        var grants = new List<AppleGrant>();
        while (reader.Read())
            grants.Add(new AppleGrant(reader.GetString(0), reader.GetString(1)));
        return grants;
    }

    /// <summary>False when the identity is already linked, to this account or another.</summary>
    private static bool InsertIdentity(NpgsqlConnection conn, NpgsqlTransaction? tx, SsoIdentity identity, string userId, DateTimeOffset now)
    {
        using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = """
            INSERT INTO user_identities (provider, provider_user_id, user_id, email, created_at)
            VALUES (@provider, @subject, @userId, @email, @now)
            ON CONFLICT DO NOTHING
            """;
        cmd.Parameters.AddWithValue("@provider", identity.Provider);
        cmd.Parameters.AddWithValue("@subject", identity.Subject);
        cmd.Parameters.AddWithValue("@userId", userId);
        cmd.Parameters.AddWithValue("@email", (object?)identity.Email ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@now", ToIso(now));
        return cmd.ExecuteNonQuery() == 1;
    }

    /// <summary>
    /// The address to start an account with: confirmed when the provider can vouch for it, otherwise on file for its
    /// owner to confirm with a link as usual. None when another account has already confirmed it.
    /// </summary>
    private static (string? Email, bool Confirmed) EmailToKeep(NpgsqlConnection conn, NpgsqlTransaction tx, SsoIdentity identity, string userId) =>
        identity.Email is null || EmailConfirmedByAnother(conn, tx, identity.Email, userId)
            ? (null, false)
            : (identity.Email, identity.EmailIsProven);

    private static string NewSsoUsername() => SsoUsernamePrefix + Guid.NewGuid().ToString("N");
}

public enum IdentityLinkOutcome { Linked, OnAnotherAccount }

public enum IdentityUnlinkOutcome { Unlinked, NotLinked, OnlySignIn }
