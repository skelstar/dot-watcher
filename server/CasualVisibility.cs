namespace DotWatcher.Server;

/// <summary>
/// Who a viewer can see in the casual session, and how. Pure (no I/O) so the rules live in one place
/// and are unit-testable. See .ai/plans/casual-tracking.md.
///
/// <list type="bullet">
/// <item>The viewer always sees themselves.</item>
/// <item>Crew are named (nickname, else initials) at any distance, whatever their non-crew toggle
/// says, unless they turned <see cref="CasualLiveEntry.VisibleToCrew"/> off. Then they don't appear
/// to their crew at all, not even as an anonymous dot (which crew could easily tell apart). Like the
/// non-crew toggle it is reciprocal: a viewer with it off doesn't see their crew either.</item>
/// <item>Group members (people the viewer shares an active group with, see .ai/plans/go-and-groups.md)
/// are named at any distance too, but "My crew" doesn't apply to them: joining a group is the consent,
/// and leaving it is the way out. Someone who is both crew and in the group keeps their crew label
/// unless the crew rule hides them, and then appears under their group label. Positions shown only
/// because of a group carry <see cref="RunnerPosition.InGroup"/>, so phones can draw them fainter.</item>
/// <item>A group's rule (see .ai/plans/group-rules.md and <see cref="GroupVisibility"/>) changes how its
/// members appear to each other: by name (Everyone), as a nameless dot at any distance (No names), or not
/// at all (Organiser only). The organiser sees every member by name, and under No names members still see
/// the organiser by name. Crew are named before the group's rule is looked at, except under Organiser
/// only. Sharing several groups, the most open one wins, except that Organiser only always does.
/// Pins the organiser drops in their group show to all its members under every rule.</item>
/// <item>Someone in an active Organiser only group, other than its organiser, is hidden from everyone but
/// that organiser: their crew, other groups and strangers' nearby dots included.</item>
/// <item>Anyone else is an anonymous dot, only if both they and the viewer have the toggle on, they are
/// within <see cref="NearbyRadiusMeters"/> of the viewer, and they are not within
/// <see cref="StartFuzzMeters"/> of where their own run began (unless they turned
/// <see cref="CasualLiveEntry.HideStartArea"/> off).</item>
/// <item>A bot-dot appears as an anonymous dot only to viewers with "see-bots".</item>
/// <item>Blocked people never appear.</item>
/// <item>Named dots other than the viewer's own carry <see cref="RunnerPosition.UserId"/>, so the viewer can block
/// or report them from the Go map.</item>
/// </list>
/// </summary>
public static class CasualVisibility
{
    public const double NearbyRadiusMeters = 5000;
    public const double StartFuzzMeters = 300;

    /// <summary>
    /// Whether someone still counts as "out": ten minutes after the server last heard from them,
    /// extended to the client's own posting interval (nextExpectedAt minus the position's time) plus a
    /// grace so a slow satellite cadence doesn't drop the dot, never beyond thirty minutes. Judged
    /// entirely on the server's clock (<see cref="CasualLiveEntry.ReceivedAt"/>): the interval is a
    /// difference between two phone times, so a wrong phone clock cancels out.
    /// </summary>
    public static bool IsLive(CasualLiveEntry entry, DateTimeOffset now)
    {
        var window = SessionStore.CasualStaleAfter;
        var position = entry.Position;
        if (position.NextExpectedAt is { } next && next > position.Timestamp)
        {
            var extended = (next - position.Timestamp) + SessionStore.CasualNextExpectedGrace;
            if (extended > window)
                window = extended;
        }

        if (window > SessionStore.CasualHardStaleCap)
            window = SessionStore.CasualHardStaleCap;

        return now - entry.ReceivedAt <= window;
    }

