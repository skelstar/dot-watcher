using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace DotWatcher.Server.Tests;

// Email addresses on accounts, and the emailed link that confirms one (see .ai/plans/password-reset.md, step 2).
public partial class AccountEmailTests
{
    private const string Password = "correct-horse-password";

    [Fact]
    public async Task AnEmailUsername_IsTheAddressOnFile_ButNotConfirmed_AndAPlainOneHasNone()
    {
        using var rig = new Rig();

        // Nobody has proved the address is theirs (a typo would send someone else a reset link), so it needs confirming.
        var withEmail = await AuthTestHelpers.RegisterWithResponseAsync(rig.Client, "sean@example.com", "SK");
        Assert.True(withEmail.User.NeedsEmail);
        Assert.Equal("sean@example.com", withEmail.User.Email);
        Assert.Empty(rig.Mail.Sent); // nothing is sent until they ask

        var plain = await AuthTestHelpers.RegisterWithResponseAsync(rig.Client, "alice", "AL");
        Assert.True(plain.User.NeedsEmail);
        Assert.Null(plain.User.Email);

        // GET /me and sign-in say the same.
        var me = await rig.SendAsync(HttpMethod.Get, "/me", plain.AccessToken);
        Assert.True((await me.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("needsEmail").GetBoolean());
        var meWithEmail = await (await rig.SendAsync(HttpMethod.Get, "/me", withEmail.AccessToken)).Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(meWithEmail.GetProperty("needsEmail").GetBoolean());
        Assert.Equal("sean@example.com", meWithEmail.GetProperty("email").GetString());

        // One tap sends the link for the address already on file; opening it clears needsEmail, which is then left out.
        var ask = await rig.SendAsync(HttpMethod.Post, "/me/email", withEmail.AccessToken, new { email = "sean@example.com" });
        Assert.Equal(HttpStatusCode.OK, ask.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await rig.Client.PostAsJsonAsync("/auth/confirm-email", new { token = rig.LastToken() })).StatusCode);
        var confirmed = await (await rig.SendAsync(HttpMethod.Get, "/me", withEmail.AccessToken)).Content.ReadFromJsonAsync<JsonElement>();
        Assert.False(confirmed.TryGetProperty("needsEmail", out _));
        Assert.Equal("sean@example.com", confirmed.GetProperty("email").GetString());

        var login = await rig.Client.PostAsJsonAsync("/auth/login", new { username = "alice", password = Password });
        Assert.True((await login.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("user").GetProperty("needsEmail").GetBoolean());
    }

    [Fact]
    public async Task AddingAnEmail_SendsALink_AndConfirmingItAllowsSignInByEmail()
    {
        using var rig = new Rig();
        var token = await AuthTestHelpers.RegisterAsync(rig.Client, "alice", "AL");

        var add = await rig.SendAsync(HttpMethod.Post, "/me/email", token, new { email = " Alice@Example.com " });
        Assert.Equal(HttpStatusCode.OK, add.StatusCode);
        Assert.False((await add.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("confirmed").GetBoolean());

        var mail = Assert.Single(rig.Mail.Sent);
        Assert.Equal("alice@example.com", mail.To);
        Assert.Equal("confirm_email", mail.Kind);
        Assert.Contains("/confirm-email#", mail.Text);
        Assert.Contains("/confirm-email#", mail.Html);

        // On file but not confirmed: still needs confirming, and it can't sign in yet.
        var me = await (await rig.SendAsync(HttpMethod.Get, "/me", token)).Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(me.GetProperty("needsEmail").GetBoolean());
        Assert.Equal("alice@example.com", me.GetProperty("email").GetString());
        Assert.Equal(HttpStatusCode.Unauthorized, (await SignIn(rig, "alice@example.com")).StatusCode);

        var confirm = await rig.Client.PostAsJsonAsync("/auth/confirm-email", new { token = rig.LastToken() });
        Assert.Equal(HttpStatusCode.OK, confirm.StatusCode);
        Assert.Equal("alice@example.com", (await confirm.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("email").GetString());

        var after = await (await rig.SendAsync(HttpMethod.Get, "/me", token)).Content.ReadFromJsonAsync<JsonElement>();
        Assert.False(after.TryGetProperty("needsEmail", out _));

        var byEmail = await SignIn(rig, "Alice@Example.com");
        Assert.Equal(HttpStatusCode.OK, byEmail.StatusCode);
        Assert.Equal("alice", (await byEmail.Content.ReadFromJsonAsync<AuthResponse>())!.User.Username);
        Assert.Equal(HttpStatusCode.OK, (await SignIn(rig, "alice")).StatusCode);
    }

    [Fact]
    public async Task ALink_WorksOnce()
    {
        using var rig = new Rig();
        var token = await AuthTestHelpers.RegisterAsync(rig.Client, "alice", "AL");
        await rig.SendAsync(HttpMethod.Post, "/me/email", token, new { email = "alice@example.com" });
        var link = rig.LastToken();

        Assert.Equal(HttpStatusCode.OK, (await rig.Client.PostAsJsonAsync("/auth/confirm-email", new { token = link })).StatusCode);
        var second = await rig.Client.PostAsJsonAsync("/auth/confirm-email", new { token = link });
        Assert.Equal(HttpStatusCode.Gone, second.StatusCode);
        Assert.Equal("link_expired", (await second.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("reason").GetString());
    }

    [Fact]
    public async Task ALink_ExpiresAfterADay()
    {
        using var rig = new Rig();
        var token = await AuthTestHelpers.RegisterAsync(rig.Client, "alice", "AL");
        await rig.SendAsync(HttpMethod.Post, "/me/email", token, new { email = "alice@example.com" });
        var link = rig.LastToken();

        rig.Clock.Advance(AccountLinks.ConfirmEmailLifetime + TimeSpan.FromMinutes(1));

        Assert.Equal(HttpStatusCode.Gone, (await rig.Client.PostAsJsonAsync("/auth/confirm-email", new { token = link })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await SignIn(rig, "alice@example.com")).StatusCode);
    }

    [Theory]
    [InlineData("")]
    [InlineData("not-a-real-token")]
    public async Task AnUnknownLink_IsGone(string token)
    {
        using var rig = new Rig();
        Assert.Equal(HttpStatusCode.Gone, (await rig.Client.PostAsJsonAsync("/auth/confirm-email", new { token })).StatusCode);
        Assert.Equal(HttpStatusCode.Gone, (await rig.Client.PostAsJsonAsync("/auth/confirm-email", new { })).StatusCode);
    }

    [Fact]
    public async Task AskingAgain_CancelsTheEarlierLink()
    {
        using var rig = new Rig();
        var token = await AuthTestHelpers.RegisterAsync(rig.Client, "alice", "AL");

        await rig.SendAsync(HttpMethod.Post, "/me/email", token, new { email = "alice@example.com" });
        var first = rig.LastToken();
        await rig.SendAsync(HttpMethod.Post, "/me/email", token, new { email = "alice@example.com" });
        var second = rig.LastToken();

        Assert.NotEqual(first, second);
        Assert.Equal(HttpStatusCode.Gone, (await rig.Client.PostAsJsonAsync("/auth/confirm-email", new { token = first })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await rig.Client.PostAsJsonAsync("/auth/confirm-email", new { token = second })).StatusCode);
    }

    [Fact]
    public async Task ChangingTheAddress_StopsTheLinkForTheOldOne()
    {
        using var rig = new Rig();
        var token = await AuthTestHelpers.RegisterAsync(rig.Client, "alice", "AL");

        await rig.SendAsync(HttpMethod.Post, "/me/email", token, new { email = "typo@example.com" });
        var typo = rig.LastToken();
        await rig.SendAsync(HttpMethod.Post, "/me/email", token, new { email = "alice@example.com" });
        var right = rig.LastToken();

        Assert.Equal(HttpStatusCode.Gone, (await rig.Client.PostAsJsonAsync("/auth/confirm-email", new { token = typo })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await rig.Client.PostAsJsonAsync("/auth/confirm-email", new { token = right })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await SignIn(rig, "alice@example.com")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await SignIn(rig, "typo@example.com")).StatusCode);
    }

    [Fact]
    public async Task AnAddressAnotherAccountHasConfirmed_IsRefused_ButAnUnconfirmedOneDoesntBlock()
    {
        using var rig = new Rig();
        var alice = await AuthTestHelpers.RegisterAsync(rig.Client, "alice", "AL");
        var bob = await AuthTestHelpers.RegisterAsync(rig.Client, "bobby", "BO");
        var carol = await AuthTestHelpers.RegisterAsync(rig.Client, "carol", "CA");

        // Alice confirms it; Bob is turned away and no email is sent to the address.
        await rig.SendAsync(HttpMethod.Post, "/me/email", alice, new { email = "shared@example.com" });
        await rig.Client.PostAsJsonAsync("/auth/confirm-email", new { token = rig.LastToken() });
        var sentBefore = rig.Mail.Sent.Count;

        var refused = await rig.SendAsync(HttpMethod.Post, "/me/email", bob, new { email = "SHARED@example.com" });
        Assert.Equal(HttpStatusCode.Conflict, refused.StatusCode);
        Assert.Equal("email_taken", (await refused.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("reason").GetString());
        Assert.Equal(sentBefore, rig.Mail.Sent.Count);

        // Two accounts can both be waiting to confirm one address; the first to click gets it.
        await rig.SendAsync(HttpMethod.Post, "/me/email", bob, new { email = "pending@example.com" });
        var bobsLink = rig.LastToken();
        Assert.Equal(HttpStatusCode.OK, (await rig.SendAsync(HttpMethod.Post, "/me/email", carol, new { email = "pending@example.com" })).StatusCode);
        var carolsLink = rig.LastToken();

        Assert.Equal(HttpStatusCode.OK, (await rig.Client.PostAsJsonAsync("/auth/confirm-email", new { token = carolsLink })).StatusCode);
        var late = await rig.Client.PostAsJsonAsync("/auth/confirm-email", new { token = bobsLink });
        Assert.Equal(HttpStatusCode.Conflict, late.StatusCode);
        Assert.Equal("carol", (await (await SignIn(rig, "pending@example.com")).Content.ReadFromJsonAsync<AuthResponse>())!.User.Username);
    }

    [Fact]
    public async Task ARegistrationWithAnAddressAnotherAccountConfirmed_IsRefused()
    {
        using var rig = new Rig();
        var carol = await AuthTestHelpers.RegisterAsync(rig.Client, "carol", "CA");
        await rig.SendAsync(HttpMethod.Post, "/me/email", carol, new { email = "dan@example.com" });
        await rig.Client.PostAsJsonAsync("/auth/confirm-email", new { token = rig.LastToken() });

        var register = await rig.Client.PostAsJsonAsync("/auth/register", new { username = "dan@example.com", password = Password, displayName = "DA" });

        Assert.Equal(HttpStatusCode.Conflict, register.StatusCode);
        // Carol still signs in by her confirmed address.
        Assert.Equal("carol", (await (await SignIn(rig, "dan@example.com")).Content.ReadFromJsonAsync<AuthResponse>())!.User.Username);
    }

    [Fact]
    public async Task AUsername_ComesFirst_ThenTheAccountThatConfirmedTheAddress()
    {
        using var rig = new Rig();
        var store = rig.Factory.Services.GetRequiredService<SessionStore>();
        // An old account whose username is an address that a newer account has since confirmed as its email.
        Assert.True(store.CreateUser(new UserAccount(Guid.NewGuid().ToString("N"), "old@example.com", "OL", PasswordHasher.Hash("old-password-here"))));
        var carol = await AuthTestHelpers.RegisterAsync(rig.Client, "carol", "CA");
        await rig.SendAsync(HttpMethod.Post, "/me/email", carol, new { email = "old@example.com" });
        await rig.Client.PostAsJsonAsync("/auth/confirm-email", new { token = rig.LastToken() });

        var login = await rig.Client.PostAsJsonAsync("/auth/login", new { username = "old@example.com", password = "old-password-here" });
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        Assert.Equal("old@example.com", (await login.Content.ReadFromJsonAsync<AuthResponse>())!.User.Username);
        // Carol's password never opens the old account, only her own: she confirmed the address (see .ai/plans/sso-sign-in.md).
        var carols = await SignIn(rig, "old@example.com");
        Assert.Equal(HttpStatusCode.OK, carols.StatusCode);
        Assert.Equal("carol", (await carols.Content.ReadFromJsonAsync<AuthResponse>())!.User.Username);
        // A password that is neither's opens nothing.
        var neither = await rig.Client.PostAsJsonAsync("/auth/login", new { username = "old@example.com", password = "neither-of-them" });
        Assert.Equal(HttpStatusCode.Unauthorized, neither.StatusCode);
    }

    [Fact]
    public async Task AConfirmedEmail_CantBeReplaced_ButAskingForTheSameOneIsFine()
    {
        using var rig = new Rig();
        var token = await AuthTestHelpers.RegisterAsync(rig.Client, "alice", "AL");
        await rig.SendAsync(HttpMethod.Post, "/me/email", token, new { email = "alice@example.com" });
        await rig.Client.PostAsJsonAsync("/auth/confirm-email", new { token = rig.LastToken() });
        var sent = rig.Mail.Sent.Count;

        var other = await rig.SendAsync(HttpMethod.Post, "/me/email", token, new { email = "other@example.com" });
        Assert.Equal(HttpStatusCode.Conflict, other.StatusCode);
        Assert.Equal("email_already_set", (await other.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("reason").GetString());

        var same = await rig.SendAsync(HttpMethod.Post, "/me/email", token, new { email = "ALICE@example.com" });
        Assert.Equal(HttpStatusCode.OK, same.StatusCode);
        Assert.True((await same.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("confirmed").GetBoolean());
        Assert.Equal(sent, rig.Mail.Sent.Count);
        Assert.Equal(HttpStatusCode.OK, (await SignIn(rig, "alice@example.com")).StatusCode);
    }

    [Fact]
    public async Task OnlyASignedInFullAccount_CanAddAnEmail()
    {
        using var rig = new Rig();
        var token = await AuthTestHelpers.RegisterAsync(rig.Client, "alice", "AL");
        var store = rig.Factory.Services.GetRequiredService<SessionStore>();
        var guest = store.CreateGuest("request-id-for-a-guest-1", "GU").Account;
        var guestToken = rig.Factory.Services.GetRequiredService<UserTokenAuth>().CreateToken(guest).Value;

        Assert.Equal(HttpStatusCode.Unauthorized, (await rig.SendAsync(HttpMethod.Post, "/me/email", null, new { email = "a@example.com" })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await rig.SendAsync(HttpMethod.Post, "/me/email", guestToken, new { email = "a@example.com" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await rig.SendAsync(HttpMethod.Post, "/me/email", token, new { email = "nope" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await rig.SendAsync(HttpMethod.Post, "/me/email", token, new { })).StatusCode);
        Assert.Empty(rig.Mail.Sent);

        // A guest is never asked for an email.
        var me = await (await rig.SendAsync(HttpMethod.Get, "/me", guestToken)).Content.ReadFromJsonAsync<JsonElement>();
        Assert.False(me.TryGetProperty("needsEmail", out _));
    }

    [Fact]
    public async Task ConfirmationEmails_AreLimitedPerAccount_PerHour()
    {
        using var rig = new Rig();
        var token = await AuthTestHelpers.RegisterAsync(rig.Client, "alice", "AL");

        for (var i = 0; i < AccountLinks.ConfirmEmailPerAccountPerHour; i++)
            Assert.Equal(HttpStatusCode.OK, (await rig.SendAsync(HttpMethod.Post, "/me/email", token, new { email = $"a{i}@example.com" })).StatusCode);

        var limited = await rig.SendAsync(HttpMethod.Post, "/me/email", token, new { email = "again@example.com" });
        Assert.Equal(HttpStatusCode.TooManyRequests, limited.StatusCode);
        Assert.True(limited.Headers.Contains("Retry-After"));
        Assert.Equal(AccountLinks.ConfirmEmailPerAccountPerHour, rig.Mail.Sent.Count);

        rig.Clock.Advance(TimeSpan.FromMinutes(61));
        Assert.Equal(HttpStatusCode.OK, (await rig.SendAsync(HttpMethod.Post, "/me/email", token, new { email = "again@example.com" })).StatusCode);
    }

    [Fact]
    public async Task AFailedSend_ReportsIt_AndTheNextTryWorks()
    {
        using var rig = new Rig();
        var token = await AuthTestHelpers.RegisterAsync(rig.Client, "alice", "AL");

        rig.Mail.Failure = "Email address is not verified.";
        var failed = await rig.SendAsync(HttpMethod.Post, "/me/email", token, new { email = "alice@example.com" });
        Assert.Equal(HttpStatusCode.BadGateway, failed.StatusCode);
        Assert.DoesNotContain("not verified", await failed.Content.ReadAsStringAsync());

        rig.Mail.Failure = null;
        Assert.Equal(HttpStatusCode.OK, (await rig.SendAsync(HttpMethod.Post, "/me/email", token, new { email = "alice@example.com" })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await rig.Client.PostAsJsonAsync("/auth/confirm-email", new { token = rig.LastToken() })).StatusCode);
    }

    [Fact]
    public async Task AGuestWhoMakesAnAccountWithAnEmailUsername_HasThatEmailOnFile_ToConfirm()
    {
        using var rig = new Rig();
        var store = rig.Factory.Services.GetRequiredService<SessionStore>();
        var guest = store.CreateGuest("request-id-for-a-guest-2", "GU").Account;
        var guestToken = rig.Factory.Services.GetRequiredService<UserTokenAuth>().CreateToken(guest).Value;

        var response = await rig.SendAsync(HttpMethod.Post, "/me/account", guestToken,
            new { username = "jt@example.com", password = Password, displayName = "JT" });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var auth = (await response.Content.ReadFromJsonAsync<AuthResponse>())!;
        Assert.True(auth.User.NeedsEmail);
        Assert.Equal("jt@example.com", auth.User.Email);
    }

    [Fact]
    public void OnStart_AnEmailUsernameBecomesTheAddressOnFile_Unconfirmed_ButNothingElseDoes()
    {
        using var factory = new DotWatcherApiFactory();
        var store = factory.Services.GetRequiredService<SessionStore>();
        var oldEmail = Guid.NewGuid().ToString("N");
        var plain = Guid.NewGuid().ToString("N");
        var guest = store.CreateGuest("request-id-for-a-guest-3", "GU").Account;
        Assert.True(store.CreateUser(new UserAccount(oldEmail, "old@example.com", "OL", PasswordHasher.Hash(Password))));
        Assert.True(store.CreateUser(new UserAccount(plain, "plainname", "PL", PasswordHasher.Hash(Password))));

        store.Initialize(); // runs on every start, so accounts made before email existed are picked up

        var (email, confirmed) = store.GetAccountEmail(oldEmail);
        Assert.Equal("old@example.com", email);
        Assert.False(confirmed);
        Assert.Null(store.GetAccountEmail(plain).Email);
        Assert.Null(store.GetAccountEmail(guest.Id).Email);
    }

    [Fact]
    public void OnStart_AUsernameThatIsAnotherAccountsConfirmedAddress_DoesntStopTheServerOrTakeIt()
    {
        using var factory = new DotWatcherApiFactory();
        var store = factory.Services.GetRequiredService<SessionStore>();
        var holder = Guid.NewGuid().ToString("N");
        var squatter = Guid.NewGuid().ToString("N");
        Assert.True(store.CreateUser(new UserAccount(holder, "holder", "HO", PasswordHasher.Hash(Password))));
        Assert.True(store.StartEmailConfirmation(holder, "taken@example.com", AccountLinks.Hash("t"), DateTimeOffset.UtcNow, DateTimeOffset.UtcNow.AddHours(1)));
        Assert.Equal(EmailConfirmOutcome.Confirmed, store.ConfirmEmailLink(AccountLinks.Hash("t"), DateTimeOffset.UtcNow).Outcome);
        Assert.True(store.CreateUser(new UserAccount(squatter, "taken@example.com", "SQ", PasswordHasher.Hash(Password))));

        store.Initialize(); // must not fail on the clash

        // The username's own address is on file but unconfirmed, so it can't sign in or be sent a reset link; the
        // account that confirmed it keeps it.
        var (squatterEmail, squatterConfirmed) = store.GetAccountEmail(squatter);
        Assert.Equal("taken@example.com", squatterEmail);
        Assert.False(squatterConfirmed);
        var (heldEmail, held) = store.GetAccountEmail(holder);
        Assert.Equal("taken@example.com", heldEmail);
        Assert.True(held);
    }

    [Fact]
    public void TheLimiter_RefusesPastTheMaximum_AndReopensAfterTheWindow()
    {
        var clock = new ManualTimeProvider();
        var limiter = new EmailLimiter(clock);
        var window = TimeSpan.FromHours(1);

        Assert.True(limiter.TryAcquire("a", 2, window, out _));
        clock.Advance(TimeSpan.FromMinutes(10));
        Assert.True(limiter.TryAcquire("a", 2, window, out _));
        Assert.False(limiter.TryAcquire("a", 2, window, out var retryAfter));
        Assert.Equal(TimeSpan.FromMinutes(50), retryAfter);
        Assert.True(limiter.TryAcquire("b", 2, window, out _)); // another key has its own count

        clock.Advance(TimeSpan.FromMinutes(51));
        Assert.True(limiter.TryAcquire("a", 2, window, out _));
    }

    [Fact]
    public void TheToken_IsLong_RandomAndOnlyItsHashIsKept()
    {
        var a = AccountLinks.NewToken();
        var b = AccountLinks.NewToken();

        Assert.NotEqual(a, b);
        Assert.True(a.Length >= 43);
        Assert.Matches("^[A-Za-z0-9_-]+$", a);
        Assert.NotEqual(a, AccountLinks.Hash(a));
        Assert.Equal(AccountLinks.Hash(a), AccountLinks.Hash(a));
    }

    private static Task<HttpResponseMessage> SignIn(Rig rig, string login) =>
        rig.Client.PostAsJsonAsync("/auth/login", new { username = login, password = Password });

    [GeneratedRegex(@"/confirm-email#([A-Za-z0-9_-]+)")]
    private static partial Regex LinkToken();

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

        /// <summary>The token in the link of the most recent email sent.</summary>
        public string LastToken() => LinkToken().Match(Mail.Sent[^1].Text).Groups[1].Value;

        public void Dispose()
        {
            Client.Dispose();
            Factory.Dispose();
        }
    }

    private sealed class FakeMail : IEmailSender
    {
        public List<EmailMessage> Sent { get; } = [];
        public string? Failure { get; set; }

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

    // Starts at the real time, so the access tokens the server makes stay valid whatever the test advances it by.
    private sealed class ManualTimeProvider : TimeProvider
    {
        private DateTimeOffset _now = DateTimeOffset.UtcNow;

        public override DateTimeOffset GetUtcNow() => _now;

        public void Advance(TimeSpan by) => _now += by;
    }
}
