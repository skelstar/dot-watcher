using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace DotWatcher.Server.Tests;

// "I forgot my password" (see .ai/plans/password-reset.md, step 3): a reset link emailed to a confirmed address.
public class PasswordResetTests
{
    private const string OldPassword = "correct-horse-password";
    private const string NewPassword = "a-brand-new-password";

    [Fact]
    public async Task TheWholeFlow_SetsTheNewPassword_SignsInAndSendsTheChangedEmail()
    {
        using var rig = new Rig();
        await rig.ConfirmedAccountAsync("alice", "alice@example.com");

        var ask = await rig.RequestResetAsync("Alice@Example.com", returnTo: "/code/ABC123");
        Assert.Equal(HttpStatusCode.Accepted, ask.StatusCode);
        Assert.Equal("", await ask.Content.ReadAsStringAsync());

        var mail = await rig.MailAsync(2); // 1 was the confirmation
        Assert.Equal("alice@example.com", mail.To);
        Assert.Equal("reset_password", mail.Kind);
        Assert.Contains("/reset-password#", mail.Text);
        Assert.Contains("/reset-password#", mail.Html);

        var complete = await rig.CompleteAsync(rig.LinkToken("reset-password"), NewPassword);
        Assert.Equal(HttpStatusCode.OK, complete.StatusCode);
        var body = await complete.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("alice", body.GetProperty("user").GetProperty("username").GetString());
        Assert.Equal("/code/ABC123", body.GetProperty("returnTo").GetString());

        // The token it returns is signed in.
        var me = await rig.SendAsync(HttpMethod.Get, "/me", body.GetProperty("accessToken").GetString());
        Assert.Equal(HttpStatusCode.OK, me.StatusCode);

        Assert.Equal(HttpStatusCode.OK, (await rig.SignInAsync("alice", NewPassword)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await rig.SignInAsync("alice@example.com", NewPassword)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await rig.SignInAsync("alice", OldPassword)).StatusCode);

        var changed = await rig.MailAsync(3);
        Assert.Equal("password_changed", changed.Kind);
        Assert.Equal("alice@example.com", changed.To);
    }

    [Fact]
    public async Task AskingAboutAnAddressWithNoAccount_GivesTheSameReply_AndSendsNothing()
    {
        using var rig = new Rig();
        await rig.ConfirmedAccountAsync("alice", "alice@example.com");

        var known = await rig.RequestResetAsync("alice@example.com");
        var unknown = await rig.RequestResetAsync("nobody@example.com");

        Assert.Equal(known.StatusCode, unknown.StatusCode);
        Assert.Equal(await known.Content.ReadAsStringAsync(), await unknown.Content.ReadAsStringAsync());
        Assert.Equal(known.Content.Headers.ContentLength, unknown.Content.Headers.ContentLength);
        await rig.MailAsync(2);
        await rig.NoMoreMailAsync(2);
        Assert.DoesNotContain(rig.Mail.Sent, m => m.To == "nobody@example.com");
    }

    [Fact]
    public async Task AnUnconfirmedAddress_AGuestAndAnAccountWithNoEmail_GetNothing()
    {
        using var rig = new Rig();
        var token = await AuthTestHelpers.RegisterAsync(rig.Client, "pending", "PE");
        await rig.SendAsync(HttpMethod.Post, "/me/email", token, new { email = "pending@example.com" }); // never confirmed
        await AuthTestHelpers.RegisterAsync(rig.Client, "noemail", "NO");
        var sentBefore = rig.Mail.Sent.Length;

        Assert.Equal(HttpStatusCode.Accepted, (await rig.RequestResetAsync("pending@example.com")).StatusCode);
        Assert.Equal(HttpStatusCode.Accepted, (await rig.RequestResetAsync("noemail@example.com")).StatusCode);

        await rig.NoMoreMailAsync(sentBefore);
    }

    [Theory]
    [InlineData("")]
    [InlineData("not-an-email")]
    [InlineData("Sean <sean@example.com>")]
    public async Task ABadAddress_IsRefused(string email)
    {
        using var rig = new Rig();
        Assert.Equal(HttpStatusCode.BadRequest, (await rig.RequestResetAsync(email)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await rig.Client.PostAsJsonAsync("/auth/password-reset", new { })).StatusCode);
        await rig.NoMoreMailAsync(0);
    }

