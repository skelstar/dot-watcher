namespace DotWatcher.Server;

/// <summary>Names of the features the phones know about. See .ai/plans/crew-feature-flag.md.</summary>
public static class Features
{
    public const string Crew = "crew";
    public const string Casual = "casual";
    public const string Events = "events";
    public const string Groups = "groups";
    public const string CreateGroups = "create-groups";

    // The server sends notifications (see .ai/plans/server-notifications.md). A phone that sees it takes alerts from
    // the server and stops working out crew alerts itself, so it never shows one twice.
    public const string ServerAlerts = "server-alerts";

    // Testers may move and resize the start screen's tiles (see .ai/plans/whats-new.md, "Editing the layout").
    // The layout stays on the phone; the server only says who sees the edit controls. Per account: off until granted.
    public const string TileEdit = "tile-edit";

    // Message pins on the maps (see .ai/plans/session-map-pins.md). Per account: off until granted, so the App Store
    // build has none until a pin can be reported. Without it, dropping a pin is refused (403).
    public const string MapPins = "map-pins";

    /// <summary>
    /// Open to every account, and nothing on the server checks them. They are still sent at sign-in and by
    /// GET /me: phones already installed hide groups and Create without them. Stop once no such build is in use.
    /// </summary>
    public static readonly IReadOnlyList<string> Everyone = [Crew, Casual, Events, Groups, CreateGroups, ServerAlerts];

    /// <summary>Granted per account.</summary>
    public static readonly IReadOnlyList<string> All = [TileEdit, MapPins];
}

/// <summary>
/// Which features an account can use: the ones everyone has, the ones granted to that account (stored on the
/// user row), and any listed in the <c>Features:EnabledForAll</c> config array.
/// </summary>
public sealed class FeatureFlags
{
    private readonly SessionStore _store;
    private readonly IReadOnlyList<string> _enabledForAll;
    private const long SwitchCacheMs = 5000;
    private volatile IReadOnlyList<string>? _switchedOff;
    private long _switchedOffAt;

    public FeatureFlags(IConfiguration configuration, SessionStore store)
    {
        _store = store;
        _enabledForAll = Normalize(configuration.GetSection("Features:EnabledForAll").Get<string[]>());
    }

    public IReadOnlyList<string> ForUser(string userId) =>
        Normalize(Features.Everyone.Concat(_enabledForAll).Concat(_store.GetUserFeatures(userId)));

    /// <summary>Features an admin has switched off (PUT /admin/features/{feature}). Cached for a few seconds.</summary>
    public IReadOnlyList<string> SwitchedOff()
    {
        var cached = _switchedOff;
        if (cached is not null && Environment.TickCount64 - _switchedOffAt < SwitchCacheMs)
            return cached;

        var fresh = _store.GetSwitchedOffFeatures();
        _switchedOff = fresh;
        _switchedOffAt = Environment.TickCount64;
        return fresh;
    }

    public void SetSwitch(string feature, bool enabled)
    {
        _store.SetFeatureSwitch(feature, enabled);
        _switchedOff = null;
    }

    /// <summary>Trims, lower-cases, drops blanks and duplicates, and sorts, so storage is stable.</summary>
    public static IReadOnlyList<string> Normalize(IEnumerable<string>? features) =>
        (features ?? [])
            .Select(f => f?.Trim().ToLowerInvariant() ?? "")
            .Where(f => f.Length > 0)
            .Distinct()
            .Order(StringComparer.Ordinal)
            .ToList();
}
