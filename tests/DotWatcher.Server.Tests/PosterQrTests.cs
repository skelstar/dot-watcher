using System.Net;
using Xunit;

namespace DotWatcher.Server.Tests;

// A race poster's QR code (.ai/plans/scan-and-run.md, step 5): the admin page asks the server for an SVG of the group's
// join link, for its printable poster.
public class PosterQrTests
{
    private const string Admin = "test-token";

    [Fact]
    public async Task AnAdmin_GetsTheGroupsJoinLink_AsAnSvgQrCode()
    {
        using var factory = new DotWatcherApiFactory();
        using var client = factory.CreateClient();
        var organiser = await AuthTestHelpers.RegisterAsync(client, "organiser", "OR");
        var group = await AuthTestHelpers.CreateSessionAsync(client, organiser, sessionName: "Ridge Run 50k");

        var response = await AuthTestHelpers.GetAsAdminAsync(
            client, $"/admin/groups/{group.SessionId}/poster-qr?webBaseUrl=https%3A%2F%2Fdot-watcher.skelstar.io");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("image/svg+xml", response.Content.Headers.ContentType?.MediaType);
        Assert.Contains("<svg", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task ItNeedsTheAdminToken_AKnownGroup_AndTheWebAddress()
    {
        using var factory = new DotWatcherApiFactory();
        using var client = factory.CreateClient();
        var organiser = await AuthTestHelpers.RegisterAsync(client, "organiser", "OR");
        var group = await AuthTestHelpers.CreateSessionAsync(client, organiser, sessionName: "Ridge Run 50k");
        var path = $"/admin/groups/{group.SessionId}/poster-qr";

        using var asOrganiser = AuthTestHelpers.WithUserToken(HttpMethod.Get, $"{path}?webBaseUrl=https%3A%2F%2Fx.io", organiser);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.SendAsync(asOrganiser)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await AuthTestHelpers.GetAsAdminAsync(client, "/admin/groups/nope/poster-qr?webBaseUrl=https%3A%2F%2Fx.io")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await AuthTestHelpers.GetAsAdminAsync(client, path)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await AuthTestHelpers.GetAsAdminAsync(client, $"{path}?webBaseUrl=javascript:alert(1)")).StatusCode);
    }
}
