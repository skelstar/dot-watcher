using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using Xunit;

namespace DotWatcher.Server.Tests;

// Sign in with Apple and Google (see .ai/plans/sso-sign-in.md). The tests sign their own ID tokens, with a key the
// server is told is the provider's.
public class SsoTests
{
    private const string Password = "correct-horse-password";

    [Fact]
    public async Task ANewPerson_IsAskedForInitials_ThenGetsAnAccount_AndTheSameOneNextTime()
    {
        using var rig = await Rig.CreateAsync();
        var token = rig.GoogleToken("g-1", "jo@gmail.com");

        var ask = await rig.PostAsync("/auth/google", new { idToken = token });
        Assert.Equal(HttpStatusCode.Conflict, ask.StatusCode);
        var asked = await ask.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("needs_initials", asked.GetProperty("reason").GetString());
        Assert.False(asked.GetProperty("existingAccount").GetBoolean());
        Assert.Null(rig.Store.GetUserByIdentity("google", "g-1")); // nothing made yet

        var made = await rig.SignInAsync("google", token, "JO");
        Assert.StartsWith("sso-", made.User.Username);
        Assert.Equal("JO", made.User.DisplayName);
        Assert.Equal("jo@gmail.com", made.User.Email);
        Assert.False(made.User.NeedsEmail); // Google vouches for it
        Assert.Equal(new[] { "google" }, made.User.Identities);

        var again = await rig.SignInAsync("google", rig.GoogleToken("g-1", "changed@gmail.com"));
        Assert.Equal(made.User.UserId, again.User.UserId);

        // The token works, and GET /me lists the provider by its JSON name.
        var me = await (await rig.SendAsync(HttpMethod.Get, "/me", again.AccessToken)).Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("google", me.GetProperty("identities")[0].GetString());
    }

    [Fact]
    public async Task AnAccountWithNoProvider_HasNoIdentitiesInTheReply()
    {
        using var rig = await Rig.CreateAsync();
        var token = await AuthTestHelpers.RegisterAsync(rig.Client, "alice", "AL");
        var me = await (await rig.SendAsync(HttpMethod.Get, "/me", token)).Content.ReadFromJsonAsync<JsonElement>();
        Assert.False(me.TryGetProperty("identities", out _));
    }

    [Fact]
    public async Task ABadToken_IsRefused()
    {
        using var rig = await Rig.CreateAsync();
        using var otherKey = RSA.Create(2048);

        var bad = new Dictionary<string, string?>
        {
            ["signed by someone else"] = rig.Token("google", "g-1", "jo@gmail.com", key: new RsaSecurityKey(otherKey) { KeyId = "test-key" }),
            ["made for another app"] = rig.Token("google", "g-1", "jo@gmail.com", audience: "someone-elses-app"),
            ["from another issuer"] = rig.Token("google", "g-1", "jo@gmail.com", issuer: "https://evil.example.com"),
            ["an Apple token sent as Google's"] = rig.AppleToken("g-1", "jo@gmail.com"),
            ["expired"] = rig.Token("google", "g-1", "jo@gmail.com", expires: DateTime.UtcNow.AddMinutes(-10)),
            ["not a token"] = "nope",
            ["missing"] = null,
        };

        foreach (var (why, idToken) in bad)
        {
            var response = await rig.PostAsync("/auth/google", new { idToken, displayName = "JO" });
            Assert.True(response.StatusCode == HttpStatusCode.Unauthorized, $"{why}: {response.StatusCode}");
        }
        Assert.Null(rig.Store.GetUserByIdentity("google", "g-1"));
    }

    [Fact]
    public async Task AnAccountWhoseOwnerConfirmedTheAddress_IsLinked()
    {
        using var rig = await Rig.CreateAsync();
        var alice = await AuthTestHelpers.RegisterWithResponseAsync(rig.Client, "alice", "AL");
        rig.ConfirmEmail(alice.User.UserId, "alice@gmail.com");

        var google = await rig.SignInAsync("google", rig.GoogleToken("g-1", "Alice@gmail.com"));
        Assert.Equal(alice.User.UserId, google.User.UserId);
        Assert.Equal("alice", google.User.Username);

        var apple = await rig.SignInAsync("apple", rig.AppleToken("a-1", "alice@gmail.com"));
        Assert.Equal(alice.User.UserId, apple.User.UserId);
        Assert.Equal(new[] { "apple", "google" }, apple.User.Identities);
    }

