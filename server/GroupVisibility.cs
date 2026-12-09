namespace DotWatcher.Server;

/// <summary>
/// A group's rule for who sees whom while its members are out on Go (see .ai/plans/group-rules.md). The
/// organiser picks it when making the group and can only make it stricter afterwards. Stored as text in
/// <c>app_sessions.visibility</c> and sent to phones as the same string.
/// </summary>
public static class GroupVisibility
{
    /// <summary>Members see each other by name. The default, and what every group did before rules existed.</summary>
    public const string Everyone = "everyone";

    /// <summary>"No names": members see each other as dots without a name, at any distance. The organiser and
    /// crew still show by name.</summary>
    public const string NoNames = "anon";

    /// <summary>"Organiser only": only the organiser sees members, and members are hidden from everyone else,
    /// crew and other groups included, while the group is active.</summary>
    public const string OrganiserOnly = "organiser";

    public static readonly IReadOnlyList<string> All = [Everyone, NoNames, OrganiserOnly];

    /// <summary>A rule as a client sent it (any case, spaces trimmed), or null when it isn't one.</summary>
    public static string? Normalize(string? value) =>
        value?.Trim().ToLowerInvariant() is { } rule && All.Contains(rule) ? rule : null;

    /// <summary>
    /// A rule as stored. Null (rows from before rules existed) is Everyone. Anything unrecognised, which a newer
    /// build could have written, is read as the strictest rule, so an older build never shows more than it should.
    /// </summary>
    public static string FromStored(string? stored) =>
        stored is null ? Everyone : Normalize(stored) ?? OrganiserOnly;

    /// <summary>0 for Everyone, rising with how much the rule hides. A group's rule can only move up.</summary>
    public static int Strictness(string rule) => rule switch
    {
        Everyone => 0,
        NoNames => 1,
        _ => 2,
    };
}

/// <summary>Changing a group's rule: <c>Looser</c> when the new rule would show members more than the current one.</summary>
public enum VisibilityOutcome { Ok, NotOwner, Archived, Looser }
