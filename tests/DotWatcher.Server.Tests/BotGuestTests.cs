using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace DotWatcher.Server.Tests;

// Bot-dots (see .ai/plans/bot-dot-army.md, revision 6): the bot service joins a group as a guest and says so with a
// shared secret. A bot is an ordinary guest in every way a group can see, but it is left out of admin counts and is
// deleted soon after it stops.
public class BotGuestTests
{
    private const string Admin = "test-token";
    private const string Secret = "bot-service-secret";

    private static DotWatcherApiFactory Factory(string secret = Secret) =>
        new() { EnabledForAll = [Features.Crew, Features.Casual, Features.Groups, Features.CreateGroups], BotServiceSecret = secret };

    [Fact]
    public async Task TheBotService_JoinsAsAGuest_WhoIsLeftOutOfTheAdminUserList()
    {
        using var factory = Factory();
        using var client = factory.CreateClient();
        var group = await GuestGroupAsync(client);

        var joined = await JoinAsync(client, group.InviteCode, "BT", Secret);
        Assert.Equal(HttpStatusCode.OK, joined.StatusCode);
        var (token, userId) = await ReadAsync(joined);

        var me = await SendAsync(client, HttpMethod.Get, "/me", token);
        var json = JsonDocument.Parse(await me.Content.ReadAsStringAsync()).RootElement;
        Assert.True(json.GetProperty("isGuest").GetBoolean());
        Assert.False(json.TryGetProperty("isBot", out _)); // never sent to a client

        var users = await (await AuthTestHelpers.GetAsAdminAsync(client, "/admin/users")).Content.ReadAsStringAsync();
        Assert.DoesNotContain(userId, users);
    }

    [Fact]
    public async Task ABot_PostsAndIsSeenInTheGroupLikeAnyGuest()
    {
        using var factory = Factory();
        using var client = factory.CreateClient();
        var group = await GuestGroupAsync(client);
        var (token, userId) = await ReadAsync(await JoinAsync(client, group.InviteCode, "BT", Secret));

        Assert.Equal(HttpStatusCode.OK, (await SendAsync(client, HttpMethod.Post, "/casual/start", token)).StatusCode);
        var post = await SendAsync(client, HttpMethod.Post, "/location", token, new
        {
            sessionId = SessionStore.CasualSessionId,
            runnerName = "BT",
            latitude = -41.29,
            longitude = 174.78,
            timestamp = DateTimeOffset.UtcNow,
        });
        Assert.Equal(HttpStatusCode.OK, post.StatusCode);

        var entrants = factory.Services.GetRequiredService<SessionStore>().GetEntrants(group.SessionId, DateTimeOffset.UtcNow);
        Assert.Equal(userId, Assert.Single(entrants!, e => e.UserId == userId).UserId);
    }

    [Fact]
    public async Task AWrongSecret_OrNoneConfigured_IsRefused_AndNoAccountIsMade()
    {
        using var factory = Factory();
        using var client = factory.CreateClient();
        var group = await GuestGroupAsync(client);
        Assert.Equal(HttpStatusCode.Forbidden, (await JoinAsync(client, group.InviteCode, "BT", "nope")).StatusCode);

        using var unset = Factory(secret: "");
        using var unsetClient = unset.CreateClient();
        var group2 = await GuestGroupAsync(unsetClient);
        Assert.Equal(HttpStatusCode.Forbidden, (await JoinAsync(unsetClient, group2.InviteCode, "BT", Secret)).StatusCode);

        // An ordinary guest, with no secret, is unchanged.
        Assert.Equal(HttpStatusCode.OK, (await JoinAsync(client, group.InviteCode, "JT", null)).StatusCode);
    }