    public static CasualLiveResponse ForViewer(
        string viewerId,
        bool viewerVisibleToNonCrew,
        (double Latitude, double Longitude)? viewerPosition,
        IReadOnlyDictionary<string, string> crewLabels,
        IReadOnlySet<string> blockedUserIds,
        IReadOnlyCollection<CasualLiveEntry> live,
        DateTimeOffset now,
        bool viewerVisibleToCrew = true,
        IReadOnlyDictionary<string, DateTimeOffset>? routeTimes = null,
        IReadOnlyDictionary<string, GroupTie>? groupTies = null,
        IReadOnlyDictionary<string, IReadOnlySet<string>>? organiserOnly = null,
        IReadOnlyDictionary<string, List<StoredCasualPin>>? pinsByUser = null,
        bool viewerSeesBots = false)
    {
        var participants = new List<string>();
        var positions = new List<RunnerPosition[]>();
        var nearby = new List<NearbyDot>();
        var routes = new List<CasualRouteRef>();
        var pins = new List<MapMessagePin>();

        // Routes are offered only for people who appear by name (the viewer and visible crew), never for
        // anonymous nearby dots, and so are the pins of anyone who is out. Only the viewer can delete pins,
        // and only their own. Through a group alone, only its organiser's route is shared (see GroupTie.SharesRoute).
        var liveUserIds = new HashSet<string>();

        // byNumber: the viewer knows them through a group, so by their number if it has them (crew see initials).
        // asOrganiser: only the pins they dropped in a group they organise.
        void AddPins(string userId, string label, bool byNumber = false, bool asOrganiser = false)
        {
            if (pinsByUser is null || !pinsByUser.TryGetValue(userId, out var userPins))
                return;
            var isMine = userId == viewerId;
            pins.AddRange(userPins.Where(p => !asOrganiser || p.OwnerIsOrganiser).Select(p => new MapMessagePin(
                p.Id, label, p.Latitude, p.Longitude, p.Message, p.CreatedAt, IsMine: isMine, CanDelete: isMine, IsOrganiser: p.OwnerIsOrganiser,
                RaceNumber: isMine || byNumber ? p.OwnerRaceNumber : null)));
        }

        void AddRoute(CasualLiveEntry entry, string label, bool withRoute = true, bool byNumber = false)
        {
            AddPins(entry.UserId, label, byNumber);
            if (withRoute && entry.RunId is { } runId && routeTimes is not null && routeTimes.TryGetValue(runId, out var uploadedAt))
                routes.Add(new CasualRouteRef(label, runId, uploadedAt));
        }

        foreach (var entry in live)
        {
            if (!IsLive(entry, now))
                continue;
            liveUserIds.Add(entry.UserId);

            if (entry.UserId == viewerId)
            {
                participants.Add(entry.Position.RunnerName);
                positions.Add([ToCasualPosition(entry, entry.Position.RunnerName, isSelf: true)]);
                AddRoute(entry, entry.Position.RunnerName);
                continue;
            }

            if (blockedUserIds.Contains(entry.UserId))
                continue;

            // In an Organiser only group: nobody but its organiser sees them, crew and strangers included.
            if (organiserOnly is not null && organiserOnly.TryGetValue(entry.UserId, out var organisers)
                && !organisers.Contains(viewerId))
                continue;

            GroupTie? tie = null;
            if (groupTies is not null && groupTies.TryGetValue(entry.UserId, out var found))
                tie = found;

            // The viewer is a member of an Organiser only group they're both in: they see nobody in it, crew included.
            // The organiser's pins there are for the members (a checkpoint, a hazard), so those still show.
            if (tie?.Look == GroupLook.Hidden)
            {
                AddPins(entry.UserId, tie.Label, byNumber: true, asOrganiser: true);
                continue;
            }

            var isCrew = crewLabels.TryGetValue(entry.UserId, out var label);
            if (isCrew && entry.VisibleToCrew && viewerVisibleToCrew)
            {
                participants.Add(label!);
                positions.Add([ToCasualPosition(entry, label!, isSelf: false)]);
                AddRoute(entry, label!);
                continue;
            }

            if (tie?.Look == GroupLook.Named)
            {
                participants.Add(tie.Label);
                // In a group shown by number the number is the whole name: the account's initials, which DisplayName
                // otherwise carries for the dot's letters, aren't shown to the group (.ai/plans/scan-and-run.md).
                positions.Add([ToCasualPosition(entry, tie.Label, isSelf: false, inGroup: true) with
                {
                    RaceNumber = tie.RaceNumber,
                    DisplayName = tie.RaceNumber ?? entry.Position.RunnerName,
                }]);
                AddRoute(entry, tie.Label, withRoute: tie.SharesRoute, byNumber: true);
                continue;
            }

            // No names: a dot without a name or id, at any distance, and no route. An older phone draws it as an
            // ordinary nearby dot, which shows no more than the rule allows.
            if (tie?.Look == GroupLook.NoName)
            {
                var dot = entry.Position;
                nearby.Add(new NearbyDot(dot.Latitude, dot.Longitude, dot.Heading, entry.InSession, InGroup: true));
                continue;
            }

            // Crew hidden by the crew switch don't show as an anonymous dot either (crew could tell them apart).
            if (isCrew)
                continue;

            // A bot is never shown as a stranger to someone who didn't ask to see bots.
            if (entry.IsBot && !viewerSeesBots)
                continue;

            if (!viewerVisibleToNonCrew || !entry.VisibleToNonCrew || viewerPosition is not { } here)
                continue;

            var p = entry.Position;
            if (GeoMath.DistanceMeters(here.Latitude, here.Longitude, p.Latitude, p.Longitude) > NearbyRadiusMeters)
                continue;

            if (entry.HideStartArea && entry.StartLatitude is { } startLat && entry.StartLongitude is { } startLon
                && GeoMath.DistanceMeters(startLat, startLon, p.Latitude, p.Longitude) < StartFuzzMeters)
                continue;

            nearby.Add(new NearbyDot(p.Latitude, p.Longitude, p.Heading, entry.InSession));
        }

        // Pins outlast their owner's run (see SessionStore.MapPins.cs): the viewer's own, and those of crew
        // and group members who aren't out, under the same crew, block and group rules as their dot.
        foreach (var (userId, userPins) in pinsByUser ?? new Dictionary<string, List<StoredCasualPin>>())
        {
            if (liveUserIds.Contains(userId) || userPins.Count == 0)
                continue;

            if (userId == viewerId)
            {
                AddPins(userId, userPins[0].OwnerName);
                continue;
            }

            if (blockedUserIds.Contains(userId))
                continue;

            if (organiserOnly is not null && organiserOnly.TryGetValue(userId, out var organisers)
                && !organisers.Contains(viewerId))
                continue;

            GroupTie? tie = null;
            if (groupTies is not null && groupTies.TryGetValue(userId, out var found))
                tie = found;
            if (tie?.Look == GroupLook.Hidden)
            {
                AddPins(userId, tie.Label, byNumber: true, asOrganiser: true);
                continue;
            }

            // Only someone the viewer would see by name: as crew, else through a group that names them.
            if (viewerVisibleToCrew && userPins[0].OwnerVisibleToCrew && crewLabels.TryGetValue(userId, out var label))
                AddPins(userId, label);
            else if (tie?.Look == GroupLook.Named)
                AddPins(userId, tie.Label, byNumber: true);
        }

        return new CasualLiveResponse(participants, positions, nearby, routes, pins.OrderBy(p => p.CreatedAt).ToList());
    }

