using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Xunit;

namespace DotWatcher.Server.Tests;

// The features an account can be granted (GET/PUT /admin/features). The ones open to everyone aren't listed.
public class FeatureSwitchTests
{
    [Fact]
    public async Task EveryFeature_IsOnByDefault_ExceptGuestJoinAndSso()
    {
        using var factory = new DotWatcherApiFactory();
        using var client = factory.CreateClient();

        var switches = (await (await SendAsync(client, HttpMethod.Get, "/admin/features", "test-token"))
            .Content.ReadFromJsonAsync<List<FeatureSwitch>>())!;

        Assert.Equal(new[] { "tile-edit", "map-pins", "see-bots", "guest-join", "sso" }, switches.Select(s => s.Feature));
        Assert.All(switches.Where(s => !Features.OffUntilSwitchedOn.Contains(s.Feature)), s => Assert.True(s.Enabled));
        // Joining without an account stays off until an admin switches it on (see .ai/plans/scan-and-run.md).
        Assert.False(switches.Single(s => s.Feature == Features.GuestJoin).Enabled);
        // So does signing in with Apple and Google (see .ai/plans/sso-sign-in.md).
        Assert.False(switches.Single(s => s.Feature == Features.Sso).Enabled);
    }

    [Fact]
    public async Task GuestJoin_CanBeSwitchedOnAndOffAgain()
    {
        using var factory = new DotWatcherApiFactory();
        using var client = factory.CreateClient();

        Assert.Equal(HttpStatusCode.OK, (await SendAsync(client, HttpMethod.Put, "/admin/features/guest-join", "test-token", new { enabled = true })).StatusCode);
        var on = (await (await SendAsync(client, HttpMethod.Get, "/admin/features", "test-token")).Content.ReadFromJsonAsync<List<FeatureSwitch>>())!;
        Assert.True(on.Single(s => s.Feature == Features.GuestJoin).Enabled);

        await SendAsync(client, HttpMethod.Put, "/admin/features/guest-join", "test-token", new { enabled = false });
        var off = (await (await SendAsync(client, HttpMethod.Get, "/admin/features", "test-token")).Content.ReadFromJsonAsync<List<FeatureSwitch>>())!;
        Assert.False(off.Single(s => s.Feature == Features.GuestJoin).Enabled);
    }

    [Theory]
    [InlineData(Features.TileEdit)]
    [InlineData(Features.MapPins)]
    [InlineData(Features.SeeBots)]
    public async Task SwitchingAGrantedFeatureOff_TakesItFromTheAccount_AndOnAgainRestoresIt(string feature)
    {
        using var factory = new DotWatcherApiFactory();
        using var client = factory.CreateClient();
        var alice = await AuthTestHelpers.RegisterWithResponseAsync(client, "alice", "AL");
        await SendAsync(client, HttpMethod.Put, $"/admin/users/{alice.User.UserId}/features", "test-token", new { features = new[] { feature } });
        Assert.Contains(feature, await FeaturesAsync(client, alice.AccessToken));

        await SendAsync(client, HttpMethod.Put, $"/admin/features/{feature}", "test-token", new { enabled = false });
        var off = await FeaturesAsync(client, alice.AccessToken);
        Assert.DoesNotContain(feature, off);
        // Only that one: what everyone has is still sent.
        Assert.Contains(Features.Groups, off);

        await SendAsync(client, HttpMethod.Put, $"/admin/features/{feature}", "test-token", new { enabled = true });
        Assert.Contains(feature, await FeaturesAsync(client, alice.AccessToken));
    }

    [Fact]
    public async Task AFeatureOpenToEveryone_CantBeSwitchedOff()
    {
        using var factory = new DotWatcherApiFactory();
        using var client = factory.CreateClient();

        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, HttpMethod.Put, "/admin/features/groups", "test-token", new { enabled = false })).StatusCode);
    }

    [Fact]
    public async Task SetSwitch_RequiresAdminTokenAKnownFeatureAndEnabled()
    {
        using var factory = new DotWatcherApiFactory();
        using var client = factory.CreateClient();

        Assert.Equal(HttpStatusCode.Unauthorized, (await SendAsync(client, HttpMethod.Put, "/admin/features/tile-edit", "wrong", new { enabled = false })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await SendAsync(client, HttpMethod.Get, "/admin/features", "wrong")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, HttpMethod.Put, "/admin/features/nope", "test-token", new { enabled = false })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync(client, HttpMethod.Put, "/admin/features/tile-edit", "test-token", new { })).StatusCode);
    }

    private static async Task<IReadOnlyList<string>> FeaturesAsync(HttpClient client, string accessToken) =>
        (await (await SendAsync(client, HttpMethod.Get, "/me", accessToken)).Content.ReadFromJsonAsync<AuthenticatedUser>())!.Features!;

    private static async Task<HttpResponseMessage> SendAsync(HttpClient client, HttpMethod method, string path, string token, object? body = null)
    {
        using var request = new HttpRequestMessage(method, path);
        if (body is not null)
            request.Content = JsonContent.Create(body);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return await client.SendAsync(request);
    }
}