    [Fact]
    public async Task ALink_WorksOnce()
    {
        using var rig = new Rig();
        await rig.ConfirmedAccountAsync("alice", "alice@example.com");
        await rig.RequestResetAsync("alice@example.com");
        await rig.MailAsync(2);
        var link = rig.LinkToken("reset-password");

        Assert.Equal(HttpStatusCode.OK, (await rig.CompleteAsync(link, NewPassword)).StatusCode);
        var again = await rig.CompleteAsync(link, "yet-another-password");
        Assert.Equal(HttpStatusCode.Gone, again.StatusCode);
        Assert.Equal("link_expired", (await again.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("reason").GetString());
        Assert.Equal(HttpStatusCode.OK, (await rig.SignInAsync("alice", NewPassword)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await rig.SignInAsync("alice", "yet-another-password")).StatusCode);
    }

    [Fact]
    public async Task CheckingALink_SaysWhetherItWorksAndForWhom_WithoutUsingItUp()
    {
        using var rig = new Rig();
        await rig.ConfirmedAccountAsync("alice", "alice@example.com");
        await rig.RequestResetAsync("alice@example.com");
        await rig.MailAsync(2);
        var link = rig.LinkToken("reset-password");

        for (var i = 0; i < 2; i++)
        {
            var check = await rig.CheckAsync(link);
            Assert.Equal(HttpStatusCode.OK, check.StatusCode);
            Assert.Equal("alice@example.com", (await check.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("email").GetString());
        }

        Assert.Equal(HttpStatusCode.OK, (await rig.CompleteAsync(link, NewPassword)).StatusCode);
        var after = await rig.CheckAsync(link);
        Assert.Equal(HttpStatusCode.Gone, after.StatusCode);
        Assert.Equal("link_expired", (await after.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("reason").GetString());
    }

    [Fact]
    public async Task CheckingALink_IsGoneWhenItIsExpiredReplacedUnknownOrNotAResetLink()
    {
        using var rig = new Rig();
        var token = await AuthTestHelpers.RegisterAsync(rig.Client, "alice", "AL");
        await rig.SendAsync(HttpMethod.Post, "/me/email", token, new { email = "alice@example.com" });
        var confirmLink = rig.LinkToken("confirm-email");
        await rig.Client.PostAsJsonAsync("/auth/confirm-email", new { token = confirmLink });

        await rig.RequestResetAsync("alice@example.com");
        await rig.MailAsync(2);
        var first = rig.LinkToken("reset-password");
        await rig.RequestResetAsync("alice@example.com");
        await rig.MailAsync(3);
        var second = rig.LinkToken("reset-password");

        Assert.Equal(HttpStatusCode.Gone, (await rig.CheckAsync(first)).StatusCode); // replaced
        Assert.Equal(HttpStatusCode.Gone, (await rig.CheckAsync(confirmLink)).StatusCode); // not a reset link
        Assert.Equal(HttpStatusCode.Gone, (await rig.CheckAsync("not-a-real-token")).StatusCode);
        Assert.Equal(HttpStatusCode.Gone, (await rig.CheckAsync("")).StatusCode);
        Assert.Equal(HttpStatusCode.Gone, (await rig.Client.PostAsJsonAsync("/auth/password-reset/check", new { })).StatusCode);

        rig.Clock.Advance(AccountLinks.ResetLifetime + TimeSpan.FromMinutes(1));
        Assert.Equal(HttpStatusCode.Gone, (await rig.CheckAsync(second)).StatusCode); // expired
    }

    [Fact]
    public async Task ALink_ExpiresAfterAnHour()
    {
        using var rig = new Rig();
        await rig.ConfirmedAccountAsync("alice", "alice@example.com");
        await rig.RequestResetAsync("alice@example.com");
        await rig.MailAsync(2);
        var link = rig.LinkToken("reset-password");

        rig.Clock.Advance(AccountLinks.ResetLifetime + TimeSpan.FromMinutes(1));

        Assert.Equal(HttpStatusCode.Gone, (await rig.CompleteAsync(link, NewPassword)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await rig.SignInAsync("alice", OldPassword)).StatusCode);
    }

    [Fact]
    public async Task ANewerLink_CancelsTheOlderOne()
    {
        using var rig = new Rig();
        await rig.ConfirmedAccountAsync("alice", "alice@example.com");

        await rig.RequestResetAsync("alice@example.com");
        await rig.MailAsync(2);
        var first = rig.LinkToken("reset-password");
        await rig.RequestResetAsync("alice@example.com");
        await rig.MailAsync(3);
        var second = rig.LinkToken("reset-password");

        Assert.NotEqual(first, second);
        Assert.Equal(HttpStatusCode.Gone, (await rig.CompleteAsync(first, NewPassword)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await rig.CompleteAsync(second, NewPassword)).StatusCode);
    }

    [Theory]
    [InlineData("")]
    [InlineData("not-a-real-token")]
    public async Task AnUnknownLink_IsGone(string token)
    {
        using var rig = new Rig();
        Assert.Equal(HttpStatusCode.Gone, (await rig.CompleteAsync(token, NewPassword)).StatusCode);
        Assert.Equal(HttpStatusCode.Gone, (await rig.Client.PostAsJsonAsync("/auth/password-reset/complete", new { password = NewPassword })).StatusCode);
    }

    [Fact]
    public async Task AConfirmationLink_CantResetAPassword()
    {
        using var rig = new Rig();
        var token = await AuthTestHelpers.RegisterAsync(rig.Client, "alice", "AL");
        await rig.SendAsync(HttpMethod.Post, "/me/email", token, new { email = "alice@example.com" });
        var confirmLink = rig.LinkToken("confirm-email");

        Assert.Equal(HttpStatusCode.Gone, (await rig.CompleteAsync(confirmLink, NewPassword)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await rig.SignInAsync("alice", OldPassword)).StatusCode);
    }

    [Fact]
    public async Task ATooShortPassword_IsRefused_AndDoesNotUseUpTheLink()
    {
        using var rig = new Rig();
        await rig.ConfirmedAccountAsync("alice", "alice@example.com");
        await rig.RequestResetAsync("alice@example.com");
        await rig.MailAsync(2);
        var link = rig.LinkToken("reset-password");

        Assert.Equal(HttpStatusCode.BadRequest, (await rig.CompleteAsync(link, "short")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await rig.Client.PostAsJsonAsync("/auth/password-reset/complete", new { token = link })).StatusCode);

        Assert.Equal(HttpStatusCode.OK, (await rig.CompleteAsync(link, NewPassword)).StatusCode);
    }

    [Fact]
    public async Task EveryOtherDevice_IsSignedOut_ButTheNewOneIsSignedIn()
    {
        using var rig = new Rig();
        var phone = await rig.ConfirmedAccountAsync("alice", "alice@example.com");
        Assert.Equal(HttpStatusCode.OK, (await rig.SendAsync(HttpMethod.Get, "/me", phone)).StatusCode);

        // Tokens are stamped to the second, so let the second the phone signed in at pass.
        await Task.Delay(1100);
        await rig.RequestResetAsync("alice@example.com");
        await rig.MailAsync(2);
        var complete = await rig.CompleteAsync(rig.LinkToken("reset-password"), NewPassword);
        var fresh = (await complete.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("accessToken").GetString();

        Assert.Equal(HttpStatusCode.Unauthorized, (await rig.SendAsync(HttpMethod.Get, "/me", phone)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await rig.SendAsync(HttpMethod.Get, "/me", fresh)).StatusCode);
        // And one signed in later is fine.
        var later = (await (await rig.SignInAsync("alice", NewPassword)).Content.ReadFromJsonAsync<JsonElement>()).GetProperty("accessToken").GetString();
        Assert.Equal(HttpStatusCode.OK, (await rig.SendAsync(HttpMethod.Get, "/me", later)).StatusCode);
    }

    [Fact]
    public async Task ALockoutFromFailedSignIns_IsClearedByTheReset()
    {
        using var rig = new Rig();
        await rig.ConfirmedAccountAsync("alice", "alice@example.com");
        for (var i = 0; i < 5; i++)
            Assert.Equal(HttpStatusCode.Unauthorized, (await rig.SignInAsync("alice", "wrong-password-here")).StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, (await rig.SignInAsync("alice", OldPassword)).StatusCode);

        await rig.RequestResetAsync("alice@example.com");
        await rig.MailAsync(2);
        Assert.Equal(HttpStatusCode.OK, (await rig.CompleteAsync(rig.LinkToken("reset-password"), NewPassword)).StatusCode);

        Assert.Equal(HttpStatusCode.OK, (await rig.SignInAsync("alice", NewPassword)).StatusCode);
    }

    [Theory]
    [InlineData("/code/ABC123", "/code/ABC123")]
    [InlineData("/", "/")]
    [InlineData("https://evil.example/login", null)]
    [InlineData("//evil.example", null)]
    [InlineData("/\\evil.example", null)]
    [InlineData("javascript:alert(1)", null)]
    [InlineData("code/ABC123", null)]
    [InlineData("/a b", null)]
    [InlineData("", null)]
    [InlineData(null, null)]
    public async Task OnlyAPageOnOurOwnSite_IsGoneBackTo(string? returnTo, string? expected)
    {
        using var rig = new Rig();
        await rig.ConfirmedAccountAsync("alice", "alice@example.com");
        await rig.RequestResetAsync("alice@example.com", returnTo);
        await rig.MailAsync(2);

        var complete = await rig.CompleteAsync(rig.LinkToken("reset-password"), NewPassword);

        Assert.Equal(HttpStatusCode.OK, complete.StatusCode);
        var value = (await complete.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("returnTo");
        Assert.Equal(expected, value.ValueKind == JsonValueKind.Null ? null : value.GetString());
    }

    [Fact]
    public async Task ResetEmails_AreLimitedPerAddress_PerHour_AndARefusedAskLooksTheSame()
    {
        using var rig = new Rig();
        await rig.ConfirmedAccountAsync("alice", "alice@example.com");

        for (var i = 0; i < AccountLinks.ResetPerAddressPerHour; i++)
            Assert.Equal(HttpStatusCode.Accepted, (await rig.RequestResetAsync("alice@example.com")).StatusCode);
        await rig.MailAsync(1 + AccountLinks.ResetPerAddressPerHour);

        var limited = await rig.RequestResetAsync("alice@example.com");
        Assert.Equal(HttpStatusCode.Accepted, limited.StatusCode);
        await rig.NoMoreMailAsync(1 + AccountLinks.ResetPerAddressPerHour);

        rig.Clock.Advance(TimeSpan.FromMinutes(61));
        Assert.Equal(HttpStatusCode.Accepted, (await rig.RequestResetAsync("alice@example.com")).StatusCode);
        await rig.MailAsync(2 + AccountLinks.ResetPerAddressPerHour);
    }

    [Fact]
    public async Task AskingAboutAddressesWithNoAccount_NeverUsesUpAnyonesAllowance()
    {
        using var rig = new Rig();
        await rig.ConfirmedAccountAsync("alice", "alice@example.com");

        for (var i = 0; i < 20; i++)
            await rig.RequestResetAsync("alice@example.com".Replace("alice", $"stranger{i}"));
        await rig.RequestResetAsync("alice@example.com");

        await rig.MailAsync(2);
        Assert.Equal("reset_password", rig.Mail.Sent[1].Kind);
    }

    [Fact]
    public async Task TheAdminUsersList_SaysWhoHasAConfirmedEmail_WithoutTheAddress()
    {
        using var rig = new Rig();
        await rig.ConfirmedAccountAsync("alice", "alice@example.com");
        await AuthTestHelpers.RegisterAsync(rig.Client, "bobby", "BO");

        var request = new HttpRequestMessage(HttpMethod.Get, "/admin/users");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", "test-token");
        var response = await rig.Client.SendAsync(request);
        var text = await response.Content.ReadAsStringAsync();
        var users = JsonDocument.Parse(text).RootElement.EnumerateArray().ToDictionary(u => u.GetProperty("username").GetString()!);

        Assert.True(users["alice"].GetProperty("emailConfirmed").GetBoolean());
        Assert.False(users["bobby"].GetProperty("emailConfirmed").GetBoolean());
        Assert.DoesNotContain("alice@example.com", text);
    }

    [Fact]
    public void TheLimiter_ForgetsAUsersFailures_WhateverTheAddress()
    {
        var limiter = new AuthAttemptLimiter(new ConfigurationBuilder().AddInMemoryCollection(
            new Dictionary<string, string?> { ["AuthMaxFailedAttempts"] = "1" }).Build());
        limiter.RecordFailure("10.0.0.1:alice");
        limiter.RecordFailure("10.0.0.2:alice");
        limiter.RecordFailure("10.0.0.1:malice");
        Assert.True(limiter.IsLocked("10.0.0.1:alice", out _));

        limiter.ClearForUser("alice");

        Assert.False(limiter.IsLocked("10.0.0.1:alice", out _));
        Assert.False(limiter.IsLocked("10.0.0.2:alice", out _));
        Assert.True(limiter.IsLocked("10.0.0.1:malice", out _)); // a different name isn't touched
    }

    [Theory]
    [InlineData("/code/ABC123", "/code/ABC123")]
    [InlineData("//evil.example", null)]
    [InlineData("/\u0000", null)]
    public void SafeReturnTo_KeepsOnlyPathsOnOurOwnSite(string value, string? expected) =>
        Assert.Equal(expected, AccountLinks.SafeReturnTo(value));

    private sealed class Rig : IDisposable
    {
        public DotWatcherApiFactory Factory { get; } = new();
        public HttpClient Client { get; }
        public FakeMail Mail { get; } = new();
        public ManualTimeProvider Clock { get; } = new();

        public Rig()
        {
            Client = Factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            {
                services.AddSingleton<IEmailSender>(Mail);
                services.AddSingleton<TimeProvider>(Clock);
            })).CreateClient();
        }

        public Task<HttpResponseMessage> SendAsync(HttpMethod method, string url, string? token, object? body = null)
        {
            var request = new HttpRequestMessage(method, url);
            if (token is not null)
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            if (body is not null)
                request.Content = JsonContent.Create(body);
            return Client.SendAsync(request);
        }

        public Task<HttpResponseMessage> RequestResetAsync(string email, string? returnTo = null) =>
            Client.PostAsJsonAsync("/auth/password-reset", new { email, returnTo });

        public Task<HttpResponseMessage> CheckAsync(string token) =>
            Client.PostAsJsonAsync("/auth/password-reset/check", new { token });

        public Task<HttpResponseMessage> CompleteAsync(string token, string password) =>
            Client.PostAsJsonAsync("/auth/password-reset/complete", new { token, password });

        public Task<HttpResponseMessage> SignInAsync(string login, string password) =>
            Client.PostAsJsonAsync("/auth/login", new { username = login, password });

        /// <summary>A full account whose email is confirmed. Returns its access token.</summary>
        public async Task<string> ConfirmedAccountAsync(string username, string email)
        {
            var token = await AuthTestHelpers.RegisterAsync(Client, username, username[..2].ToUpperInvariant());
            Assert.Equal(HttpStatusCode.OK, (await SendAsync(HttpMethod.Post, "/me/email", token, new { email })).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await Client.PostAsJsonAsync("/auth/confirm-email", new { token = LinkToken("confirm-email") })).StatusCode);
            return token;
        }

        /// <summary>The token in the link of the most recent email sent, for the page the link opens.</summary>
        public string LinkToken(string page) =>
            Regex.Match(Mail.Sent[^1].Text, $"/{page}#([A-Za-z0-9_-]+)").Groups[1].Value;

        /// <summary>
        /// The nth email sent (counting from 1). Reset emails go out after the reply, so wait for it to arrive.
        /// </summary>
        public async Task<EmailMessage> MailAsync(int n)
        {
            for (var i = 0; i < 100; i++)
            {
                var sent = Mail.Sent;
                if (sent.Length >= n)
                    return sent[n - 1];
                await Task.Delay(50);
            }

            throw new TimeoutException($"Email {n} was never sent; {Mail.Sent.Length} were.");
        }

        /// <summary>Gives a late email time to turn up, then checks that exactly <paramref name="count"/> were sent.</summary>
        public async Task NoMoreMailAsync(int count)
        {
            await Task.Delay(400);
            Assert.Equal(count, Mail.Sent.Length);
        }

        public void Dispose()
        {
            Client.Dispose();
            Factory.Dispose();
        }
    }

    private sealed class FakeMail : IEmailSender
    {
        private readonly ConcurrentQueue<EmailMessage> _sent = new();

        public EmailMessage[] Sent => _sent.ToArray();

        public string Name => "fake";
        public bool Configured => true;
        public string From => "DotWatcher <no-reply@example.com>";

        public Task SendAsync(EmailMessage message, CancellationToken cancellationToken)
        {
            _sent.Enqueue(message);
            return Task.CompletedTask;
        }
    }

    // Starts at the real time, so the access tokens the server makes stay valid whatever the test advances it by.
    private sealed class ManualTimeProvider : TimeProvider
    {
        private DateTimeOffset _now = DateTimeOffset.UtcNow;

        public override DateTimeOffset GetUtcNow() => _now;

        public void Advance(TimeSpan by) => _now += by;
    }
}
