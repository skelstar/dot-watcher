using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Npgsql;
using Xunit;

namespace DotWatcher.Server.Tests;

// Watch links: a secret link to one casual run that anyone can open without an account. See
// .ai/plans/casual-tracking.md.
public class CasualWatchTests
{
    private const double Latitude = -41.17;
    private const double Longitude = 174.7762;

    private static DotWatcherApiFactory CasualFactory() =>
        new();

    [Fact]
    public async Task CreateLink_WhenNotOut_IsAConflict()
    {
        using var factory = CasualFactory();
        using var client = factory.CreateClient();
        var alice = await RegisterAsync(client, "alice", "AL");

        var response = await SendAsync(client, HttpMethod.Post, "/casual/watch-link", alice.AccessToken);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Fact]
    public async Task Link_ShowsTheRunnersPosition_WithNoSignIn()
    {
        using var factory = CasualFactory();
        using var client = factory.CreateClient();
        var alice = await RegisterAsync(client, "alice", "AL");
        await StartAndPostAsync(client, alice.AccessToken);
        var link = await CreateLinkAsync(client, alice.AccessToken);

        // No Authorization header at all.
        var response = await client.GetAsync(link.Path);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var view = (await response.Content.ReadFromJsonAsync<CasualWatchView>())!;
        Assert.Equal("AL", view.Label);
        Assert.False(view.Ended);
        Assert.True(view.Live);
        Assert.Equal(Latitude, view.Position!.Latitude);
        Assert.Equal(Longitude, view.Position.Longitude);
        Assert.Contains("no-store", response.Headers.CacheControl!.ToString());
    }

    [Fact]
    public async Task Link_SaysWhenTheNextPositionIsDue_EvenIfThePhonesClockIsWrong()
    {
        using var factory = CasualFactory();
        using var client = factory.CreateClient();
        var alice = await RegisterAsync(client, "alice", "AL");
        await SendAsync(client, HttpMethod.Post, "/casual/start", alice.AccessToken);
        var phoneNow = DateTimeOffset.UtcNow.AddMinutes(-2);
        var post = await LocationsApiTests.PostLocationAsync(
            client,
            new LocationUpdate("ignored", SessionStore.CasualSessionId, Latitude, Longitude, 90, phoneNow, phoneNow.AddMinutes(5)),
            alice.AccessToken);
        Assert.Equal(HttpStatusCode.OK, post.StatusCode);
        var link = await CreateLinkAsync(client, alice.AccessToken);
        var (store, _) = StoreFor(factory, "alice");
        var token = link.Path["/watch/".Length..];

        var position = (await client.GetFromJsonAsync<CasualWatchView>(link.Path))!.Position!;
        var later = store.GetCasualWatchView(token, position.ReceivedAt.AddMinutes(2))!.Position!;
        var overdue = store.GetCasualWatchView(token, position.ReceivedAt.AddMinutes(6))!.Position!;

        Assert.Equal(300, position.UpdateIntervalSeconds!.Value, precision: 1);
        Assert.InRange(position.NextUpdateInSeconds!.Value, 240, 300);
        Assert.Equal(180, later.NextUpdateInSeconds!.Value, precision: 1);
        Assert.Equal(0d, overdue.NextUpdateInSeconds!.Value);
    }

    [Fact]
    public async Task Link_WhenThePhoneDoesntSayWhenItsNextPositionIsDue_LeavesItOut()
    {
        using var factory = CasualFactory();
        using var client = factory.CreateClient();
        var alice = await RegisterAsync(client, "alice", "AL");
        await StartAndPostAsync(client, alice.AccessToken);
        var link = await CreateLinkAsync(client, alice.AccessToken);

        var position = (await client.GetFromJsonAsync<CasualWatchView>(link.Path))!.Position!;

        Assert.Null(position.NextUpdateInSeconds);
        Assert.Null(position.UpdateIntervalSeconds);
    }

    [Fact]
    public async Task Link_ShowsOnlyOneRunner_AndNothingElse()
    {
        using var factory = CasualFactory();
        using var client = factory.CreateClient();
        var alice = await RegisterAsync(client, "alice", "AL");
        await StartAndPostAsync(client, alice.AccessToken);
        var link = await CreateLinkAsync(client, alice.AccessToken);

        var json = await client.GetStringAsync(link.Path);

        using var document = JsonDocument.Parse(json);
        Assert.Equal(
            // pins: the runner's message pins on this run, labelled with their initials (MapPinTests).
            new[] { "ended", "hasRoute", "label", "live", "pins", "position" },
            document.RootElement.EnumerateObject().Select(p => p.Name).Order().ToArray());
        Assert.DoesNotContain(alice.User.UserId, json);
        Assert.DoesNotContain("alice", json);
    }

