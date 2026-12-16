using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace DotWatcher.Server.Tests;

// Scan and Run, step 6 (see .ai/plans/scan-and-run.md): keep or delete the guest account. A guest can make a full
// account (email, password, initials) and keep the same account; otherwise it's deleted with all its data 30 days after
// the last group they joined ends.
public class GuestAccountTests
{
    private const string Admin = "test-token";

    private static DotWatcherApiFactory GroupsFactory() =>
        new() { EnabledForAll = [Features.Crew, Features.Casual, Features.Groups, Features.CreateGroups] };

    [Fact]
    public async Task AGuest_CanMakeAFullAccount_AndKeepsTheSameAccount()
    {
        using var factory = GroupsFactory();
        using var client = factory.CreateClient();
        var (guestToken, guestId, group) = await GuestAsync(client);

        var response = await SendAsync(client, HttpMethod.Post, "/me/account", guestToken,
            new { username = "jt@example.com", password = "correct-horse-password", displayName = "JT" });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var auth = (await response.Content.ReadFromJsonAsync<AuthResponse>())!;
        Assert.Equal(guestId, auth.User.UserId);
        Assert.False(auth.User.IsGuest);
        Assert.Equal("jt@example.com", auth.User.Username);

        // Signs in with the password now, and is still in the group.
        var login = await client.PostAsJsonAsync("/auth/login", new { username = "jt@example.com", password = "correct-horse-password" });
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        var sessions = (await (await SendAsync(client, HttpMethod.Get, "/me/sessions", auth.AccessToken))
            .Content.ReadFromJsonAsync<List<SessionMembership>>())!;
        Assert.Equal(group.SessionId, Assert.Single(sessions).SessionId);

        // And can do what a full account does.
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(client, HttpMethod.Get, "/me/crew", auth.AccessToken)).StatusCode);
    }

    [Fact]
    public async Task MakingAnAccount_IsRefused_ForATakenUsername_ABadPassword_OrAFullAccount()
    {
        using var factory = GroupsFactory();
        using var client = factory.CreateClient();
        var (guestToken, _, _) = await GuestAsync(client);
        var full = await AuthTestHelpers.RegisterAsync(client, "taken@example.com", "TK");

        Assert.Equal(HttpStatusCode.Conflict, (await SendAsync(client, HttpMethod.Post, "/me/account", guestToken,
            new { username = "taken@example.com", password = "correct-horse-password", displayName = "JT" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync(client, HttpMethod.Post, "/me/account", guestToken,
            new { username = "jt@example.com", password = "short", displayName = "JT" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync(client, HttpMethod.Post, "/me/account", guestToken,
            new { username = "guest-sneaky", password = "correct-horse-password", displayName = "JT" })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await SendAsync(client, HttpMethod.Post, "/me/account", full,
            new { username = "other@example.com", password = "correct-horse-password", displayName = "OT" })).StatusCode);
    }

    [Fact]
    public async Task AGuest_IsDeleted_30DaysAfterTheirGroupEnds_NotBefore()
    {
        using var factory = GroupsFactory();
        using var client = factory.CreateClient();
        var (guestToken, guestId, group) = await GuestAsync(client);
        var store = factory.Services.GetRequiredService<SessionStore>();
        var groupEnds = DateTimeOffset.Parse(group.EndsAt!);

        Assert.Equal(groupEnds + SessionStore.GuestKeptAfterGroupEnds, store.GetGuestDeleteAfter(guestId));

        Assert.Equal(0, store.PurgeExpiredGuests(groupEnds.AddDays(29)));
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(client, HttpMethod.Get, "/me", guestToken)).StatusCode);

        Assert.Equal(1, store.PurgeExpiredGuests(groupEnds.AddDays(30).AddMinutes(1)));
        Assert.Equal(HttpStatusCode.Unauthorized, (await SendAsync(client, HttpMethod.Get, "/me", guestToken)).StatusCode);
    }

    [Fact]
    public async Task AGuestWhoMadeAnAccount_IsNeverDeleted()
    {
        using var factory = GroupsFactory();
        using var client = factory.CreateClient();
        var (guestToken, guestId, group) = await GuestAsync(client);
        var made = await SendAsync(client, HttpMethod.Post, "/me/account", guestToken,
            new { username = "jt@example.com", password = "correct-horse-password", displayName = "JT" });
        Assert.Equal(HttpStatusCode.OK, made.StatusCode);
        var store = factory.Services.GetRequiredService<SessionStore>();

        Assert.Null(store.GetGuestDeleteAfter(guestId));
        Assert.Equal(0, store.PurgeExpiredGuests(DateTimeOffset.Parse(group.EndsAt!).AddDays(365)));
    }

    // ---- helpers ---------------------------------------------------------------------------------

    // A guest in a group that takes guests: their token, account id and the group.
    private static async Task<(string Token, string UserId, SessionMembership Group)> GuestAsync(HttpClient client)
    {
        var organiser = await AuthTestHelpers.RegisterAsync(client, "organiser", "OR");
        var group = await AuthTestHelpers.CreateSessionAsync(client, organiser, sessionName: "Ridge Run 50k", maxLengthHours: 12);
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(client, HttpMethod.Patch, $"/admin/groups/{group.SessionId}", Admin, new { allowGuests = true })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(client, HttpMethod.Put, $"/admin/features/{Features.GuestJoin}", Admin, new { enabled = true })).StatusCode);

        var joined = await client.PostAsJsonAsync("/auth/guest", new { inviteCode = group.InviteCode, initials = "JT", requestId = $"tap-{Guid.NewGuid():N}" });
        Assert.Equal(HttpStatusCode.OK, joined.StatusCode);
        var root = JsonDocument.Parse(await joined.Content.ReadAsStringAsync()).RootElement;
        return (root.GetProperty("accessToken").GetString()!, root.GetProperty("user").GetProperty("userId").GetString()!, group);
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
