namespace DotWatcher.Server;

public record AuthenticatedUser(
    string UserId,
    string Username,
    string DisplayName,
    // What this account can use (e.g. "crew"). Filled in for login, register and GET /me; null when
    // the user was read from a bearer token, which doesn't carry it.
    IReadOnlyList<string>? Features = null,
    // Server-driven settings (e.g. the palette). Same fill rule as Features; omitted from the JSON when null.
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    UserConfig? Config = null,
    // How many server notifications are waiting; GET /me only. Absent when none.
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    int? Alerts = null,
    // A guest account (see .ai/plans/scan-and-run.md): made by joining a group without signing up. Sent only when
    // true; older clients never see it, and never get a guest.
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    bool IsGuest = false,
    // A bot-dot (see .ai/plans/bot-dot-army.md): a guest made by the bot service. Never sent to a client.
    [property: System.Text.Json.Serialization.JsonIgnore]
    bool IsBot = false,
    // True when this is a full account without a confirmed email, so it can't reset its password (see
    // .ai/plans/password-reset.md). Sent only when true; sign-in, register and GET /me. Older clients ignore it.
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    bool NeedsEmail = false,
    // The address on file, confirmed or not (so the app can say "confirm" rather than "add"). Left out when none.
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    string? Email = null,
    // The providers they can sign in with ("apple", "google"; see .ai/plans/sso-sign-in.md). Sign-in, register and
    // GET /me. Left out when none.
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    IReadOnlyList<string>? Identities = null
);

/// <summary>
/// Signing in with Apple or Google, or adding one to an account. <c>IdToken</c> comes from the provider.
/// <c>DisplayName</c> (initials) is needed only when an account is made. <c>AuthorizationCode</c> is Apple's one-use
/// code, sent every time. <c>SignInOnly</c> never makes an account (POST /auth/apple and /auth/google).
/// </summary>
public record SsoRequest(string? IdToken = null, string? DisplayName = null, string? AuthorizationCode = null, bool SignInOnly = false);

/// <summary>GET /auth/providers: which sign-in buttons to show.</summary>
public record SsoProvidersResponse(IReadOnlyList<string> Providers);

/// <summary>POST /me/identities/{provider}: every provider now linked to the account.</summary>
public record IdentitiesResponse(IReadOnlyList<string> Identities);

/// <summary>POST /me/email: the address to add to the account. A confirmation link is sent to it.</summary>
public record AddEmailRequest(string? Email = null);

/// <summary>POST /auth/confirm-email: the token from the link in the confirmation email.</summary>
public record ConfirmEmailRequest(string? Token = null);

/// <summary>
/// POST /auth/password-reset: the confirmed email address to send a reset link to. <c>ReturnTo</c> is the page on
/// our own site (a path starting with one /) to go back to after the new password is saved; anything else is ignored.
/// </summary>
public record PasswordResetRequest(string? Email = null, string? ReturnTo = null);

/// <summary>POST /auth/password-reset/check: the token from the link in the reset email.</summary>
public record CheckPasswordResetRequest(string? Token = null);

/// <summary>POST /auth/password-reset/complete: the token from the link in the reset email, and the new password.</summary>
public record CompletePasswordResetRequest(string? Token = null, string? Password = null);

/// <summary>Admin/ops: replaces the features granted to an account.</summary>
public record SetFeaturesRequest(IReadOnlyList<string>? Features);

public record SetFeatureSwitchRequest(bool? Enabled);

public record FeatureSwitch(string Feature, bool Enabled);

public record UserAccount(
    string Id,
    string Username,
    string DisplayName,
    string PasswordHash,
    // A guest has no password and can't sign in with /auth/login (see .ai/plans/scan-and-run.md).
    bool IsGuest = false,
    // An address to start the account with, unconfirmed: set only when the username is itself an email. Whoever it's
    // for has to open the link we send before it counts (see .ai/plans/password-reset.md).
    string? Email = null
);

