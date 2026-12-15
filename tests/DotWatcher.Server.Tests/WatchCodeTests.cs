using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Xunit;

namespace DotWatcher.Server.Tests;

// Scan and Run, step 3 (see .ai/plans/scan-and-run.md): a race has a join code, for the poster, and a separate watch
// code, for family. The join code shows the race's details and joins it, but never where anyone is. The watch code
// shows the race live and its replay, but can't join. A group without a watch code works as before.
public class WatchCodeTests
{
    private const string Admin = "test-token";

    private static DotWatcherApiFactory GroupsFactory() =>
        new() { EnabledForAll = [Features.Crew, Features.Casual, Features.Groups, Features.CreateGroups] };

    // ---- making a race ---------------------------------------------------------------------------

    [Fact]
    public async Task AnAdmin_MakesARace_ShownByNumber_ForGuests_WithAWatchCode()
    {
        using var factory = GroupsFactory();
        using var client = factory.CreateClient();
        await AuthTestHelpers.RegisterAsync(client, "organiser", "OR");

        var response = await SendAsync(client, HttpMethod.Post, "/admin/groups", Admin,
            new { ownerUsername = "organiser", sessionName = "Ridge Run 50k", lengthHours = 12, visibility = "anon" });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var race = (await response.Content.ReadFromJsonAsync<AdminGroupSummary>())!;
        Assert.Equal("Ridge Run 50k", race.SessionName);
        Assert.Equal(GroupShownBy.Number, race.ShownBy);
        Assert.True(race.AllowGuests);
        Assert.Equal(12, race.LengthHours);
        // Eight of the invite-code letters, so it can't be mistaken for a six-letter join code.
        Assert.Matches("^[BCDFGHJKLMNPQRSTVWXZ]{8}$", race.WatchCode);
        Assert.NotEqual(race.InviteCode, race.WatchCode);
    }

    [Fact]
    public async Task OnlyAnAdmin_MakesARace_AndBadRequestsAreRefused()
    {
        using var factory = GroupsFactory();
        using var client = factory.CreateClient();
        var organiser = await AuthTestHelpers.RegisterAsync(client, "organiser", "OR");

        var asOrganiser = await SendAsync(client, HttpMethod.Post, "/admin/groups", organiser,
            new { ownerUsername = "organiser", sessionName = "Ridge Run 50k" });
        Assert.Equal(HttpStatusCode.Unauthorized, asOrganiser.StatusCode);

        Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync(client, HttpMethod.Post, "/admin/groups", Admin,
            new { sessionName = "Ridge Run 50k" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync(client, HttpMethod.Post, "/admin/groups", Admin,
            new { ownerUsername = "organiser", sessionName = "" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync(client, HttpMethod.Post, "/admin/groups", Admin,
            new { ownerUsername = "organiser", sessionName = "Ridge Run 50k", visibility = "nobody" })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, HttpMethod.Post, "/admin/groups", Admin,
            new { ownerUsername = "nobody-here", sessionName = "Ridge Run 50k" })).StatusCode);
    }

    [Fact]
    public async Task LettingGuestsIntoAGroup_GivesItAWatchCode_AndItsInviteCodeStopsShowingPositions()
    {
        using var factory = GroupsFactory();
        using var client = factory.CreateClient();
        var organiser = await AuthTestHelpers.RegisterAsync(client, "organiser", "OR");
        var group = await AuthTestHelpers.CreateSessionAsync(client, organiser, sessionName: "Hill Reps");

        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync($"/session-invites/{group.InviteCode}/locations")).StatusCode);

        var mark = await SendAsync(client, HttpMethod.Patch, $"/admin/groups/{group.SessionId}", Admin, new { allowGuests = true });
        var marked = (await mark.Content.ReadFromJsonAsync<AdminGroupSummary>())!;

