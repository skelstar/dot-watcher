using System.Net;
using System.Net.Http.Json;
using Xunit;

namespace DotWatcher.Server.Tests;

// Groups, step 1 (see .ai/plans/go-and-groups.md): with the "groups" feature, people who share an
// active named session see each other by name in casual, as crew do, at any distance.
public class GroupsCasualTests
{
    private const double HereLatitude = -41.17;
    private const double HereLongitude = 174.7762;
    // About 55 km north: far outside the 5 km nearby radius, so only a name can make them visible.
    private const double FarLatitude = -40.67;

    private static readonly DateTimeOffset Created = new(2026, 11, 22, 8, 0, 0, TimeSpan.Zero);

    private static DotWatcherApiFactory GroupsFactory() =>
        new() { EnabledForAll = [Features.Crew, Features.Casual, Features.Groups, Features.CreateGroups] };

    // ---- the pure rule ---------------------------------------------------------------------------

    [Fact]
    public void IsGroupActive_WithinItsEventLength() =>
        Assert.True(SessionStore.IsGroupActive(Created, 4, Created.AddHours(3.9)));

    [Fact]
    public void IsGroupActive_EndsAtItsEventLength()
    {
        Assert.False(SessionStore.IsGroupActive(Created, 4, Created.AddHours(4)));
        Assert.False(SessionStore.IsGroupActive(Created, 4, Created.AddHours(5)));
    }

    [Fact]
    public void IsGroupActive_WithNoLengthSet_LastsTwentyFourHours()
    {
        Assert.True(SessionStore.IsGroupActive(Created, null, Created.AddHours(23.9)));
        Assert.False(SessionStore.IsGroupActive(Created, null, Created.AddHours(24)));
    }

    // ---- through the API -------------------------------------------------------------------------

    [Fact]
    public async Task GroupMembers_SeeEachOtherByTheirGroupName_AtAnyDistance()
    {
        using var factory = GroupsFactory();
        using var client = factory.CreateClient();
        var (alice, bob, _) = await GroupOfTwoAsync(client);
        await GoAsync(client, bob.AccessToken, FarLatitude);
        await GoAsync(client, alice.AccessToken, HereLatitude);

        var aliceSees = await GetLiveAsync(client, alice.AccessToken);
        var bobSees = await GetLiveAsync(client, bob.AccessToken);

        Assert.Contains("Bobby", aliceSees.Participants);
        Assert.Contains("Ali", bobSees.Participants);
        Assert.Empty(aliceSees.Nearby);
    }

    [Fact]
    public async Task GroupMembers_AreMarkedInGroup_AndTheViewerIsNot()
    {
        using var factory = GroupsFactory();
        using var client = factory.CreateClient();
        var (alice, bob, _) = await GroupOfTwoAsync(client);
        await GoAsync(client, bob.AccessToken, FarLatitude);
        await GoAsync(client, alice.AccessToken, HereLatitude);

        var positions = (await GetLiveAsync(client, alice.AccessToken)).Positions.Select(p => p[0]).ToList();

        Assert.True(Assert.Single(positions, p => p.RunnerName == "Bobby").InGroup);
        Assert.False(Assert.Single(positions, p => p.IsSelf).InGroup);
    }

    [Fact]
    public async Task MemberWhoLeft_IsNoLongerNamed_EitherWay()
    {
        using var factory = GroupsFactory();
        using var client = factory.CreateClient();
        var (alice, bob, session) = await GroupOfTwoAsync(client);
        await GoAsync(client, alice.AccessToken, HereLatitude);
        await GoAsync(client, bob.AccessToken, FarLatitude);

        var leave = await SendAsync(client, HttpMethod.Delete, $"/me/sessions/{session.SessionId}/membership", bob.AccessToken);
        Assert.Equal(HttpStatusCode.NoContent, leave.StatusCode);

        Assert.DoesNotContain("Bobby", (await GetLiveAsync(client, alice.AccessToken)).Participants);
        Assert.DoesNotContain("Ali", (await GetLiveAsync(client, bob.AccessToken)).Participants);
    }

    [Fact]
    public async Task EndedSession_NoLongerCounts()
    {
        using var factory = GroupsFactory();
        using var client = factory.CreateClient();
        var (alice, bob, session) = await GroupOfTwoAsync(client);
        await GoAsync(client, bob.AccessToken, FarLatitude);

        var end = await SendAsync(client, HttpMethod.Post, $"/sessions/{session.SessionId}/end", alice.AccessToken);
        Assert.True(end.IsSuccessStatusCode);

        Assert.Empty((await GetLiveAsync(client, alice.AccessToken)).Participants);
    }

    [Fact]
    public async Task GroupMembers_CarryTheirUserId_SoTheyCanBeBlocked_AndTheViewerDoesNot()
    {
        using var factory = GroupsFactory();
        using var client = factory.CreateClient();
        var (alice, bob, _) = await GroupOfTwoAsync(client);
        await GoAsync(client, bob.AccessToken, FarLatitude);
        await GoAsync(client, alice.AccessToken, HereLatitude);

        var positions = (await GetLiveAsync(client, alice.AccessToken)).Positions.Select(p => p[0]).ToList();

        Assert.Equal(bob.User.UserId, Assert.Single(positions, p => p.RunnerName == "Bobby").UserId);
        Assert.Null(Assert.Single(positions, p => p.IsSelf).UserId);
    }