    [Fact]
    public async Task AnAccountThatOnlyTypedTheAddress_IsNotLinked_ButTheReplySaysThereIsOne()
    {
        using var rig = await Rig.CreateAsync();
        // Anyone can sign up with someone else's address and wait. It's their username too.
        var squatter = await AuthTestHelpers.RegisterWithResponseAsync(rig.Client, "victim@gmail.com", "SQ");

        var ask = await rig.PostAsync("/auth/google", new { idToken = rig.GoogleToken("g-1", "victim@gmail.com") });
        Assert.Equal(HttpStatusCode.Conflict, ask.StatusCode);
        Assert.True((await ask.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("existingAccount").GetBoolean());

        // Making a new one works although the address is a taken username, and the address is confirmed on it.
        var victim = await rig.SignInAsync("google", rig.GoogleToken("g-1", "victim@gmail.com"), "VI");
        Assert.NotEqual(squatter.User.UserId, victim.User.UserId);
        Assert.Equal("victim@gmail.com", victim.User.Email);
        Assert.False(victim.User.NeedsEmail);
        Assert.Empty(rig.Store.GetIdentityProviders(squatter.User.UserId));
    }

    [Fact]
    public async Task AnAddressGoogleCantVouchFor_IsNotLinkedOrConfirmed()
    {
        using var rig = await Rig.CreateAsync();
        var alice = await AuthTestHelpers.RegisterWithResponseAsync(rig.Client, "alice", "AL");
        rig.ConfirmEmail(alice.User.UserId, "alice@outlook.com");

        var ask = await rig.PostAsync("/auth/google", new { idToken = rig.GoogleToken("g-1", "alice@outlook.com") });
        Assert.Equal(HttpStatusCode.Conflict, ask.StatusCode);
        Assert.True((await ask.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("existingAccount").GetBoolean());

        // The address is confirmed on alice's account, so a new one is made without it.
        var other = await rig.SignInAsync("google", rig.GoogleToken("g-1", "alice@outlook.com"), "OT");
        Assert.NotEqual(alice.User.UserId, other.User.UserId);
        Assert.Null(other.User.Email);

        // One nobody has confirmed goes on file, for them to confirm with a link as usual.
        var bob = await rig.SignInAsync("google", rig.GoogleToken("g-2", "bob@outlook.com"), "BO");
        Assert.Equal("bob@outlook.com", bob.User.Email);
        Assert.True(bob.User.NeedsEmail);

        // A Workspace address is one Google can vouch for.
        rig.ConfirmEmail(bob.User.UserId, "bob@club.example.com");
        var workspace = await rig.SignInAsync("google", rig.GoogleToken("g-3", "bob@club.example.com", hostedDomain: "club.example.com"));
        Assert.Equal(bob.User.UserId, workspace.User.UserId);
    }

    [Fact]
    public async Task AnUnverifiedAddress_IsIgnored()
    {
        using var rig = await Rig.CreateAsync();
        var alice = await AuthTestHelpers.RegisterWithResponseAsync(rig.Client, "alice", "AL");
        rig.ConfirmEmail(alice.User.UserId, "alice@gmail.com");

        var other = await rig.SignInAsync("google", rig.Token("google", "g-1", "alice@gmail.com", emailVerified: false), "OT");
        Assert.NotEqual(alice.User.UserId, other.User.UserId);
        Assert.Null(other.User.Email);
        Assert.True(other.User.NeedsEmail);
    }

    [Fact]
    public async Task SignInOnly_NeverMakesAnAccount()
    {
        using var rig = await Rig.CreateAsync();
        var token = rig.GoogleToken("g-1", "jo@gmail.com");

        var none = await rig.PostAsync("/auth/google", new { idToken = token, displayName = "JO", signInOnly = true });
        Assert.Equal(HttpStatusCode.NotFound, none.StatusCode);
        Assert.Equal("no_account", await ReasonAsync(none));
        Assert.Null(rig.Store.GetUserByIdentity("google", "g-1"));

        await rig.SignInAsync("google", token, "JO");
        Assert.Equal(HttpStatusCode.OK, (await rig.PostAsync("/auth/google", new { idToken = token, signInOnly = true })).StatusCode);
    }

    [Fact]
    public async Task AnAccountWithNoPassword_CantSignInWithOne_UntilAResetSetsIt()
    {
        using var rig = await Rig.CreateAsync();
        // An older account has the address as its username, so it comes first when signing in with it.
        await AuthTestHelpers.RegisterAsync(rig.Client, "jo@gmail.com", "OL");
        var jo = await rig.SignInAsync("google", rig.GoogleToken("g-1", "jo@gmail.com"), "JO");

        foreach (var password in new[] { "", " ", "wrong-password" })
        {
            Assert.Equal(HttpStatusCode.Unauthorized, (await rig.PostAsync("/auth/login", new { username = jo.User.Username, password })).StatusCode);
            Assert.Equal(HttpStatusCode.Unauthorized, (await rig.PostAsync("/auth/login", new { username = "jo@gmail.com", password })).StatusCode);
        }
        rig.ClearLockouts();

        var now = DateTimeOffset.UtcNow;
        rig.Store.StartPasswordReset(jo.User.UserId, "jo@gmail.com", null, AccountLinks.Hash("reset"), now, now.AddHours(1));
        Assert.Equal(HttpStatusCode.OK, (await rig.PostAsync("/auth/password-reset/complete", new { token = "reset", password = "a-brand-new-password" })).StatusCode);

        var mine = await rig.PostAsync("/auth/login", new { username = "jo@gmail.com", password = "a-brand-new-password" });
        Assert.Equal(jo.User.UserId, (await mine.Content.ReadFromJsonAsync<AuthResponse>())!.User.UserId);
        var older = await rig.PostAsync("/auth/login", new { username = "jo@gmail.com", password = Password });
        Assert.Equal("OL", (await older.Content.ReadFromJsonAsync<AuthResponse>())!.User.DisplayName);
    }

    [Theory]
    [InlineData("sso-sneaky")]
    [InlineData("guest-sneaky")]
    public async Task TheServersOwnUsernames_CantBeRegistered(string username)
    {
        using var rig = await Rig.CreateAsync();
        Assert.Equal(HttpStatusCode.BadRequest, (await rig.PostAsync("/auth/register", new { username, password = Password, displayName = "SN" })).StatusCode);
    }

    [Fact]
    public async Task AGuest_CanMakeAFullAccount_AndKeepsTheSameOne()
    {
        using var rig = await Rig.CreateAsync();
        var (guest, guestToken) = rig.Guest();

        Assert.Equal(HttpStatusCode.BadRequest, (await rig.SendAsync(HttpMethod.Post, "/me/account/google", guestToken,
            new { idToken = rig.GoogleToken("g-1", "jo@gmail.com") })).StatusCode); // no initials

        var response = await rig.SendAsync(HttpMethod.Post, "/me/account/google", guestToken,
            new { idToken = rig.GoogleToken("g-1", "jo@gmail.com"), displayName = "JO" });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var auth = (await response.Content.ReadFromJsonAsync<AuthResponse>())!;
        Assert.Equal(guest.Id, auth.User.UserId);
        Assert.False(auth.User.IsGuest);
        Assert.Equal("JO", auth.User.DisplayName);
        Assert.Equal("jo@gmail.com", auth.User.Email);
        Assert.False(auth.User.NeedsEmail);
        Assert.Null(rig.Store.GetGuestDeleteAfter(guest.Id)); // no longer due to be deleted

        Assert.Equal(guest.Id, (await rig.SignInAsync("google", rig.GoogleToken("g-1", "jo@gmail.com"))).User.UserId);
    }

    [Fact]
    public async Task AGuest_CantTakeASignInThatIsOnAnotherAccount_AndStaysAGuest()
    {
        using var rig = await Rig.CreateAsync();
        await rig.SignInAsync("google", rig.GoogleToken("g-1", "jo@gmail.com"), "JO");
        var (guest, guestToken) = rig.Guest();

        var taken = await rig.SendAsync(HttpMethod.Post, "/me/account/google", guestToken,
            new { idToken = rig.GoogleToken("g-1", "jo@gmail.com"), displayName = "GU" });
        Assert.Equal(HttpStatusCode.Conflict, taken.StatusCode);
        Assert.Equal("identity_in_use", await ReasonAsync(taken));
        Assert.NotNull(rig.Store.GetGuestDeleteAfter(guest.Id));

        var full = await AuthTestHelpers.RegisterAsync(rig.Client, "alice", "AL");
        var notGuest = await rig.SendAsync(HttpMethod.Post, "/me/account/google", full,
            new { idToken = rig.GoogleToken("g-2", "al@gmail.com"), displayName = "AL" });
        Assert.Equal("not_guest", await ReasonAsync(notGuest));
    }

    [Fact]
    public async Task Linking_KeepsTheAccount_ConfirmsItsAddress_AndSignsInToIt()
    {
        using var rig = await Rig.CreateAsync();
        var alice = await AuthTestHelpers.RegisterWithResponseAsync(rig.Client, "alice@gmail.com", "AL");
        Assert.True(alice.User.NeedsEmail);

        var token = new { idToken = rig.GoogleToken("g-1", "alice@gmail.com") };
        var link = await rig.SendAsync(HttpMethod.Post, "/me/identities/google", alice.AccessToken, token);
        Assert.Equal(HttpStatusCode.OK, link.StatusCode);
        Assert.Equal("google", (await link.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("identities")[0].GetString());
        Assert.Equal(HttpStatusCode.OK, (await rig.SendAsync(HttpMethod.Post, "/me/identities/google", alice.AccessToken, token)).StatusCode); // again is fine

        var signedIn = await rig.SignInAsync("google", rig.GoogleToken("g-1", "alice@gmail.com"));
        Assert.Equal(alice.User.UserId, signedIn.User.UserId);
        Assert.False(signedIn.User.NeedsEmail);
    }

    [Fact]
    public async Task Linking_GivesAnAccountWithNoAddressOne_ButNeverChangesADifferentOne()
    {
        using var rig = await Rig.CreateAsync();
        var plain = await AuthTestHelpers.RegisterWithResponseAsync(rig.Client, "plainname", "PL");
        await rig.SendAsync(HttpMethod.Post, "/me/identities/google", plain.AccessToken, new { idToken = rig.GoogleToken("g-1", "plain@gmail.com") });
        Assert.Equal(("plain@gmail.com", true), rig.Store.GetAccountEmail(plain.User.UserId));

        var work = await AuthTestHelpers.RegisterWithResponseAsync(rig.Client, "work@example.com", "WO");
        await rig.SendAsync(HttpMethod.Post, "/me/identities/google", work.AccessToken, new { idToken = rig.GoogleToken("g-2", "home@gmail.com") });
        Assert.Equal(("work@example.com", false), rig.Store.GetAccountEmail(work.User.UserId));
    }

    [Fact]
    public async Task Linking_IsRefused_ForASignInOnAnotherAccount_ABadToken_OrAGuest()
    {
        using var rig = await Rig.CreateAsync();
        await rig.SignInAsync("google", rig.GoogleToken("g-1", "jo@gmail.com"), "JO");
        var alice = await AuthTestHelpers.RegisterAsync(rig.Client, "alice", "AL");

        var inUse = await rig.SendAsync(HttpMethod.Post, "/me/identities/google", alice, new { idToken = rig.GoogleToken("g-1", "jo@gmail.com") });
        Assert.Equal(HttpStatusCode.Conflict, inUse.StatusCode);
        Assert.Equal("identity_in_use", await ReasonAsync(inUse));

        // Not a 401, which the apps would take as being signed out.
        var bad = await rig.SendAsync(HttpMethod.Post, "/me/identities/google", alice, new { idToken = "nope" });
        Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);
        Assert.Equal("invalid_token", await ReasonAsync(bad));

        var (_, guestToken) = rig.Guest();
        Assert.Equal("guest", await ReasonAsync(await rig.SendAsync(HttpMethod.Post, "/me/identities/google", guestToken, new { idToken = rig.GoogleToken("g-2", "x@gmail.com") })));
        Assert.Equal(HttpStatusCode.Unauthorized, (await rig.SendAsync(HttpMethod.Post, "/me/identities/google", null, new { idToken = rig.GoogleToken("g-2", "x@gmail.com") })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await rig.SendAsync(HttpMethod.Post, "/me/identities/strava", alice, new { idToken = "x" })).StatusCode);
    }

    [Fact]
    public async Task Unlinking_WorksUnlessItsTheOnlyWayIn()
    {
        using var rig = await Rig.CreateAsync();
        var jo = await rig.SignInAsync("google", rig.GoogleToken("g-1", "jo@gmail.com"), "JO");

        var only = await rig.SendAsync(HttpMethod.Delete, "/me/identities/google", jo.AccessToken);
        Assert.Equal(HttpStatusCode.Conflict, only.StatusCode);
        Assert.Equal("only_sign_in", await ReasonAsync(only));

        await rig.SendAsync(HttpMethod.Post, "/me/identities/apple", jo.AccessToken, new { idToken = rig.AppleToken("a-1", "jo@gmail.com"), authorizationCode = "code-1" });
        Assert.Equal(HttpStatusCode.NoContent, (await rig.SendAsync(HttpMethod.Delete, "/me/identities/google", jo.AccessToken)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await rig.SendAsync(HttpMethod.Delete, "/me/identities/google", jo.AccessToken)).StatusCode);
        Assert.Equal(new[] { "apple" }, rig.Store.GetIdentityProviders(jo.User.UserId));
        Assert.Empty(rig.Apple.Revoked);

        // With a password, the last one can go too, and Apple is told.
        var alice = await AuthTestHelpers.RegisterAsync(rig.Client, "alice", "AL");
        await rig.SendAsync(HttpMethod.Post, "/me/identities/apple", alice, new { idToken = rig.AppleToken("a-2", "al@icloud.com"), authorizationCode = "code-2" });
        Assert.Equal(HttpStatusCode.NoContent, (await rig.SendAsync(HttpMethod.Delete, "/me/identities/apple", alice)).StatusCode);
        Assert.Equal(new AppleGrant(Rig.AppleClient, "refresh-code-2"), Assert.Single(rig.Apple.Revoked));
    }

    [Fact]
    public async Task DeletingAnAccount_RemovesItsSignIns_AndRevokesApples()
    {
        using var rig = await Rig.CreateAsync();
        var jo = await rig.SignInAsync("apple", rig.AppleToken("a-1", "jo@icloud.com"), "JO", "code-1");
        await rig.SignInAsync("apple", rig.AppleToken("a-1", "jo@icloud.com"), null, "code-2"); // the first grant is kept
        Assert.Equal(new[] { "code-1" }, rig.Apple.Exchanged);

        Assert.Equal(HttpStatusCode.NoContent, (await rig.SendAsync(HttpMethod.Delete, "/me", jo.AccessToken)).StatusCode);
        Assert.Null(rig.Store.GetUserByIdentity("apple", "a-1"));
        Assert.Equal(new AppleGrant(Rig.AppleClient, "refresh-code-1"), Assert.Single(rig.Apple.Revoked));

        // An admin deleting someone tells Apple too.
        var al = await rig.SignInAsync("apple", rig.AppleToken("a-2", "al@icloud.com"), "AL", "code-3");
        Assert.Equal(HttpStatusCode.NoContent, (await rig.SendAsync(HttpMethod.Delete, $"/admin/users/{al.User.UserId}", "test-token")).StatusCode);
        Assert.Equal(2, rig.Apple.Revoked.Count);
    }

    [Fact]
    public async Task IfAppleGivesNoRefreshToken_SigningInStillWorks_AndTheNextOneTriesAgain()
    {
        using var rig = await Rig.CreateAsync();
        rig.Apple.Fails = true;
        var jo = await rig.SignInAsync("apple", rig.AppleToken("a-1", "jo@icloud.com"), "JO", "code-1");
        Assert.Empty(rig.Store.GetAppleGrants(jo.User.UserId));

        rig.Apple.Fails = false;
        await rig.SignInAsync("apple", rig.AppleToken("a-1", "jo@icloud.com"), null, "code-2");
        Assert.Equal("refresh-code-2", Assert.Single(rig.Store.GetAppleGrants(jo.User.UserId)).RefreshToken);
    }

    [Fact]
    public async Task TheRealAppleClient_NeverThrows_WithNoKeyOrABadOne()
    {
        var grant = new AppleGrant(Rig.AppleClient, "refresh");
        foreach (var settings in new Dictionary<string, string>[]
        {
            [],
            new() { ["Auth:Apple:TeamId"] = "team", ["Auth:Apple:KeyId"] = "key", ["Auth:Apple:PrivateKey"] = "not a key" },
        })
        {
            using var factory = new DotWatcherApiFactory { Settings = settings };
            using var scope = factory.Services.CreateScope();
            var apple = scope.ServiceProvider.GetRequiredService<IAppleTokens>();
            Assert.Null(await apple.ExchangeAsync(Rig.AppleClient, "code", CancellationToken.None));
            await apple.RevokeAsync(grant);
        }
    }

    [Fact]
    public async Task WhileTheSwitchIsOff_NothingIsOffered_AndSigningInIsRefused()
    {
        using var rig = await Rig.CreateAsync(switchedOn: false);
        Assert.Empty(await rig.ProvidersAsync());
        var off = await rig.PostAsync("/auth/google", new { idToken = rig.GoogleToken("g-1", "jo@gmail.com"), displayName = "JO" });
        Assert.Equal(HttpStatusCode.Forbidden, off.StatusCode);
        Assert.Equal("sso_off", await ReasonAsync(off));

        await rig.SwitchAsync(true);
        Assert.Equal(new[] { "apple", "google" }, await rig.ProvidersAsync());
    }

    [Fact]
    public async Task AProviderWithNoClientId_IsNotOffered()
    {
        using var rig = await Rig.CreateAsync(google: "");
        Assert.Equal(new[] { "apple" }, await rig.ProvidersAsync());
        Assert.Equal(HttpStatusCode.NotFound, (await rig.PostAsync("/auth/google", new { idToken = rig.GoogleToken("g-1", "jo@gmail.com") })).StatusCode);
    }

    [Fact]
    public async Task WhenTheProvidersKeysCantBeFetched_ItSaysSo_RatherThanRefusing()
    {
        using var rig = await Rig.CreateAsync();
        rig.Keys.Fails = true;
        var response = await rig.PostAsync("/auth/google", new { idToken = rig.GoogleToken("g-1", "jo@gmail.com"), displayName = "JO" });
        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.Equal("provider_unavailable", await ReasonAsync(response));
    }

    private static async Task<string?> ReasonAsync(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("reason").GetString();

    private sealed class Rig : IDisposable
    {
        public const string AppleClient = "nz.example.app";
        public const string GoogleClient = "google-ios-client";

        private readonly DotWatcherApiFactory _factory;
        private readonly Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<global::Program> _host;

        public HttpClient Client { get; }
        public FakeKeys Keys { get; } = new();
        public FakeApple Apple { get; } = new();
        public SessionStore Store { get; }

        private Rig(string google)
        {
            _factory = new DotWatcherApiFactory
            {
                Settings = new() { ["Auth:Apple:ClientIds"] = AppleClient, ["Auth:Google:ClientIds"] = google },
            };
            _host = _factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            {
                services.AddSingleton<ISsoKeys>(Keys);
                services.AddSingleton<IAppleTokens>(Apple);
            }));
            Client = _host.CreateClient();
            Store = _host.Services.GetRequiredService<SessionStore>();
        }

        public static async Task<Rig> CreateAsync(bool switchedOn = true, string google = $"google-web-client, {GoogleClient}")
        {
            var rig = new Rig(google);
            if (switchedOn)
                await rig.SwitchAsync(true);
            return rig;
        }

        public async Task SwitchAsync(bool on) =>
            Assert.Equal(HttpStatusCode.OK, (await SendAsync(HttpMethod.Put, "/admin/features/sso", "test-token", new { enabled = on })).StatusCode);

        public async Task<string[]> ProvidersAsync() =>
            (await Client.GetFromJsonAsync<JsonElement>("/auth/providers")).GetProperty("providers")
                .EnumerateArray().Select(p => p.GetString()!).ToArray();

        public Task<HttpResponseMessage> PostAsync(string url, object body) => SendAsync(HttpMethod.Post, url, null, body);

        public Task<HttpResponseMessage> SendAsync(HttpMethod method, string url, string? token, object? body = null)
        {
            var request = new HttpRequestMessage(method, url);
            if (token is not null)
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            if (body is not null)
                request.Content = JsonContent.Create(body);
            return Client.SendAsync(request);
        }

        public async Task<AuthResponse> SignInAsync(string provider, string idToken, string? displayName = null, string? authorizationCode = null)
        {
            var response = await PostAsync($"/auth/{provider}", new { idToken, displayName, authorizationCode });
            Assert.True(response.StatusCode == HttpStatusCode.OK, $"{response.StatusCode}: {await response.Content.ReadAsStringAsync()}");
            return (await response.Content.ReadFromJsonAsync<AuthResponse>())!;
        }

        public (UserAccount Account, string Token) Guest()
        {
            var guest = Store.CreateGuest($"request-{Guid.NewGuid():N}", "GU").Account;
            return (guest, _host.Services.GetRequiredService<UserTokenAuth>().CreateToken(guest).Value);
        }

        public void ConfirmEmail(string userId, string email)
        {
            var now = DateTimeOffset.UtcNow;
            var token = AccountLinks.Hash(Guid.NewGuid().ToString());
            Assert.True(Store.StartEmailConfirmation(userId, email, token, now, now.AddHours(1)));
            Assert.Equal(EmailConfirmOutcome.Confirmed, Store.ConfirmEmailLink(token, now).Outcome);
        }

        public void ClearLockouts()
        {
            var limiter = _host.Services.GetRequiredService<AuthAttemptLimiter>();
            limiter.ClearForUser("jo@gmail.com");
        }

        public string GoogleToken(string subject, string email, string? hostedDomain = null) =>
            Token("google", subject, email, hostedDomain: hostedDomain);

        public string AppleToken(string subject, string email) => Token("apple", subject, email);

        public string Token(
            string provider, string subject, string email, string? issuer = null, string? audience = null,
            DateTime? expires = null, bool emailVerified = true, string? hostedDomain = null, SecurityKey? key = null)
        {
            var isApple = provider == "apple";
            var claims = new Dictionary<string, object>
            {
                ["sub"] = subject,
                ["email"] = email,
                // Apple has sent this as text; Google sends a real true or false.
                ["email_verified"] = isApple ? (emailVerified ? "true" : "false") : emailVerified,
            };
            if (hostedDomain is not null)
                claims["hd"] = hostedDomain;

            var expiry = expires ?? DateTime.UtcNow.AddMinutes(10);
            return new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
            {
                Issuer = issuer ?? (isApple ? "https://appleid.apple.com" : "https://accounts.google.com"),
                Audience = audience ?? (isApple ? AppleClient : GoogleClient),
                IssuedAt = expiry.AddMinutes(-10),
                NotBefore = expiry.AddMinutes(-10),
                Expires = expiry,
                Claims = claims,
                SigningCredentials = new SigningCredentials(key ?? Keys.Key, SecurityAlgorithms.RsaSha256),
            });
        }

        public void Dispose()
        {
            Client.Dispose();
            _host.Dispose();
            _factory.Dispose();
        }
    }

