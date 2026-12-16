using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Xunit;

namespace DotWatcher.Server.Tests;

// Scan and Run, step 1 (see .ai/plans/scan-and-run.md): joining a group without an account. POST /auth/guest makes a
// guest account and joins the group in one step, only for groups an admin marked as taking guests, and only while
// the guest-join switch is on. A guest sees only their group and is never shown to anyone outside it.
public class GuestJoinTests
{
    private const string Admin = "test-token";
    private const double HereLatitude = -41.17;
    private const double HereLongitude = 174.7762;

    private static DotWatcherApiFactory GroupsFactory() =>
        new() { EnabledForAll = [Features.Crew, Features.Casual, Features.Groups, Features.CreateGroups] };

    // ---- the pure rules --------------------------------------------------------------------------

    [Theory]
    [InlineData("jt", "JT")]
    [InlineData(" k ", "K")]
    [InlineData("ÉA", "ÉA")]
    [InlineData("", null)]
    [InlineData("ABC", null)]
    [InlineData("J1", null)]
    [InlineData(null, null)]
    public void Initials_AreOneOrTwoLetters_InCapitals(string? value, string? expected) =>
        Assert.Equal(expected, Controllers.AuthController.NormalizeGuestInitials(value));

    [Fact]
    public void Limiter_CountsByAddressAndByGroup_AndReopensAfterAnHour()
    {
        var clock = new ManualTimeProvider();
        var limiter = new GuestJoinLimiter(clock);

        for (var i = 0; i < GuestJoinLimiter.PerAddressPerHour; i++)
            Assert.True(limiter.TryAccept("10.0.0.1", $"group-{i % 2}"));

        Assert.False(limiter.TryAccept("10.0.0.1", "group-new"));
        Assert.True(limiter.TryAccept("10.0.0.2", "group-new"));

        clock.Advance(TimeSpan.FromHours(1));
        Assert.True(limiter.TryAccept("10.0.0.1", "group-new"));
    }

    [Fact]
    public void Limiter_CapsOneGroup_WhateverTheAddress()
    {
        var limiter = new GuestJoinLimiter(new ManualTimeProvider());

        for (var i = 0; i < GuestJoinLimiter.PerGroupPerHour; i++)
            Assert.True(limiter.TryAccept($"10.0.{i / 250}.{i % 250}", "race"));

        Assert.False(limiter.TryAccept("10.9.9.9", "race"));
        Assert.True(limiter.TryAccept("10.9.9.9", "other"));
    }

    // ---- the switch and the group ----------------------------------------------------------------

    [Fact]
    public async Task GuestJoin_IsOffUntilAnAdminSwitchesItOn()
    {
        using var factory = GroupsFactory();
        using var client = factory.CreateClient();
        var group = await GuestGroupAsync(client, switchOn: false);

        var response = await GuestJoinAsync(client, group.InviteCode);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal("guest_join_off", await ReasonAsync(response));
    }

    [Fact]
    public async Task AGroupNotMarkedForGuests_RefusesThem()
    {
        using var factory = GroupsFactory();
        using var client = factory.CreateClient();
        var group = await GuestGroupAsync(client, allowGuests: false);

        var response = await GuestJoinAsync(client, group.InviteCode);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal("guests_not_allowed", await ReasonAsync(response));
    }

    [Fact]
    public async Task WrongCode_IsNotFound_AndAnEndedGroup_IsGone()
    {
        using var factory = GroupsFactory();
        using var client = factory.CreateClient();
        var group = await GuestGroupAsync(client);

        Assert.Equal(HttpStatusCode.NotFound, (await GuestJoinAsync(client, "NOPE99")).StatusCode);

        var end = await SendAsync(client, HttpMethod.Post, $"/admin/groups/{group.SessionId}/end", Admin);
        Assert.Equal(HttpStatusCode.NoContent, end.StatusCode);
        Assert.Equal(HttpStatusCode.Gone, (await GuestJoinAsync(client, group.InviteCode)).StatusCode);
    }