    [Fact]
    public async Task GroupDeletedByAnAdmin_NoLongerNamesItsMembers()
    {
        using var factory = GroupsFactory();
        using var client = factory.CreateClient();
        var (alice, bob, session) = await GroupOfTwoAsync(client);
        await GoAsync(client, alice.AccessToken, HereLatitude);
        await GoAsync(client, bob.AccessToken, FarLatitude);
        Assert.Contains("Bobby", (await GetLiveAsync(client, alice.AccessToken)).Participants);

        using (var delete = new HttpRequestMessage(HttpMethod.Delete, $"/admin/sessions/{session.SessionId}"))
        {
            delete.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", "test-token");
            Assert.Equal(HttpStatusCode.NoContent, (await client.SendAsync(delete)).StatusCode);
        }

        Assert.DoesNotContain("Bobby", (await GetLiveAsync(client, alice.AccessToken)).Participants);
        Assert.DoesNotContain("Ali", (await GetLiveAsync(client, bob.AccessToken)).Participants);
        var memberships = await SendAsync(client, HttpMethod.Get, "/me/sessions", bob.AccessToken);
        Assert.Equal(HttpStatusCode.OK, memberships.StatusCode);
        Assert.DoesNotContain(session.SessionId, await memberships.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task BlockedMember_IsNeverNamed()
    {
        using var factory = GroupsFactory();
        using var client = factory.CreateClient();
        var (alice, bob, _) = await GroupOfTwoAsync(client);
        await GoAsync(client, bob.AccessToken, FarLatitude);

        var block = await SendAsync(client, HttpMethod.Post, $"/me/blocks/{bob.User.UserId}", alice.AccessToken);
        Assert.True(block.IsSuccessStatusCode);

        Assert.Empty((await GetLiveAsync(client, alice.AccessToken)).Participants);
    }

    [Fact]
    public async Task MyCrewSwitchedOff_DoesNotHideGroupMembers()
    {
        using var factory = GroupsFactory();
        using var client = factory.CreateClient();
        var (alice, bob, _) = await GroupOfTwoAsync(client);
        await GoAsync(client, bob.AccessToken, FarLatitude);
        // Either side switching "My crew" off: the group still names them (joining is the consent).
        foreach (var token in new[] { bob.AccessToken, alice.AccessToken })
        {
            var settings = await SendAsync(client, HttpMethod.Put, "/me/casual/settings", token, new { visibleToCrew = false });
            Assert.Equal(HttpStatusCode.OK, settings.StatusCode);
        }

        var live = await GetLiveAsync(client, alice.AccessToken);
        Assert.Equal(new[] { "Bobby" }, live.Participants);
        Assert.True(live.Positions.Single()[0].InGroup);
    }

    [Fact]
    public async Task CrewInTheSameGroup_WithMyCrewOff_StillShowUnderTheirGroupName()
    {
        using var factory = GroupsFactory();
        using var client = factory.CreateClient();
        var (alice, bob, _) = await GroupOfTwoAsync(client);
        var code = await CrewApiTests.CreateCodeAsync(client, alice.AccessToken);
        var redeem = await SendAsync(client, HttpMethod.Post, $"/me/crew/codes/{code.Code}/redeem", bob.AccessToken);
        Assert.Equal(HttpStatusCode.OK, redeem.StatusCode);
        await GoAsync(client, bob.AccessToken, FarLatitude);
        var settings = await SendAsync(client, HttpMethod.Put, "/me/casual/settings", bob.AccessToken, new { visibleToCrew = false });
        Assert.Equal(HttpStatusCode.OK, settings.StatusCode);

        Assert.Equal(new[] { "Bobby" }, (await GetLiveAsync(client, alice.AccessToken)).Participants);
    }

    [Fact]
    public async Task CrewInTheSameGroup_KeepTheirCrewLabel()
    {
        using var factory = GroupsFactory();
        using var client = factory.CreateClient();
        var (alice, bob, _) = await GroupOfTwoAsync(client);
        var code = await CrewApiTests.CreateCodeAsync(client, alice.AccessToken);
        var redeem = await SendAsync(client, HttpMethod.Post, $"/me/crew/codes/{code.Code}/redeem", bob.AccessToken);
        Assert.Equal(HttpStatusCode.OK, redeem.StatusCode);
        await GoAsync(client, bob.AccessToken, FarLatitude);

        var live = await GetLiveAsync(client, alice.AccessToken);

        // Bob's crew label is his account's display name ("BO"), not the name he uses in the group.
        Assert.Equal(new[] { "BO" }, live.Participants);
        // Crew first: drawn in their full colour, not as a group member.
        Assert.False(live.Positions.Single()[0].InGroup);
    }

    // ---- helpers ---------------------------------------------------------------------------------

    // Alice creates a named session as "Ali"; Bob joins it as a runner called "Bobby". They aren't crew.
    private static async Task<(AuthResponse Alice, AuthResponse Bob, SessionMembership Session)> GroupOfTwoAsync(HttpClient client)
    {
        var alice = await AuthTestHelpers.RegisterWithResponseAsync(client, "alice", "AL");
        var bob = await AuthTestHelpers.RegisterWithResponseAsync(client, "bob", "BO");
        var session = await AuthTestHelpers.CreateSessionAsync(client, alice.AccessToken, displayName: "Ali");
        var joined = await AuthTestHelpers.JoinSessionAsync(client, bob.AccessToken, session.InviteCode, role: "runner", displayName: "Bobby");
        Assert.Equal(session.SessionId, joined.SessionId);
        return (alice, bob, session);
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

    private static async Task<HttpResponseMessage> SendAsync(
        HttpClient client, HttpMethod method, string url, string accessToken, object? body = null)
    {
        using var request = AuthTestHelpers.WithUserToken(method, url, accessToken);
        if (body is not null)
            request.Content = JsonContent.Create(body);
        return await client.SendAsync(request);
    }
}