    private sealed class FakeKeys : ISsoKeys
    {
        public RsaSecurityKey Key { get; } = new(RSA.Create(2048)) { KeyId = "test-key" };
        public bool Fails { get; set; }

        public Task<IEnumerable<SecurityKey>> GetAsync(string provider, bool refresh, CancellationToken cancellationToken) =>
            Fails ? throw new HttpRequestException("No connection.") : Task.FromResult<IEnumerable<SecurityKey>>([Key]);
    }

    private sealed class FakeApple : IAppleTokens
    {
        private readonly ConcurrentQueue<string> _exchanged = new();
        private readonly ConcurrentQueue<AppleGrant> _revoked = new();

        public bool Fails { get; set; }
        public IReadOnlyCollection<string> Exchanged => _exchanged;
        public IReadOnlyCollection<AppleGrant> Revoked => _revoked;

        public Task<string?> ExchangeAsync(string clientId, string authorizationCode, CancellationToken cancellationToken)
        {
            if (Fails)
                return Task.FromResult<string?>(null);
            _exchanged.Enqueue(authorizationCode);
            return Task.FromResult<string?>($"refresh-{authorizationCode}");
        }

        public Task RevokeAsync(AppleGrant grant)
        {
            _revoked.Enqueue(grant);
            return Task.CompletedTask;
        }
    }
}