/// <summary>
/// POST /auth/guest: join a group that takes guests, without an account. <c>RequestId</c> is the phone's random id
/// for this Join tap (16-64 letters, digits or dashes), so a retry gets the same account.
/// </summary>
public record GuestJoinRequest(
    string? InviteCode = null,
    string? Initials = null,
    string? RequestId = null,
    // In a group shown by number: the number they were given (then initials aren't needed), and an optional name.
    string? RaceNumber = null,
    string? Name = null
);

public record RegisterRequest(
    string Username,
    string Password,
    string DisplayName
);

public record LoginRequest(
    string Username,
    string Password
);

public record AuthResponse(
    string AccessToken,
    DateTimeOffset ExpiresAt,
    AuthenticatedUser User
);

public record IssuedUserToken(
    string Value,
    DateTimeOffset ExpiresAt,
    string TokenId
);

public record ValidatedUserToken(
    string TokenId,
    DateTimeOffset ExpiresAt,
    DateTimeOffset AcceptedUntil
);

public record CreateSessionRequest(
    string? SessionName = null,
    string? DisplayName = null,
    int? MaxLengthHours = null,
    bool? Nearby = null,
    int? NearbyRadiusMeters = null,
    double? Latitude = null,
    double? Longitude = null,
    double? Accuracy = null,
    // Groups (see .ai/plans/go-and-groups.md): 4-8 letters or digits; nearby sessions only, and only
    // for accounts with the "groups" feature.
    string? EntryCode = null,
    // "Get a notification when someone joins (in app)": the organiser hears each time someone joins. Off when left out.
    bool? AlertOnJoin = null,
    // Who sees whom in the group (see .ai/plans/group-rules.md): "everyone" (when left out), "anon" or "organiser".
    string? Visibility = null,
    // How the group shows people (see .ai/plans/scan-and-run.md): "initials" (when left out) or "number". Fixed once made.
    string? ShownBy = null,
    // "Let people without an account join with the invite code": off when left out. The organiser can change it later.
    bool? AllowGuests = null
);

/// <summary>The organiser changes the group's rule. It can only get stricter (see <see cref="GroupVisibility.Strictness"/>).</summary>
public record VisibilityRequest(string? Visibility = null);

public record VisibilityStatus(string Visibility);

/// <summary>The organiser's Ping: a fresh fix sets the meeting point; Enabled/RadiusMeters change the nearby setting.</summary>
public record UpdateNearbyRequest(
    double? Latitude = null,
    double? Longitude = null,
    double? Accuracy = null,
    bool? Enabled = null,
    int? RadiusMeters = null
);

/// <summary>Joining a nearby session: the joiner's current fix, which the server checks against the radius.</summary>
public record JoinNearbyRequest(
    double? Latitude = null,
    double? Longitude = null,
    double? Accuracy = null,
    string? DisplayName = null,
    // The organiser's entry code, when the tile said one is needed. Case and spaces don't matter.
    string? EntryCode = null,
    // In a group shown by number (see .ai/plans/scan-and-run.md): the number they were given, and an optional name.
    string? RaceNumber = null,
    string? Name = null
);

/// <summary>Admin/ops: creates a session owned by an existing account, for callers (e.g. the admin
/// panel's NDJSON import) that have no session-owning user token of their own.</summary>
public record AdminCreateSessionRequest(
    string OwnerUsername,
    string? SessionName = null,
    string? DisplayName = null
);

public record JoinSessionRequest(
    string? DisplayName = null,
    string? Role = null,
    // In a group shown by number (see .ai/plans/scan-and-run.md): the number they were given, and an optional name.
    string? RaceNumber = null,
    string? Name = null
);