    [Fact]
    public async Task Link_BeforeTheFirstPosition_HasNoPositionYet()
    {
        using var factory = CasualFactory();
        using var client = factory.CreateClient();
        var alice = await RegisterAsync(client, "alice", "AL");
        await SendAsync(client, HttpMethod.Post, "/casual/start", alice.AccessToken);
        var link = await CreateLinkAsync(client, alice.AccessToken);

        var view = (await client.GetFromJsonAsync<CasualWatchView>(link.Path))!;

        Assert.False(view.Ended);
        Assert.False(view.Live);
        Assert.Null(view.Position);
    }

    [Fact]
    public async Task Link_AfterStop_SaysTheRunEnded_AndGivesNoPosition()
    {
        using var factory = CasualFactory();
        using var client = factory.CreateClient();
        var alice = await RegisterAsync(client, "alice", "AL");
        await StartAndPostAsync(client, alice.AccessToken);
        var link = await CreateLinkAsync(client, alice.AccessToken);

        await SendAsync(client, HttpMethod.Post, "/casual/stop", alice.AccessToken);
        var view = (await client.GetFromJsonAsync<CasualWatchView>(link.Path))!;

        Assert.True(view.Ended);
        Assert.False(view.Live);
        Assert.Null(view.Position);
    }

    [Fact]
    public async Task ANewRun_DoesNotReviveAnOldLink()
    {
        using var factory = CasualFactory();
        using var client = factory.CreateClient();
        var alice = await RegisterAsync(client, "alice", "AL");
        await StartAndPostAsync(client, alice.AccessToken);
        var oldLink = await CreateLinkAsync(client, alice.AccessToken);
        await SendAsync(client, HttpMethod.Post, "/casual/stop", alice.AccessToken);

        await StartAndPostAsync(client, alice.AccessToken);

        var view = (await client.GetFromJsonAsync<CasualWatchView>(oldLink.Path))!;
        Assert.True(view.Ended);
        Assert.Null(view.Position);
    }

