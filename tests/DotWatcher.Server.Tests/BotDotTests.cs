using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Xunit;

namespace DotWatcher.Server.Tests;

// Bot-dots, the server side (see .ai/plans/bot-dot-army.md, revisions 3 to 5): a bot posts like a phone with a signed
// token, is kept in memory only, and shows only to the right viewers. Off, nothing changes.
public class BotDotTests
{
    private const double HereLatitude = -41.17;
    private const double HereLongitude = 174.7762;
    private const double NearLatitude = -41.16;

    private static DotWatcherApiFactory Factory(bool enabled = true, string? audience = null)
    {
        var settings = new Dictionary<string, string> { ["Bots:Enabled"] = enabled ? "true" : "false", ["Bots:TokenSecret"] = "test-bot-secret" };
        if (audience is not null)
            settings["Bots:Audience"] = audience;
        return new() { EnabledForAll = [Features.Crew, Features.Casual], Settings = settings };
    }

    private static string Start(DotWatcherApiFactory factory, string id = "b-1", string name = "Bot 1",
        string kind = BotKinds.Ambient, TimeSpan? lasts = null)
    {
        var until = DateTimeOffset.UtcNow + (lasts ?? TimeSpan.FromMinutes(30));
        factory.Services.GetRequiredService<BotDotStore>().Register(new BotIdentity(id, name, kind), until);
        return factory.Services.GetRequiredService<BotTokens>().Issue(id, until);
    }

    // ---- off: nothing changes ----------------------------------------------------------------------

