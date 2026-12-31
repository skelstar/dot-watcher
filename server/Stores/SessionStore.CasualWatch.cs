using System.Security.Cryptography;
using System.Text;
using Npgsql;

namespace DotWatcher.Server;

// Watch links: a secret link to one casual run, for someone with no account (and no app) to watch it
// on the web. The link belongs to the run: it works while the run is open and says "ended" afterwards.
// Only a hash of the secret is stored. A link for a whole trip is in SessionStore.TripLinks.cs. See .ai/plans/casual-tracking.md.
public partial class SessionStore
{
    // 16 random bytes, base64url: 22 characters, 128 bits.
    public const int WatchTokenLength = 22;

    private static string HashWatchToken(string token) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token))).ToLowerInvariant();

    /// <summary>True for a string shaped like a watch token, so anything else is refused before a lookup.</summary>
    public static bool LooksLikeWatchToken(string? value) =>
        value is { Length: WatchTokenLength } && value.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_');

    /// <summary>
    /// Makes a new link for the caller's open run, or null when they aren't out. Every call makes a
    /// fresh link (the secret is only ever shown once); all of a run's links end with the run, and
    /// <see cref="RevokeCasualWatchLinks"/> ends them sooner.
    /// </summary>
    public string? CreateCasualWatchLink(string userId, DateTimeOffset now) =>
        CreateCasualWatchLink(userId, now, out _);

    /// <inheritdoc cref="CreateCasualWatchLink(string, DateTimeOffset)"/>
    /// <param name="runId">The run the link belongs to, when one was made.</param>
    public string? CreateCasualWatchLink(string userId, DateTimeOffset now, out string? runId)
    {
        runId = null;
        using var conn = Connect();
        var run = FindOpenCasualRun(conn, userId);
        if (run is null)
            return null;
        runId = run.Id;

        var token = NewWatchToken();

        using var cmd = conn.CreateCommand();
        cmd.CommandText = "INSERT INTO casual_watch_links (token_hash, run_id, created_at) VALUES (@hash, @runId, @createdAt)";
        cmd.Parameters.AddWithValue("@hash", HashWatchToken(token));
        cmd.Parameters.AddWithValue("@runId", run.Id);
        cmd.Parameters.AddWithValue("@createdAt", ToIso(now));
        cmd.ExecuteNonQuery();
        return token;
    }

    /// <summary>Ends every watch link for the caller's open run, and all their trip links. Safe to repeat.</summary>
    public void RevokeCasualWatchLinks(string userId)
    {
        using var conn = Connect();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            DELETE FROM casual_watch_links
            WHERE run_id IN (SELECT id FROM casual_runs WHERE user_id = @userId AND ended_at IS NULL);
            DELETE FROM casual_trip_links WHERE user_id = @userId;
            """;
        cmd.Parameters.AddWithValue("@userId", userId);
        cmd.ExecuteNonQuery();
    }

    /// <summary>What a watch link shows, or null for a link that doesn't exist (or was revoked, or has expired).</summary>
    public CasualWatchView? GetCasualWatchView(string token, DateTimeOffset now) =>
        GetCasualWatchView(token, now, out _, out _);

    /// <inheritdoc cref="GetCasualWatchView(string, DateTimeOffset)"/>
    /// <param name="runId">The run behind the link, when it exists. Null for a trip link whose owner isn't out.</param>
    /// <param name="ownerUserId">Whose run it is, when the link exists. Never part of the view.</param>
    public CasualWatchView? GetCasualWatchView(string token, DateTimeOffset now, out string? runId, out string? ownerUserId)
    {
        runId = null;
        ownerUserId = null;
        using var conn = Connect();

        var found = false;
        var ended = false;
        var label = "";
        DateTimeOffset startedAt = default;
        using (var lookup = conn.CreateCommand())
        {
            lookup.CommandText = """
                SELECT r.id, r.ended_at, u.display_name, r.user_id, r.started_at
                FROM casual_watch_links w
                JOIN casual_runs r ON r.id = w.run_id
                JOIN users u ON u.id = r.user_id
                WHERE w.token_hash = @hash
                """;
            lookup.Parameters.AddWithValue("@hash", HashWatchToken(token));
            using var reader = lookup.ExecuteReader();
            if (reader.Read())
            {
                found = true;
                runId = reader.GetString(0);
                ended = !reader.IsDBNull(1);
                label = reader.GetString(2);
                ownerUserId = reader.GetString(3);
                startedAt = DateTimeOffset.Parse(reader.GetString(4));
            }
        }

        TripView? trip = null;
        if (!found)
        {
            if (FindTripLink(conn, token, now) is not { } link)
                return null;
            label = link.Label;
            ownerUserId = link.UserId;

            // Not out: no position, route or pins, so the link doesn't say where they stopped for the night.
            // Ended stays false: the link still works, and shows their next run.
            if (FindOpenCasualRun(conn, link.UserId) is not { } run)
                return new CasualWatchView(label, Ended: false, Live: false, Position: null, Trip: new TripView(
                    link.ExpiresAt, RunStartedAt: null, LastHeardBeforeSilence(conn, link.UserId, link.CreatedAt)));

            runId = run.Id;
            startedAt = run.StartedAt;
            trip = new TripView(link.ExpiresAt, run.StartedAt, LastHeardAt: null);
        }

        if (ended)
            return new CasualWatchView(label, Ended: true, Live: false, Position: null);

        var hasRoute = CasualRunHasRoute(conn, runId!);
        var pins = GetCasualWatchPins(conn, ownerUserId!, startedAt, label, now);

        using var latest = conn.CreateCommand();
        latest.CommandText = """
            SELECT latitude, longitude, heading, timestamp, received_at, next_expected_at
            FROM location_updates
            WHERE casual_run_id = @runId AND received_at IS NOT NULL
            ORDER BY received_at DESC
            LIMIT 1
            """;
        latest.Parameters.AddWithValue("@runId", runId!);
        using var row = latest.ExecuteReader();
        if (!row.Read())
            return new CasualWatchView(label, Ended: false, Live: false, Position: null, HasRoute: hasRoute, Pins: pins, Trip: trip);

        var position = new RunnerPosition(
            label,
            row.GetDouble(0),
            row.GetDouble(1),
            row.IsDBNull(2) ? null : row.GetDouble(2),
            DateTimeOffset.Parse(row.GetString(3)),
            row.IsDBNull(5) ? null : DateTimeOffset.Parse(row.GetString(5)));
        var receivedAt = DateTimeOffset.Parse(row.GetString(4));
        var live = CasualVisibility.IsLive(
            new CasualLiveEntry("", position, InSession: false, VisibleToNonCrew: false, null, null, receivedAt), now);

        // Both times are the phone's, so a wrong phone clock cancels out; the wait is counted from when we heard.
        double? interval = position.NextExpectedAt is { } next && next > position.Timestamp
            ? (next - position.Timestamp).TotalSeconds
            : null;
        double? nextIn = interval is { } wait
            ? Math.Clamp(wait - (now - receivedAt).TotalSeconds, 0, wait)
            : null;

        return new CasualWatchView(
            label,
            Ended: false,
            live,
            new WatchPosition(position.Latitude, position.Longitude, position.Heading, position.Timestamp, receivedAt, nextIn, interval),
            hasRoute,
            pins,
            trip);
    }
}
