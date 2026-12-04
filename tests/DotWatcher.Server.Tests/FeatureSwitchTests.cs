using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Xunit;

namespace DotWatcher.Server.Tests;

// The features an account can be granted (GET/PUT /admin/features). The ones open to everyone aren't listed.
public class FeatureSwitchTests
{
    [Fact]
    public async Task EveryFeature_IsOnByDefault()
    {
        using var factory = new DotWatcherApiFactory();
        using var client = factory.CreateClient();

        var switches = (await (await SendAsync(client, HttpMethod.Get, "/admin/features", "test-token"))
            .Content.ReadFromJsonAsync<List<FeatureSwitch>>())!;

        Assert.Equal(new[] { "tile-edit" }, switches.Select(s => s.Feature));
        Assert.All(switches, s => Assert.True(s.Enabled));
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

}
