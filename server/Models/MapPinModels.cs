namespace DotWatcher.Server;

// Message pins: a runner presses and holds on the map, types a short message, and a pin goes there.
// In a named session everyone in it sees the pin; on a casual run the runner's crew and anyone with
// their watch link do. See .ai/plans/session-map-pins.md.

/// <summary>
/// A pin as one viewer sees it. <see cref="Author"/> is the name the viewer knows the author by (their
/// session name, or the crew label used on the casual map). <see cref="IsMine"/> and
/// <see cref="CanDelete"/> are worked out for the viewer, so clients don't need user ids.
/// </summary>
public record MapMessagePin(
    string Id,
    string Author,
    double Latitude,
    double Longitude,
    string Message,
    DateTimeOffset CreatedAt,
    bool IsMine = false,
    bool CanDelete = false,
    // Dropped by the organiser of the session or group it is in; the apps draw those in their own colour.
    bool IsOrganiser = false,
    // The author's number, when the pin's group shows them to this viewer by number: the apps sign the message with
    // it whole, not with initials taken from Author. Null otherwise.
    string? RaceNumber = null
);

public record CreateMapPinRequest(double? Latitude, double? Longitude, string? Message);

public static class MapPinRules
{
    public const int MaxMessageLength = 140;
    // The pin limits count the pins on the map now, so deleting one gives it back.
    /// <summary>Most pins one named session can hold, from everyone together.</summary>
    public const int MaxPinsPerSession = 50;
    /// <summary>Most pins a session's organiser (its owner) can have in it.</summary>
    public const int MaxPinsPerOrganiser = 10;
    /// <summary>Most pins anyone else can have in a session.</summary>
    public const int MaxPinsPerMember = 1;
    /// <summary>Most Go pins one person can have on the map, including ones left from earlier runs.</summary>
    public const int MaxCasualPinsPerPerson = 3;

    /// <summary>The trimmed message, or an error for the caller.</summary>
    public static (string? Message, string? Error) Validate(CreateMapPinRequest? request)
    {
        if (request?.Latitude is not { } lat || request.Longitude is not { } lon
            || double.IsNaN(lat) || double.IsNaN(lon)
            || lat is < -90 or > 90 || lon is < -180 or > 180)
            return (null, "Invalid position.");

        var message = request.Message?.Trim();
        if (string.IsNullOrEmpty(message))
            return (null, "Write a message for the pin.");
        if (message.Length > MaxMessageLength)
            return (null, $"Keep the message to {MaxMessageLength} characters.");
        return (message, null);
    }
}

public enum MapPinCreateOutcome
{
    Created,
    // Casual: no open run to put the pin on.
    NoRun,
    // The session or group is at MapPinRules.MaxPinsPerSession.
    Full,
    // The caller has all the pins one person may have, though there may be room for others'.
    OutOfPins,
}

public record MapPinCreateResult(MapPinCreateOutcome Outcome, MapMessagePin? Pin = null, string? RunId = null);

/// <summary>A casual run's pin as stored, before it is labelled for a viewer.</summary>
public record StoredCasualPin(
    string Id,
    string UserId,
    double Latitude,
    double Longitude,
    string Message,
    DateTimeOffset CreatedAt,
    // The owner's initials and their "My crew" setting, for showing the pin while they aren't out.
    string OwnerName,
    bool OwnerVisibleToCrew,
    // The owner organises the group the pin is in.
    bool OwnerIsOrganiser,
    // The owner's number in that group, when it shows people by number.
    string? OwnerRaceNumber = null);
