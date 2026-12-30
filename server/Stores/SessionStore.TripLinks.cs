using System.Security.Cryptography;
using Npgsql;

namespace DotWatcher.Server;

// Trip links: a watch link that belongs to the person until it expires, not to one run. It opens at the same
// /watch/{token} address and shows whichever Go run they have open; between runs it gives no position.
// Only a hash of the secret is stored. See .ai/plans/trip-links.md.
public partial class SessionStore
{
    /// <summary>How long a trip link can last, in days.</summary>
    public static readonly IReadOnlyList<int> TripLinkDays = [3, 7, 14];

    /// <summary>The most unexpired trip links one account can have, so forgotten ones don't pile up.</summary>
    public const int MaxTripLinks = 5;

    /// <summary>
    /// Makes a trip link, or returns null when the account already has <see cref="MaxTripLinks"/>. Unlike a run's
    /// link it doesn't need an open run. The secret is only ever returned here.
    /// </summary>
    /// <param name="runId">The caller's open run, if they are out.</param>
    public CasualWatchLinkResponse? CreateTripLink(string userId, int days, DateTimeOffset now, out string? runId)
    {
        using var conn = Connect();
        runId = FindOpenCasualRun(conn, userId)?.Id;

        var token = NewWatchToken();
        var id = Guid.NewGuid().ToString();
        var expiresAt = now.AddDays(days).ToUniversalTime();

        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO casual_trip_links (token_hash, id, user_id, created_at, expires_at)
            SELECT @hash, @id, @userId, @now, @expiresAt
            WHERE (SELECT COUNT(*) FROM casual_trip_links WHERE user_id = @userId AND expires_at > @now) < @max
            """;
        cmd.Parameters.AddWithValue("@hash", HashWatchToken(token));
        cmd.Parameters.AddWithValue("@id", id);
        cmd.Parameters.AddWithValue("@userId", userId);
        cmd.Parameters.AddWithValue("@now", ToIso(now));
        cmd.Parameters.AddWithValue("@expiresAt", ToIso(expiresAt));
        cmd.Parameters.AddWithValue("@max", MaxTripLinks);
        return cmd.ExecuteNonQuery() == 0
            ? null
            : new CasualWatchLinkResponse(token, $"/watch/{token}", id, expiresAt);
    }

    /// <summary>The account's unexpired trip links, the one that lasts longest first. Never the secrets.</summary>
    public IReadOnlyList<TripLink> GetTripLinks(string userId, DateTimeOffset now)
    {
        using var conn = Connect();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT id, created_at, expires_at FROM casual_trip_links
            WHERE user_id = @userId AND expires_at > @now
            ORDER BY expires_at DESC
            """;
        cmd.Parameters.AddWithValue("@userId", userId);
        cmd.Parameters.AddWithValue("@now", ToIso(now));

        var links = new List<TripLink>();
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
            links.Add(new TripLink(
                reader.GetString(0), DateTimeOffset.Parse(reader.GetString(1)), DateTimeOffset.Parse(reader.GetString(2))));
        return links;
    }

    private static string NewWatchToken() =>
        Convert.ToBase64String(RandomNumberGenerator.GetBytes(16))
            .TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private sealed record TripLinkOwner(string UserId, string Label, DateTimeOffset CreatedAt, DateTimeOffset ExpiresAt);

    private static TripLinkOwner? FindTripLink(NpgsqlConnection conn, string token, DateTimeOffset now)
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT t.user_id, u.display_name, t.created_at, t.expires_at
            FROM casual_trip_links t
            JOIN users u ON u.id = t.user_id
            WHERE t.token_hash = @hash AND t.expires_at > @now
            """;
        cmd.Parameters.AddWithValue("@hash", HashWatchToken(token));
        cmd.Parameters.AddWithValue("@now", ToIso(now));
        using var reader = cmd.ExecuteReader();
        return reader.Read()
            ? new TripLinkOwner(
                reader.GetString(0),
                reader.GetString(1),
                DateTimeOffset.Parse(reader.GetString(2)),
                DateTimeOffset.Parse(reader.GetString(3)))
            : null;
    }

    /// <summary>
    /// When the person was last heard from, if their latest run was closed because it went silent. Null when they
    /// pressed Stop, or when that run was over before the link was made (it was never the link's to show).
    /// </summary>
    private static DateTimeOffset? LastHeardBeforeSilence(NpgsqlConnection conn, string userId, DateTimeOffset linkCreatedAt)
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT ended_at, stopped_by_user FROM casual_runs
            WHERE user_id = @userId AND ended_at IS NOT NULL
            ORDER BY started_at DESC
            LIMIT 1
            """;
        cmd.Parameters.AddWithValue("@userId", userId);
        using var reader = cmd.ExecuteReader();
        if (!reader.Read() || reader.GetBoolean(1))
            return null;
        var endedAt = DateTimeOffset.Parse(reader.GetString(0));
        return endedAt >= linkCreatedAt ? endedAt : null;
    }

    private static void DeleteExpiredTripLinks(NpgsqlConnection conn, DateTimeOffset now)
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "DELETE FROM casual_trip_links WHERE expires_at <= @now";
        cmd.Parameters.AddWithValue("@now", ToIso(now));
        cmd.ExecuteNonQuery();
    }
}
