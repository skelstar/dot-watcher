using System.Text.RegularExpressions;

namespace BotDots.Service;

/// <summary>
/// One instruction to <c>POST /bots</c>: make a bot, join a group and act. Everything but the movement is common to
/// every <see cref="Type"/>; only <c>route</c> exists so far (<c>wander</c> and <c>follow</c> are planned).
/// </summary>
public sealed record BotInstruction
{
    public const string RouteType = "route";

    /// <summary>Chosen by the caller, so sending the same instruction again does nothing while the bot exists.</summary>
    public string? BotId { get; init; }

    public string? Type { get; init; }

    /// <summary>What the group shows (1 or 2 letters) in a group shown by initials.</summary>
    public string? Initials { get; init; }

    /// <summary>The number to join as in a group shown by number.</summary>
    public string? RaceNumber { get; init; }

    /// <summary>Optional name for the organiser's list.</summary>
    public string? Name { get; init; }

    /// <summary>
    /// The invite code of a group that allows guests. Left out, the bot joins no group: it just tracks, and is seen as
    /// a person nearby by accounts that see bots.
    /// </summary>
    public string? JoinCode { get; init; }

    /// <summary>The route, as GPX text.</summary>
    public string? Gpx { get; init; }

    /// <summary>Pace in seconds per kilometre: 360 is 6 minutes per km.</summary>
    public double? PaceSecPerKm { get; init; }

    /// <summary>Each bot's pace is nudged by up to this many percent, always the same for one botId.</summary>
    public double? SpreadPct { get; init; }

    /// <summary>When it starts running. Default: now.</summary>
    public DateTimeOffset? StartAt { get; init; }

    /// <summary>How long it stands still at the end before it stops. Default 120.</summary>
    public int? EndStillSeconds { get; init; }

    public static readonly TimeSpan MaxStartAhead = TimeSpan.FromHours(24);

    private static readonly Regex IdPattern = new("^[A-Za-z0-9-]{1,40}$", RegexOptions.Compiled);
    private static readonly Regex InitialsPattern = new("^[A-Za-z]{1,2}$", RegexOptions.Compiled);

    /// <summary>The bot's movement, or null with a reason when the instruction can't be followed.</summary>
    public RouteMovement? Validate(DateTimeOffset now, out string error)
    {
        error = "";
        if (BotId is null || !IdPattern.IsMatch(BotId))
            return Fail("botId must be 1 to 40 letters, digits or dashes.", out error);
        if (!string.Equals(Type, RouteType, StringComparison.Ordinal))
            return Fail($"Unknown type. Known types: {RouteType}.", out error);
        if (!string.IsNullOrWhiteSpace(JoinCode) && Initials is null && string.IsNullOrWhiteSpace(RaceNumber))
            return Fail("Give initials (1 or 2 letters) or a raceNumber.", out error);
        if (Initials is not null && !InitialsPattern.IsMatch(Initials))
            return Fail("initials must be 1 or 2 letters.", out error);
        if (RaceNumber is { Length: > 10 } || Name is { Length: > 40 })
            return Fail("raceNumber is at most 10 characters and name at most 40.", out error);
        if (PaceSecPerKm is not { } pace || pace is < 120 or > 1800)
            return Fail("paceSecPerKm must be between 120 and 1800.", out error);
        if (SpreadPct is { } spread && spread is < 0 or > 30)
            return Fail("spreadPct must be between 0 and 30.", out error);
        if (EndStillSeconds is { } still && still is < 0 or > 3600)
            return Fail("endStillSeconds must be between 0 and 3600.", out error);
        if (StartAt is { } startAt && startAt - now > MaxStartAhead)
            return Fail("startAt is more than 24 hours away.", out error);
        if (string.IsNullOrWhiteSpace(Gpx) || Gpx.Length > 8_000_000)
            return Fail("gpx is required (at most 8 MB).", out error);

        var points = global::BotDots.Service.Gpx.Parse(Gpx, out var gpxError);
        if (points is null)
            return Fail(gpxError, out error);
        if (RoutePath.Create(points) is not { } path)
            return Fail("The route is shorter than 10 m.", out error);

        var rng = new Random(StableSeed(BotId));
        var jittered = pace * (1 + (rng.NextDouble() * 2 - 1) * (SpreadPct ?? 0) / 100.0);
        return new RouteMovement(path, jittered, StartAt ?? now, TimeSpan.FromSeconds(EndStillSeconds ?? 120));
    }

    private static RouteMovement? Fail(string message, out string error)
    {
        error = message;
        return null;
    }

    // string.GetHashCode differs between runs; a bot restarted by a repeat instruction must pace the same.
    private static int StableSeed(string text)
    {
        unchecked
        {
            var hash = 17;
            foreach (var c in text)
                hash = hash * 31 + c;
            return hash;
        }
    }
}