public record SessionMembership(
    string SessionId,
    string SessionName,
    string InviteCode,
    string Role,
    string DisplayName,
    string OwnerDisplayName,
    // ISO-8601 UTC creation time of the session (not the membership), so clients can tell
    // same-named sessions apart ("3 days ago"). Additive; older clients ignore it.
    string? CreatedAt = null,
    // ISO-8601 UTC time the session (a group, see .ai/plans/go-and-groups.md) ends: created_at plus its
    // event length (max_length_hours, default 24 h). Additive; older clients ignore it.
    string? EndsAt = null,
    // Whether the caller owns (organised) this session, so a phone can show the organiser's controls on
    // the start screen. Additive; older clients ignore it.
    bool IsOwner = false,
    // The owner's view of whether people nearby can find it; null for everyone else (not their business,
    // and an older client never reads it).
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    bool? Nearby = null,
    // The owner's nearby radius in metres while it's shown nearby, so the group card can show and change the
    // area's size; null (and left out) for everyone else. Additive.
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    int? NearbyRadiusMeters = null,
    // The group's rule for who sees whom (see .ai/plans/group-rules.md): "everyone", "anon" or "organiser".
    // Sent to every member, so their phone can say who sees them. Additive; older clients ignore it.
    string Visibility = GroupVisibility.Everyone,
    // How the group shows people (see .ai/plans/scan-and-run.md): "initials" or "number". Additive.
    string ShownBy = GroupShownBy.Initials,
    // The caller's race number in a number group; null (and left out) otherwise. Additive.
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    string? RaceNumber = null,
    // A race's watch code (see .ai/plans/scan-and-run.md), for members to share with family: it shows the race live
    // and its replay, but can't join. Null (and left out) for a group watched by its invite code. Additive.
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    string? WatchCode = null
);

/// <summary>A member's race number with the optional name that goes with it (see .ai/plans/scan-and-run.md).</summary>
public record RaceEntry(string Number, string? Name);

public record BlockedUser(
    string UserId,
    string DisplayName,
    string BlockedAt
);

/// <summary>A person in the caller's crew. Deliberately has no username: usernames are login
/// identifiers (and may become email addresses), so crew members only ever see a nickname the
/// person chose, falling back to the account's initials (<see cref="DisplayName"/>).</summary>
public record CrewMember(
    string UserId,
    string? Nickname,
    string DisplayName,
    // ISO-8601 UTC time the two became crew.
    string Since
);

public record CrewOverview(
    IReadOnlyList<CrewMember> Crew
);

/// <summary>A single-use, expiring code that lets one person add the caller to their crew.</summary>
public record CrewCode(
    string Code,
    string ExpiresAt
);

/// <summary>Who a crew code belongs to, shown on the confirm screen before it is redeemed.</summary>
public record CrewCodePreview(
    string UserId,
    string? Nickname,
    string DisplayName,
    bool AlreadyCrew
);

public record UpdateProfileRequest(
    string? Nickname = null
);

public record ProfileResponse(
    string? Nickname
);

public enum CrewCodeOutcome
{
    Ok,
    // Unknown, expired, already used, malformed, or the two people have blocked each other. These
    // are deliberately indistinguishable to the caller.
    Invalid,
    OwnCode,
    CrewFull,
}

public enum CrewLinkOutcome
{
    Ok,
    // Blocked either way round, or an account that no longer exists.
    Blocked,
    CrewFull,
}

/// <summary>A position for "Find new crew". Accuracy in metres; 100 or better.</summary>
public record CrewFindingRequest(
    double? Latitude = null,
    double? Longitude = null,
    double? Accuracy = null
);

/// <summary>
/// Someone near the caller who also has "Find new crew" on. <see cref="Id"/> is a random token for
/// this person's current window, never their account id, and there is no position or distance.
/// </summary>
public record CrewNearbyPerson(
    string Id,
    string? Nickname,
    string DisplayName,
    // The caller tapped this person and accepted.
    bool YouAccepted,
    // This person tapped the caller and accepted; the caller accepting back makes them crew.
    bool AcceptedYou
);

