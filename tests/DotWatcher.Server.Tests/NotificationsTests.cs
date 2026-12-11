using System.Net;
using System.Net.Http.Json;
using Xunit;

namespace DotWatcher.Server.Tests;

// Server notifications (see .ai/plans/server-notifications.md): the server writes them, a reply carries the count,
// and POST /me/alerts/take hands them over once.
public class NotificationsTests
{
    private const double Lat = -41.17;
    private const double Lon = 174.7762;

    // ---- crew_joined ------------------------------------------------------------------------------

    [Fact]
    public async Task CrewWhoAreOut_HearWhenACrewMemberStartsTracking_Once()
    {
        using var factory = new DotWatcherApiFactory();
        using var client = factory.CreateClient();
        var (mia, sam) = await MakeCrewAsync(client, "mia", "sam");
        await GoAsync(client, sam.AccessToken);

        // Mia starts: her first position is the start.
        await GoAsync(client, mia.AccessToken);
        var reply = await PostAsync(client, sam.AccessToken);
        Assert.Equal(1, reply.Alerts);

        var alert = Assert.Single(await TakeAsync(client, sam.AccessToken));
        Assert.Equal("crew_joined", alert.Kind);
        Assert.Equal("DW: MI started tracking", alert.Title);
        Assert.Equal("Tap to see them on the map", alert.Body);
        Assert.Equal("go_map", alert.Tap);

        // Taken: gone from the count and from the next take. Mia's later positions don't repeat it.
        await PostAsync(client, mia.AccessToken);
        Assert.Null((await PostAsync(client, sam.AccessToken)).Alerts);
        Assert.Empty(await TakeAsync(client, sam.AccessToken));
    }

    [Fact]
    public async Task CrewDontHear_WhenTheRunnerIsInAnOrganiserOnlyGroup()
    {
        // See .ai/plans/group-rules.md: an alert would tell Sam that Mia is out, which the rule hides.
        using var factory = new DotWatcherApiFactory();
        using var client = factory.CreateClient();
        var (mia, sam) = await MakeCrewAsync(client, "mia", "sam");
        var org = await AuthTestHelpers.RegisterWithResponseAsync(client, "org", "OR");
        var created = await SendAsync(client, HttpMethod.Post, "/sessions", org.AccessToken,
            new { sessionName = "Rogaine", visibility = "organiser" });
        var group = (await created.Content.ReadFromJsonAsync<SessionMembership>())!;
        await AuthTestHelpers.JoinSessionAsync(client, mia.AccessToken, group.InviteCode, role: "runner");
        await GoAsync(client, sam.AccessToken);

        await GoAsync(client, mia.AccessToken);

        Assert.Empty(await TakeAsync(client, sam.AccessToken));
    }

    [Fact]
    public async Task CrewWhoAreNotOut_AndTheRunnerThemselves_DontHear()
    {
        using var factory = new DotWatcherApiFactory();
        using var client = factory.CreateClient();
        var (mia, sam) = await MakeCrewAsync(client, "mia", "sam");

        await GoAsync(client, mia.AccessToken);

        Assert.Empty(await TakeAsync(client, sam.AccessToken));
        Assert.Empty(await TakeAsync(client, mia.AccessToken));
    }

    [Fact]
    public async Task StoppingAndStartingAgainSoon_DoesntRepeatIt()
    {
        using var factory = new DotWatcherApiFactory();
        using var client = factory.CreateClient();
        var (mia, sam) = await MakeCrewAsync(client, "mia", "sam");
        await GoAsync(client, sam.AccessToken);
        await GoAsync(client, mia.AccessToken);
        Assert.Single(await TakeAsync(client, sam.AccessToken));

        await SendAsync(client, HttpMethod.Post, "/casual/stop", mia.AccessToken);
        await GoAsync(client, mia.AccessToken);

        Assert.Empty(await TakeAsync(client, sam.AccessToken));
    }

    [Fact]
    public async Task AGroupMemberWhoIsntCrew_DoesntHear()
    {
        using var factory = new DotWatcherApiFactory();
        using var client = factory.CreateClient();
        var kiri = await AuthTestHelpers.RegisterWithResponseAsync(client, "kiri", "KI");
        var bob = await AuthTestHelpers.RegisterWithResponseAsync(client, "bob", "BO");
        var group = await AuthTestHelpers.CreateSessionAsync(client, kiri.AccessToken);
        await AuthTestHelpers.JoinSessionAsync(client, bob.AccessToken, group.InviteCode);
        await GoAsync(client, bob.AccessToken);

        await GoAsync(client, kiri.AccessToken);

        Assert.Empty(await TakeAsync(client, bob.AccessToken));
    }