    [Fact]
    public async Task ABot_IsDeleted_SoonAfterItStops_ButNotWhileRunning_AndAnOrdinaryGuestIsNot()
    {
        using var factory = Factory();
        using var client = factory.CreateClient();
        var group = await GuestGroupAsync(client);
        var store = factory.Services.GetRequiredService<SessionStore>();
        var (botToken, _) = await ReadAsync(await JoinAsync(client, group.InviteCode, "BT", Secret));
        var (guestToken, _) = await ReadAsync(await JoinAsync(client, group.InviteCode, "JT", null));
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(client, HttpMethod.Post, "/casual/start", botToken)).StatusCode);
        var now = DateTimeOffset.UtcNow;

        // Running: kept, even a long time on (up to the hard limit).
        Assert.Equal(0, store.PurgeFinishedBots(now.AddHours(10)));
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(client, HttpMethod.Get, "/me", botToken)).StatusCode);

        // Stopped: kept for a few minutes, then gone with its data.
        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync(client, HttpMethod.Post, "/casual/stop", botToken)).StatusCode);
        Assert.Equal(0, store.PurgeFinishedBots(now));
        Assert.Equal(1, store.PurgeFinishedBots(now.AddMinutes(30)));
        Assert.Equal(HttpStatusCode.Unauthorized, (await SendAsync(client, HttpMethod.Get, "/me", botToken)).StatusCode);

        // The ordinary guest keeps its 30 days.
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(client, HttpMethod.Get, "/me", guestToken)).StatusCode);
    }

    [Fact]
    public async Task ABot_IsDeletedAtTheHardLimit_EvenIfItNeverStops()
    {
        using var factory = Factory();
        using var client = factory.CreateClient();
        var group = await GuestGroupAsync(client);
        var store = factory.Services.GetRequiredService<SessionStore>();
        var (botToken, _) = await ReadAsync(await JoinAsync(client, group.InviteCode, "BT", Secret));
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(client, HttpMethod.Post, "/casual/start", botToken)).StatusCode);

        Assert.Equal(1, store.PurgeFinishedBots(DateTimeOffset.UtcNow + SessionStore.BotKeptAtMost + TimeSpan.FromMinutes(1)));
    }

    [Fact]
    public async Task ABotWithNoGroup_IsSeenNearby_OnlyByAccountsThatSeeBots()
    {
        using var factory = Factory();
        using var client = factory.CreateClient();
        await GuestGroupAsync(client); // switches guest join on
        var seer = await ViewerAsync(client, "seer", "SE");
        var other = await ViewerAsync(client, "other", "OT");
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(client, HttpMethod.Put, $"/admin/users/{seer.UserId}/features", Admin,
            new { features = new[] { Features.SeeBots } })).StatusCode);

        var joined = await JoinAsync(client, null, null, Secret);
        Assert.Equal(HttpStatusCode.OK, joined.StatusCode);
        var (botToken, _) = await ReadAsync(joined);
        await TrackAsync(client, botToken);

        var seen = await TrackAsync(client, seer.Token);
        Assert.Single(seen.GetProperty("nearby").EnumerateArray());
        // The viewers are visible to each other, so the other one gets that one dot and not the bot as well.
        var unseen = await TrackAsync(client, other.Token);
        Assert.Single(unseen.GetProperty("nearby").EnumerateArray());
    }

    [Fact]
    public async Task AGuestThatIsNotABot_CannotJoinWithNoGroup()
    {
        using var factory = Factory();
        using var client = factory.CreateClient();
        await GuestGroupAsync(client);

        Assert.Equal(HttpStatusCode.NotFound, (await JoinAsync(client, null, "JT", null)).StatusCode);
    }

    // ---- helpers ---------------------------------------------------------------------------------

    private static async Task<SessionMembership> GuestGroupAsync(HttpClient client)
    {
        var organiser = await AuthTestHelpers.RegisterAsync(client, "organiser", "OR");
        var group = await AuthTestHelpers.CreateSessionAsync(client, organiser, sessionName: "Ridge Run 50k", maxLengthHours: 12);
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(client, HttpMethod.Patch, $"/admin/groups/{group.SessionId}", Admin, new { allowGuests = true })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(client, HttpMethod.Put, $"/admin/features/{Features.GuestJoin}", Admin, new { enabled = true })).StatusCode);
        return group;
    }

    // A full account that has turned "visible to people nearby" on.
    private static async Task<(string Token, string UserId)> ViewerAsync(HttpClient client, string username, string initials)
    {
        var account = await AuthTestHelpers.RegisterWithResponseAsync(client, username, initials);
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(client, HttpMethod.Put, "/me/casual/settings", account.AccessToken,
            new { visibleToNonCrew = true, hideStartArea = false })).StatusCode);
        return (account.AccessToken, account.User.UserId);
    }

    // Starts tracking and posts one position, all at the same spot; returns the reply.
    private static async Task<JsonElement> TrackAsync(HttpClient client, string token)
    {
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(client, HttpMethod.Post, "/casual/start", token)).StatusCode);
        var post = await SendAsync(client, HttpMethod.Post, "/location", token, new
        {
            sessionId = SessionStore.CasualSessionId,
            runnerName = "XX",
            latitude = -41.29,
            longitude = 174.78,
            timestamp = DateTimeOffset.UtcNow,
        });
        Assert.Equal(HttpStatusCode.OK, post.StatusCode);
        return JsonDocument.Parse(await post.Content.ReadAsStringAsync()).RootElement;
    }

    private static async Task<HttpResponseMessage> JoinAsync(HttpClient client, string? inviteCode, string? initials, string? secret)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/auth/guest")
        {
            Content = JsonContent.Create(new { inviteCode, initials, requestId = $"tap-{Guid.NewGuid():N}" }),
        };
        if (secret is not null)
            request.Headers.Add(BotServiceAuth.Header, secret);
        return await client.SendAsync(request);
    }

    private static async Task<(string Token, string UserId)> ReadAsync(HttpResponseMessage joined)
    {
        var root = JsonDocument.Parse(await joined.Content.ReadAsStringAsync()).RootElement;
        return (root.GetProperty("accessToken").GetString()!, root.GetProperty("user").GetProperty("userId").GetString()!);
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
