namespace DotWatcher.Server;

/// <summary>
/// How a group shows its members on the map (see .ai/plans/scan-and-run.md, "Initials or number"). The organiser picks
/// it when making the group and it can't change afterwards, as people have already joined with one kind of label.
/// Stored as text in <c>app_sessions.shown_by</c> and sent to phones as the same string.
/// </summary>
public static class GroupShownBy
{
    /// <summary>Signed-in members use their account's initials; guests type theirs. The default, as before.</summary>
    public const string Initials = "initials";

    /// <summary>Everyone types the number they were given (a bib, a sail number). Crew still see initials.</summary>
    public const string Number = "number";

    public static readonly IReadOnlyList<string> All = [Initials, Number];

    /// <summary>A choice as a client sent it (any case, spaces trimmed), or null when it isn't one.</summary>
    public static string? Normalize(string? value) =>
        value?.Trim().ToLowerInvariant() is { } shownBy && All.Contains(shownBy) ? shownBy : null;

    /// <summary>As stored. Anything unrecognised (a newer build's choice) reads as initials, today's behaviour.</summary>
    public static string FromStored(string? stored) => Normalize(stored) ?? Initials;
}

/// <summary>
/// A race number: whatever the event uses to tell entrants apart, such as 214 or NZL32 (see .ai/plans/scan-and-run.md,
/// "Race numbers"). Letters and digits only. Spaces are dropped and letters made capitals, so "nzl 32" is NZL32 and the
/// stored form is also the one compared.
/// </summary>
public static class RaceNumber
{
    /// <summary>The longest number allowed. The plan leaves this open at "about 6".</summary>
    public const int MaxLength = 6;

    /// <summary>The number as stored and shown, or null when it isn't a valid one.</summary>
    public static string? Normalize(string? value)
    {
        if (value is null)
            return null;

        var number = string.Concat(value.Where(c => !char.IsWhiteSpace(c))).ToUpperInvariant();
        return number.Length is >= 1 and <= MaxLength && number.All(char.IsAsciiLetterOrDigit) ? number : null;
    }

    /// <summary>The longest optional name that can go with a number, for the organiser's list.</summary>
    public const int MaxNameLength = 40;

    /// <summary>An optional name, trimmed; null when blank. Invalid is reported separately by <see cref="IsValidName"/>.</summary>
    public static string? NormalizeName(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    public static bool IsValidName(string? value) =>
        NormalizeName(value) is not { } name || (name.Length <= MaxNameLength && !name.Any(char.IsControl));
}

/// <summary>The reply for a race number a join can't use (see <see cref="SessionStore.PrepareRaceJoin"/>), or null when it's fine.</summary>
public static class RaceJoinRefusal
{
    public static Microsoft.AspNetCore.Mvc.ObjectResult? For(RaceJoin join) => join.Outcome switch
    {
        RaceJoinOutcome.Required => new Microsoft.AspNetCore.Mvc.BadRequestObjectResult(new
        {
            error = "This group needs the number you were given. If the app doesn't ask for it, update the app.",
            reason = "number_required",
        }),
        RaceJoinOutcome.Invalid => new Microsoft.AspNetCore.Mvc.BadRequestObjectResult(new
        {
            error = $"A number is 1-{RaceNumber.MaxLength} letters or digits.",
            reason = "number_invalid",
        }),
        RaceJoinOutcome.InvalidName => new Microsoft.AspNetCore.Mvc.BadRequestObjectResult(new
        {
            error = $"A name is up to {RaceNumber.MaxNameLength} characters.",
        }),
        RaceJoinOutcome.Taken => Taken(join.Label),
        _ => null,
    };

    /// <summary>409 for a number another member holds. Also used when two joins race and the unique index refuses one.</summary>
    public static Microsoft.AspNetCore.Mvc.ObjectResult Taken(string? number) =>
        new Microsoft.AspNetCore.Mvc.ConflictObjectResult(new
        {
            error = $"{number ?? "That number"} is already taken in this group. Got a new phone? Ask the organiser to free your number.",
            reason = "number_taken",
        });

    /// <summary>Whether a join failed because the number was taken in the meantime.</summary>
    public static bool IsTakenRace(Exception ex) =>
        ex is Npgsql.PostgresException { SqlState: Npgsql.PostgresErrorCodes.UniqueViolation, ConstraintName: "idx_session_members_race_number" };
}
