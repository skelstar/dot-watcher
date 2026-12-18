using System.Net;
using System.Net.Http.Json;
using System.Text;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace DotWatcher.Server.Tests;

// The admin Bots tab (see .ai/plans/bot-dot-army.md): the server relays to the bot service and decides nothing.
public class AdminBotsTests
{
    private static DotWatcherApiFactory Configured() => new()
    {
        Settings = new() { ["Bots:ServiceUrl"] = "http://bot-service.test", ["Bots:ServiceToken"] = "service-token" },
    };

    private static HttpClient ClientWith(DotWatcherApiFactory factory, FakeService service) =>
        factory.WithWebHostBuilder(b => b.ConfigureTestServices(services =>
            services.AddHttpClient<BotServiceClient>().ConfigurePrimaryHttpMessageHandler(() => service))).CreateClient();

    private static HttpRequestMessage Admin(HttpMethod method, string url, object? body = null)
    {
        var request = new HttpRequestMessage(method, url);
        request.Headers.Authorization = new("Bearer", "test-token");
        if (body is not null)
            request.Content = JsonContent.Create(body);
        return request;
    }

    [Fact]
    public async Task WithoutAService_TheListSaysSo_AndSendingIsRefused()
    {
        using var factory = new DotWatcherApiFactory();
        using var client = factory.CreateClient();

        var list = await client.SendAsync(Admin(HttpMethod.Get, "/admin/bots"));
        Assert.Equal(HttpStatusCode.OK, list.StatusCode);
        Assert.Contains("\"configured\":false", await list.Content.ReadAsStringAsync());

        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await client.SendAsync(Admin(HttpMethod.Post, "/admin/bots", new { botId = "a" }))).StatusCode);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await client.SendAsync(Admin(HttpMethod.Delete, "/admin/bots/a"))).StatusCode);
    }

    [Fact]
    public async Task OnlyAnAdmin_CanUseIt()
    {
        using var factory = Configured();
        var service = new FakeService();
        using var client = ClientWith(factory, service);

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/admin/bots")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync("/admin/bots", new { botId = "a" })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.DeleteAsync("/admin/bots/a")).StatusCode);
        Assert.Empty(service.Requests);
    }

    [Fact]
    public async Task Sending_PassesTheBodyOnWithTheServiceToken_AndReturnsTheServicesAnswer()
    {
        using var factory = Configured();
        var service = new FakeService { Status = HttpStatusCode.Accepted, Body = """{"botId":"a","status":"started"}""" };
        using var client = ClientWith(factory, service);

        var response = await client.SendAsync(Admin(HttpMethod.Post, "/admin/bots", new { botId = "a", joinCode = "ABC123" }));

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        Assert.Equal("""{"botId":"a","status":"started"}""", await response.Content.ReadAsStringAsync());
        var sent = Assert.Single(service.Requests);
        Assert.Equal("POST http://bot-service.test/bots", sent.Line);
        Assert.Equal("Bearer service-token", sent.Authorization);
        Assert.Contains("\"joinCode\":\"ABC123\"", sent.Body);
    }

    [Fact]
    public async Task AServiceRefusal_ComesThroughWithItsReason()
    {
        using var factory = Configured();
        var service = new FakeService { Status = HttpStatusCode.BadRequest, Body = """{"error":"paceSecPerKm must be between 120 and 1800."}""" };
        using var client = ClientWith(factory, service);

        var response = await client.SendAsync(Admin(HttpMethod.Post, "/admin/bots", new { botId = "a" }));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("paceSecPerKm", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task TheList_IsWrappedWithConfigured_AndStopGoesToTheService()
    {
        using var factory = Configured();
        var service = new FakeService { Body = """[{"botId":"a","status":"Running"}]""" };
        using var client = ClientWith(factory, service);

        var list = await client.SendAsync(Admin(HttpMethod.Get, "/admin/bots"));
        Assert.Equal("""{"configured":true,"bots":[{"botId":"a","status":"Running"}]}""", await list.Content.ReadAsStringAsync());

        service.Status = HttpStatusCode.NoContent;
        service.Body = "";
        Assert.Equal(HttpStatusCode.NoContent, (await client.SendAsync(Admin(HttpMethod.Delete, "/admin/bots/a"))).StatusCode);
        Assert.Equal("DELETE http://bot-service.test/bots/a", service.Requests[^1].Line);
    }

    [Fact]
    public async Task AnUnreachableService_IsABadGateway_WithAMessage()
    {
        using var factory = Configured();
        var service = new FakeService { Throw = true };
        using var client = ClientWith(factory, service);

        var response = await client.SendAsync(Admin(HttpMethod.Post, "/admin/bots", new { botId = "a" }));

        Assert.Equal(HttpStatusCode.BadGateway, response.StatusCode);
        Assert.Contains("Couldn't reach the bot service", await response.Content.ReadAsStringAsync());
    }

    private sealed class FakeService : HttpMessageHandler
    {
        public HttpStatusCode Status { get; set; } = HttpStatusCode.OK;
        public string Body { get; set; } = "[]";
        public bool Throw { get; set; }
        public List<(string Line, string? Authorization, string Body)> Requests { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (Throw)
                throw new HttpRequestException("down");

            Requests.Add(($"{request.Method} {request.RequestUri}", request.Headers.Authorization?.ToString(),
                request.Content is null ? "" : await request.Content.ReadAsStringAsync(cancellationToken)));
            return new HttpResponseMessage(Status) { Content = new StringContent(Body, Encoding.UTF8, "application/json") };
        }
    }
}
