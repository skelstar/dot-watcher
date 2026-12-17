using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Xunit;

namespace DotWatcher.Server.Tests;

// The admin page's Crew tab (/admin/crew): make and remove crew links by hand.
public class AdminCrewTests
{
    private const string Admin = "test-token";

    [Fact]
    public async Task AddThenRemove_ChangesBothPeoplesCrew()
    {
        using var factory = new DotWatcherApiFactory();
        using var client = factory.CreateClient();
        var kiri = await AuthTestHelpers.RegisterAsync(client, "kiri", "Kiri");
        var mia = await AuthTestHelpers.RegisterAsync(client, "mia", "Mia");

        var added = await SendAsync(client, HttpMethod.Post, "/admin/crew", Admin, new { usernameA = "Kiri", usernameB = "mia" });
        Assert.Equal(HttpStatusCode.NoContent, added.StatusCode);

        var kiriCrew = await CrewAsync(client, kiri);
        var miaCrew = await CrewAsync(client, mia);
        Assert.Single(kiriCrew.Crew);
        Assert.Single(miaCrew.Crew);

        var removed = await SendAsync(client, HttpMethod.Delete,
            $"/admin/crew/{miaCrew.Crew[0].UserId}/{kiriCrew.Crew[0].UserId}", Admin);
        Assert.Equal(HttpStatusCode.NoContent, removed.StatusCode);
        Assert.Empty((await CrewAsync(client, kiri)).Crew);
        Assert.Empty((await CrewAsync(client, mia)).Crew);
    }

    [Fact]
    public async Task Add_RefusesUnknownAccountsAndTheSamePersonTwice()
    {
        using var factory = new DotWatcherApiFactory();
        using var client = factory.CreateClient();
        await AuthTestHelpers.RegisterAsync(client, "kiri", "Kiri");

        var unknown = await SendAsync(client, HttpMethod.Post, "/admin/crew", Admin, new { usernameA = "kiri", usernameB = "nobody" });
        Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);

        var same = await SendAsync(client, HttpMethod.Post, "/admin/crew", Admin, new { usernameA = "kiri", usernameB = "kiri" });
        Assert.Equal(HttpStatusCode.BadRequest, same.StatusCode);
    }

    [Fact]
    public async Task NeedsTheAdminToken()
    {
        using var factory = new DotWatcherApiFactory();
        using var client = factory.CreateClient();

        var response = await SendAsync(client, HttpMethod.Post, "/admin/crew", "wrong", new { usernameA = "a", usernameB = "b" });
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    private static async Task<CrewOverview> CrewAsync(HttpClient client, string token)
    {
        var response = await SendAsync(client, HttpMethod.Get, "/me/crew", token);
        return (await response.Content.ReadFromJsonAsync<CrewOverview>())!;
    }

    private static async Task<HttpResponseMessage> SendAsync(
        HttpClient client, HttpMethod method, string path, string token, object? body = null)
    {
        using var request = new HttpRequestMessage(method, path);
        if (body is not null)
            request.Content = JsonContent.Create(body);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return await client.SendAsync(request);
    }
}
