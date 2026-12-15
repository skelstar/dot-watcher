using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;

namespace DotWatcher.Server;

/// <summary>
/// Bot-dots: robot runners run by the separate bot-dots service. A bot-dot has no account and no database row.
/// It posts with the same <c>POST /location</c> request a phone does, using a signed bot token, and the server
/// keeps only its latest position in memory. Off unless <c>Bots:Enabled</c>. See .ai/plans/bot-dot-army.md
/// (revisions 3 to 5).
/// </summary>
public static class BotKinds
{
    /// <summary>Grey dots in the "nearby" layer (casual session).</summary>
    public const string Ambient = "ambient";
}

/// <summary>One bot-dot the server has started. The name and kind come from here, never from what the bot posts.</summary>
public sealed record BotIdentity(string Id, string Name, string Kind);

/// <summary>Latest position of one bot-dot.</summary>
public sealed record BotPosition(double Latitude, double Longitude, double? Heading, DateTimeOffset ReceivedAt);

/// <summary>
/// The bot-dots the server has started, and the latest position of each, in memory only. A restart forgets
/// them all, which is the intent: the server starts them again. Thread-safe.
/// </summary>
public sealed class BotDotStore
{
    /// <summary>How long a position counts as live. A bot posts every 15 s.</summary>
    public static readonly TimeSpan PositionLifetime = TimeSpan.FromSeconds(60);

    private sealed class Entry(BotIdentity identity, DateTimeOffset until)
    {
        public BotIdentity Identity { get; } = identity;
        public DateTimeOffset Until { get; } = until;
        public volatile BotPosition? Position;
    }

    private readonly ConcurrentDictionary<string, Entry> _bots = new();

    /// <summary>Starts (or restarts) a bot. A repeat for a running id keeps its position.</summary>
    public void Register(BotIdentity identity, DateTimeOffset until)
    {
        _bots.AddOrUpdate(
            identity.Id,
            _ => new Entry(identity, until),
            (_, existing) => existing.Until == until && existing.Identity == identity ? existing : new Entry(identity, until));
    }

    /// <summary>Stops a bot: its next post is refused (401), like a phone that has signed out.</summary>
    public bool Revoke(string id) => _bots.TryRemove(id, out _);

    public bool TryGet(string id, DateTimeOffset now, out BotIdentity identity)
    {
        if (_bots.TryGetValue(id, out var entry) && entry.Until > now)
        {
            identity = entry.Identity;
            return true;
        }

        identity = null!;
        return false;
    }

    public void SetPosition(string id, BotPosition position)
    {
        if (_bots.TryGetValue(id, out var entry))
            entry.Position = position;
    }

    public int Count => _bots.Count;

    /// <summary>The latest live position of a bot, or null.</summary>
    public BotPosition? GetPosition(string id, DateTimeOffset now) =>
        _bots.TryGetValue(id, out var entry) && entry.Position is { } p && now - p.ReceivedAt < PositionLifetime ? p : null;

    /// <summary>The ambient bot-dots within <see cref="CasualVisibility.NearbyRadiusMeters"/> of a point, as nearby dots.</summary>
    public IReadOnlyList<NearbyDot> NearbyAmbient(double latitude, double longitude, DateTimeOffset now)
    {
        var dots = new List<NearbyDot>();
        foreach (var (id, entry) in _bots)
        {
            if (entry.Until <= now)
            {
                _bots.TryRemove(id, out _);
                continue;
            }

            if (entry.Identity.Kind != BotKinds.Ambient || entry.Position is not { } p || now - p.ReceivedAt >= PositionLifetime)
                continue;

            if (GeoMath.DistanceMeters(latitude, longitude, p.Latitude, p.Longitude) > CasualVisibility.NearbyRadiusMeters)
                continue;

            dots.Add(new NearbyDot(p.Latitude, p.Longitude, p.Heading, InSession: false, IsBot: true));
        }

        return dots;
    }
}

/// <summary>
/// Signs and checks bot tokens: <c>bot.&lt;id&gt;.&lt;expiry unix seconds&gt;.&lt;signature&gt;</c>. Nothing is stored; a
/// token is only good for a bot the store still has. While bot-dots are off nothing matches, so every request
/// takes the path it always did.
/// </summary>
public sealed class BotTokens
{
    private const string Prefix = "bot.";

    private readonly bool _enabled;
    private readonly byte[] _secret;
    private readonly BotDotStore _store;
    private readonly TimeProvider _time;

    public BotTokens(IConfiguration configuration, BotDotStore store, TimeProvider time)
    {
        _enabled = configuration.GetValue<bool>("Bots:Enabled");
        _store = store;
        _time = time;
        var configured = configuration["Bots:TokenSecret"];
        // No secret configured: a random one per process, so tokens die with a restart (the server starts bots again).
        _secret = string.IsNullOrWhiteSpace(configured) ? RandomNumberGenerator.GetBytes(32) : Encoding.UTF8.GetBytes(configured);
    }

    public bool Enabled => _enabled;

    public string Issue(string id, DateTimeOffset expiresAt)
    {
        var expiry = expiresAt.ToUnixTimeSeconds();
        return $"{Prefix}{id}.{expiry}.{Sign(id, expiry)}";
    }

    /// <summary>True when the request carries a valid, unexpired bot token for a bot the store still has.</summary>
    public bool TryMatch(HttpRequest request, out BotIdentity bot)
    {
        bot = null!;
        if (!_enabled)
            return false;

        if (!request.Headers.TryGetValue("Authorization", out var header))
            return false;

        var value = header.ToString();
        const string scheme = "Bearer ";
        if (!value.StartsWith(scheme + Prefix, StringComparison.Ordinal))
            return false;

        // bot.<id>.<expiry>.<signature>; the id never contains a dot.
        var parts = value[(scheme.Length + Prefix.Length)..].Split('.');
        if (parts.Length != 3 || !long.TryParse(parts[1], out var expiry))
            return false;

        var now = _time.GetUtcNow();
        if (DateTimeOffset.FromUnixTimeSeconds(Math.Clamp(expiry, 0, 253402300799)) <= now)
            return false;

        var expected = Encoding.ASCII.GetBytes(Sign(parts[0], expiry));
        var given = Encoding.ASCII.GetBytes(parts[2]);
        if (!CryptographicOperations.FixedTimeEquals(expected, given))
            return false;

        return _store.TryGet(parts[0], now, out bot);
    }

    private string Sign(string id, long expiry) =>
        Convert.ToHexString(HMACSHA256.HashData(_secret, Encoding.UTF8.GetBytes($"{id}.{expiry}")))[..32];
}
