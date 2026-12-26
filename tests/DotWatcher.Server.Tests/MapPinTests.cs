using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Xunit;

namespace DotWatcher.Server.Tests;

// Message pins on the map: in a named session (everyone in it sees them; the author or owner deletes)
// and on a casual run (a group's are its own; otherwise the runner, crew and watch links see them; gone once the runner, their crew and
// groups have all stopped tracking for 30 minutes).
// See .ai/plans/session-map-pins.md.
public class MapPinTests
{
    private const double Lat = -41.17;
    private const double Lon = 174.7762;

    // Pins are a per-account feature ("map-pins"), off until granted; these tests grant it to everyone they register.
    private static async Task<AuthResponse> RegisterWithPinsAsync(HttpClient client, string username, string displayName)
    {
        var account = await AuthTestHelpers.RegisterWithResponseAsync(client, username, displayName);
        await GrantPinsAsync(client, account.User.UserId);
        return account;
    }

    private static async Task GrantPinsAsync(HttpClient client, string userId)
    {
        using var grant = new HttpRequestMessage(HttpMethod.Put, $"/admin/users/{userId}/features");
        grant.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", "test-token");
        grant.Content = JsonContent.Create(new { features = new[] { Features.MapPins } });
        Assert.Equal(HttpStatusCode.OK, (await client.SendAsync(grant)).StatusCode);
    }

    // ---- Named sessions ------------------------------------------------------------------------

    [Fact]
    public async Task SessionPin_IsSeenByEveryoneInTheSession_LabelledWithTheAuthorsName()
    {
        using var factory = new DotWatcherApiFactory();
        using var client = factory.CreateClient();
        var owner = await RegisterWithPinsAsync(client, "owner", "OW");
        var runner = await RegisterWithPinsAsync(client, "runner", "RU");
        var viewer = await RegisterWithPinsAsync(client, "viewer", "VI");
        var session = await AuthTestHelpers.CreateSessionAsync(client, owner.AccessToken);
        await AuthTestHelpers.JoinSessionAsync(client, runner.AccessToken, session.InviteCode, role: "runner");
        await AuthTestHelpers.JoinSessionAsync(client, viewer.AccessToken, session.InviteCode);

        var created = await CreateSessionPinAsync(client, session.SessionId, runner.AccessToken, "Water here");
        Assert.Equal(HttpStatusCode.OK, created.StatusCode);
        var pin = (await created.Content.ReadFromJsonAsync<MapMessagePin>())!;
        Assert.Equal("Water here", pin.Message);
        Assert.True(pin.IsMine);

        var seen = Assert.Single(await GetSessionPinsAsync(client, session.SessionId, viewer.AccessToken));
        Assert.Equal(pin.Id, seen.Id);
        Assert.Equal(pin.Author, seen.Author);
        Assert.False(seen.IsMine);
        Assert.False(seen.CanDelete);

        var ownerSees = Assert.Single(await GetSessionPinsAsync(client, session.SessionId, owner.AccessToken));
        Assert.True(ownerSees.CanDelete);
    }

