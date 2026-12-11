namespace DotWatcher.Server;

public record SessionInfo(
    string SessionName,
    string OwnerDisplayName,
    // True once watchers should stop seeing the session (see SessionStore.IsSessionOver).
    bool Ended = false
);
