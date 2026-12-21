using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace DotWatcher.Server.Tests;

// An organiser lets people without an account join their group with its invite code: a switch on the New group sheet,
// and one on the group's card afterwards (see .ai/plans/scan-and-run.md). The joining itself is GuestJoinTests.
public class AllowGuestsTests
{
    private const string Admin = "test-token";

    private static DotWatcherApiFactory Factory() =>
        new() { EnabledForAll = [Features.Crew, Features.Casual, Features.Groups, Features.CreateGroups] };

    [Fact]
    public async Task AGroupMadeWithTheSwitchOn_TakesGuests()
    {
        using var factory = Factory();
        using var client = factory.CreateClient();
        await GuestJoinOnAsync(client);
        var (token, group) = await MakeGroupAsync(client, allowGuests: true);

        var joined = await GuestJoinAsync(client, group.InviteCode);

        Assert.Equal(HttpStatusCode.OK, joined.StatusCode);
        Assert.True((await StatusAsync(client, token, group.SessionId)).Enabled);
    }

    [Fact]
    public async Task AGroupMadeWithoutIt_RefusesGuests()
    {
        using var factory = Factory();
        using var client = factory.CreateClient();
        await GuestJoinOnAsync(client);
        var (token, group) = await MakeGroupAsync(client, allowGuests: null);

        var joined = await GuestJoinAsync(client, group.InviteCode);

        Assert.Equal(HttpStatusCode.Forbidden, joined.StatusCode);
        Assert.False((await StatusAsync(client, token, group.SessionId)).Enabled);
    }

    [Fact]
    public async Task TheOrganiser_CanTurnItOnAndOffAgain()
    {
        using var factory = Factory();
        using var client = factory.CreateClient();
        await GuestJoinOnAsync(client);
        var (token, group) = await MakeGroupAsync(client, allowGuests: null);

        var on = await PutAsync(client, token, group.SessionId, enabled: true);
        Assert.Equal(HttpStatusCode.OK, on.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await GuestJoinAsync(client, group.InviteCode)).StatusCode);

        var off = await PutAsync(client, token, group.SessionId, enabled: false);
        Assert.Equal(HttpStatusCode.OK, off.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await GuestJoinAsync(client, group.InviteCode)).StatusCode);
    }

    [Fact]
    public async Task AGroupTheOrganiserOpenedToGuests_StillHasNoSeparateWatchCode()
    {
        using var factory = Factory();
        using var client = factory.CreateClient();
        var (_, group) = await MakeGroupAsync(client, allowGuests: true);

        // Its invite code joins and watches, as any group's does; a race's admin-made watch code isn't made here.
        Assert.Null(group.WatchCode);
        Assert.True(factory.Services.GetRequiredService<SessionStore>().ResolveSessionCode(group.InviteCode)!.CanWatch);
    }

    [Fact]
    public async Task OnlyTheOrganiser_CanReadOrChangeIt()
    {
        using var factory = Factory();
        using var client = factory.CreateClient();
        var (_, group) = await MakeGroupAsync(client, allowGuests: null);
        var other = await AuthTestHelpers.RegisterAsync(client, "someone-else", "SE");

        Assert.Equal(HttpStatusCode.Forbidden, (await GetAsync(client, other, group.SessionId)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await PutAsync(client, other, group.SessionId, enabled: true)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync($"/sessions/{group.SessionId}/allow-guests")).StatusCode);
    }

    [Fact]
    public async Task PuttingNothing_IsABadRequest()
    {
        using var factory = Factory();
        using var client = factory.CreateClient();
        var (token, group) = await MakeGroupAsync(client, allowGuests: null);

        using var request = Authorised(HttpMethod.Put, $"/sessions/{group.SessionId}/allow-guests", token);
        request.Content = JsonContent.Create(new { });

        Assert.Equal(HttpStatusCode.BadRequest, (await client.SendAsync(request)).StatusCode);
    }

    private static async Task<(string Token, SessionMembership Group)> MakeGroupAsync(HttpClient client, bool? allowGuests)
    {
        var token = await AuthTestHelpers.RegisterAsync(client, "organiser", "OR");
        using var request = Authorised(HttpMethod.Post, "/sessions", token);
        request.Content = JsonContent.Create(new { sessionName = "Saturday long run", allowGuests });
        var response = await client.SendAsync(request);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (token, (await response.Content.ReadFromJsonAsync<SessionMembership>())!);
    }

    private static async Task GuestJoinOnAsync(HttpClient client)
    {
        using var request = new HttpRequestMessage(HttpMethod.Put, $"/admin/features/{Features.GuestJoin}");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", Admin);
        request.Content = JsonContent.Create(new { enabled = true });
        Assert.Equal(HttpStatusCode.OK, (await client.SendAsync(request)).StatusCode);
    }

    private static Task<HttpResponseMessage> GuestJoinAsync(HttpClient client, string inviteCode) =>
        client.PostAsJsonAsync("/auth/guest", new { inviteCode, initials = "JT", requestId = $"tap-{Guid.NewGuid():N}" });

    private static HttpRequestMessage Authorised(HttpMethod method, string path, string token)
    {
        var request = new HttpRequestMessage(method, path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return request;
    }

    private static async Task<HttpResponseMessage> GetAsync(HttpClient client, string token, string sessionId)
    {
        using var request = Authorised(HttpMethod.Get, $"/sessions/{sessionId}/allow-guests", token);
        return await client.SendAsync(request);
    }

    private static async Task<AllowGuestsStatus> StatusAsync(HttpClient client, string token, string sessionId)
    {
        var response = await GetAsync(client, token, sessionId);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<AllowGuestsStatus>())!;
    }

    private static async Task<HttpResponseMessage> PutAsync(HttpClient client, string token, string sessionId, bool enabled)
    {
        using var request = Authorised(HttpMethod.Put, $"/sessions/{sessionId}/allow-guests", token);
        request.Content = JsonContent.Create(new { enabled });
        return await client.SendAsync(request);
    }
}