    [Fact]
    public async Task EachCall_MakesANewLink_AndAllWorkUntilRevoked()
    {
        using var factory = CasualFactory();
        using var client = factory.CreateClient();
        var alice = await RegisterAsync(client, "alice", "AL");
        await StartAndPostAsync(client, alice.AccessToken);
        var first = await CreateLinkAsync(client, alice.AccessToken);
        var second = await CreateLinkAsync(client, alice.AccessToken);

        Assert.NotEqual(first.Token, second.Token);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync(first.Path)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync(second.Path)).StatusCode);

        var revoke = await SendAsync(client, HttpMethod.Delete, "/casual/watch-link", alice.AccessToken);
        Assert.Equal(HttpStatusCode.NoContent, revoke.StatusCode);

        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(first.Path)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(second.Path)).StatusCode);
    }

    [Fact]
    public async Task Token_IsLongAndRandom()
    {
        using var factory = CasualFactory();
        using var client = factory.CreateClient();
        var alice = await RegisterAsync(client, "alice", "AL");
        await StartAndPostAsync(client, alice.AccessToken);

        var tokens = new HashSet<string>();
        for (var i = 0; i < 5; i++)
            tokens.Add((await CreateLinkAsync(client, alice.AccessToken)).Token);

        Assert.Equal(5, tokens.Count);
        Assert.All(tokens, t => Assert.Matches("^[A-Za-z0-9_-]{22}$", t));
    }

    [Fact]
    public async Task OnlyAHashOfTheSecret_IsStored()
    {
        using var factory = CasualFactory();
        using var client = factory.CreateClient();
        var alice = await RegisterAsync(client, "alice", "AL");
        await StartAndPostAsync(client, alice.AccessToken);
        var link = await CreateLinkAsync(client, alice.AccessToken);

        using var conn = new NpgsqlConnection($"Host=localhost;Port=5432;Database=dotwatcher;Username=dotwatcher;Password=dotwatcher-dev;SearchPath={factory.Schema}");
        conn.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT token_hash FROM casual_watch_links";
        var stored = (string)cmd.ExecuteScalar()!;

        Assert.NotEqual(link.Token, stored);
        Assert.DoesNotContain(link.Token, stored);
        Assert.Equal(64, stored.Length);
    }

    [Theory]
    [InlineData("nope")]
    [InlineData("AAAAAAAAAAAAAAAAAAAAAA")]
    [InlineData("AAAAAAAAAAAAAAAAAAAAAAAAAAAA")]
    public async Task AnUnknownOrMalformedLink_IsNotFound(string token)
    {
        using var factory = CasualFactory();
        using var client = factory.CreateClient();

        var response = await client.GetAsync($"/watch/{token}");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task ManyWrongGuesses_AreLimited_ButAValidLinkStillWorks()
    {
        using var factory = CasualFactory();
        using var client = factory.CreateClient();
        var alice = await RegisterAsync(client, "alice", "AL");
        await StartAndPostAsync(client, alice.AccessToken);
        var link = await CreateLinkAsync(client, alice.AccessToken);

        HttpStatusCode last = default;
        for (var i = 0; i < 125; i++)
            last = (await client.GetAsync("/watch/AAAAAAAAAAAAAAAAAAAAAA")).StatusCode;

        Assert.Equal(HttpStatusCode.TooManyRequests, last);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync(link.Path)).StatusCode);
    }

    [Fact]
    public async Task DeletingTheAccount_RemovesItsLinks()
    {
        using var factory = CasualFactory();
        using var client = factory.CreateClient();
        var alice = await RegisterAsync(client, "alice", "AL");
        await StartAndPostAsync(client, alice.AccessToken);
        var link = await CreateLinkAsync(client, alice.AccessToken);

        var delete = await SendAsync(client, HttpMethod.Delete, "/me", alice.AccessToken);
        Assert.True(delete.IsSuccessStatusCode);

        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(link.Path)).StatusCode);
    }

    // ---- trip links (.ai/plans/trip-links.md) --------------------------------------------------

    [Fact]
    public async Task TripLink_FollowsTheNextRun_AndGivesNoPositionBetween()
    {
        using var factory = CasualFactory();
        using var client = factory.CreateClient();
        var alice = await RegisterAsync(client, "alice", "AL");
        await StartAndPostAsync(client, alice.AccessToken);
        var link = await CreateTripLinkAsync(client, alice.AccessToken, 7);
        Assert.NotNull((await client.GetFromJsonAsync<CasualWatchView>(link.Path))!.Position);

        await SendAsync(client, HttpMethod.Post, "/casual/stop", alice.AccessToken);
        var between = (await client.GetFromJsonAsync<CasualWatchView>(link.Path))!;
        Assert.False(between.Ended);
        Assert.False(between.Live);
        Assert.Null(between.Position);
        Assert.Null(between.Pins);
        Assert.Null(between.Trip!.RunStartedAt);
        Assert.Null(between.Trip.LastHeardAt); // she pressed Stop
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"{link.Path}/route")).StatusCode);

        await StartAndPostAsync(client, alice.AccessToken);
        var next = (await client.GetFromJsonAsync<CasualWatchView>(link.Path))!;
        Assert.True(next.Live);
        Assert.NotNull(next.Position);
        Assert.NotNull(next.Trip!.RunStartedAt);
    }

    [Fact]
    public async Task TripLink_BetweenRuns_SaysNothingAboutWhereTheyAre()
    {
        using var factory = CasualFactory();
        using var client = factory.CreateClient();
        var alice = await RegisterAsync(client, "alice", "AL");
        await StartAndPostAsync(client, alice.AccessToken);
        var link = await CreateTripLinkAsync(client, alice.AccessToken, 3);
        await SendAsync(client, HttpMethod.Post, "/casual/stop", alice.AccessToken);

        var json = JsonSerializer.Deserialize<JsonElement>(await client.GetStringAsync(link.Path));

        Assert.Equal(
            ["ended", "hasRoute", "label", "live", "pins", "position", "trip"],
            json.EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal));
        Assert.Equal(JsonValueKind.Null, json.GetProperty("position").ValueKind);
        Assert.Equal(JsonValueKind.Null, json.GetProperty("pins").ValueKind);
        Assert.False(json.GetProperty("hasRoute").GetBoolean());
        Assert.Equal(
            ["expiresAt", "lastHeardAt", "runStartedAt"],
            json.GetProperty("trip").EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task TripLink_CarriesOnToTheRunAfterALongSilence()
    {
        using var factory = CasualFactory();
        using var client = factory.CreateClient();
        var alice = await RegisterAsync(client, "alice", "AL");
        await StartAndPostAsync(client, alice.AccessToken);
        var runLink = await CreateLinkAsync(client, alice.AccessToken);
        var tripLink = await CreateTripLinkAsync(client, alice.AccessToken, 3);
        var (store, userId) = StoreFor(factory, "alice");

        var later = DateTimeOffset.UtcNow.AddHours(2);
        store.StartCasualRun(userId, later);

        Assert.True(store.GetCasualWatchView(runLink.Token, later)!.Ended);
        var trip = store.GetCasualWatchView(tripLink.Token, later)!;
        Assert.False(trip.Ended);
        Assert.NotNull(trip.Trip!.RunStartedAt);
        Assert.Null(trip.Position); // the new run has none yet, and the old run's isn't shown
    }

    [Fact]
    public async Task TripLink_AfterARunGoesSilent_SaysWhenTheyWereLastHeardFrom()
    {
        using var factory = CasualFactory();
        using var client = factory.CreateClient();
        var alice = await RegisterAsync(client, "alice", "AL");
        await SendAsync(client, HttpMethod.Post, "/casual/start", alice.AccessToken);
        var link = await CreateTripLinkAsync(client, alice.AccessToken, 3);
        await StartAndPostAsync(client, alice.AccessToken);
        var (store, _) = StoreFor(factory, "alice");

        var later = DateTimeOffset.UtcNow.AddHours(2);
        store.PurgeCasualData(later, TimeSpan.FromDays(7));

        var view = store.GetCasualWatchView(link.Token, later)!;
        Assert.Null(view.Position);
        Assert.Null(view.Trip!.RunStartedAt);
        Assert.NotNull(view.Trip.LastHeardAt);
    }

    [Fact]
    public async Task TripLink_DoesNotMentionARunFromBeforeItWasMade()
    {
        using var factory = CasualFactory();
        using var client = factory.CreateClient();
        var alice = await RegisterAsync(client, "alice", "AL");
        await StartAndPostAsync(client, alice.AccessToken);
        var (store, userId) = StoreFor(factory, "alice");
        var later = DateTimeOffset.UtcNow.AddHours(2);
        store.PurgeCasualData(later, TimeSpan.FromDays(7));

        var link = store.CreateTripLink(userId, 3, later, out _)!;

        Assert.Null(store.GetCasualWatchView(link.Token, later)!.Trip!.LastHeardAt);
    }

    [Fact]
    public async Task TripLink_OutlivesThePurgeOfItsFirstRun_UntilItExpires()
    {
        using var factory = CasualFactory();
        using var client = factory.CreateClient();
        var alice = await RegisterAsync(client, "alice", "AL");
        await StartAndPostAsync(client, alice.AccessToken);
        var link = await CreateTripLinkAsync(client, alice.AccessToken, 14);
        var (store, userId) = StoreFor(factory, "alice");

        var day10 = DateTimeOffset.UtcNow.AddDays(10);
        store.PurgeCasualData(day10, TimeSpan.FromDays(7));
        Assert.NotNull(store.GetCasualWatchView(link.Token, day10));
        Assert.Single(store.GetTripLinks(userId, day10));

        var day15 = DateTimeOffset.UtcNow.AddDays(15);
        Assert.Null(store.GetCasualWatchView(link.Token, day15));
        Assert.Empty(store.GetTripLinks(userId, day15));
        store.PurgeCasualData(day15, TimeSpan.FromDays(7));
        Assert.Null(store.GetCasualWatchView(link.Token, day10)); // deleted, not only hidden
    }

    [Fact]
    public async Task TurnOffLinks_EndsTripLinks_EvenWhenNotOut()
    {
        using var factory = CasualFactory();
        using var client = factory.CreateClient();
        var alice = await RegisterAsync(client, "alice", "AL");
        var bob = await RegisterAsync(client, "bob", "BO");
        var link = await CreateTripLinkAsync(client, alice.AccessToken, 3);
        var bobs = await CreateTripLinkAsync(client, bob.AccessToken, 3);

        var revoke = await SendAsync(client, HttpMethod.Delete, "/casual/watch-link", alice.AccessToken);

        Assert.Equal(HttpStatusCode.NoContent, revoke.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(link.Path)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync(bobs.Path)).StatusCode);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-3")]
    [InlineData("30")]
    [InlineData("week")]
    public async Task TripLink_OfAnyOtherLength_IsRefused(string days)
    {
        using var factory = CasualFactory();
        using var client = factory.CreateClient();
        var alice = await RegisterAsync(client, "alice", "AL");

        var response = await SendAsync(client, HttpMethod.Post, $"/casual/watch-link?days={days}", alice.AccessToken);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task TripLinks_AreListedWithoutTheSecret_AndLimited()
    {
        using var factory = CasualFactory();
        using var client = factory.CreateClient();
        var alice = await RegisterAsync(client, "alice", "AL");
        var tokens = new List<string>();
        for (var i = 0; i < SessionStore.MaxTripLinks; i++)
            tokens.Add((await CreateTripLinkAsync(client, alice.AccessToken, 3)).Token);

        var oneMore = await SendAsync(client, HttpMethod.Post, "/casual/watch-link?days=3", alice.AccessToken);
        Assert.Equal(HttpStatusCode.Conflict, oneMore.StatusCode);

        var list = await SendAsync(client, HttpMethod.Get, "/casual/watch-links", alice.AccessToken);
        var json = await list.Content.ReadAsStringAsync();
        Assert.Equal(SessionStore.MaxTripLinks, JsonSerializer.Deserialize<JsonElement>(json).GetArrayLength());
        Assert.All(tokens, t => Assert.DoesNotContain(t, json));
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/casual/watch-links")).StatusCode);
    }

    [Fact]
    public async Task DeletingTheAccount_RemovesItsTripLinks()
    {
        using var factory = CasualFactory();
        using var client = factory.CreateClient();
        var alice = await RegisterAsync(client, "alice", "AL");
        var link = await CreateTripLinkAsync(client, alice.AccessToken, 3);

        Assert.True((await SendAsync(client, HttpMethod.Delete, "/me", alice.AccessToken)).IsSuccessStatusCode);

        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(link.Path)).StatusCode);
    }

    // ---- helpers -------------------------------------------------------------------------------

    private static async Task<AuthResponse> RegisterAsync(HttpClient client, string username, string displayName) =>
        await AuthTestHelpers.RegisterWithResponseAsync(client, username, displayName);

    private static async Task<HttpResponseMessage> SendAsync(
        HttpClient client, HttpMethod method, string url, string accessToken, object? body = null)
    {
        using var request = AuthTestHelpers.WithUserToken(method, url, accessToken);
        if (body is not null)
            request.Content = JsonContent.Create(body);
        return await client.SendAsync(request);
    }

    private static async Task StartAndPostAsync(HttpClient client, string accessToken)
    {
        var start = await SendAsync(client, HttpMethod.Post, "/casual/start", accessToken);
        Assert.Equal(HttpStatusCode.OK, start.StatusCode);
        var post = await LocationsApiTests.PostLocationAsync(
            client,
            new LocationUpdate("ignored", SessionStore.CasualSessionId, Latitude, Longitude, 90, DateTimeOffset.UtcNow),
            accessToken);
        Assert.Equal(HttpStatusCode.OK, post.StatusCode);
    }

    private static (SessionStore Store, string UserId) StoreFor(DotWatcherApiFactory factory, string username)
    {
        var store = (SessionStore)factory.Services.GetService(typeof(SessionStore))!;
        return (store, store.GetUserByUsername(username)!.Id);
    }

    private static async Task<CasualWatchLinkResponse> CreateTripLinkAsync(HttpClient client, string accessToken, int days)
    {
        var response = await SendAsync(client, HttpMethod.Post, $"/casual/watch-link?days={days}", accessToken);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var link = (await response.Content.ReadFromJsonAsync<CasualWatchLinkResponse>())!;
        Assert.Equal($"/watch/{link.Token}", link.Path);
        Assert.NotNull(link.Id);
        Assert.InRange(link.ExpiresAt!.Value, DateTimeOffset.UtcNow.AddDays(days).AddMinutes(-1), DateTimeOffset.UtcNow.AddDays(days));
        return link;
    }

    private static async Task<CasualWatchLinkResponse> CreateLinkAsync(HttpClient client, string accessToken)
    {
        var response = await SendAsync(client, HttpMethod.Post, "/casual/watch-link", accessToken);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var link = (await response.Content.ReadFromJsonAsync<CasualWatchLinkResponse>())!;
        Assert.Equal($"/watch/{link.Token}", link.Path);
        return link;
    }
}