    [Fact]
    public async Task SessionPin_ViewersCantDropOne_AndOutsidersCantSeeThem()
    {
        using var factory = new DotWatcherApiFactory();
        using var client = factory.CreateClient();
        var owner = await RegisterWithPinsAsync(client, "owner", "OW");
        var viewer = await RegisterWithPinsAsync(client, "viewer", "VI");
        var outsider = await RegisterWithPinsAsync(client, "outsider", "OU");
        var session = await AuthTestHelpers.CreateSessionAsync(client, owner.AccessToken);
        await AuthTestHelpers.JoinSessionAsync(client, viewer.AccessToken, session.InviteCode);

        Assert.Equal(HttpStatusCode.Forbidden,
            (await CreateSessionPinAsync(client, session.SessionId, viewer.AccessToken, "Hi")).StatusCode);

        using var request = AuthTestHelpers.WithUserToken(HttpMethod.Get, $"/sessions/{session.SessionId}/pins", outsider.AccessToken);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.SendAsync(request)).StatusCode);
    }

    [Theory]
    [InlineData("   ")]
    [InlineData(null)]
    public async Task SessionPin_WithNoMessage_IsRejected(string? message)
    {
        using var factory = new DotWatcherApiFactory();
        using var client = factory.CreateClient();
        var owner = await RegisterWithPinsAsync(client, "owner", "OW");
        var session = await AuthTestHelpers.CreateSessionAsync(client, owner.AccessToken);

        var response = await CreateSessionPinAsync(client, session.SessionId, owner.AccessToken, message);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task SessionPin_TooLongOrOffTheMap_IsRejected()
    {
        using var factory = new DotWatcherApiFactory();
        using var client = factory.CreateClient();
        var owner = await RegisterWithPinsAsync(client, "owner", "OW");
        var session = await AuthTestHelpers.CreateSessionAsync(client, owner.AccessToken);

        Assert.Equal(HttpStatusCode.BadRequest,
            (await CreateSessionPinAsync(client, session.SessionId, owner.AccessToken, new string('a', MapPinRules.MaxMessageLength + 1))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest,
            (await CreateSessionPinAsync(client, session.SessionId, owner.AccessToken, "Hi", latitude: 91)).StatusCode);
        Assert.Equal(HttpStatusCode.OK,
            (await CreateSessionPinAsync(client, session.SessionId, owner.AccessToken, new string('a', MapPinRules.MaxMessageLength))).StatusCode);
    }

    [Fact]
    public async Task SessionPin_OnlyTheAuthorOrOwnerCanDeleteIt()
    {
        using var factory = new DotWatcherApiFactory();
        using var client = factory.CreateClient();
        var owner = await RegisterWithPinsAsync(client, "owner", "OW");
        var alice = await RegisterWithPinsAsync(client, "alice", "AL");
        var bob = await RegisterWithPinsAsync(client, "bob", "BO");
        var session = await AuthTestHelpers.CreateSessionAsync(client, owner.AccessToken);
        await AuthTestHelpers.JoinSessionAsync(client, alice.AccessToken, session.InviteCode, role: "runner");
        await AuthTestHelpers.JoinSessionAsync(client, bob.AccessToken, session.InviteCode, role: "runner");
        var first = await ReadPinAsync(await CreateSessionPinAsync(client, session.SessionId, alice.AccessToken, "One"));
        var second = await ReadPinAsync(await CreateSessionPinAsync(client, session.SessionId, bob.AccessToken, "Two"));

        Assert.Equal(HttpStatusCode.Forbidden, await DeleteAsync(client, $"/sessions/{session.SessionId}/pins/{first.Id}", bob.AccessToken));
        Assert.Equal(HttpStatusCode.NoContent, await DeleteAsync(client, $"/sessions/{session.SessionId}/pins/{first.Id}", alice.AccessToken));
        Assert.Equal(HttpStatusCode.NoContent, await DeleteAsync(client, $"/sessions/{session.SessionId}/pins/{second.Id}", owner.AccessToken));
        Assert.Equal(HttpStatusCode.NotFound, await DeleteAsync(client, $"/sessions/{session.SessionId}/pins/{second.Id}", owner.AccessToken));

        Assert.Empty(await GetSessionPinsAsync(client, session.SessionId, bob.AccessToken));
    }

    [Fact]
    public async Task SessionPins_AreReadableByInviteCode_ForTheWebViewer()
    {
        using var factory = new DotWatcherApiFactory();
        using var client = factory.CreateClient();
        var owner = await RegisterWithPinsAsync(client, "owner", "OW");
        var session = await AuthTestHelpers.CreateSessionAsync(client, owner.AccessToken);
        await CreateSessionPinAsync(client, session.SessionId, owner.AccessToken, "Turn left");

        var pins = await client.GetFromJsonAsync<List<MapMessagePin>>($"/session-invites/{session.InviteCode}/pins");

        var pin = Assert.Single(pins!);
        Assert.Equal("Turn left", pin.Message);
        Assert.False(pin.IsMine);
        Assert.False(pin.CanDelete);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/session-invites/NOPE1234/pins")).StatusCode);
    }

    [Fact]
    public async Task SessionPins_TheOrganiserGetsTen_AndDeletingOneGivesItBack()
    {
        using var factory = new DotWatcherApiFactory();
        using var client = factory.CreateClient();
        var owner = await RegisterWithPinsAsync(client, "owner", "OW");
        var session = await AuthTestHelpers.CreateSessionAsync(client, owner.AccessToken);
        var first = await ReadPinAsync(await CreateSessionPinAsync(client, session.SessionId, owner.AccessToken, "Pin 0"));
        for (var i = 1; i < MapPinRules.MaxPinsPerOrganiser; i++)
            Assert.Equal(HttpStatusCode.OK, (await CreateSessionPinAsync(client, session.SessionId, owner.AccessToken, $"Pin {i}")).StatusCode);

        Assert.Equal(HttpStatusCode.Conflict,
            (await CreateSessionPinAsync(client, session.SessionId, owner.AccessToken, "One too many")).StatusCode);

        Assert.Equal(HttpStatusCode.NoContent, await DeleteAsync(client, $"/sessions/{session.SessionId}/pins/{first.Id}", owner.AccessToken));
        Assert.Equal(HttpStatusCode.OK,
            (await CreateSessionPinAsync(client, session.SessionId, owner.AccessToken, "Its replacement")).StatusCode);
    }

    [Fact]
    public async Task SessionPins_AnyoneElseGetsOne()
    {
        using var factory = new DotWatcherApiFactory();
        using var client = factory.CreateClient();
        var owner = await RegisterWithPinsAsync(client, "owner", "OW");
        var runner = await RegisterWithPinsAsync(client, "runner", "RU");
        var session = await AuthTestHelpers.CreateSessionAsync(client, owner.AccessToken);
        await AuthTestHelpers.JoinSessionAsync(client, runner.AccessToken, session.InviteCode, role: "runner");

        Assert.Equal(HttpStatusCode.OK,
            (await CreateSessionPinAsync(client, session.SessionId, runner.AccessToken, "Mine")).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict,
            (await CreateSessionPinAsync(client, session.SessionId, runner.AccessToken, "Another")).StatusCode);
        // Their limit is their own: the organiser can still drop one.
        Assert.Equal(HttpStatusCode.OK,
            (await CreateSessionPinAsync(client, session.SessionId, owner.AccessToken, "Organiser's")).StatusCode);
    }

    // ---- Casual runs ---------------------------------------------------------------------------

    [Fact]
    public async Task CasualPin_WhenNotOut_IsAConflict()
    {
        using var factory = new DotWatcherApiFactory();
        using var client = factory.CreateClient();
        var alice = await RegisterWithPinsAsync(client, "alice", "AL");

        Assert.Equal(HttpStatusCode.Conflict, (await CreateCasualPinAsync(client, alice.AccessToken, "Hi")).StatusCode);
    }

    [Fact]
    public async Task CasualPin_IsSeenByTheRunnerAndTheirCrew_OnlyTheRunnerCanDeleteIt()
    {
        using var factory = new DotWatcherApiFactory();
        using var client = factory.CreateClient();
        var alice = await RegisterWithPinsAsync(client, "alice", "AL");
        var bob = await RegisterWithPinsAsync(client, "bob", "BO");
        var stranger = await RegisterWithPinsAsync(client, "stranger", "ST");
        var code = await CrewApiTests.CreateCodeAsync(client, alice.AccessToken);
        using (var redeem = AuthTestHelpers.WithUserToken(HttpMethod.Post, $"/me/crew/codes/{code.Code}/redeem", bob.AccessToken))
            Assert.Equal(HttpStatusCode.OK, (await client.SendAsync(redeem)).StatusCode);
        await StartAndPostAsync(client, alice.AccessToken);

        var created = await CreateCasualPinAsync(client, alice.AccessToken, "Coffee stop");
        Assert.Equal(HttpStatusCode.OK, created.StatusCode);
        var pin = await ReadPinAsync(created);

        var mine = Assert.Single((await GetLiveAsync(client, alice.AccessToken)).Pins!);
        Assert.True(mine.IsMine);
        Assert.True(mine.CanDelete);
        Assert.Equal("AL", mine.Author);

        var crewSees = Assert.Single((await GetLiveAsync(client, bob.AccessToken)).Pins!);
        Assert.Equal(pin.Id, crewSees.Id);
        Assert.Equal("AL", crewSees.Author);
        Assert.False(crewSees.IsMine);
        Assert.False(crewSees.CanDelete);

        Assert.Empty((await GetLiveAsync(client, stranger.AccessToken)).Pins!);
        Assert.Equal(HttpStatusCode.NotFound, await DeleteAsync(client, $"/casual/pins/{pin.Id}", bob.AccessToken));
        Assert.Equal(HttpStatusCode.NoContent, await DeleteAsync(client, $"/casual/pins/{pin.Id}", alice.AccessToken));
        Assert.Empty((await GetLiveAsync(client, alice.AccessToken)).Pins!);
    }

    [Fact]
    public async Task CasualPins_ShowOnTheWatchLinkWhileTheRunLasts_AndOutlastIt()
    {
        using var factory = new DotWatcherApiFactory();
        using var client = factory.CreateClient();
        var alice = await RegisterWithPinsAsync(client, "alice", "AL");
        await StartAndPostAsync(client, alice.AccessToken);
        using var linkRequest = AuthTestHelpers.WithUserToken(HttpMethod.Post, "/casual/watch-link", alice.AccessToken);
        var link = (await (await client.SendAsync(linkRequest)).Content.ReadFromJsonAsync<CasualWatchLinkResponse>())!;
        await CreateCasualPinAsync(client, alice.AccessToken, "Halfway");

        var watched = Assert.Single((await client.GetFromJsonAsync<CasualWatchView>(link.Path))!.Pins!);
        Assert.Equal("Halfway", watched.Message);
        Assert.False(watched.CanDelete);

        using var stop = AuthTestHelpers.WithUserToken(HttpMethod.Post, "/casual/stop", alice.AccessToken);
        await client.SendAsync(stop);
        Assert.Null((await client.GetFromJsonAsync<CasualWatchView>(link.Path))!.Pins);

        var lingering = Assert.Single((await GetLiveAsync(client, alice.AccessToken)).Pins!);
        Assert.Equal("Halfway", lingering.Message);
        Assert.True(lingering.CanDelete);
        Assert.Equal(HttpStatusCode.NoContent, await DeleteAsync(client, $"/casual/pins/{lingering.Id}", alice.AccessToken));
        Assert.Empty((await GetLiveAsync(client, alice.AccessToken)).Pins!);
    }

    [Fact]
    public async Task CasualPin_StaysWhileAnyoneInTheCrewIsTracking_AndGoesThirtyMinutesAfterTheyAllStop()
    {
        var clock = new AdjustableTimeProvider();
        using var factory = new DotWatcherApiFactory();
        using var timed = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<TimeProvider>();
            services.AddSingleton<TimeProvider>(clock);
        }));
        using var client = timed.CreateClient();
        var alice = await RegisterWithPinsAsync(client, "alice", "AL");
        var bob = await RegisterWithPinsAsync(client, "bob", "BO");
        var code = await CrewApiTests.CreateCodeAsync(client, alice.AccessToken);
        using (var redeem = AuthTestHelpers.WithUserToken(HttpMethod.Post, $"/me/crew/codes/{code.Code}/redeem", bob.AccessToken))
            Assert.Equal(HttpStatusCode.OK, (await client.SendAsync(redeem)).StatusCode);
        await StartAndPostAsync(client, alice.AccessToken);
        await StartAndPostAsync(client, bob.AccessToken);
        await CreateCasualPinAsync(client, alice.AccessToken, "Gate is open");
        await StopAsync(client, alice.AccessToken);

        // Alice has stopped, Bob is still out: both still see it.
        Assert.Single((await GetLiveAsync(client, bob.AccessToken)).Pins!);
        await StopAsync(client, bob.AccessToken);

        clock.Advance(TimeSpan.FromMinutes(29));
        var seen = Assert.Single((await GetLiveAsync(client, bob.AccessToken)).Pins!);
        Assert.Equal("AL", seen.Author);
        Assert.False(seen.CanDelete);

        clock.Advance(TimeSpan.FromMinutes(2));
        Assert.Empty((await GetLiveAsync(client, bob.AccessToken)).Pins!);
        Assert.Empty((await GetLiveAsync(client, alice.AccessToken)).Pins!);

        // Heading out again doesn't bring it back.
        await StartAndPostAsync(client, alice.AccessToken);
        Assert.Empty((await GetLiveAsync(client, alice.AccessToken)).Pins!);
    }

    [Fact]
    public async Task CasualPin_IsKeptForAGroupMemberWhoIsNotCrew()
    {
        var clock = new AdjustableTimeProvider();
        using var factory = new DotWatcherApiFactory();
        using var timed = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<TimeProvider>();
            services.AddSingleton<TimeProvider>(clock);
        }));
        using var client = timed.CreateClient();
        var alice = await RegisterWithPinsAsync(client, "alice", "AL");
        var bob = await RegisterWithPinsAsync(client, "bob", "BO");
        var group = await AuthTestHelpers.CreateSessionAsync(client, alice.AccessToken);
        await AuthTestHelpers.JoinSessionAsync(client, bob.AccessToken, group.InviteCode);
        await StartAndPostAsync(client, alice.AccessToken);
        await StartAndPostAsync(client, bob.AccessToken);
        await CreateCasualPinAsync(client, alice.AccessToken, "Gate is open");
        await StopAsync(client, alice.AccessToken);

        // Long after Alice stopped, Bob is heard from until he stops too.
        var seen = Assert.Single((await GetLiveAsync(client, bob.AccessToken)).Pins!);
        Assert.Equal("Gate is open", seen.Message);
        Assert.False(seen.CanDelete);
        await StopAsync(client, bob.AccessToken);

        clock.Advance(TimeSpan.FromMinutes(29));
        Assert.Single((await GetLiveAsync(client, bob.AccessToken)).Pins!);

        clock.Advance(TimeSpan.FromMinutes(2));
        Assert.Empty((await GetLiveAsync(client, bob.AccessToken)).Pins!);
    }

    [Fact]
    public async Task CasualPin_DroppedInAGroup_IsSeenOnlyByPeopleInIt()
    {
        using var factory = new DotWatcherApiFactory();
        using var client = factory.CreateClient();
        var owner = await RegisterWithPinsAsync(client, "owner", "OW");
        var alice = await RegisterWithPinsAsync(client, "alice", "AL");
        var bob = await RegisterWithPinsAsync(client, "bob", "BO");
        var code = await CrewApiTests.CreateCodeAsync(client, alice.AccessToken);
        using (var redeem = AuthTestHelpers.WithUserToken(HttpMethod.Post, $"/me/crew/codes/{code.Code}/redeem", bob.AccessToken))
            Assert.Equal(HttpStatusCode.OK, (await client.SendAsync(redeem)).StatusCode);
        var group = await AuthTestHelpers.CreateSessionAsync(client, owner.AccessToken);
        await AuthTestHelpers.JoinSessionAsync(client, alice.AccessToken, group.InviteCode);
        await StartAndPostAsync(client, alice.AccessToken);
        await CreateCasualPinAsync(client, alice.AccessToken, "Gate is open");

        // Bob is Alice's crew, but not in the group.
        Assert.Single((await GetLiveAsync(client, alice.AccessToken)).Pins!);
        Assert.Empty((await GetLiveAsync(client, bob.AccessToken)).Pins!);

        await AuthTestHelpers.JoinSessionAsync(client, bob.AccessToken, group.InviteCode);
        Assert.Single((await GetLiveAsync(client, bob.AccessToken)).Pins!);

        // Once Alice leaves, she no longer sees it either; Bob, still in the group, does.
        Assert.Equal(HttpStatusCode.NoContent,
            await DeleteAsync(client, $"/me/sessions/{group.SessionId}/membership", alice.AccessToken));
        Assert.Empty((await GetLiveAsync(client, alice.AccessToken)).Pins!);
        Assert.Single((await GetLiveAsync(client, bob.AccessToken)).Pins!);
    }

    [Fact]
    public async Task CasualPins_StopAtThreeAPerson_CountingThoseFromEarlierRuns()
    {
        using var factory = new DotWatcherApiFactory();
        using var client = factory.CreateClient();
        var alice = await RegisterWithPinsAsync(client, "alice", "AL");
        await StartAndPostAsync(client, alice.AccessToken);
        for (var i = 0; i < MapPinRules.MaxCasualPinsPerPerson; i++)
            Assert.Equal(HttpStatusCode.OK, (await CreateCasualPinAsync(client, alice.AccessToken, $"Pin {i}")).StatusCode);

        Assert.Equal(HttpStatusCode.Conflict, (await CreateCasualPinAsync(client, alice.AccessToken, "One too many")).StatusCode);

        // The pins outlast the run, so they still count on the next one.
        await StopAsync(client, alice.AccessToken);
        await StartAndPostAsync(client, alice.AccessToken);
        Assert.Equal(HttpStatusCode.Conflict, (await CreateCasualPinAsync(client, alice.AccessToken, "Next run")).StatusCode);
    }

    [Fact]
    public async Task CasualPins_InAGroup_TheOrganiserGetsTen_AndAMemberOne()
    {
        using var factory = new DotWatcherApiFactory();
        using var client = factory.CreateClient();
        var owner = await RegisterWithPinsAsync(client, "owner", "OW");
        var member = await RegisterWithPinsAsync(client, "member", "ME");
        var group = await AuthTestHelpers.CreateSessionAsync(client, owner.AccessToken);
        await AuthTestHelpers.JoinSessionAsync(client, member.AccessToken, group.InviteCode);
        await StartAndPostAsync(client, owner.AccessToken);
        await StartAndPostAsync(client, member.AccessToken);
        Assert.Equal(MapPinRules.MaxPinsPerOrganiser, (await GetLiveAsync(client, owner.AccessToken)).PinsLeft);
        Assert.Equal(MapPinRules.MaxPinsPerMember, (await GetLiveAsync(client, member.AccessToken)).PinsLeft);
        Assert.NotNull((await GetLiveAsync(client, member.AccessToken)).PinGroup);

        for (var i = 0; i < MapPinRules.MaxPinsPerOrganiser; i++)
            Assert.Equal(HttpStatusCode.OK, (await CreateCasualPinAsync(client, owner.AccessToken, $"Pin {i}")).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await CreateCasualPinAsync(client, owner.AccessToken, "One too many")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await CreateCasualPinAsync(client, member.AccessToken, "Mine")).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await CreateCasualPinAsync(client, member.AccessToken, "Another")).StatusCode);

        // The organiser's pins are marked as theirs for everyone; nobody else's are.
        var seen = (await GetLiveAsync(client, member.AccessToken)).Pins!;
        Assert.All(seen, p => Assert.Equal(!p.IsMine, p.IsOrganiser));

        Assert.Equal(0, (await GetLiveAsync(client, owner.AccessToken)).PinsLeft);
        Assert.Equal(0, (await GetLiveAsync(client, member.AccessToken)).PinsLeft);
    }

    [Fact]
    public async Task CasualPin_DroppedOutsideAGroup_IsHiddenFromAnyoneInOne()
    {
        using var factory = new DotWatcherApiFactory();
        using var client = factory.CreateClient();
        var alice = await RegisterWithPinsAsync(client, "alice", "AL");
        var bob = await RegisterWithPinsAsync(client, "bob", "BO");
        var code = await CrewApiTests.CreateCodeAsync(client, alice.AccessToken);
        using (var redeem = AuthTestHelpers.WithUserToken(HttpMethod.Post, $"/me/crew/codes/{code.Code}/redeem", bob.AccessToken))
            Assert.Equal(HttpStatusCode.OK, (await client.SendAsync(redeem)).StatusCode);
        await StartAndPostAsync(client, alice.AccessToken);
        await CreateCasualPinAsync(client, alice.AccessToken, "Before the group");
        Assert.Single((await GetLiveAsync(client, bob.AccessToken)).Pins!);

        // Bob, Alice's crew, joins a group: her pin from outside it goes from his map, not from hers.
        var group = await AuthTestHelpers.CreateSessionAsync(client, bob.AccessToken);
        Assert.Empty((await GetLiveAsync(client, bob.AccessToken)).Pins!);
        Assert.Single((await GetLiveAsync(client, alice.AccessToken)).Pins!);

        // Once Alice is in it too, it goes from hers, and it doesn't use up her pin in the group.
        await AuthTestHelpers.JoinSessionAsync(client, alice.AccessToken, group.InviteCode);
        var inGroup = await GetLiveAsync(client, alice.AccessToken);
        Assert.Empty(inGroup.Pins!);
        Assert.Equal(MapPinRules.MaxPinsPerMember, inGroup.PinsLeft);

        // Out of the group, it is back.
        Assert.Equal(HttpStatusCode.NoContent,
            await DeleteAsync(client, $"/me/sessions/{group.SessionId}/membership", alice.AccessToken));
        Assert.Single((await GetLiveAsync(client, alice.AccessToken)).Pins!);
    }

    [Fact]
    public async Task CasualPin_InSeveralGroups_GoesToTheOneJoinedLast()
    {
        using var factory = new DotWatcherApiFactory();
        using var client = factory.CreateClient();
        var alice = await RegisterWithPinsAsync(client, "alice", "AL");
        var early = await RegisterWithPinsAsync(client, "early", "EA");
        var late = await RegisterWithPinsAsync(client, "late", "LA");
        var first = await AuthTestHelpers.CreateSessionAsync(client, early.AccessToken);
        var second = await AuthTestHelpers.CreateSessionAsync(client, late.AccessToken);
        await AuthTestHelpers.JoinSessionAsync(client, alice.AccessToken, first.InviteCode);
        await AuthTestHelpers.JoinSessionAsync(client, alice.AccessToken, second.InviteCode);
        await StartAndPostAsync(client, alice.AccessToken);
        await CreateCasualPinAsync(client, alice.AccessToken, "Gate is open");

        Assert.Single((await GetLiveAsync(client, late.AccessToken)).Pins!);
        Assert.Empty((await GetLiveAsync(client, early.AccessToken)).Pins!);
    }

    [Theory]
    [InlineData("anon")]
    [InlineData("organiser")]
    public async Task CasualPins_UnderAStricterRule_TheOrganisersShowToMembers_AndAMembersOnlyToTheOrganiser(string visibility)
    {
        using var factory = new DotWatcherApiFactory();
        using var client = factory.CreateClient();
        var owner = await RegisterWithPinsAsync(client, "owner", "OW");
        var alice = await RegisterWithPinsAsync(client, "alice", "AL");
        var bob = await RegisterWithPinsAsync(client, "bob", "BO");
        var group = await CreateGroupAsync(client, owner.AccessToken, new { sessionName = "Rogaine", visibility });
        await AuthTestHelpers.JoinSessionAsync(client, alice.AccessToken, group.InviteCode);
        await AuthTestHelpers.JoinSessionAsync(client, bob.AccessToken, group.InviteCode);
        await StartAndPostAsync(client, owner.AccessToken);
        await StartAndPostAsync(client, alice.AccessToken);
        await StartAndPostAsync(client, bob.AccessToken);
        await ReadPinAsync(await CreateCasualPinAsync(client, owner.AccessToken, "Checkpoint"));
        await ReadPinAsync(await CreateCasualPinAsync(client, alice.AccessToken, "Alice was here"));

        var bobs = await GetLiveAsync(client, bob.AccessToken);
        var seen = Assert.Single(bobs.Pins!);
        Assert.Equal("Checkpoint", seen.Message);
        Assert.True(seen.IsOrganiser);
        Assert.False(seen.CanDelete);
        // The pin doesn't bring its organiser onto an Organiser only map.
        if (visibility == "organiser")
            Assert.Equal("BO", Assert.Single(bobs.Participants));
        Assert.Equal(2, (await GetLiveAsync(client, owner.AccessToken)).Pins!.Count);

        // The same once the organiser has stopped.
        await StopAsync(client, owner.AccessToken);
        Assert.Equal("Checkpoint", Assert.Single((await GetLiveAsync(client, bob.AccessToken)).Pins!).Message);
    }

    [Fact]
    public async Task CasualPin_InAGroupShownByNumber_CarriesTheAuthorsNumber_ExceptToCrew()
    {
        using var factory = new DotWatcherApiFactory();
        using var client = factory.CreateClient();
        var owner = await RegisterWithPinsAsync(client, "owner", "OW");
        var alice = await RegisterWithPinsAsync(client, "alice", "AL");
        var bob = await RegisterWithPinsAsync(client, "bob", "BO");
        var code = await CrewApiTests.CreateCodeAsync(client, alice.AccessToken);
        using (var redeem = AuthTestHelpers.WithUserToken(HttpMethod.Post, $"/me/crew/codes/{code.Code}/redeem", bob.AccessToken))
            Assert.Equal(HttpStatusCode.OK, (await client.SendAsync(redeem)).StatusCode);
        var group = await CreateGroupAsync(client, owner.AccessToken, new { sessionName = "Ridge Run 50k", shownBy = "number" });
        foreach (var (account, raceNumber) in new[] { (alice, "NZL32"), (bob, "215") })
        {
            using var join = AuthTestHelpers.WithUserToken(HttpMethod.Post, $"/session-invites/{group.InviteCode}/join", account.AccessToken);
            join.Content = JsonContent.Create(new { role = "runner", raceNumber });
            Assert.Equal(HttpStatusCode.OK, (await client.SendAsync(join)).StatusCode);
        }
        await StartAndPostAsync(client, alice.AccessToken);

        Assert.Equal("NZL32", (await ReadPinAsync(await CreateCasualPinAsync(client, alice.AccessToken, "Water here"))).RaceNumber);

        Assert.Equal("NZL32", Assert.Single((await GetLiveAsync(client, owner.AccessToken)).Pins!).RaceNumber);
        Assert.Equal("NZL32", Assert.Single((await GetLiveAsync(client, alice.AccessToken)).Pins!).RaceNumber);
        Assert.Null(Assert.Single((await GetLiveAsync(client, bob.AccessToken)).Pins!).RaceNumber);
    }

    // ---- The "map-pins" feature -----------------------------------------------------------------

    [Fact]
    public async Task WithoutTheFeature_DroppingAPin_IsForbidden()
    {
        using var factory = new DotWatcherApiFactory();
        using var client = factory.CreateClient();
        var owner = await AuthTestHelpers.RegisterWithResponseAsync(client, "owner", "OW");
        var runner = await AuthTestHelpers.RegisterWithResponseAsync(client, "runner", "RU");
        var session = await AuthTestHelpers.CreateSessionAsync(client, owner.AccessToken);
        await AuthTestHelpers.JoinSessionAsync(client, runner.AccessToken, session.InviteCode, role: "runner");

        Assert.Equal(HttpStatusCode.Forbidden,
            (await CreateSessionPinAsync(client, session.SessionId, runner.AccessToken, "Water here")).StatusCode);
        // Refused before "not out" (409): the feature comes first.
        Assert.Equal(HttpStatusCode.Forbidden, (await CreateCasualPinAsync(client, runner.AccessToken, "Hi")).StatusCode);
    }

    [Fact]
    public async Task TheFeatureGrantedToOneAccount_LetsOnlyThemDropPins()
    {
        using var factory = new DotWatcherApiFactory();
        using var client = factory.CreateClient();
        var owner = await AuthTestHelpers.RegisterWithResponseAsync(client, "owner", "OW");
        var tester = await AuthTestHelpers.RegisterWithResponseAsync(client, "tester", "TE");
        var other = await AuthTestHelpers.RegisterWithResponseAsync(client, "other", "OT");
        var session = await AuthTestHelpers.CreateSessionAsync(client, owner.AccessToken);
        await AuthTestHelpers.JoinSessionAsync(client, tester.AccessToken, session.InviteCode, role: "runner");
        await AuthTestHelpers.JoinSessionAsync(client, other.AccessToken, session.InviteCode, role: "runner");

        await GrantPinsAsync(client, tester.User.UserId);

        Assert.Equal(HttpStatusCode.OK,
            (await CreateSessionPinAsync(client, session.SessionId, tester.AccessToken, "Water here")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,
            (await CreateSessionPinAsync(client, session.SessionId, other.AccessToken, "Hi")).StatusCode);
    }

    // ---- helpers -------------------------------------------------------------------------------

    private static async Task<SessionMembership> CreateGroupAsync(HttpClient client, string accessToken, object body)
    {
        using var request = AuthTestHelpers.WithUserToken(HttpMethod.Post, "/sessions", accessToken);
        request.Content = JsonContent.Create(body);
        var response = await client.SendAsync(request);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<SessionMembership>())!;
    }

    private static async Task<HttpResponseMessage> CreateSessionPinAsync(
        HttpClient client, string sessionId, string accessToken, string? message, double latitude = Lat)
    {
        using var request = AuthTestHelpers.WithUserToken(HttpMethod.Post, $"/sessions/{sessionId}/pins", accessToken);
        request.Content = JsonContent.Create(new { latitude, longitude = Lon, message });
        return await client.SendAsync(request);
    }

    private static async Task<HttpResponseMessage> CreateCasualPinAsync(HttpClient client, string accessToken, string message)
    {
        using var request = AuthTestHelpers.WithUserToken(HttpMethod.Post, "/casual/pins", accessToken);
        request.Content = JsonContent.Create(new { latitude = Lat, longitude = Lon, message });
        return await client.SendAsync(request);
    }

    private static async Task<List<MapMessagePin>> GetSessionPinsAsync(HttpClient client, string sessionId, string accessToken)
    {
        using var request = AuthTestHelpers.WithUserToken(HttpMethod.Get, $"/sessions/{sessionId}/pins", accessToken);
        var response = await client.SendAsync(request);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<List<MapMessagePin>>())!;
    }

    private static async Task<MapMessagePin> ReadPinAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<MapMessagePin>())!;
    }

    private static async Task<HttpStatusCode> DeleteAsync(HttpClient client, string url, string accessToken)
    {
        using var request = AuthTestHelpers.WithUserToken(HttpMethod.Delete, url, accessToken);
        return (await client.SendAsync(request)).StatusCode;
    }

    private static async Task<CasualLiveResponse> GetLiveAsync(HttpClient client, string accessToken)
    {
        using var request = AuthTestHelpers.WithUserToken(HttpMethod.Get, "/casual/live", accessToken);
        var response = await client.SendAsync(request);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<CasualLiveResponse>())!;
    }

    private static async Task StopAsync(HttpClient client, string accessToken)
    {
        using var stop = AuthTestHelpers.WithUserToken(HttpMethod.Post, "/casual/stop", accessToken);
        Assert.Equal(HttpStatusCode.NoContent, (await client.SendAsync(stop)).StatusCode);
    }

    private static async Task StartAndPostAsync(HttpClient client, string accessToken)
    {
        using var start = AuthTestHelpers.WithUserToken(HttpMethod.Post, "/casual/start", accessToken);
        Assert.Equal(HttpStatusCode.OK, (await client.SendAsync(start)).StatusCode);
        var post = await LocationsApiTests.PostLocationAsync(
            client,
            new LocationUpdate("ignored", SessionStore.CasualSessionId, Lat, Lon, 90, DateTimeOffset.UtcNow),
            accessToken);
        Assert.Equal(HttpStatusCode.OK, post.StatusCode);
    }

    private sealed class AdjustableTimeProvider : TimeProvider
    {
        private DateTimeOffset _now = DateTimeOffset.UtcNow;

        public override DateTimeOffset GetUtcNow() => _now;

        public void Advance(TimeSpan by) => _now += by;
    }
}
