using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Xunit;

namespace DotWatcher.Server.Tests;

// Scan and Run, step 2 (see .ai/plans/scan-and-run.md): race numbers. The organiser picks "People are shown by:
// Initials or Number" when making a group. In a number group everyone joins with the number they were given, which is
// their name in the group; crew still see each other's initials. A number is unique among current members, and the
// organiser can free one for a runner on a new phone.
public class RaceNumberTests
{
    private const string Admin = "test-token";
    private const double HereLatitude = -41.17;
    private const double HereLongitude = 174.7762;

    private static DotWatcherApiFactory GroupsFactory() =>
        new() { EnabledForAll = [Features.Crew, Features.Casual, Features.Groups, Features.CreateGroups] };

    // ---- the pure rules --------------------------------------------------------------------------

    [Theory]
    [InlineData("214", "214")]
    [InlineData("nzl 32", "NZL32")]
    [InlineData(" 7 ", "7")]
    [InlineData("A1B2C3", "A1B2C3")]
    [InlineData("1234567", null)]
    [InlineData("21-4", null)]
    [InlineData("É12", null)]
    [InlineData("   ", null)]
    [InlineData(null, null)]
    public void Numbers_AreLettersAndDigits_WithoutSpaces_InCapitals(string? value, string? expected) =>
        Assert.Equal(expected, RaceNumber.Normalize(value));

    [Theory]
    [InlineData(null, "initials")]
    [InlineData("number", "number")]
    [InlineData("something-newer", "initials")]
    public void ShownBy_ReadsOldAndUnknownRowsAsInitials(string? stored, string expected) =>
        Assert.Equal(expected, GroupShownBy.FromStored(stored));

    // ---- making a group --------------------------------------------------------------------------

    [Fact]
    public async Task AGroup_IsShownByInitials_UnlessTheOrganiserPicksNumber()
    {
        using var factory = GroupsFactory();
        using var client = factory.CreateClient();
        var alice = await AuthTestHelpers.RegisterAsync(client, "alice", "AL");
        var bob = await AuthTestHelpers.RegisterAsync(client, "bob", "BO");

        var plain = await ParseAsync(await SendAsync(client, HttpMethod.Post, "/sessions", alice, new { sessionName = "Club run" }));
        var race = await ParseAsync(await SendAsync(client, HttpMethod.Post, "/sessions", bob, new { sessionName = "Ridge Run 50k", shownBy = "Number" }));

        Assert.Equal("initials", plain.GetProperty("shownBy").GetString());
        Assert.Equal("number", race.GetProperty("shownBy").GetString());
        // The organiser has no number, and keeps their initials.
        Assert.False(race.TryGetProperty("raceNumber", out _));
        Assert.Equal("BO", race.GetProperty("displayName").GetString());
    }

