using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Xunit;

namespace DotWatcher.Server.Tests;

// The owner's replay of their group (see .ai/plans/group-admin.md, "Replay").
public class GroupReplayTests
{
    private static DotWatcherApiFactory GroupsFactory() =>
        new() { EnabledForAll = [Features.Crew, Features.Casual, Features.Groups, Features.CreateGroups] };

    [Fact]
    public async Task SignedOut_Gets401_AndAnyoneElse_Gets404()
    {
        using var factory = GroupsFactory();
        using var client = factory.CreateClient();
        var (group, _) = await CreateGroupAsync(client);
        var other = await AuthTestHelpers.RegisterAsync(client, "other", "OT");

        foreach (var path in new[] { "recording/meta", "recording" })
        {
            var url = $"/group-admin/{group.InviteCode}/{path}";
            Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync(url)).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await GetAsync(client, url, other)).StatusCode);
        }
    }

    [Fact]
    public async Task TheAdmin_GetsAnyGroupsReplay()
    {
        using var factory = GroupsFactory();
        using var client = factory.CreateClient();
        var (group, _) = await CreateGroupAsync(client);

        foreach (var path in new[] { "recording/meta", "recording" })
            Assert.Equal(HttpStatusCode.OK, (await GetAsync(client, $"/group-admin/{group.InviteCode}/{path}", "test-token")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await GetAsync(client, "/group-admin/NOSUCHCODE/recording/meta", "test-token")).StatusCode);
    }

    [Fact]
    public async Task TheOwner_GetsAGroupWithNothingRecorded_EvenAfterEndingIt()
    {
        using var factory = GroupsFactory();
        using var client = factory.CreateClient();
        var (group, owner) = await CreateGroupAsync(client);
        using (var end = AuthTestHelpers.WithUserToken(HttpMethod.Post, $"/sessions/{group.SessionId}/end", owner))
            Assert.Equal(HttpStatusCode.NoContent, (await client.SendAsync(end)).StatusCode);

        var response = await GetAsync(client, $"/group-admin/{group.InviteCode.ToLowerInvariant()}/recording/meta", owner);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var info = (await response.Content.ReadFromJsonAsync<GroupReplayInfo>())!;
        Assert.Equal("Ridge Run", info.Name);
        Assert.Null(info.RunStartTimestamp);
    }

    [Fact]
    public async Task TheOwner_GetsMembersPositions_OnlyFromWhileTheyWereInTheGroup()
    {
        using var factory = GroupsFactory();
        using var client = factory.CreateClient();
        var (group, owner) = await CreateGroupAsync(client);
        // Both members have the same initials, so the replay has to tell them apart.
        var first = await AuthTestHelpers.RegisterAsync(client, "first", "AB");
        var second = await AuthTestHelpers.RegisterAsync(client, "second", "AB");
        var outsider = await AuthTestHelpers.RegisterAsync(client, "outsider", "ZZ");
        foreach (var token in new[] { first, second, outsider })
            await StartAsync(client, token);

        // From before they joined: not the group's to see.
        await PostAsync(client, first, -41.10, DateTimeOffset.UtcNow);
        await JoinAsync(client, group, first);
        await JoinAsync(client, group, second);
        await PostAsync(client, first, -41.11, DateTimeOffset.UtcNow);
        await PostAsync(client, second, -41.12, DateTimeOffset.UtcNow);
        await PostAsync(client, outsider, -41.13, DateTimeOffset.UtcNow);
        using (var leave = AuthTestHelpers.WithUserToken(HttpMethod.Delete, $"/me/sessions/{group.SessionId}/membership", second))
            Assert.True((await client.SendAsync(leave)).IsSuccessStatusCode);
        // After they left: not the group's either.
        await PostAsync(client, second, -41.14, DateTimeOffset.UtcNow);

        var response = await GetAsync(client, $"/group-admin/{group.InviteCode}/recording", owner);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var lines = (await response.Content.ReadAsStringAsync())
            .Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Select(line => JsonSerializer.Deserialize<GroupReplayPosition>(line, JsonSerializerOptions.Web)!)
            .ToList();
        Assert.Equal(new[] { -41.11, -41.12 }, lines.Select(l => l.Latitude));
        Assert.Equal(new[] { "AB", "AB 2" }, lines.Select(l => l.RunnerName));
    }

    private static async Task JoinAsync(HttpClient client, SessionMembership group, string accessToken)
    {
        using var request = AuthTestHelpers.WithUserToken(HttpMethod.Post, $"/session-invites/{group.InviteCode}/join", accessToken);
        request.Content = JsonContent.Create(new { role = "runner" });
        Assert.Equal(HttpStatusCode.OK, (await client.SendAsync(request)).StatusCode);
    }

    private static async Task StartAsync(HttpClient client, string accessToken)
    {
        using var request = AuthTestHelpers.WithUserToken(HttpMethod.Post, "/casual/start", accessToken);
        Assert.Equal(HttpStatusCode.OK, (await client.SendAsync(request)).StatusCode);
    }

    private static async Task PostAsync(HttpClient client, string accessToken, double latitude, DateTimeOffset at)
    {
        var post = await LocationsApiTests.PostLocationAsync(
            client,
            new LocationUpdate(
                RunnerName: "ignored",
                SessionId: SessionStore.CasualSessionId,
                Latitude: latitude,
                Longitude: 174.7762,
                Heading: 90,
                Timestamp: at),
            accessToken);
        Assert.Equal(HttpStatusCode.OK, post.StatusCode);
    }

    private static async Task<(SessionMembership Group, string OwnerToken)> CreateGroupAsync(HttpClient client)
    {
        var owner = await AuthTestHelpers.RegisterAsync(client, "owner", "OW");
        using var request = AuthTestHelpers.WithUserToken(HttpMethod.Post, "/sessions", owner);
        request.Content = JsonContent.Create(new { sessionName = "Ridge Run", maxLengthHours = 12 });
        var response = await client.SendAsync(request);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return ((await response.Content.ReadFromJsonAsync<SessionMembership>())!, owner);
    }

    private static async Task<HttpResponseMessage> GetAsync(HttpClient client, string url, string accessToken)
    {
        using var request = AuthTestHelpers.WithUserToken(HttpMethod.Get, url, accessToken);
        return await client.SendAsync(request);
    }
}
