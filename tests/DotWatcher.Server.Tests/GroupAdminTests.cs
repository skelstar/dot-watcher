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

    // ---- the roster: a name against a bib, typed in by the organiser ---------------------------------

    [Fact]
    public async Task TheOrganiser_AddsReplacesListsAndRemovesNames()
    {
        using var factory = GroupsFactory();
        using var client = factory.CreateClient();
        var (race, organiser) = await CreateGroupAsync(client);
        var url = $"/sessions/{race.SessionId}/roster";

        var added = await SendAsync(client, HttpMethod.Put, $"{url}/nzl%2032", organiser, new { name = "  Sam Hill " });
        Assert.Equal(HttpStatusCode.OK, added.StatusCode);
        Assert.Equal(new RosterEntry("NZL32", "Sam Hill"), await added.Content.ReadFromJsonAsync<RosterEntry>());
        await SendAsync(client, HttpMethod.Put, $"{url}/214", organiser, new { name = "Ana" });
        await SendAsync(client, HttpMethod.Put, $"{url}/214", organiser, new { name = "Ana Lee", shortName = " Annie " });

        var list = await (await SendAsync(client, HttpMethod.Get, url, organiser)).Content.ReadFromJsonAsync<List<RosterEntry>>();
        Assert.Equal(new[] { new RosterEntry("214", "Ana Lee", "Annie"), new RosterEntry("NZL32", "Sam Hill") }, list);

        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync(client, HttpMethod.Delete, $"{url}/214", organiser)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, HttpMethod.Delete, $"{url}/214", organiser)).StatusCode);
    }

    [Fact]
    public async Task ABadBibOrName_Gets400()
    {
        using var factory = GroupsFactory();
        using var client = factory.CreateClient();
        var (race, organiser) = await CreateGroupAsync(client);
        var url = $"/sessions/{race.SessionId}/roster";

        Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync(client, HttpMethod.Put, $"{url}/TOOLONG1", organiser, new { name = "Ana" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync(client, HttpMethod.Put, $"{url}/214", organiser, new { name = "  " })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync(client, HttpMethod.Put, $"{url}/214", organiser, new { name = new string('x', 41) })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync(client, HttpMethod.Put, $"{url}/214", organiser, new { name = "Ana", shortName = new string('x', 13) })).StatusCode);
    }

    [Fact]
    public async Task TheRoster_IsForTheOrganiserOnly()
    {
        using var factory = GroupsFactory();
        using var client = factory.CreateClient();
        var (race, organiser) = await CreateGroupAsync(client);
        var other = await AuthTestHelpers.RegisterAsync(client, "other", "OT");
        var url = $"/sessions/{race.SessionId}/roster";
        await SendAsync(client, HttpMethod.Put, $"{url}/214", organiser, new { name = "Ana" });

        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, HttpMethod.Get, url, other)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, HttpMethod.Put, $"{url}/87", other, new { name = "Bo" })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, HttpMethod.Delete, $"{url}/214", other)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync(url)).StatusCode);
    }

    [Fact]
    public async Task TheAdmin_SeesAndChangesAnyGroup()
    {
        using var factory = GroupsFactory();
        using var client = factory.CreateClient();
        var (race, _) = await CreateGroupAsync(client);
        var roster = $"/sessions/{race.SessionId}/roster";

        Assert.Equal(HttpStatusCode.OK, (await SendAsync(client, $"/group-admin/{race.InviteCode}", "test-token")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, "/group-admin/NOSUCHCODE", "test-token")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(client, $"/sessions/{race.SessionId}/entrants", "test-token")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(client, HttpMethod.Put, $"{roster}/214", "test-token", new { name = "Ana" })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(client, roster, "test-token")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync(client, HttpMethod.Delete, $"{roster}/214", "test-token")).StatusCode);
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

    private static Task<HttpResponseMessage> SendAsync(HttpClient client, string url, string accessToken) =>
        SendAsync(client, HttpMethod.Get, url, accessToken);

    private static async Task<HttpResponseMessage> SendAsync(
        HttpClient client, HttpMethod method, string url, string accessToken, object? body = null)
    {
        using var request = AuthTestHelpers.WithUserToken(method, url, accessToken);
        if (body is not null)
            request.Content = JsonContent.Create(body);
        return await client.SendAsync(request);
    }
}
