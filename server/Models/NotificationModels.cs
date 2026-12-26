namespace DotWatcher.Server;

/// <summary>
/// A notification for the phone to show (see .ai/plans/server-notifications.md). <see cref="Id"/> is the
/// notification's identifier on the phone, so it can't show twice. <see cref="Tap"/> says what a tap opens:
/// "go_map", "group:{sessionId}", "join:{sessionId}", or null for just the app. <see cref="Kind"/> lets the phone
/// drop the kinds the person has switched off.
/// </summary>
public record ServerAlert(string Id, string Kind, string Title, string Body, string? Tap, string CreatedAt);

public record TakeAlertsResponse(IReadOnlyList<ServerAlert> Alerts);

/// <summary>"shown" or "tapped".</summary>
public record AlertSeenRequest(string? Seen);

public record AlertOnJoinStatus(bool Enabled);

public record AlertOnJoinRequest(bool? Enabled);

/// <summary>The organiser's "Let people without an account join" for a group (<c>GET/PUT /sessions/{id}/allow-guests</c>).</summary>
public record AllowGuestsStatus(bool Enabled);

public record AllowGuestsRequest(bool? Enabled);
