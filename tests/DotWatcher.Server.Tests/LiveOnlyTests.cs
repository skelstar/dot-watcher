using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Xunit;

namespace DotWatcher.Server.Tests;

// Watchers (anyone with an invite code) see a session live only: recordings are for admins, trails go back
// 30 minutes, and a session that is over shows nothing.
public class LiveOnlyTests
{
    [Theory]
    [InlineData("recording")]
    [InlineData("recording/meta")]
    public async Task RecordingByInviteCode_NeedsTheAdminToken(string path)
    {
        using var factory = new DotWatcherApiFactory();
        using var client = factory.CreateClient();
        var token = await AuthTestHelpers.RegisterAsync(client, "alice", "Alice");
        var session = await AuthTestHelpers.CreateSessionAsync(client, token);
        await PostAsync(client, session, token, DateTimeOffset.UtcNow);
        var uri = $"/session-invites/{session.InviteCode}/{path}";

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync(uri)).StatusCode);
        // A signed-in owner isn't enough either.
        using var asOwner = AuthTestHelpers.WithUserToken(HttpMethod.Get, uri, token);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.SendAsync(asOwner)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await AuthTestHelpers.GetAsAdminAsync(client, uri)).StatusCode);
    }

    [Fact]
    public async Task Trail_LeavesOutPositionsOlderThan30Minutes()
    {
        using var factory = new DotWatcherApiFactory();
        using var client = factory.CreateClient();
        var token = await AuthTestHelpers.RegisterAsync(client, "alice", "Alice");
        var session = await AuthTestHelpers.CreateSessionAsync(client, token);
        var now = DateTimeOffset.UtcNow;
        await PostAsync(client, session, token, now.AddMinutes(-40));
        await PostAsync(client, session, token, now.AddMinutes(-20));
        await PostAsync(client, session, token, now);

        var lines = await TrailAsync(client, session);

        Assert.Equal(2, lines.Length);
    }

    [Fact]
    public async Task Trail_UnknownInvite_ReturnsNotFound()
    {
        using var factory = new DotWatcherApiFactory();
        using var client = factory.CreateClient();

        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/session-invites/NOPE99/trail")).StatusCode);
    }

    [Fact]
    public async Task EndedSession_ShowsNothingToWatchers_ButAdminsKeepTheRecording()
    {
        using var factory = new DotWatcherApiFactory();
        using var client = factory.CreateClient();
        var token = await AuthTestHelpers.RegisterAsync(client, "alice", "Alice");
        var session = await AuthTestHelpers.CreateSessionAsync(client, token);
        await PostAsync(client, session, token, DateTimeOffset.UtcNow);
        Assert.False((await InfoAsync(client, session)).Ended);
        Assert.NotEmpty(await LocationsAsync(client, session));

        using var end = AuthTestHelpers.WithUserToken(HttpMethod.Post, $"/sessions/{session.SessionId}/end", token);
        Assert.True((await client.SendAsync(end)).IsSuccessStatusCode);

        Assert.True((await InfoAsync(client, session)).Ended);
        Assert.Empty(await LocationsAsync(client, session));
        Assert.Empty(await TrailAsync(client, session));
        var recording = await AuthTestHelpers.GetAsAdminAsync(
            client, $"/session-invites/{session.InviteCode}/recording");
        Assert.Equal(HttpStatusCode.OK, recording.StatusCode);
    }

    [Fact]
    public async Task PastItsEndTime_ASessionIsOverOnlyOnceNobodyIsTracking()
    {
        var clock = new SettableClock();
        using var factory = new DotWatcherApiFactory();
        using var timed = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<TimeProvider>();
            services.AddSingleton<TimeProvider>(clock);
        }));
        using var client = timed.CreateClient();
        var token = await AuthTestHelpers.RegisterAsync(client, "alice", "Alice");
        var session = await AuthTestHelpers.CreateSessionAsync(client, token, maxLengthHours: 1);
        var posted = DateTimeOffset.UtcNow.AddMinutes(50);
        await PostAsync(client, session, token, posted);

        // Ten minutes past the end, but heard from 20 minutes ago: still out.
        clock.Now = posted.AddMinutes(20);
        Assert.False((await InfoAsync(client, session)).Ended);

        clock.Now = posted.AddMinutes(40);
        Assert.True((await InfoAsync(client, session)).Ended);
        Assert.Empty(await LocationsAsync(client, session));
    }

    private static Task<HttpResponseMessage> PostAsync(
        HttpClient client, SessionMembership session, string token, DateTimeOffset at) =>
        LocationsApiTests.PostLocationAsync(
            client, LocationsApiTests.TestLocation("Ignored", session.SessionId) with { Timestamp = at }, token);

    private static async Task<SessionInfo> InfoAsync(HttpClient client, SessionMembership session) =>
        (await client.GetFromJsonAsync<SessionInfo>($"/session-invites/{session.InviteCode}"))!;

    private static async Task<List<List<RunnerPosition>>> LocationsAsync(HttpClient client, SessionMembership session) =>
        (await client.GetFromJsonAsync<List<List<RunnerPosition>>>($"/session-invites/{session.InviteCode}/locations"))!;

    private static async Task<string[]> TrailAsync(HttpClient client, SessionMembership session)
    {
        var response = await client.GetAsync($"/session-invites/{session.InviteCode}/trail");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync();
        return body.Split('\n', StringSplitOptions.RemoveEmptyEntries);
    }

    private sealed class SettableClock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = DateTimeOffset.UtcNow;

        public override DateTimeOffset GetUtcNow() => Now;
    }
}