    [Fact]
    public async Task AnUnknownChoice_IsRefused()
    {
        using var factory = GroupsFactory();
        using var client = factory.CreateClient();
        var alice = await AuthTestHelpers.RegisterAsync(client, "alice", "AL");

        var response = await SendAsync(client, HttpMethod.Post, "/sessions", alice, new { sessionName = "Race", shownBy = "bib" });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    // ---- joining a number group ------------------------------------------------------------------

    [Fact]
    public async Task JoiningANumberGroup_NeedsTheNumber()
    {
        using var factory = GroupsFactory();
        using var client = factory.CreateClient();
        var (race, _) = await NumberGroupAsync(client);
        var bob = await AuthTestHelpers.RegisterAsync(client, "bob", "BO");

        var response = await JoinAsync(client, bob, race.InviteCode, raceNumber: null);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("number_required", await ReasonAsync(response));
    }

    [Fact]
    public async Task TheNumber_IsTheirNameInTheGroup_AsTyped_InCapitals()
    {
        using var factory = GroupsFactory();
        using var client = factory.CreateClient();
        var (race, _) = await NumberGroupAsync(client);
        var bob = await AuthTestHelpers.RegisterAsync(client, "bob", "BO");

        var response = await JoinAsync(client, bob, race.InviteCode, raceNumber: "nzl 32", name: "Bob Smith");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var joined = await ParseAsync(response);

        Assert.Equal("NZL32", joined.GetProperty("displayName").GetString());
        Assert.Equal("NZL32", joined.GetProperty("raceNumber").GetString());
        Assert.Equal("number", joined.GetProperty("shownBy").GetString());

        var members = (await (await SendAsync(client, HttpMethod.Get, $"/admin/groups/{race.SessionId}/members", Admin))
            .Content.ReadFromJsonAsync<List<AdminGroupMember>>())!;
        var member = Assert.Single(members, m => m.RaceNumber == "NZL32");
        Assert.Equal("Bob Smith", member.Name);
    }

    [Fact]
    public async Task ANumberAnotherMemberHas_IsRefused_WhateverTheCaseOrSpaces()
    {
        using var factory = GroupsFactory();
        using var client = factory.CreateClient();
        var (race, _) = await NumberGroupAsync(client);
        var bob = await AuthTestHelpers.RegisterAsync(client, "bob", "BO");
        var cara = await AuthTestHelpers.RegisterAsync(client, "cara", "CA");
        Assert.Equal(HttpStatusCode.OK, (await JoinAsync(client, bob, race.InviteCode, raceNumber: "NZL32")).StatusCode);

        var response = await JoinAsync(client, cara, race.InviteCode, raceNumber: "nzl 32");

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("number_taken", await ReasonAsync(response));
    }

    [Fact]
    public async Task AMember_RejoiningWithoutANumber_KeepsTheirs()
    {
        using var factory = GroupsFactory();
        using var client = factory.CreateClient();
        var (race, _) = await NumberGroupAsync(client);
        var bob = await AuthTestHelpers.RegisterAsync(client, "bob", "BO");
        await JoinAsync(client, bob, race.InviteCode, raceNumber: "214");

        var again = await JoinAsync(client, bob, race.InviteCode, raceNumber: null);

        Assert.Equal(HttpStatusCode.OK, again.StatusCode);
        var joined = await ParseAsync(again);
        Assert.Equal("214", joined.GetProperty("raceNumber").GetString());
        Assert.Equal("214", joined.GetProperty("displayName").GetString());
    }

    [Fact]
    public async Task TheOrganiser_CanFreeANumber_SoTheRunnerCanJoinAgainOnANewPhone()
    {
        using var factory = GroupsFactory();
        using var client = factory.CreateClient();
        var (race, organiser) = await NumberGroupAsync(client);
        var oldPhone = await AuthTestHelpers.RegisterAsync(client, "bob", "BO");
        var newPhone = await AuthTestHelpers.RegisterAsync(client, "bob2", "BO");
        await JoinAsync(client, oldPhone, race.InviteCode, raceNumber: "214");

        // Only the organiser can free it.
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, HttpMethod.Delete, $"/sessions/{race.SessionId}/numbers/214", newPhone)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await JoinAsync(client, newPhone, race.InviteCode, raceNumber: "214")).StatusCode);

        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync(client, HttpMethod.Delete, $"/sessions/{race.SessionId}/numbers/214", organiser)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await JoinAsync(client, newPhone, race.InviteCode, raceNumber: "214")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, HttpMethod.Delete, $"/sessions/{race.SessionId}/numbers/999", organiser)).StatusCode);

        // The old phone is out of the group, with no number.
        var mine = (await (await SendAsync(client, HttpMethod.Get, "/me/sessions", oldPhone)).Content.ReadFromJsonAsync<List<SessionMembership>>())!;
        Assert.Empty(mine);
    }

    [Fact]
    public async Task AnInitialsGroup_IsAsBefore_AndIgnoresANumber()
    {
        using var factory = GroupsFactory();
        using var client = factory.CreateClient();
        var alice = await AuthTestHelpers.RegisterAsync(client, "alice", "AL");
        var bob = await AuthTestHelpers.RegisterAsync(client, "bob", "BO");
        var club = await AuthTestHelpers.CreateSessionAsync(client, alice, sessionName: "Club run");

        var response = await JoinAsync(client, bob, club.InviteCode, raceNumber: "214");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var joined = await ParseAsync(response);
        Assert.Equal("BO", joined.GetProperty("displayName").GetString());
        Assert.Equal("initials", joined.GetProperty("shownBy").GetString());
        Assert.True(!joined.TryGetProperty("raceNumber", out var number) || number.ValueKind == JsonValueKind.Null);
    }

    // ---- on the map ------------------------------------------------------------------------------

    [Fact]
    public async Task TheGroup_SeesTheNumber_ButCrewStillSeeInitials()
    {
        using var factory = GroupsFactory();
        using var client = factory.CreateClient();
        var (race, organiser) = await NumberGroupAsync(client);
        var bob = await AuthTestHelpers.RegisterAsync(client, "bob", "BO");
        var cara = await AuthTestHelpers.RegisterAsync(client, "cara", "CA");
        await JoinAsync(client, bob, race.InviteCode, raceNumber: "214");
        await JoinAsync(client, cara, race.InviteCode, raceNumber: "87");
        await MakeCrewAsync(client, bob, cara);

        await GoAsync(client, bob, HereLatitude);
        await GoAsync(client, cara, HereLatitude + 0.001);
        await GoAsync(client, organiser, HereLatitude + 0.002);

        var organiserSees = (await GetLiveAsync(client, organiser)).Participants;
        Assert.Contains("214", organiserSees);
        Assert.Contains("87", organiserSees);

        var caraSees = (await GetLiveAsync(client, cara)).Participants;
        Assert.Contains("BO", caraSees);
        Assert.DoesNotContain("214", caraSees);
    }

    [Fact]
    public async Task ANumberGroupsDots_CarryTheRaceNumber_ForTheMapsTags_ButCrewDotsDont()
    {
        using var factory = GroupsFactory();
        using var client = factory.CreateClient();
        var (race, organiser) = await NumberGroupAsync(client);
        var bob = await AuthTestHelpers.RegisterAsync(client, "bob", "BO");
        var cara = await AuthTestHelpers.RegisterAsync(client, "cara", "CA");
        await JoinAsync(client, bob, race.InviteCode, raceNumber: "214");
        await JoinAsync(client, cara, race.InviteCode, raceNumber: "87");
        await MakeCrewAsync(client, bob, cara);

        await GoAsync(client, bob, HereLatitude);
        await GoAsync(client, cara, HereLatitude + 0.001);
        await GoAsync(client, organiser, HereLatitude + 0.002);

        var organiserSees = (await GetLiveAsync(client, organiser)).Positions.SelectMany(p => p).ToList();
        Assert.Equal("214", Assert.Single(organiserSees, p => p.RunnerName == "214").RaceNumber);
        Assert.Equal("87", Assert.Single(organiserSees, p => p.RunnerName == "87").RaceNumber);

        // Crew see initials, so no tag; the organiser has no number, so they're an initials dot to everyone.
        var caraSees = (await GetLiveAsync(client, cara)).Positions.SelectMany(p => p).ToList();
        Assert.Null(Assert.Single(caraSees, p => p.RunnerName == "BO").RaceNumber);
        Assert.Null(Assert.Single(caraSees, p => p.RunnerName == "OR").RaceNumber);
    }

    [Fact]
    public async Task ANumberGroup_NeverSendsTheGroupAMembersInitials()
    {
        using var factory = GroupsFactory();
        using var client = factory.CreateClient();
        var (race, organiser) = await NumberGroupAsync(client);
        var bob = await AuthTestHelpers.RegisterAsync(client, "bob", "BO");
        await JoinAsync(client, bob, race.InviteCode, raceNumber: "1032");

        await GoAsync(client, bob, HereLatitude);
        await GoAsync(client, organiser, HereLatitude + 0.001);

        var json = await (await SendAsync(client, HttpMethod.Get, "/casual/live", organiser)).Content.ReadAsStringAsync();
        var bobSeen = Assert.Single((await GetLiveAsync(client, organiser)).Positions.SelectMany(p => p), p => p.RunnerName == "1032");
        Assert.Equal("1032", bobSeen.DisplayName);
        Assert.DoesNotContain("\"BO\"", json);
    }

    // ---- guests ----------------------------------------------------------------------------------

    [Fact]
    public async Task AGuest_JoinsANumberGroup_WithTheirNumber_AndNoInitials()
    {
        using var factory = GroupsFactory();
        using var client = factory.CreateClient();
        var (race, _) = await NumberGroupAsync(client);
        await SendAsync(client, HttpMethod.Patch, $"/admin/groups/{race.SessionId}", Admin, new { allowGuests = true });
        await SendAsync(client, HttpMethod.Put, $"/admin/features/{Features.GuestJoin}", Admin, new { enabled = true });

        var missing = await client.PostAsJsonAsync("/auth/guest", new { inviteCode = race.InviteCode, initials = "JT", requestId = $"tap-{Guid.NewGuid():N}" });
        Assert.Equal(HttpStatusCode.BadRequest, missing.StatusCode);
        Assert.Equal("number_required", await ReasonAsync(missing));

        var response = await client.PostAsJsonAsync("/auth/guest", new { inviteCode = race.InviteCode, raceNumber = "nzl32", requestId = $"tap-{Guid.NewGuid():N}" });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var root = await ParseAsync(response);
        Assert.Equal("NZL32", root.GetProperty("session").GetProperty("raceNumber").GetString());
        Assert.Equal("NZL32", root.GetProperty("session").GetProperty("displayName").GetString());

        var taken = await client.PostAsJsonAsync("/auth/guest", new { inviteCode = race.InviteCode, raceNumber = "NZL32", requestId = $"tap-{Guid.NewGuid():N}" });
        Assert.Equal(HttpStatusCode.Conflict, taken.StatusCode);
    }

    [Fact]
    public async Task TheAdminPage_SeesHowAGroupShowsPeople()
    {
        using var factory = GroupsFactory();
        using var client = factory.CreateClient();
        var (race, _) = await NumberGroupAsync(client);

        var groups = (await (await SendAsync(client, HttpMethod.Get, "/admin/groups", Admin))
            .Content.ReadFromJsonAsync<List<AdminGroupSummary>>())!;

        Assert.Equal("number", Assert.Single(groups, g => g.SessionId == race.SessionId).ShownBy);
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

    private static Task<HttpResponseMessage> JoinAsync(
        HttpClient client, string accessToken, string inviteCode, string? raceNumber, string? name = null) =>
        SendAsync(client, HttpMethod.Post, $"/session-invites/{inviteCode}/join", accessToken,
            new { role = "runner", raceNumber, name });

    private static async Task MakeCrewAsync(HttpClient client, string ownerToken, string redeemerToken)
    {
        var code = (await (await SendAsync(client, HttpMethod.Post, "/me/crew/codes", ownerToken)).Content.ReadFromJsonAsync<CrewCode>())!;
        var redeem = await SendAsync(client, HttpMethod.Post, $"/me/crew/codes/{code.Code}/redeem", redeemerToken);
        Assert.Equal(HttpStatusCode.OK, redeem.StatusCode);
    }

    private static async Task GoAsync(HttpClient client, string accessToken, double latitude)
    {
        var start = await SendAsync(client, HttpMethod.Post, "/casual/start", accessToken);
        Assert.Equal(HttpStatusCode.OK, start.StatusCode);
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