    [Theory]
    [InlineData("ABC", "guest-request-0001")]
    [InlineData("JT", "short")]
    [InlineData("JT", "has spaces in it, not allowed")]
    public async Task BadInitialsOrRequestId_AreRefused(string initials, string requestId)
    {
        using var factory = GroupsFactory();
        using var client = factory.CreateClient();
        var group = await GuestGroupAsync(client);

        var response = await GuestJoinAsync(client, group.InviteCode, initials, requestId);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task TheAdminPage_SeesWhetherAGroupTakesGuests_AndSoDoesThePublicInvite()
    {
        using var factory = GroupsFactory();
        using var client = factory.CreateClient();
        var group = await GuestGroupAsync(client);

        var admin = await SendAsync(client, HttpMethod.Get, "/admin/groups", Admin);
        var groups = (await admin.Content.ReadFromJsonAsync<List<AdminGroupSummary>>())!;
        Assert.True(Assert.Single(groups, g => g.SessionId == group.SessionId).AllowGuests);

        var info = (await client.GetFromJsonAsync<SessionInfo>($"/session-invites/{group.InviteCode}"))!;
        Assert.True(info.AllowGuests);
        Assert.False(info.Ended);
    }

    // ---- joining ---------------------------------------------------------------------------------

    [Fact]
    public async Task AGuest_JoinsAsARunner_UnderTheirInitials_AndGetsAToken()
    {
        using var factory = GroupsFactory();
        using var client = factory.CreateClient();
        var group = await GuestGroupAsync(client);

        var response = await GuestJoinAsync(client, group.InviteCode, initials: "jt");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var root = await ParseAsync(response);

        var user = root.GetProperty("user");
        Assert.True(user.GetProperty("isGuest").GetBoolean());
        Assert.Equal("JT", user.GetProperty("displayName").GetString());
        // Never the initials (or anything else they typed) in the username.
        Assert.StartsWith("guest-", user.GetProperty("username").GetString());

        var session = root.GetProperty("session");
        Assert.Equal(group.SessionId, session.GetProperty("sessionId").GetString());
        Assert.Equal("runner", session.GetProperty("role").GetString());
        Assert.Equal("JT", session.GetProperty("displayName").GetString());

        var token = root.GetProperty("accessToken").GetString()!;
        var mine = await SendAsync(client, HttpMethod.Get, "/me/sessions", token);
        var sessions = (await mine.Content.ReadFromJsonAsync<List<SessionMembership>>())!;
        Assert.Equal(group.SessionId, Assert.Single(sessions).SessionId);

        var me = await ParseAsync(await SendAsync(client, HttpMethod.Get, "/me", token));
        Assert.True(me.GetProperty("isGuest").GetBoolean());
    }

    [Fact]
    public async Task ASignedInAccount_IsNotMarkedAsAGuest()
    {
        using var factory = GroupsFactory();
        using var client = factory.CreateClient();
        var token = await AuthTestHelpers.RegisterAsync(client, "alice", "AL");

        var me = await ParseAsync(await SendAsync(client, HttpMethod.Get, "/me", token));

        Assert.False(me.TryGetProperty("isGuest", out _));
    }

    [Fact]
    public async Task ARetryOfTheSameTap_GetsTheSameAccount()
    {
        using var factory = GroupsFactory();
        using var client = factory.CreateClient();
        var group = await GuestGroupAsync(client);

        var first = await ParseAsync(await GuestJoinAsync(client, group.InviteCode, requestId: "tap-0123456789abcdef"));
        var again = await ParseAsync(await GuestJoinAsync(client, group.InviteCode, requestId: "tap-0123456789abcdef"));
        var other = await ParseAsync(await GuestJoinAsync(client, group.InviteCode, requestId: "tap-fedcba9876543210"));

        var firstId = first.GetProperty("user").GetProperty("userId").GetString();
        Assert.Equal(firstId, again.GetProperty("user").GetProperty("userId").GetString());
        Assert.NotEqual(firstId, other.GetProperty("user").GetProperty("userId").GetString());

        var members = await SendAsync(client, HttpMethod.Get, $"/admin/groups/{group.SessionId}/members", Admin);
        // The organiser and two guests.
        Assert.Equal(3, (await members.Content.ReadFromJsonAsync<List<AdminGroupMember>>())!.Count);
    }

    [Fact]
    public async Task AGuest_CantSignInWithAPassword()
    {
        using var factory = GroupsFactory();
        using var client = factory.CreateClient();
        var group = await GuestGroupAsync(client);
        var guest = await ParseAsync(await GuestJoinAsync(client, group.InviteCode));
        var username = guest.GetProperty("user").GetProperty("username").GetString();

        var login = await client.PostAsJsonAsync("/auth/login", new { username, password = "" });
        var guessed = await client.PostAsJsonAsync("/auth/login", new { username, password = "anything-at-all" });

        Assert.Equal(HttpStatusCode.Unauthorized, login.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, guessed.StatusCode);
    }

    [Fact]
    public async Task AGuest_CanDeleteTheirAccount()
    {
        using var factory = GroupsFactory();
        using var client = factory.CreateClient();
        var group = await GuestGroupAsync(client);
        var token = await GuestTokenAsync(client, group.InviteCode);

        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync(client, HttpMethod.Delete, "/me", token)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await SendAsync(client, HttpMethod.Get, "/me", token)).StatusCode);
    }

    // ---- what a guest can't do -------------------------------------------------------------------

    [Fact]
    public async Task AGuest_CantMakeAGroup_OrUseCrew()
    {
        using var factory = GroupsFactory();
        using var client = factory.CreateClient();
        var group = await GuestGroupAsync(client);
        var token = await GuestTokenAsync(client, group.InviteCode);

        var create = await SendAsync(client, HttpMethod.Post, "/sessions", token, new { sessionName = "Mine" });
        Assert.Equal(HttpStatusCode.Forbidden, create.StatusCode);
        Assert.Equal("guest", await ReasonAsync(create));

        Assert.Equal(HttpStatusCode.Forbidden, (await SendAsync(client, HttpMethod.Get, "/me/crew", token)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await SendAsync(client, HttpMethod.Post, "/me/crew/codes", token)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await SendAsync(client, HttpMethod.Post, "/me/crew/finding", token,
            new { latitude = HereLatitude, longitude = HereLongitude })).StatusCode);
    }

    [Fact]
    public async Task AGuest_CantJoinAGroupThatNeedsAnAccount_OrOneNearby()
    {
        using var factory = GroupsFactory();
        using var client = factory.CreateClient();
        var group = await GuestGroupAsync(client);
        var token = await GuestTokenAsync(client, group.InviteCode);
        var bob = await AuthTestHelpers.RegisterAsync(client, "bob", "BO");
        var club = await AuthTestHelpers.CreateSessionAsync(client, bob, sessionName: "Club run");

        var byCode = await SendAsync(client, HttpMethod.Post, $"/session-invites/{club.InviteCode}/join", token, new { role = "runner" });
        Assert.Equal(HttpStatusCode.Forbidden, byCode.StatusCode);

        var nearby = await SendAsync(client, HttpMethod.Post, $"/nearby/sessions/{club.SessionId}/join", token,
            new { latitude = HereLatitude, longitude = HereLongitude, accuracy = 10 });
        Assert.Equal(HttpStatusCode.NotFound, nearby.StatusCode);
    }

    [Fact]
    public async Task AGuest_CantBeShownToPeopleNearby()
    {
        using var factory = GroupsFactory();
        using var client = factory.CreateClient();
        var group = await GuestGroupAsync(client);
        var token = await GuestTokenAsync(client, group.InviteCode);

        var on = await SendAsync(client, HttpMethod.Put, "/me/casual/settings", token, new { visibleToNonCrew = true });

        Assert.Equal(HttpStatusCode.Forbidden, on.StatusCode);
    }

    // ---- who sees a guest, and whom a guest sees --------------------------------------------------

    [Fact]
    public async Task TheGroup_SeesAGuest_ButAStrangerNearbyDoesnt_AndTheGuestSeesNoStrangers()
    {
        using var factory = GroupsFactory();
        using var client = factory.CreateClient();
        var (group, organiser) = await GuestGroupWithOrganiserAsync(client);
        var guest = await GuestTokenAsync(client, group.InviteCode, initials: "JT");
        var stranger = await AuthTestHelpers.RegisterAsync(client, "stranger", "ST");
        await SendAsync(client, HttpMethod.Put, "/me/casual/settings", stranger, new { visibleToNonCrew = true, hideStartArea = false });

        await GoAsync(client, guest, HereLatitude);
        await GoAsync(client, stranger, HereLatitude + 0.001);
        await GoAsync(client, organiser, HereLatitude + 0.002);

        var organiserSees = await GetLiveAsync(client, organiser);
        Assert.Contains("JT", organiserSees.Participants);

        var strangerSees = await GetLiveAsync(client, stranger);
        Assert.DoesNotContain("JT", strangerSees.Participants);
        Assert.Empty(strangerSees.Nearby);

        var guestSees = await GetLiveAsync(client, guest);
        Assert.Empty(guestSees.Nearby);
        Assert.DoesNotContain("ST", guestSees.Participants);
    }

    // ---- helpers ---------------------------------------------------------------------------------

    // An organiser's group, marked by an admin as taking guests, with the guest-join switch on (unless told otherwise).
    private static async Task<SessionMembership> GuestGroupAsync(HttpClient client, bool switchOn = true, bool allowGuests = true) =>
        (await GuestGroupWithOrganiserAsync(client, switchOn, allowGuests)).Group;

    private static async Task<(SessionMembership Group, string OrganiserToken)> GuestGroupWithOrganiserAsync(
        HttpClient client, bool switchOn = true, bool allowGuests = true)
    {
        var organiser = await AuthTestHelpers.RegisterAsync(client, "organiser", "OR");
        var group = await AuthTestHelpers.CreateSessionAsync(client, organiser, sessionName: "Ridge Run 50k", maxLengthHours: 12);

        if (allowGuests)
        {
            var mark = await SendAsync(client, HttpMethod.Patch, $"/admin/groups/{group.SessionId}", Admin, new { allowGuests = true });
            Assert.Equal(HttpStatusCode.OK, mark.StatusCode);
        }

        if (switchOn)
        {
            var on = await SendAsync(client, HttpMethod.Put, $"/admin/features/{Features.GuestJoin}", Admin, new { enabled = true });
            Assert.Equal(HttpStatusCode.OK, on.StatusCode);
        }

        return (group, organiser);
    }

    private static Task<HttpResponseMessage> GuestJoinAsync(
        HttpClient client, string inviteCode, string initials = "JT", string? requestId = null) =>
        client.PostAsJsonAsync("/auth/guest", new
        {
            inviteCode,
            initials,
            requestId = requestId ?? $"tap-{Guid.NewGuid():N}",
        });

    private static async Task<string> GuestTokenAsync(HttpClient client, string inviteCode, string initials = "JT")
    {
        var response = await GuestJoinAsync(client, inviteCode, initials);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await ParseAsync(response)).GetProperty("accessToken").GetString()!;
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

    private sealed class ManualTimeProvider : TimeProvider
    {
        private DateTimeOffset _now = new(2026, 12, 15, 9, 0, 0, TimeSpan.Zero);

        public override DateTimeOffset GetUtcNow() => _now;

        public void Advance(TimeSpan by) => _now += by;
    }
}
