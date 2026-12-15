namespace DotWatcher.Server;

public record SessionInfo(
    string SessionName,
    string OwnerDisplayName,
    // True once watchers should stop seeing the session (see SessionStore.IsSessionOver).
    bool Ended = false,
    // Whether people can join without an account (see .ai/plans/scan-and-run.md), so the web join page knows to
    // offer the app for a guest. Additive; older clients ignore it.
    bool AllowGuests = false,
    // What the code asked with can do (see .ai/plans/scan-and-run.md, step 3). A race's join code can join but not
    // watch, and its watch code can watch but not join; any other group's invite code does both. Additive.
    bool CanJoin = true,
    bool CanWatch = true,
    // How the group shows people and its rule for who sees whom, so a join sheet opened from a code can ask for a
    // number and say who will see the joiner before they join. Additive.
    string ShownBy = GroupShownBy.Initials,
    string Visibility = GroupVisibility.Everyone,
    // ISO-8601 UTC time the group ends, for the join sheet's "Until the group ends at". Additive.
    string? EndsAt = null
);
