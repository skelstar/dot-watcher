using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace DotWatcher.Server.Tests;

// Sending email (see .ai/plans/password-reset.md, step 1) and the admin page's Email tab. Tests have no AWS key, so
// email goes to the log, as on a developer's machine; a fake sender stands in for SES.
public class AdminEmailTests
{
    private static HttpRequestMessage Admin(HttpMethod method, string url, object? body = null)
    {
        var request = new HttpRequestMessage(method, url);
        request.Headers.Authorization = new("Bearer", "test-token");
        if (body is not null)
            request.Content = JsonContent.Create(body);
        return request;
    }

    private static HttpClient ClientWith(DotWatcherApiFactory factory, IEmailSender sender) =>
        factory.WithWebHostBuilder(b => b.ConfigureTestServices(services =>
            services.AddSingleton(sender))).CreateClient();

    private static async Task<JsonElement> StatusOf(HttpClient client)
    {
        var response = await client.SendAsync(Admin(HttpMethod.Get, "/admin/email"));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    [Fact]
    public async Task OnlyAnAdmin_CanUseIt()
    {
        using var factory = new DotWatcherApiFactory();
        var sender = new FakeSender();
        using var client = ClientWith(factory, sender);

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/admin/email")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync("/admin/email/test", new { to = "a@example.com" })).StatusCode);
        Assert.Empty(sender.Sent);
    }

    [Fact]
    public async Task WithoutAKey_TheTestEmailIsLogged_AndCounted()
    {
        using var factory = new DotWatcherApiFactory();
        using var client = factory.CreateClient();

        var before = await StatusOf(client);
        Assert.False(before.GetProperty("configured").GetBoolean());
        Assert.Equal(0, before.GetProperty("sentThisMonth").GetInt32());

        var response = await client.SendAsync(Admin(HttpMethod.Post, "/admin/email/test", new { to = "sean@example.com" }));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(body.GetProperty("loggedOnly").GetBoolean());

        var after = await StatusOf(client);
        Assert.Equal(1, after.GetProperty("sentThisMonth").GetInt32());
        Assert.Equal(0, after.GetProperty("failedThisMonth").GetInt32());
        Assert.Equal(JsonValueKind.Null, after.GetProperty("lastFailure").ValueKind);
    }

    [Fact]
    public async Task TheTestEmail_GoesToTheAddressGiven()
    {
        using var factory = new DotWatcherApiFactory();
        var sender = new FakeSender();
        using var client = ClientWith(factory, sender);

        var response = await client.SendAsync(Admin(HttpMethod.Post, "/admin/email/test", new { to = " sean@example.com " }));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var sent = Assert.Single(sender.Sent);
        Assert.Equal("sean@example.com", sent.To);
        Assert.Equal("test", sent.Kind);
        Assert.True((await StatusOf(client)).GetProperty("configured").GetBoolean());
    }

    [Theory]
    [InlineData("")]
    [InlineData("not-an-email")]
    [InlineData("Sean <sean@example.com>")]
    [InlineData("sean@localhost")]
    [InlineData("se an@example.com")]
    public async Task ABadAddress_IsRefused(string to)
    {
        using var factory = new DotWatcherApiFactory();
        var sender = new FakeSender();
        using var client = ClientWith(factory, sender);

        var response = await client.SendAsync(Admin(HttpMethod.Post, "/admin/email/test", new { to }));
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Empty(sender.Sent);
    }

    [Fact]
    public async Task AFailedSend_IsReported_AndShownAsTheLastFailure()
    {
        using var factory = new DotWatcherApiFactory();
        using var client = ClientWith(factory, new FakeSender { Failure = "Email address is not verified." });

        var response = await client.SendAsync(Admin(HttpMethod.Post, "/admin/email/test", new { to = "sean@example.com" }));
        Assert.Equal(HttpStatusCode.BadGateway, response.StatusCode);
        Assert.Contains("not verified", await response.Content.ReadAsStringAsync());

        var status = await StatusOf(client);
        Assert.Equal(0, status.GetProperty("sentThisMonth").GetInt32());
        Assert.Equal(1, status.GetProperty("failedThisMonth").GetInt32());
        var last = status.GetProperty("lastFailure");
        Assert.Equal("test", last.GetProperty("kind").GetString());
        Assert.Equal("Email address is not verified.", last.GetProperty("error").GetString());
    }

    [Fact]
    public void LastMonthsEmails_AreNotCountedThisMonth()
    {
        using var factory = new DotWatcherApiFactory();
        var store = factory.Services.GetRequiredService<SessionStore>();
        var now = DateTimeOffset.UtcNow;
        var monthStart = new DateTimeOffset(now.Year, now.Month, 1, 0, 0, 0, TimeSpan.Zero);
        store.RecordEmailSend("test", "ses", null, monthStart.AddMinutes(-5));
        store.RecordEmailSend("test", "ses", null, monthStart.AddMinutes(5));

        Assert.Equal(1, store.GetEmailSendStats(monthStart).Sent);
    }

    private sealed class FakeSender : IEmailSender
    {
        public List<EmailMessage> Sent { get; } = [];
        public string? Failure { get; init; }

        public string Name => "fake";
        public bool Configured => true;
        public string From => "DotWatcher <no-reply@example.com>";

        public Task SendAsync(EmailMessage message, CancellationToken cancellationToken)
        {
            if (Failure is not null)
                throw new InvalidOperationException(Failure);
            Sent.Add(message);
            return Task.CompletedTask;
        }
    }
}