    /// <summary>
    /// How the other person looks to the viewer because of one group they're both in, under its rule.
    /// The organiser sees everyone by name; under No names members see the organiser by name too.
    /// </summary>
    public static GroupLook LookInGroup(string rule, bool viewerIsOrganiser, bool otherIsOrganiser) => rule switch
    {
        GroupVisibility.Everyone => GroupLook.Named,
        GroupVisibility.NoNames => viewerIsOrganiser || otherIsOrganiser ? GroupLook.Named : GroupLook.NoName,
        _ => viewerIsOrganiser ? GroupLook.Named : GroupLook.Hidden,
    };

    /// <summary>
    /// The one tie that counts when two people share several active groups, given newest group first: hidden if
    /// any of them hides (Organiser only wins), else named by the newest group that names them, else a nameless dot.
    /// Null when there are no shared groups.
    /// </summary>
    public static GroupTie? CombineTies(IEnumerable<GroupTie> newestFirst)
    {
        GroupTie? named = null, noName = null;
        var sharesRoute = false;
        foreach (var tie in newestFirst)
        {
            switch (tie.Look)
            {
                case GroupLook.Hidden:
                    return tie;
                case GroupLook.Named:
                    named ??= tie;
                    sharesRoute |= tie.SharesRoute;
                    break;
                default:
                    noName ??= tie;
                    break;
            }
        }

        // The newest group names them; their route shows if they organise any group that does.
        return named is null ? noName : named with { SharesRoute = sharesRoute };
    }

    /// <summary>The stored position, labelled for this viewer. RunnerName at rest is the account's initials.</summary>
    private static RunnerPosition ToCasualPosition(CasualLiveEntry entry, string name, bool isSelf, bool inGroup = false) =>
        entry.Position with
        {
            RunnerName = name,
            InSession = entry.InSession,
            IsSelf = isSelf,
            DisplayName = entry.Position.RunnerName,
            InGroup = inGroup,
            UserId = isSelf ? null : entry.UserId,
        };
}

/// <summary>How someone appears to a viewer because of a group they share. See <see cref="CasualVisibility.LookInGroup"/>.</summary>
public enum GroupLook
{
    Named,
    NoName,
    Hidden,
}

/// <summary>
/// A shared group's effect on one person, for one viewer: the name they use in that group, and how they look.
/// <paramref name="RaceNumber"/> is set when the group shows people by number (the label is then that number).
/// <paramref name="SharesRoute"/>: they organise the group, so the viewer gets their route. A member's route isn't
/// shown to the group.
/// </summary>
public record GroupTie(string Label, GroupLook Look, string? RaceNumber = null, bool SharesRoute = false);

public static class GeoMath
{
    private const double EarthRadiusMeters = 6_371_000;

    public static double DistanceMeters(double lat1, double lon1, double lat2, double lon2)
    {
        var dLat = ToRadians(lat2 - lat1);
        var dLon = ToRadians(lon2 - lon1);
        var a = Math.Sin(dLat / 2) * Math.Sin(dLat / 2)
              + Math.Cos(ToRadians(lat1)) * Math.Cos(ToRadians(lat2)) * Math.Sin(dLon / 2) * Math.Sin(dLon / 2);
        return 2 * EarthRadiusMeters * Math.Asin(Math.Min(1, Math.Sqrt(a)));
    }

    private static double ToRadians(double degrees) => degrees * Math.PI / 180.0;
}
