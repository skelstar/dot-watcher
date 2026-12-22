using System.Net;
using System.Net.Http.Json;
using Xunit;

namespace DotWatcher.Server.Tests;

// Group rules (see .ai/plans/group-rules.md): the organiser picks who in a group sees whom. Everyone (the default),
// No names ("anon": members are dots without names, at any distance) and Organiser only (members see nobody in the
// group, and only the organiser sees them).
public class GroupRulesTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 9, 9, 0, 0, TimeSpan.Zero);
    private static readonly IReadOnlyDictionary<string, string> NoCrew = new Dictionary<string, string>();
    private static readonly IReadOnlySet<string> NoBlocks = new HashSet<string>();
    private const double HereLatitude = -41.17;
    private const double HereLongitude = 174.7762;
    // About 55 km north: far outside the 5 km nearby radius.
    private const double FarLatitude = -40.67;

    // ---- the pure rule ---------------------------------------------------------------------------

    [Theory]
    [InlineData("everyone", false, false, GroupLook.Named)]
    [InlineData("anon", false, false, GroupLook.NoName)]
    [InlineData("anon", true, false, GroupLook.Named)]   // the organiser sees members by name
    [InlineData("anon", false, true, GroupLook.Named)]   // members see the organiser by name
    [InlineData("organiser", false, false, GroupLook.Hidden)]
    [InlineData("organiser", false, true, GroupLook.Hidden)] // members don't see the organiser either
    [InlineData("organiser", true, false, GroupLook.Named)]
    public void LookInGroup_FollowsTheRule(string rule, bool viewerIsOrganiser, bool otherIsOrganiser, GroupLook expected) =>
        Assert.Equal(expected, CasualVisibility.LookInGroup(rule, viewerIsOrganiser, otherIsOrganiser));

    [Fact]
    public void ARouteIsShared_OnlyByAGroupsOrganiser()
    {
        Assert.False(CasualVisibility.CombineTies([new GroupTie("Bob", GroupLook.Named)])!.SharesRoute);

        // Named by the newest group, organiser of an older one: the route still shows.
        var tie = CasualVisibility.CombineTies(
            [new GroupTie("Bobby", GroupLook.Named), new GroupTie("Bob", GroupLook.Named, SharesRoute: true)])!;
        Assert.Equal("Bobby", tie.Label);
        Assert.True(tie.SharesRoute);
    }

    [Fact]
    public void CombineTies_OrganiserOnlyWins_OverAnOpenerGroup() =>
        Assert.Equal(GroupLook.Hidden, CasualVisibility.CombineTies(
            [new GroupTie("Bobby", GroupLook.Named), new GroupTie("B", GroupLook.Hidden)])!.Look);

    [Fact]
    public void CombineTies_OtherwiseTheMostOpenWins_UnderTheNewestNamingGroupsLabel()
    {
        var tie = CasualVisibility.CombineTies(
            [new GroupTie("anon", GroupLook.NoName), new GroupTie("Bobby", GroupLook.Named), new GroupTie("Bob", GroupLook.Named)])!;

        Assert.Equal(GroupLook.Named, tie.Look);
        Assert.Equal("Bobby", tie.Label);
    }

    [Fact]
    public void CombineTies_NoSharedGroups_IsNull() => Assert.Null(CasualVisibility.CombineTies([]));

    [Theory]
    [InlineData("everyone", "everyone")]
    [InlineData(" ANON ", "anon")]
    [InlineData("Organiser", "organiser")]
    [InlineData("race", null)]
    [InlineData("", null)]
    public void Normalize_AcceptsOnlyTheThreeRules(string value, string? expected) =>
        Assert.Equal(expected, GroupVisibility.Normalize(value));

    [Fact]
    public void FromStored_ReadsOldRowsAsEveryone_AndUnknownRulesAsTheStrictest()
    {
        Assert.Equal(GroupVisibility.Everyone, GroupVisibility.FromStored(null));
        Assert.Equal(GroupVisibility.OrganiserOnly, GroupVisibility.FromStored("something-newer"));
    }

    [Fact]
    public void NoNames_ShowsAMemberAsANamelessDot_AtAnyDistance_WithNoRoute()
    {
        var view = View(
            [Entry("bob", latitude: FarLatitude, runId: "run-bob")],
            ties: new Dictionary<string, GroupTie> { ["bob"] = new("Bobby", GroupLook.NoName) },
            routeTimes: new Dictionary<string, DateTimeOffset> { ["run-bob"] = Now });

        Assert.DoesNotContain("Bobby", view.Participants);
        Assert.Single(view.Positions); // only the viewer
        var dot = Assert.Single(view.Nearby);
        Assert.True(dot.InGroup);
        Assert.Equal(FarLatitude, dot.Latitude);
        Assert.DoesNotContain(view.Routes!, r => r.RunId == "run-bob");
    }

    [Fact]
    public void NoNames_CrewInTheGroup_AreStillNamed()
    {
        var view = View(
            [Entry("bob")],
            crew: new Dictionary<string, string> { ["bob"] = "BO" },
            ties: new Dictionary<string, GroupTie> { ["bob"] = new("Bobby", GroupLook.NoName) });

        Assert.Contains("BO", view.Participants);
        Assert.Empty(view.Nearby);
    }

    [Fact]
    public void OrganiserOnly_AMemberSeesNobodyInTheGroup_CrewIncluded()
    {
        var view = View(
            [Entry("bob")],
            crew: new Dictionary<string, string> { ["bob"] = "BO" },
            ties: new Dictionary<string, GroupTie> { ["bob"] = new("Bobby", GroupLook.Hidden) });

        Assert.Equal(new[] { "ME" }, view.Participants);
        Assert.Empty(view.Nearby);
    }

    [Fact]
    public void OrganiserOnly_HidesAMember_FromTheirCrewAndFromStrangers()
    {
        var organiserOnly = new Dictionary<string, IReadOnlySet<string>> { ["bob"] = new HashSet<string> { "org" } };

        var asCrew = View([Entry("bob")], crew: new Dictionary<string, string> { ["bob"] = "BO" }, organiserOnly: organiserOnly);
        var asStranger = View([Entry("bob")], organiserOnly: organiserOnly);

        Assert.Equal(new[] { "ME" }, asCrew.Participants);
        Assert.Empty(asStranger.Nearby);
    }

    [Fact]
    public void OrganiserOnly_WinsOverAnotherGroupTheyShare()
    {
        var view = View(
            [Entry("bob")],
            ties: new Dictionary<string, GroupTie> { ["bob"] = new("Bobby", GroupLook.Named) },
            organiserOnly: new Dictionary<string, IReadOnlySet<string>> { ["bob"] = new HashSet<string> { "org" } });

        Assert.Equal(new[] { "ME" }, view.Participants);
    }

    [Fact]
    public void OrganiserOnly_TheOrganiserStillSeesThem_ButNotIfBlocked()
    {
        var ties = new Dictionary<string, GroupTie> { ["bob"] = new("Bobby", GroupLook.Named) };
        var organiserOnly = new Dictionary<string, IReadOnlySet<string>> { ["bob"] = new HashSet<string> { "me" } };

        var seen = View([Entry("bob", latitude: FarLatitude)], ties: ties, organiserOnly: organiserOnly);
        var blocked = View([Entry("bob")], ties: ties, organiserOnly: organiserOnly, blocked: new HashSet<string> { "bob" });

        Assert.Contains("Bobby", seen.Participants);
        Assert.DoesNotContain("Bobby", blocked.Participants);
    }

    // ---- through the API -------------------------------------------------------------------------

    [Fact]
    public async Task Create_StoresTheRule_AndEveryMemberIsToldIt()
    {
        using var factory = new DotWatcherApiFactory();
        using var client = factory.CreateClient();
        var (alice, bob, carl, group) = await GroupOfThreeAsync(client, "anon");

        Assert.Equal("anon", group.Visibility);
        foreach (var token in new[] { alice.AccessToken, bob.AccessToken, carl.AccessToken })
        {
            var mine = await SendAsync(client, HttpMethod.Get, "/me/sessions", token);
            var memberships = (await mine.Content.ReadFromJsonAsync<List<SessionMembership>>())!;
            Assert.Equal("anon", Assert.Single(memberships).Visibility);
        }
    }

    [Fact]
    public async Task Create_WithoutARule_IsEveryone()
    {
        using var factory = new DotWatcherApiFactory();
        using var client = factory.CreateClient();
        var alice = await AuthTestHelpers.RegisterWithResponseAsync(client, "alice", "AL");

        var group = await AuthTestHelpers.CreateSessionAsync(client, alice.AccessToken);

        Assert.Equal("everyone", group.Visibility);
    }

    [Fact]
    public async Task Create_WithAnUnknownRule_Is400()
    {
        using var factory = new DotWatcherApiFactory();
        using var client = factory.CreateClient();
        var alice = await AuthTestHelpers.RegisterWithResponseAsync(client, "alice", "AL");

        var response = await SendAsync(client, HttpMethod.Post, "/sessions", alice.AccessToken,
            new { sessionName = "Rogaine", visibility = "race" });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task NoNames_MembersAreNamelessDots_ButTheOrganiserIsNamed_AndSeesEveryone()
    {
        using var factory = new DotWatcherApiFactory();
        using var client = factory.CreateClient();
        var (alice, bob, carl, _) = await GroupOfThreeAsync(client, "anon");
        await GoAsync(client, alice.AccessToken, HereLatitude);
        await GoAsync(client, carl.AccessToken, FarLatitude);
        await GoAsync(client, bob.AccessToken, HereLatitude);

        var bobSees = await GetLiveAsync(client, bob.AccessToken);
        var aliceSees = await GetLiveAsync(client, alice.AccessToken);

        Assert.Contains("Ali", bobSees.Participants);
        Assert.DoesNotContain("Carly", bobSees.Participants);
        Assert.True(Assert.Single(bobSees.Nearby).InGroup); // Carl, 55 km away
        Assert.Contains("Bobby", aliceSees.Participants);
        Assert.Contains("Carly", aliceSees.Participants);
        Assert.Empty(aliceSees.Nearby);
    }

    [Fact]
    public async Task OrganiserOnly_OnlyTheOrganiserSeesMembers_AndMembersSeeNobodyInTheGroup()
    {
        using var factory = new DotWatcherApiFactory();
        using var client = factory.CreateClient();
        var (alice, bob, carl, _) = await GroupOfThreeAsync(client, "organiser");
        await GoAsync(client, alice.AccessToken, HereLatitude);
        await GoAsync(client, carl.AccessToken, HereLatitude);
        await GoAsync(client, bob.AccessToken, HereLatitude);

        var bobSees = await GetLiveAsync(client, bob.AccessToken);
        var aliceSees = await GetLiveAsync(client, alice.AccessToken);

        Assert.Equal(new[] { "BO" }, bobSees.Participants);
        Assert.Empty(bobSees.Nearby);
        Assert.Contains("Bobby", aliceSees.Participants);
        Assert.Contains("Carly", aliceSees.Participants);
    }

    [Fact]
    public async Task OrganiserOnly_HidesAMemberFromTheirCrewOutsideTheGroup_WhoTheyStillSee()
    {
        using var factory = new DotWatcherApiFactory();
        using var client = factory.CreateClient();
        var (_, bob, _, _) = await GroupOfThreeAsync(client, "organiser");
        var dan = await AuthTestHelpers.RegisterWithResponseAsync(client, "dan", "DA");
        var code = await CrewApiTests.CreateCodeAsync(client, bob.AccessToken);
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(client, HttpMethod.Post, $"/me/crew/codes/{code.Code}/redeem", dan.AccessToken)).StatusCode);
        await GoAsync(client, bob.AccessToken, FarLatitude);
        await GoAsync(client, dan.AccessToken, HereLatitude);

        Assert.Equal(new[] { "DA" }, (await GetLiveAsync(client, dan.AccessToken)).Participants);
        Assert.Contains("DA", (await GetLiveAsync(client, bob.AccessToken)).Participants);
    }

    [Fact]
    public async Task OrganiserOnly_WinsOverAnEveryoneGroup_AndHidesTheGreyDotFromStrangers()
    {
        using var factory = new DotWatcherApiFactory();
        using var client = factory.CreateClient();
        var alice = await AuthTestHelpers.RegisterWithResponseAsync(client, "alice", "AL");
        var bob = await AuthTestHelpers.RegisterWithResponseAsync(client, "bob", "BO");
        var erin = await AuthTestHelpers.RegisterWithResponseAsync(client, "erin", "ER");
        var frank = await AuthTestHelpers.RegisterWithResponseAsync(client, "frank", "FR");
        var mates = await AuthTestHelpers.CreateSessionAsync(client, erin.AccessToken, displayName: "Erin");
        await AuthTestHelpers.JoinSessionAsync(client, bob.AccessToken, mates.InviteCode, role: "runner", displayName: "Bobby");
        var rogaine = await AuthTestHelpers.CreateSessionAsync(client, alice.AccessToken, displayName: "Ali");
        await AuthTestHelpers.JoinSessionAsync(client, bob.AccessToken, rogaine.InviteCode, role: "runner", displayName: "Bobby");
        foreach (var token in new[] { bob.AccessToken, frank.AccessToken })
            Assert.Equal(HttpStatusCode.OK, (await SendAsync(client, HttpMethod.Put, "/me/casual/settings", token, new { visibleToNonCrew = true, hideStartArea = false })).StatusCode);
        await GoAsync(client, bob.AccessToken, HereLatitude);
        await GoAsync(client, erin.AccessToken, HereLatitude);
        await GoAsync(client, frank.AccessToken, HereLatitude);

        // Both groups are Everyone so far: Erin names Bob, Frank sees a grey dot.
        Assert.Contains("Bobby", (await GetLiveAsync(client, erin.AccessToken)).Participants);
        Assert.Single((await GetLiveAsync(client, frank.AccessToken)).Nearby);

        var tighten = await SendAsync(client, HttpMethod.Put, $"/sessions/{rogaine.SessionId}/visibility", alice.AccessToken,
            new { visibility = "organiser" });
        Assert.Equal(HttpStatusCode.OK, tighten.StatusCode);

        Assert.DoesNotContain("Bobby", (await GetLiveAsync(client, erin.AccessToken)).Participants);
        Assert.Empty((await GetLiveAsync(client, frank.AccessToken)).Nearby);
    }

    [Fact]
    public async Task OrganiserOnly_EndingTheGroup_ShowsMembersAgain()
    {
        using var factory = new DotWatcherApiFactory();
        using var client = factory.CreateClient();
        var (alice, bob, carl, group) = await GroupOfThreeAsync(client, "organiser");
        var code = await CrewApiTests.CreateCodeAsync(client, bob.AccessToken);
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(client, HttpMethod.Post, $"/me/crew/codes/{code.Code}/redeem", carl.AccessToken)).StatusCode);
        await GoAsync(client, bob.AccessToken, FarLatitude);
        await GoAsync(client, carl.AccessToken, HereLatitude);
        Assert.DoesNotContain("BO", (await GetLiveAsync(client, carl.AccessToken)).Participants);

        Assert.True((await SendAsync(client, HttpMethod.Post, $"/sessions/{group.SessionId}/end", alice.AccessToken)).IsSuccessStatusCode);

        Assert.Contains("BO", (await GetLiveAsync(client, carl.AccessToken)).Participants);
    }

    [Fact]
    public async Task ChangingTheRule_OnlyTowardsStricter_AndOnlyByTheOrganiser()
    {
        using var factory = new DotWatcherApiFactory();
        using var client = factory.CreateClient();
        var (alice, bob, _, group) = await GroupOfThreeAsync(client, "anon");
        var path = $"/sessions/{group.SessionId}/visibility";

        Assert.Equal(HttpStatusCode.Forbidden, (await SendAsync(client, HttpMethod.Put, path, bob.AccessToken, new { visibility = "organiser" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync(client, HttpMethod.Put, path, alice.AccessToken, new { visibility = "race" })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await SendAsync(client, HttpMethod.Put, path, alice.AccessToken, new { visibility = "everyone" })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(client, HttpMethod.Put, path, alice.AccessToken, new { visibility = "anon" })).StatusCode);

        var stricter = await SendAsync(client, HttpMethod.Put, path, alice.AccessToken, new { visibility = "organiser" });
        Assert.Equal(HttpStatusCode.OK, stricter.StatusCode);
        Assert.Equal("organiser", (await stricter.Content.ReadFromJsonAsync<VisibilityStatus>())!.Visibility);
        var mine = await SendAsync(client, HttpMethod.Get, "/me/sessions", bob.AccessToken);
        Assert.Equal("organiser", Assert.Single((await mine.Content.ReadFromJsonAsync<List<SessionMembership>>())!).Visibility);
    }

    // ---- helpers ---------------------------------------------------------------------------------

    private static CasualLiveEntry Entry(string userId, double latitude = HereLatitude, string? runId = null) =>
        new(
            userId,
            new RunnerPosition(userId.ToUpperInvariant(), latitude, HereLongitude, 90, Now - TimeSpan.FromSeconds(5)),
            InSession: false,
            VisibleToNonCrew: true,
            StartLatitude: null,
            StartLongitude: null,
            ReceivedAt: Now - TimeSpan.FromSeconds(5),
            RunId: runId);

    private static CasualLiveResponse View(
        IReadOnlyCollection<CasualLiveEntry> others,
        IReadOnlyDictionary<string, string>? crew = null,
        IReadOnlySet<string>? blocked = null,
        IReadOnlyDictionary<string, GroupTie>? ties = null,
        IReadOnlyDictionary<string, IReadOnlySet<string>>? organiserOnly = null,
        IReadOnlyDictionary<string, DateTimeOffset>? routeTimes = null) =>
        CasualVisibility.ForViewer(
            "me", viewerVisibleToNonCrew: true, (HereLatitude, HereLongitude), crew ?? NoCrew, blocked ?? NoBlocks,
            [Entry("me"), .. others], Now, viewerVisibleToCrew: true, routeTimes, ties, organiserOnly);

    // Alice organises a group under the rule as "Ali"; Bob ("Bobby") and Carl ("Carly") join as runners. Nobody is crew.
    private static async Task<(AuthResponse Alice, AuthResponse Bob, AuthResponse Carl, SessionMembership Group)> GroupOfThreeAsync(
        HttpClient client, string visibility)
    {
        var alice = await AuthTestHelpers.RegisterWithResponseAsync(client, "alice", "AL");
        var bob = await AuthTestHelpers.RegisterWithResponseAsync(client, "bob", "BO");
        var carl = await AuthTestHelpers.RegisterWithResponseAsync(client, "carl", "CA");
        var created = await SendAsync(client, HttpMethod.Post, "/sessions", alice.AccessToken,
            new { sessionName = "Rogaine", displayName = "Ali", visibility });
        Assert.Equal(HttpStatusCode.OK, created.StatusCode);
        var group = (await created.Content.ReadFromJsonAsync<SessionMembership>())!;
        await AuthTestHelpers.JoinSessionAsync(client, bob.AccessToken, group.InviteCode, role: "runner", displayName: "Bobby");
        await AuthTestHelpers.JoinSessionAsync(client, carl.AccessToken, group.InviteCode, role: "runner", displayName: "Carly");
        return (alice, bob, carl, group);
    }

    private static async Task GoAsync(HttpClient client, string accessToken, double latitude)
    {
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(client, HttpMethod.Post, "/casual/start", accessToken)).StatusCode);
        var post = await LocationsApiTests.PostLocationAsync(
            client,
            new LocationUpdate(
                RunnerName: "ignored",
                SessionId: SessionStore.CasualSessionId,
                Latitude: latitude,
                Longitude: HereLongitude,
                Heading: 90,
                Timestamp: DateTimeOffset.UtcNow),
            accessToken);
        Assert.Equal(HttpStatusCode.OK, post.StatusCode);
    }

    private static async Task<CasualLiveResponse> GetLiveAsync(HttpClient client, string accessToken)
    {
        var response = await SendAsync(client, HttpMethod.Get, "/casual/live", accessToken);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<CasualLiveResponse>())!;
    }

    private static async Task<HttpResponseMessage> SendAsync(
        HttpClient client, HttpMethod method, string url, string accessToken, object? body = null)
    {
        using var request = AuthTestHelpers.WithUserToken(method, url, accessToken);
        if (body is not null)
            request.Content = JsonContent.Create(body);
        return await client.SendAsync(request);
    }
}