/// <summary>The caller's "Find new crew" window.</summary>
public record CrewFindingState(
    // ISO-8601 UTC time the window closes by itself.
    string ExpiresAt,
    IReadOnlyList<CrewNearbyPerson> People,
    // People who became the caller's crew during this window, most recent first.
    IReadOnlyList<CrewMember> Added
);

public record SessionRunner(
    string UserId,
    string DisplayName
);

public record AdminUserSummary(
    string Id,
    string Username,
    string DisplayName,
    string CreatedAt,
    IReadOnlyList<string> Features,
    // Last authenticated request or sign-in (to within a few minutes); null if not seen since this was tracked.
    string? LastSeenAt = null,
    // Whether the account has a confirmed email address, so it can reset its password. The address itself isn't sent.
    bool EmailConfirmed = false
);

public record AdminSessionSummary(
    string SessionId,
    string SessionName,
    string InviteCode,
    string OwnerUsername,
    int MemberCount,
    string CreatedAt
);

public record AdminMemberStats(
    string DisplayName,
    string Role,
    int PositionCount,
    string? LastPositionAt
);


/// <summary>A group on the admin page's Groups tab. <c>Status</c> is "active", "expired" (past its end
/// time) or "ended" (archived: its organiser or an admin ended it). The join location is the admin's
/// to see; it's never returned to phones.</summary>
public record AdminGroupSummary(
    string SessionId,
    string SessionName,
    string InviteCode,
    string OwnerUserId,
    string OwnerUsername,
    string OwnerDisplayName,
    int MemberCount,
    string CreatedAt,
    int LengthHours,
    string EndsAt,
    string Status,
    bool Nearby,
    int? NearbyRadiusMeters,
    double? JoinLatitude,
    double? JoinLongitude,
    string? EntryCode,
    // Whether people can join it without an account (see .ai/plans/scan-and-run.md). Admin-set, for the trial.
    bool AllowGuests = false,
    // How it shows people: "initials" or "number". Fixed when the group is made.
    string ShownBy = GroupShownBy.Initials,
    // A race's watch code, for watching and replay only; null for a group watched by its invite code.
    string? WatchCode = null
);

/// <summary>Someone who is or was in a group; <c>LeftAt</c> null means they're still in.</summary>
public record AdminGroupMember(
    string UserId,
    string Username,
    string DisplayName,
    string Role,
    string JoinedAt,
    string? LeftAt,
    // In a group shown by number (see .ai/plans/scan-and-run.md): their number and the optional name that goes with it.
    string? RaceNumber = null,
    string? Name = null
);

/// <summary>PATCH /admin/groups/{id}: only the fields given change. <c>EntryCode</c> "" removes the code.
/// <c>JoinLatitude</c> and <c>JoinLongitude</c> go together.</summary>
public record AdminUpdateGroupRequest(
    string? SessionName = null,
    int? LengthHours = null,
    bool? Nearby = null,
    int? NearbyRadiusMeters = null,
    double? JoinLatitude = null,
    double? JoinLongitude = null,
    string? EntryCode = null,
    bool? AllowGuests = null
);

/// <summary>
/// POST /admin/groups: makes a race (see .ai/plans/scan-and-run.md, step 3), a group shown by number that guests may
/// join, with a join code and a watch code. Owned by an existing account; <c>DisplayName</c> null uses theirs.
/// <c>Visibility</c> is the group's rule (everyone, anon or organiser), everyone when left out.
/// </summary>
public record AdminCreateRaceRequest(
    string? OwnerUsername = null,
    string? SessionName = null,
    int? LengthHours = null,
    string? Visibility = null,
    string? DisplayName = null
);

/// <summary>POST /admin/groups/{id}/members: an existing account by username; <c>DisplayName</c> null uses theirs.</summary>
public record AdminAddGroupMemberRequest(
    string? Username = null,
    string? DisplayName = null
);

/// <summary>POST /admin/crew: two existing accounts, by username, to make crew.</summary>
public record AdminCrewLinkRequest(
    string? UsernameA = null,
    string? UsernameB = null
);