    [Fact]
    public async Task WithCrewVisibilityOff_NobodyHears()
    {
        using var factory = new DotWatcherApiFactory();
        using var client = factory.CreateClient();
        var (mia, sam) = await MakeCrewAsync(client, "mia", "sam");
        await SendAsync(client, HttpMethod.Put, "/me/casual/settings", mia.AccessToken, new { visibleToCrew = false });
        await GoAsync(client, sam.AccessToken);

        await GoAsync(client, mia.AccessToken);

        Assert.Empty(await TakeAsync(client, sam.AccessToken));
    }

    // ---- group_joined -----------------------------------------------------------------------------

    [Fact]
    public async Task TheOrganiser_HearsWhenSomeoneJoins_OnlyIfTheyChoseIt()
    {
        using var factory = new DotWatcherApiFactory();
        using var client = factory.CreateClient();
        var kiri = await AuthTestHelpers.RegisterWithResponseAsync(client, "kiri", "KI");
        var aroha = await AuthTestHelpers.RegisterWithResponseAsync(client, "aroha", "Aroha");
        var bob = await AuthTestHelpers.RegisterWithResponseAsync(client, "bob", "Bob");
        var on = await CreateGroupAsync(client, kiri.AccessToken, "HILLREPS", alertOnJoin: true);
        var off = await CreateGroupAsync(client, bob.AccessToken, "QUIETRUN", alertOnJoin: false);

        await AuthTestHelpers.JoinSessionAsync(client, aroha.AccessToken, on.InviteCode);
        await AuthTestHelpers.JoinSessionAsync(client, aroha.AccessToken, off.InviteCode);

        var me = await GetMeAsync(client, kiri.AccessToken);
        Assert.Equal(1, me.Alerts);
        var alert = Assert.Single(await TakeAsync(client, kiri.AccessToken));
        Assert.Equal("group_joined", alert.Kind);
        Assert.Equal("Aroha joined HILLREPS", alert.Title);
        Assert.Equal($"group:{on.SessionId}", alert.Tap);
        Assert.Empty(await TakeAsync(client, bob.AccessToken));
    }

    [Fact]
    public async Task SeveralJoinsBeforeTheOrganiserLooks_BecomeOne_AndJoiningAgainDoesntRepeat()
    {
        using var factory = new DotWatcherApiFactory();
        using var client = factory.CreateClient();
        var kiri = await AuthTestHelpers.RegisterWithResponseAsync(client, "kiri", "KI");
        var group = await CreateGroupAsync(client, kiri.AccessToken, "HILLREPS", alertOnJoin: true);
        foreach (var name in new[] { "Aroha", "Bob", "Cara" })
        {
            var joiner = await AuthTestHelpers.RegisterWithResponseAsync(client, name.ToLowerInvariant(), name);
            await AuthTestHelpers.JoinSessionAsync(client, joiner.AccessToken, group.InviteCode);
            if (name == "Aroha")
                await AuthTestHelpers.JoinSessionAsync(client, joiner.AccessToken, group.InviteCode);
        }

        var alert = Assert.Single(await TakeAsync(client, kiri.AccessToken));
        Assert.Equal("Aroha and 2 others joined HILLREPS", alert.Title);
    }

    [Fact]
    public async Task OnlyTheOrganiser_CanSeeOrChangeTheSetting()
    {
        using var factory = new DotWatcherApiFactory();
        using var client = factory.CreateClient();
        var kiri = await AuthTestHelpers.RegisterWithResponseAsync(client, "kiri", "KI");
        var bob = await AuthTestHelpers.RegisterWithResponseAsync(client, "bob", "BO");
        var group = await CreateGroupAsync(client, kiri.AccessToken, "HILLREPS", alertOnJoin: false);
        var path = $"/sessions/{group.SessionId}/alert-on-join";

        var set = await SendAsync(client, HttpMethod.Put, path, kiri.AccessToken, new { enabled = true });
        var read = await (await SendAsync(client, HttpMethod.Get, path, kiri.AccessToken)).Content.ReadFromJsonAsync<AlertOnJoinStatus>();

        Assert.Equal(HttpStatusCode.OK, set.StatusCode);
        Assert.True(read!.Enabled);
        Assert.Equal(HttpStatusCode.Forbidden, (await SendAsync(client, HttpMethod.Get, path, bob.AccessToken)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await SendAsync(client, HttpMethod.Put, path, bob.AccessToken, new { enabled = false })).StatusCode);
    }

    // ---- group_nearby -----------------------------------------------------------------------------

