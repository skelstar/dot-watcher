using System.Net;
using System.Net.Http.Json;
using Xunit;

namespace DotWatcher.Server.Tests;

// Scan and Run, step 7 (see .ai/plans/scan-and-run.md): the organiser's screen. Everyone in the group with whether
// they've started, are sharing or have stopped, and when they were last heard from. Only the organiser and admins.
public class EntrantTests
{
    private const string Admin = "test-token";
    private const double HereLatitude = -41.17;
    private const double HereLongitude = 174.7762;
    private static readonly DateTimeOffset Now = new(2026, 12, 16, 9, 0, 0, TimeSpan.Zero);

    private static DotWatcherApiFactory GroupsFactory() =>
        new() { EnabledForAll = [Features.Crew, Features.Casual, Features.Groups, Features.CreateGroups] };

    // ---- the pure rule ---------------------------------------------------------------------------

    [Fact]
    public void NotOutAndNeverHeardFrom_IsNotStarted() =>
        Assert.Equal((EntrantState.NotStarted, false), SessionStore.EntrantStatus(isOut: false, lastSeen: null, Now));

    [Fact]
    public void OutAndHeardFromRecently_IsSharing() =>
        Assert.Equal((EntrantState.Sharing, false), SessionStore.EntrantStatus(isOut: true, Now.AddMinutes(-14), Now));

    [Fact]
    public void OutButSilentFor15Minutes_IsNotSeen()
    {
        Assert.Equal((EntrantState.Sharing, true), SessionStore.EntrantStatus(isOut: true, Now.AddMinutes(-15), Now));
        Assert.Equal((EntrantState.Sharing, true), SessionStore.EntrantStatus(isOut: true, lastSeen: null, Now));
    }

    [Fact]
    public void BackFromGo_IsStopped_NeverNotSeen() =>
        Assert.Equal((EntrantState.Stopped, false), SessionStore.EntrantStatus(isOut: false, Now.AddHours(-2), Now));

    // ---- through the API -------------------------------------------------------------------------

    [Fact]
    public async Task TheOrganiser_SeesEachEntrantsState_AndLastPosition_ButNotThemselves()
    {
        using var factory = GroupsFactory();
        using var client = factory.CreateClient();
        var (race, organiser) = await NumberGroupAsync(client);
        var waiting = await JoinedAsync(client, race, "waiting", "214");
        var running = await JoinedAsync(client, race, "running", "87");
        var finished = await JoinedAsync(client, race, "finished", "1032");
        await GoAsync(client, running);
        await GoAsync(client, finished);
        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync(client, HttpMethod.Post, "/casual/stop", finished)).StatusCode);

        var entrants = await EntrantsAsync(client, $"/sessions/{race.SessionId}/entrants", organiser);

        Assert.Equal(3, entrants.Count);
        Assert.Equal(EntrantState.NotStarted, entrants.Single(e => e.RaceNumber == "214").State);
        var sharing = entrants.Single(e => e.RaceNumber == "87");
        Assert.Equal(EntrantState.Sharing, sharing.State);
        Assert.False(sharing.NotSeen);
        Assert.NotNull(sharing.LastSeenAt);
        Assert.Equal(HereLatitude, sharing.Latitude);
        Assert.Equal(EntrantState.Stopped, entrants.Single(e => e.RaceNumber == "1032").State);
        // Sharing first, then not started, then stopped.
        Assert.Equal(new[] { "87", "214", "1032" }, entrants.Select(e => e.RaceNumber));
        _ = waiting;
    }

    [Fact]
    public async Task OnlyTheOrganiserAndAdmins_CanSeeIt()
    {
        using var factory = GroupsFactory();
        using var client = factory.CreateClient();
        var (race, _) = await NumberGroupAsync(client);
        var runner = await JoinedAsync(client, race, "runner", "214");

        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, HttpMethod.Get, $"/sessions/{race.SessionId}/entrants", runner)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync($"/sessions/{race.SessionId}/entrants")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await SendAsync(client, HttpMethod.Get, $"/admin/groups/{race.SessionId}/entrants", runner)).StatusCode);

        var asAdmin = await EntrantsAsync(client, $"/admin/groups/{race.SessionId}/entrants", Admin);
        Assert.Equal("214", Assert.Single(asAdmin).RaceNumber);
    }

    [Fact]
    public async Task TheOrganiser_CanRemoveAnEntrant_WhichFreesTheirNumber()
    {
        using var factory = GroupsFactory();
        using var client = factory.CreateClient();
        var (race, organiser) = await NumberGroupAsync(client);
        var runner = await JoinedAsync(client, race, "runner", "214");
        var entrant = Assert.Single(await EntrantsAsync(client, $"/sessions/{race.SessionId}/entrants", organiser));

        var byRunner = await SendAsync(client, HttpMethod.Delete, $"/sessions/{race.SessionId}/members/{entrant.UserId}", runner);
        Assert.Equal(HttpStatusCode.NotFound, byRunner.StatusCode);

        var removed = await SendAsync(client, HttpMethod.Delete, $"/sessions/{race.SessionId}/members/{entrant.UserId}", organiser);
        Assert.Equal(HttpStatusCode.NoContent, removed.StatusCode);
        Assert.Empty(await EntrantsAsync(client, $"/sessions/{race.SessionId}/entrants", organiser));

        // The number is free again.
        await JoinedAsync(client, race, "newphone", "214");
    }

    // ---- helpers ---------------------------------------------------------------------------------

    private static async Task<(SessionMembership Race, string OrganiserToken)> NumberGroupAsync(HttpClient client)
    {
        var organiser = await AuthTestHelpers.RegisterAsync(client, "organiser", "OR");
        var response = await SendAsync(client, HttpMethod.Post, "/sessions", organiser,
            new { sessionName = "Ridge Run 50k", shownBy = "number", maxLengthHours = 12 });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return ((await response.Content.ReadFromJsonAsync<SessionMembership>())!, organiser);
    }

    private static async Task<string> JoinedAsync(HttpClient client, SessionMembership race, string username, string number)
    {
        var token = await AuthTestHelpers.RegisterAsync(client, username, "XX");
        var joined = await SendAsync(client, HttpMethod.Post, $"/session-invites/{race.InviteCode}/join", token,
            new { role = "runner", raceNumber = number });
        Assert.Equal(HttpStatusCode.OK, joined.StatusCode);
        return token;
    }

    private static async Task<List<Entrant>> EntrantsAsync(HttpClient client, string path, string token)
    {
        var response = await SendAsync(client, HttpMethod.Get, path, token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<List<Entrant>>())!;
    }

    private static async Task GoAsync(HttpClient client, string accessToken)
    {
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(client, HttpMethod.Post, "/casual/start", accessToken)).StatusCode);
        var post = await LocationsApiTests.PostLocationAsync(
            client,
            new LocationUpdate(
                RunnerName: "ignored",
                SessionId: SessionStore.CasualSessionId,
                Latitude: HereLatitude,
                Longitude: HereLongitude,
                Heading: 90,
                Timestamp: DateTimeOffset.UtcNow),
            accessToken);
        Assert.Equal(HttpStatusCode.OK, post.StatusCode);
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