        Assert.NotNull(marked.WatchCode);
        var refused = await client.GetAsync($"/session-invites/{group.InviteCode}/locations");
        Assert.Equal(HttpStatusCode.Forbidden, refused.StatusCode);
        Assert.Equal("join_code", await ReasonAsync(refused));
    }

    // ---- what each code may do -------------------------------------------------------------------

    [Fact]
    public async Task TheJoinCode_ShowsTheRace_AndJoins_ButNeverShowsWhereAnyoneIs()
    {
        using var factory = GroupsFactory();
        using var client = factory.CreateClient();
        var (race, organiser) = await RaceAsync(client);
        await PostPositionAsync(client, organiser, race.SessionId);

        var info = await ParseAsync(await client.GetAsync($"/session-invites/{race.InviteCode}"));
        Assert.Equal("Ridge Run 50k", info.GetProperty("sessionName").GetString());
        Assert.True(info.GetProperty("canJoin").GetBoolean());
        Assert.False(info.GetProperty("canWatch").GetBoolean());
        Assert.True(info.GetProperty("allowGuests").GetBoolean());
        Assert.Equal("number", info.GetProperty("shownBy").GetString());
        Assert.Equal("everyone", info.GetProperty("visibility").GetString());

        foreach (var path in new[] { "locations", "trail", "pins", "route" })
        {
            var response = await client.GetAsync($"/session-invites/{race.InviteCode}/{path}");
            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
            Assert.Equal("join_code", await ReasonAsync(response));
        }

        var runner = await AuthTestHelpers.RegisterAsync(client, "runner", "RU");
        var join = await JoinAsync(client, runner, race.InviteCode, "214");
        Assert.Equal(HttpStatusCode.OK, join.StatusCode);
    }

    [Fact]
    public async Task TheWatchCode_ShowsWhereEveryoneIs_ButCantJoin()
    {
        using var factory = GroupsFactory();
        using var client = factory.CreateClient();
        var (race, organiser) = await RaceAsync(client);
        await PostPositionAsync(client, organiser, race.SessionId);

        var info = await ParseAsync(await client.GetAsync($"/session-invites/{race.WatchCode}"));
        Assert.Equal("Ridge Run 50k", info.GetProperty("sessionName").GetString());
        Assert.False(info.GetProperty("canJoin").GetBoolean());
        Assert.True(info.GetProperty("canWatch").GetBoolean());
        Assert.False(info.GetProperty("allowGuests").GetBoolean());
        Assert.DoesNotContain(race.InviteCode, info.GetRawText());

        var locations = await client.GetAsync($"/session-invites/{race.WatchCode}/locations");
        Assert.Equal(HttpStatusCode.OK, locations.StatusCode);
        Assert.NotEqual(0, (await ParseAsync(locations)).GetArrayLength());
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync($"/session-invites/{race.WatchCode}/trail")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync($"/session-invites/{race.WatchCode}/pins")).StatusCode);

        var runner = await AuthTestHelpers.RegisterAsync(client, "runner", "RU");
        var join = await JoinAsync(client, runner, race.WatchCode!, "214");
        Assert.Equal(HttpStatusCode.Forbidden, join.StatusCode);
        Assert.Equal("watch_code", await ReasonAsync(join));

        var on = await SendAsync(client, HttpMethod.Put, $"/admin/features/{Features.GuestJoin}", Admin, new { enabled = true });
        Assert.Equal(HttpStatusCode.OK, on.StatusCode);
        var guest = await client.PostAsJsonAsync("/auth/guest", new
        {
            inviteCode = race.WatchCode,
            initials = "JT",
            raceNumber = "215",
            requestId = $"tap-{Guid.NewGuid():N}",
        });
        Assert.Equal(HttpStatusCode.Forbidden, guest.StatusCode);
        Assert.Equal("watch_code", await ReasonAsync(guest));
    }

    [Fact]
    public async Task MembersOfARace_AreGivenTheWatchCode_ToShare()
    {
        using var factory = GroupsFactory();
        using var client = factory.CreateClient();
        var (race, organiser) = await RaceAsync(client);

        var runner = await AuthTestHelpers.RegisterAsync(client, "runner", "RU");
        var join = await ParseAsync(await JoinAsync(client, runner, race.InviteCode, "214"));
        Assert.Equal(race.WatchCode, join.GetProperty("watchCode").GetString());

        var on = await SendAsync(client, HttpMethod.Put, $"/admin/features/{Features.GuestJoin}", Admin, new { enabled = true });
        Assert.Equal(HttpStatusCode.OK, on.StatusCode);
        var guest = await client.PostAsJsonAsync("/auth/guest", new
        {
            inviteCode = race.InviteCode,
            initials = "JT",
            raceNumber = "215",
            requestId = $"tap-{Guid.NewGuid():N}",
        });
        Assert.Equal(HttpStatusCode.OK, guest.StatusCode);
        Assert.Equal(race.WatchCode, (await ParseAsync(guest)).GetProperty("session").GetProperty("watchCode").GetString());

        var sessions = await SendAsync(client, HttpMethod.Get, "/me/sessions", organiser);
        var mine = (await sessions.Content.ReadFromJsonAsync<List<SessionMembership>>())!;
        Assert.Equal(race.WatchCode, Assert.Single(mine, m => m.SessionId == race.SessionId).WatchCode);
    }

    [Fact]
    public async Task AnOrdinaryGroup_HasNoWatchCode_AndItsInviteCodeDoesBoth()
    {
        using var factory = GroupsFactory();
        using var client = factory.CreateClient();
        var organiser = await AuthTestHelpers.RegisterAsync(client, "organiser", "OR");
        var group = await AuthTestHelpers.CreateSessionAsync(client, organiser, sessionName: "Hill Reps");
        await PostPositionAsync(client, organiser, group.SessionId);

        Assert.Null(group.WatchCode);
        var info = await ParseAsync(await client.GetAsync($"/session-invites/{group.InviteCode}"));
        Assert.True(info.GetProperty("canJoin").GetBoolean());
        Assert.True(info.GetProperty("canWatch").GetBoolean());

        var locations = await client.GetAsync($"/session-invites/{group.InviteCode}/locations");
        Assert.Equal(HttpStatusCode.OK, locations.StatusCode);
        Assert.NotEqual(0, (await ParseAsync(locations)).GetArrayLength());

        var friend = await AuthTestHelpers.RegisterAsync(client, "friend", "FR");
        var join = await ParseAsync(await JoinAsync(client, friend, group.InviteCode, raceNumber: null));
        Assert.True(!join.TryGetProperty("watchCode", out var watchCode) || watchCode.ValueKind == JsonValueKind.Null);
    }

    // ---- what watchers see: members out on Go ------------------------------------------------------

    [Fact]
    public async Task Watchers_SeeTheRaceRunnersOutOnGo_ByNumber()
    {
        using var factory = GroupsFactory();
        using var client = factory.CreateClient();
        var (race, _) = await RaceAsync(client);
        var runner = await AuthTestHelpers.RegisterAsync(client, "runner", "RU");
        Assert.Equal(HttpStatusCode.OK, (await JoinAsync(client, runner, race.InviteCode, "214")).StatusCode);

        await GoAsync(client, runner, -41.17);

        var dots = (await ParseAsync(await client.GetAsync($"/session-invites/{race.WatchCode}/locations")))
            .EnumerateArray().Select(group => group[0]).ToList();
        var dot = Assert.Single(dots);
        Assert.Equal("214", dot.GetProperty("runnerName").GetString());
        Assert.Equal("214", dot.GetProperty("raceNumber").GetString());
    }

    [Fact]
    public async Task UnderNoNames_WatchersSeeDotsWithNoName_AndTheOrganiserByName()
    {
        using var factory = GroupsFactory();
        using var client = factory.CreateClient();
        var (race, organiser) = await RaceAsync(client, visibility: "anon");
        var runner = await AuthTestHelpers.RegisterAsync(client, "runner", "RU");
        Assert.Equal(HttpStatusCode.OK, (await JoinAsync(client, runner, race.InviteCode, "214")).StatusCode);

        await GoAsync(client, runner, -41.17);
        await GoAsync(client, organiser, -41.171);

        var dots = (await ParseAsync(await client.GetAsync($"/session-invites/{race.WatchCode}/locations")))
            .EnumerateArray().Select(group => group[0]).ToList();
        Assert.Equal(2, dots.Count);
        var nameless = Assert.Single(dots, d => d.TryGetProperty("noName", out var n) && n.GetBoolean());
        Assert.DoesNotContain("214", nameless.GetRawText());
        Assert.Contains(dots, d => d.GetProperty("runnerName").GetString() == "OR");
    }

    [Fact]
    public async Task UnderOrganiserOnly_WatchersSeeNobody()
    {
        using var factory = GroupsFactory();
        using var client = factory.CreateClient();
        var (race, _) = await RaceAsync(client, visibility: "organiser");
        var runner = await AuthTestHelpers.RegisterAsync(client, "runner", "RU");
        Assert.Equal(HttpStatusCode.OK, (await JoinAsync(client, runner, race.InviteCode, "214")).StatusCode);

        await GoAsync(client, runner, -41.17);

        var dots = await ParseAsync(await client.GetAsync($"/session-invites/{race.WatchCode}/locations"));
        Assert.Equal(0, dots.GetArrayLength());
    }

    // ---- replacing a leaked code -----------------------------------------------------------------

    [Fact]
    public async Task AnAdmin_ReplacesTheWatchCode_AndTheOldOneStopsWorking()
    {
        using var factory = GroupsFactory();
        using var client = factory.CreateClient();
        var (race, _) = await RaceAsync(client);

        var response = await SendAsync(client, HttpMethod.Post, $"/admin/groups/{race.SessionId}/codes/watch", Admin);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var replaced = (await response.Content.ReadFromJsonAsync<AdminGroupSummary>())!;

        Assert.NotEqual(race.WatchCode, replaced.WatchCode);
        Assert.Equal(race.InviteCode, replaced.InviteCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/session-invites/{race.WatchCode}/locations")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync($"/session-invites/{replaced.WatchCode}/locations")).StatusCode);
    }

    [Fact]
    public async Task AnAdmin_ReplacesTheJoinCode_AndTheOldOneStopsWorking()
    {
        using var factory = GroupsFactory();
        using var client = factory.CreateClient();
        var (race, _) = await RaceAsync(client);

        var response = await SendAsync(client, HttpMethod.Post, $"/admin/groups/{race.SessionId}/codes/join", Admin);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var replaced = (await response.Content.ReadFromJsonAsync<AdminGroupSummary>())!;

        Assert.NotEqual(race.InviteCode, replaced.InviteCode);
        Assert.Equal(6, replaced.InviteCode.Length);
        Assert.Equal(race.WatchCode, replaced.WatchCode);

        var runner = await AuthTestHelpers.RegisterAsync(client, "runner", "RU");
        Assert.Equal(HttpStatusCode.NotFound, (await JoinAsync(client, runner, race.InviteCode, "214")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await JoinAsync(client, runner, replaced.InviteCode, "214")).StatusCode);
    }

    [Fact]
    public async Task ReplacingACode_NeedsTheAdmin_AKind_AndAGroup()
    {
        using var factory = GroupsFactory();
        using var client = factory.CreateClient();
        var (race, organiser) = await RaceAsync(client);

        Assert.Equal(HttpStatusCode.Unauthorized,
            (await SendAsync(client, HttpMethod.Post, $"/admin/groups/{race.SessionId}/codes/watch", organiser)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest,
            (await SendAsync(client, HttpMethod.Post, $"/admin/groups/{race.SessionId}/codes/secret", Admin)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,
            (await SendAsync(client, HttpMethod.Post, $"/admin/groups/{Guid.NewGuid()}/codes/watch", Admin)).StatusCode);
    }

    // ---- helpers ---------------------------------------------------------------------------------

    private static async Task<(AdminGroupSummary Race, string OrganiserToken)> RaceAsync(
        HttpClient client, string visibility = "everyone")
    {
        var organiser = await AuthTestHelpers.RegisterAsync(client, "organiser", "OR");
        var response = await SendAsync(client, HttpMethod.Post, "/admin/groups", Admin,
            new { ownerUsername = "organiser", sessionName = "Ridge Run 50k", lengthHours = 12, visibility });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return ((await response.Content.ReadFromJsonAsync<AdminGroupSummary>())!, organiser);
    }

    private static async Task PostPositionAsync(HttpClient client, string accessToken, string sessionId, double latitude = -41.17)
    {
        var post = await LocationsApiTests.PostLocationAsync(
            client,
            new LocationUpdate(
                RunnerName: "ignored",
                SessionId: sessionId,
                Latitude: latitude,
                Longitude: 174.7762,
                Heading: 90,
                Timestamp: DateTimeOffset.UtcNow),
            accessToken);
        Assert.Equal(HttpStatusCode.OK, post.StatusCode);
    }

    /// <summary>Out on Go (a casual run) with one position, as the app does.</summary>
    private static async Task GoAsync(HttpClient client, string accessToken, double latitude)
    {
        var start = await SendAsync(client, HttpMethod.Post, "/casual/start", accessToken);
        Assert.Equal(HttpStatusCode.OK, start.StatusCode);
        await PostPositionAsync(client, accessToken, SessionStore.CasualSessionId, latitude);
    }

    private static Task<HttpResponseMessage> JoinAsync(
        HttpClient client, string accessToken, string code, string? raceNumber) =>
        SendAsync(client, HttpMethod.Post, $"/session-invites/{code}/join", accessToken,
            new { role = "runner", raceNumber });

    private static async Task<string?> ReasonAsync(HttpResponseMessage response) =>
        (await ParseAsync(response)).TryGetProperty("reason", out var reason) ? reason.GetString() : null;

    private static async Task<JsonElement> ParseAsync(HttpResponseMessage response) =>
        JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement.Clone();

    private static async Task<HttpResponseMessage> SendAsync(
        HttpClient client, HttpMethod method, string url, string accessToken, object? body = null)
    {
        using var request = AuthTestHelpers.WithUserToken(method, url, accessToken);
        if (body is not null)
            request.Content = JsonContent.Create(body);
        return await client.SendAsync(request);
    }
}
