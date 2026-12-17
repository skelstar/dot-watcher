using System.Net;
using System.Net.Http.Json;
using Xunit;

namespace DotWatcher.Server.Tests;

// The group-admin page (see .ai/plans/group-admin.md): /group-admin/{inviteCode} tells the organiser's web page which
// group a code is, and nobody else.
public class GroupAdminTests
{
    private static DotWatcherApiFactory GroupsFactory() =>
        new() { EnabledForAll = [Features.Crew, Features.Casual, Features.Groups, Features.CreateGroups] };

    [Fact]
    public async Task TheOrganiser_GetsTheGroup_ByInviteCode_InAnyCase()
    {
        using var factory = GroupsFactory();
        using var client = factory.CreateClient();
        var (race, organiser) = await CreateGroupAsync(client);

        var response = await SendAsync(client, $"/group-admin/{race.InviteCode.ToLowerInvariant()}", organiser);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var info = (await response.Content.ReadFromJsonAsync<GroupAdminInfo>())!;
        Assert.Equal(race.SessionId, info.SessionId);
        Assert.Equal("Ridge Run 50k", info.Name);
        Assert.Equal("number", info.ShownBy);
        Assert.False(info.HasRoute);
    }

    [Fact]
    public async Task SomeoneElse_AndAnUnknownCode_BothGet404()
    {
        using var factory = GroupsFactory();
        using var client = factory.CreateClient();
        var (race, _) = await CreateGroupAsync(client);
        var other = await AuthTestHelpers.RegisterAsync(client, "other", "OT");

        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, $"/group-admin/{race.InviteCode}", other)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, "/group-admin/NOSUCHCODE", other)).StatusCode);
    }

    [Fact]
    public async Task SignedOut_Gets401()
    {
        using var factory = GroupsFactory();
        using var client = factory.CreateClient();
        var (race, _) = await CreateGroupAsync(client);

        var response = await client.GetAsync($"/group-admin/{race.InviteCode}");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    private static async Task<(SessionMembership Race, string OrganiserToken)> CreateGroupAsync(HttpClient client)
    {
        var organiser = await AuthTestHelpers.RegisterAsync(client, "organiser", "OR");
        using var request = AuthTestHelpers.WithUserToken(HttpMethod.Post, "/sessions", organiser);
        request.Content = JsonContent.Create(new { sessionName = "Ridge Run 50k", shownBy = "number", maxLengthHours = 12 });
        var response = await client.SendAsync(request);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return ((await response.Content.ReadFromJsonAsync<SessionMembership>())!, organiser);
    }

    private static async Task<HttpResponseMessage> SendAsync(HttpClient client, string url, string accessToken)
    {
        using var request = AuthTestHelpers.WithUserToken(HttpMethod.Get, url, accessToken);
        return await client.SendAsync(request);
    }
}