    [Fact]
    public async Task WalkingIntoAGroupsJoinZone_TellsYouOnce_AndNotTheOrganiser()
    {
        using var factory = new DotWatcherApiFactory();
        using var client = factory.CreateClient();
        var kiri = await AuthTestHelpers.RegisterWithResponseAsync(client, "kiri", "KI");
        var sam = await AuthTestHelpers.RegisterWithResponseAsync(client, "sam", "SA");
        var group = await CreateNearbyGroupAsync(client, kiri.AccessToken, "Hill reps");

        await GoAsync(client, sam.AccessToken);
        var alert = Assert.Single(await TakeAsync(client, sam.AccessToken));
        Assert.Equal("group_nearby", alert.Kind);
        Assert.Equal("Hill reps is starting here", alert.Title);
        Assert.Equal($"join:{group.SessionId}", alert.Tap);

        // Out and back in, a minute later: not again.
        var store = factory.Services.GetService(typeof(SessionStore)) as SessionStore;
        store!.CheckGroupsNearby(sam.User.UserId, Lat, Lon, DateTimeOffset.UtcNow.AddMinutes(2));
        Assert.Empty(await TakeAsync(client, sam.AccessToken));

        await GoAsync(client, kiri.AccessToken);
        Assert.DoesNotContain(await TakeAsync(client, kiri.AccessToken), a => a.Kind == "group_nearby");
    }

    // ---- take and seen ----------------------------------------------------------------------------

    [Fact]
    public async Task Seen_RecordsOnlyYourOwnAlerts()
    {
        using var factory = new DotWatcherApiFactory();
        using var client = factory.CreateClient();
        var (mia, sam) = await MakeCrewAsync(client, "mia", "sam");
        await GoAsync(client, sam.AccessToken);
        await GoAsync(client, mia.AccessToken);
        var alert = Assert.Single(await TakeAsync(client, sam.AccessToken));
        var path = $"/me/alerts/{alert.Id}/seen";

        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync(client, HttpMethod.Post, path, sam.AccessToken, new { seen = "tapped" })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, HttpMethod.Post, path, mia.AccessToken, new { seen = "shown" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync(client, HttpMethod.Post, path, sam.AccessToken, new { seen = "maybe" })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsync("/me/alerts/take", null)).StatusCode);
    }

    // ---- helpers ----------------------------------------------------------------------------------

    private static async Task<(AuthResponse A, AuthResponse B)> MakeCrewAsync(HttpClient client, string a, string b)
    {
        var first = await AuthTestHelpers.RegisterWithResponseAsync(client, a, a[..2].ToUpperInvariant());
        var second = await AuthTestHelpers.RegisterWithResponseAsync(client, b, b[..2].ToUpperInvariant());
        var code = await CrewApiTests.CreateCodeAsync(client, first.AccessToken);
        var redeem = await SendAsync(client, HttpMethod.Post, $"/me/crew/codes/{code.Code}/redeem", second.AccessToken);
        Assert.Equal(HttpStatusCode.OK, redeem.StatusCode);
        return (first, second);
    }

    // Starts a Go run and posts its first position.
    private static async Task GoAsync(HttpClient client, string token)
    {
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(client, HttpMethod.Post, "/casual/start", token)).StatusCode);
        await PostAsync(client, token);
    }

    private static async Task<CasualLiveResponse> PostAsync(HttpClient client, string token)
    {
        var fix = new LocationUpdate(
            RunnerName: "ignored", SessionId: SessionStore.CasualSessionId, Latitude: Lat, Longitude: Lon,
            Heading: 90, Timestamp: DateTimeOffset.UtcNow);
        var response = await LocationsApiTests.PostLocationAsync(client, fix, token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<CasualLiveResponse>())!;
    }

    private static async Task<IReadOnlyList<ServerAlert>> TakeAsync(HttpClient client, string token)
    {
        var response = await SendAsync(client, HttpMethod.Post, "/me/alerts/take", token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<TakeAlertsResponse>())!.Alerts;
    }

    private static async Task<AuthenticatedUser> GetMeAsync(HttpClient client, string token) =>
        (await (await SendAsync(client, HttpMethod.Get, "/me", token)).Content.ReadFromJsonAsync<AuthenticatedUser>())!;

    private static async Task<SessionMembership> CreateGroupAsync(HttpClient client, string token, string name, bool alertOnJoin)
    {
        var response = await SendAsync(client, HttpMethod.Post, "/sessions", token, new { sessionName = name, alertOnJoin });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<SessionMembership>())!;
    }

    private static async Task<SessionMembership> CreateNearbyGroupAsync(HttpClient client, string token, string title)
    {
        var response = await SendAsync(client, HttpMethod.Post, "/sessions", token, new
        {
            sessionName = title, nearby = true, nearbyRadiusMeters = 100, latitude = Lat, longitude = Lon, accuracy = 8,
        });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<SessionMembership>())!;
    }

    private static async Task<HttpResponseMessage> SendAsync(
        HttpClient client, HttpMethod method, string url, string token, object? body = null)
    {
        using var request = AuthTestHelpers.WithUserToken(method, url, token);
        if (body is not null)
            request.Content = JsonContent.Create(body);
        return await client.SendAsync(request);
    }
}