    [Fact]
    public async Task BotToken_IsRefused_WhileBotDotsAreOff()
    {
        using var factory = Factory(enabled: false);
        using var client = factory.CreateClient();
        var token = Start(factory);

        var response = await PostAsync(client, token, NearLatitude);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Live_HasNoBotDots_WhileOff_EvenForAGrantedAccount()
    {
        using var factory = Factory(enabled: false);
        using var client = factory.CreateClient();
        Start(factory);
        var alice = await RunnerAsync(client, "alice");
        await GrantAsync(client, alice);

        var live = await GetLiveAsync(client, alice.AccessToken);

        Assert.Empty(live.RootElement.GetProperty("nearby").EnumerateArray());
    }

    // ---- on: a bot posts like a phone ----------------------------------------------------------------

    [Fact]
    public async Task BotPost_IsAccepted_AndGetsAnEmptyReply()
    {
        using var factory = Factory();
        using var client = factory.CreateClient();
        var token = Start(factory);

        var response = await PostAsync(client, token, NearLatitude);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Empty(json.RootElement.GetProperty("participants").EnumerateArray());
        Assert.Empty(json.RootElement.GetProperty("positions").EnumerateArray());
    }

    [Fact]
    public async Task BotPost_WritesNothingToTheDatabase()
    {
        using var factory = Factory();
        using var client = factory.CreateClient();
        var token = Start(factory);
        var before = CountRows(factory);

        for (var i = 0; i < 3; i++)
            Assert.Equal(HttpStatusCode.OK, (await PostAsync(client, token, NearLatitude)).StatusCode);

        Assert.Equal(before, CountRows(factory));
        Assert.NotNull(factory.Services.GetRequiredService<BotDotStore>().GetPosition("b-1", DateTimeOffset.UtcNow));
    }

    [Fact]
    public async Task BotPost_CannotChangeItsName_OrPostToAnotherSession()
    {
        using var factory = Factory();
        using var client = factory.CreateClient();
        var token = Start(factory, name: "Bot 1");

        var renamed = new LocationUpdate("Mallory", SessionStore.CasualSessionId, NearLatitude, HereLongitude, 90, DateTimeOffset.UtcNow);
        Assert.Equal(HttpStatusCode.OK, (await PostAsync(client, token, renamed)).StatusCode);
        var store = factory.Services.GetRequiredService<BotDotStore>();
        Assert.True(store.TryGet("b-1", DateTimeOffset.UtcNow, out var identity));
        Assert.Equal("Bot 1", identity.Name);

        var elsewhere = renamed with { SessionId = Guid.NewGuid().ToString() };
        Assert.Equal(HttpStatusCode.BadRequest, (await PostAsync(client, token, elsewhere)).StatusCode);
    }

    [Theory]
    [InlineData("forged")]
    [InlineData("expired")]
    [InlineData("other-bot")]
    [InlineData("revoked")]
    public async Task BadBotTokens_AreRefused(string kind)
    {
        using var factory = Factory();
        using var client = factory.CreateClient();
        var good = Start(factory, id: "b-1");
        var tokens = factory.Services.GetRequiredService<BotTokens>();
        var store = factory.Services.GetRequiredService<BotDotStore>();

        var token = kind switch
        {
            "forged" => good[..^1] + (good[^1] == '0' ? '1' : '0'),
            "expired" => tokens.Issue("b-1", DateTimeOffset.UtcNow.AddMinutes(-1)),
            // Bot 2's signature, with bot 1's id in front of it.
            "other-bot" => "bot.b-1." + Start(factory, id: "b-2", name: "Bot 2").Split('.', 3)[2],
            _ => good,
        };
        if (kind == "revoked")
            store.Revoke("b-1");

        Assert.Equal(HttpStatusCode.Unauthorized, (await PostAsync(client, token, NearLatitude)).StatusCode);
    }

    [Fact]
    public async Task OrdinaryUserPosts_AreUnchanged_WhileBotDotsAreOn()
    {
        using var factory = Factory();
        using var client = factory.CreateClient();
        var alice = await RunnerAsync(client, "alice");

        var response = await PostAsync(client, alice.AccessToken, NearLatitude);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await PostAsync(client, "not-a-token", NearLatitude)).StatusCode);
    }

    // ---- who sees them -------------------------------------------------------------------------------

    [Fact]
    public async Task GrantedAccount_SeesBotDots_AndOthersDoNot()
    {
        using var factory = Factory(audience: "granted");
        using var client = factory.CreateClient();
        var token = Start(factory);
        await PostAsync(client, token, NearLatitude);
        var alice = await RunnerAsync(client, "alice");
        var bob = await RunnerAsync(client, "bob");
        await GrantAsync(client, alice);

        var granted = await GetLiveAsync(client, alice.AccessToken);
        var other = await GetLiveAsync(client, bob.AccessToken);

        var dot = Assert.Single(granted.RootElement.GetProperty("nearby").EnumerateArray());
        Assert.True(dot.GetProperty("isBot").GetBoolean());
        Assert.Empty(other.RootElement.GetProperty("nearby").EnumerateArray());
        Assert.DoesNotContain("isBot", other.RootElement.GetRawText());
    }

    [Fact]
    public async Task Everyone_SeesBotDots_WhenTheAudienceIsEveryone()
    {
        using var factory = Factory(audience: "everyone");
        using var client = factory.CreateClient();
        await PostAsync(client, Start(factory), NearLatitude);
        var bob = await RunnerAsync(client, "bob");

        var live = await GetLiveAsync(client, bob.AccessToken);

        Assert.Single(live.RootElement.GetProperty("nearby").EnumerateArray());
    }

    [Fact]
    public async Task ViewerNotVisibleToPeopleNearby_SeesNoBotDots()
    {
        using var factory = Factory(audience: "everyone");
        using var client = factory.CreateClient();
        await PostAsync(client, Start(factory), NearLatitude);
        var hidden = await RunnerAsync(client, "hidden", visible: false);

        var live = await GetLiveAsync(client, hidden.AccessToken);

        Assert.Empty(live.RootElement.GetProperty("nearby").EnumerateArray());
    }

    [Fact]
    public async Task BotDot_IsLeftOut_WhenFarAway_OrWhenItsPositionIsStale()
    {
        using var factory = Factory(audience: "everyone");
        using var client = factory.CreateClient();
        var far = Start(factory, id: "b-far", name: "Far");
        await PostAsync(client, far, -40.0);
        var bob = await RunnerAsync(client, "bob");
        Assert.Empty((await GetLiveAsync(client, bob.AccessToken)).RootElement.GetProperty("nearby").EnumerateArray());

        // Not posting for a minute: gone. (Checked against the store's clock rather than waiting.)
        var store = factory.Services.GetRequiredService<BotDotStore>();
        await PostAsync(client, Start(factory, id: "b-old", name: "Old"), NearLatitude);
        Assert.Empty(store.NearbyAmbient(NearLatitude, HereLongitude, DateTimeOffset.UtcNow.AddMinutes(2)));
        Assert.Single(store.NearbyAmbient(NearLatitude, HereLongitude, DateTimeOffset.UtcNow));
    }

    [Fact]
    public async Task DemoKind_IsNotShownInTheNearbyLayer()
    {
        using var factory = Factory(audience: "everyone");
        using var client = factory.CreateClient();
        await PostAsync(client, Start(factory, kind: "demo"), NearLatitude);
        var bob = await RunnerAsync(client, "bob");

        var live = await GetLiveAsync(client, bob.AccessToken);

        Assert.Empty(live.RootElement.GetProperty("nearby").EnumerateArray());
    }

    // ---- helpers -------------------------------------------------------------------------------------

    private static async Task<AuthResponse> RunnerAsync(HttpClient client, string username, bool visible = true)
    {
        var auth = await AuthTestHelpers.RegisterWithResponseAsync(client, username, username[..2].ToUpperInvariant());
        using (var settings = AuthTestHelpers.WithUserToken(HttpMethod.Put, "/me/casual/settings", auth.AccessToken))
        {
            settings.Content = JsonContent.Create(new { visibleToNonCrew = visible });
            Assert.Equal(HttpStatusCode.OK, (await client.SendAsync(settings)).StatusCode);
        }

        using (var start = AuthTestHelpers.WithUserToken(HttpMethod.Post, "/casual/start", auth.AccessToken))
            Assert.Equal(HttpStatusCode.OK, (await client.SendAsync(start)).StatusCode);

        var response = await PostAsync(client, auth.AccessToken, HereLatitude);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return auth;
    }

    private static async Task GrantAsync(HttpClient client, AuthResponse user)
    {
        using var request = new HttpRequestMessage(HttpMethod.Put, $"/admin/users/{user.User.UserId}/features");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", "test-token");
        request.Content = JsonContent.Create(new { features = new[] { Features.BotDots } });
        Assert.Equal(HttpStatusCode.OK, (await client.SendAsync(request)).StatusCode);
    }

    private static Task<HttpResponseMessage> PostAsync(HttpClient client, string token, double latitude) =>
        PostAsync(client, token, new LocationUpdate(
            "ignored", SessionStore.CasualSessionId, latitude, HereLongitude, 90, DateTimeOffset.UtcNow));

    private static async Task<HttpResponseMessage> PostAsync(HttpClient client, string token, LocationUpdate update)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/location");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        request.Content = JsonContent.Create(update);
        return await client.SendAsync(request);
    }

    private static async Task<JsonDocument> GetLiveAsync(HttpClient client, string accessToken)
    {
        using var request = AuthTestHelpers.WithUserToken(HttpMethod.Get, "/casual/live", accessToken);
        var response = await client.SendAsync(request);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return JsonDocument.Parse(await response.Content.ReadAsStringAsync());
    }

    // Every row in the tables a bot-dot must never touch.
    private static long CountRows(DotWatcherApiFactory factory)
    {
        using var conn = new NpgsqlConnection(
            $"Host=localhost;Port=5432;Database=dotwatcher;Username=dotwatcher;Password=dotwatcher-dev;SearchPath={factory.Schema}");
        conn.Open();
        long total = 0;
        foreach (var table in new[] { "users", "casual_runs", "location_updates", "crew_links", "activity_events" })
        {
            using var cmd = conn.CreateCommand();
            cmd.CommandText = $"SELECT COUNT(*) FROM {table}";
            total += (long)cmd.ExecuteScalar()!;
        }
        return total;
    }
}
