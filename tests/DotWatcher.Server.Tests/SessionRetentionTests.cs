using System.Net;
using System.Net.Http.Headers;
using System.Text;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace DotWatcher.Server.Tests;

// Positions and routes of finished sessions are deleted after Sessions:RetentionDays (7). Imported recordings stay.
public class SessionRetentionTests
{
    private static readonly TimeSpan Retention = TimeSpan.FromDays(7);

    [Fact]
    public async Task Purge_DeletesPositionsAndRoute_OnlyOnceOverForTheRetention()
    {
        using var factory = new DotWatcherApiFactory();
        using var client = factory.CreateClient();
        var (token, session) = await StartAsync(client);
        await PostAsync(client, session, token, DateTimeOffset.UtcNow);
        var store = factory.Services.GetRequiredService<SessionStore>();
        store.SaveRoute(session.SessionId, "<gpx></gpx>");
        var endsAt = DateTimeOffset.Parse(session.EndsAt!);

        Assert.Equal((0, 0), store.PurgeSessionData(endsAt + Retention - TimeSpan.FromMinutes(1), Retention));
        Assert.True(store.HasRecording(session.SessionId));

        Assert.Equal((1, 1), store.PurgeSessionData(endsAt + Retention + TimeSpan.FromMinutes(1), Retention));
        Assert.False(store.HasRecording(session.SessionId));
        Assert.False(store.HasRoute(session.SessionId));
        Assert.Empty(store.GetLatestPositions(session.SessionId));
    }

    [Fact]
    public async Task Purge_CountsAnEndedSessionFromWhenItWasEnded()
    {
        using var factory = new DotWatcherApiFactory();
        using var client = factory.CreateClient();
        var (token, session) = await StartAsync(client, maxLengthHours: 240);
        await PostAsync(client, session, token, DateTimeOffset.UtcNow);
        var store = factory.Services.GetRequiredService<SessionStore>();
        Assert.True(store.AdminEndGroup(session.SessionId));

        var later = DateTimeOffset.UtcNow + Retention + TimeSpan.FromMinutes(1);
        Assert.Equal((1, 0), store.PurgeSessionData(later, Retention));
    }

    [Fact]
    public async Task Purge_LeavesARunningSessionAlone()
    {
        using var factory = new DotWatcherApiFactory();
        using var client = factory.CreateClient();
        var (token, session) = await StartAsync(client, maxLengthHours: 240);
        // Old enough to go, but the session itself is still on.
        await PostAsync(client, session, token, DateTimeOffset.UtcNow.AddDays(-30));
        var store = factory.Services.GetRequiredService<SessionStore>();
        store.SaveRoute(session.SessionId, "<gpx></gpx>");

        Assert.Equal((0, 0), store.PurgeSessionData(DateTimeOffset.UtcNow, Retention));
        Assert.True(store.HasRecording(session.SessionId));
        Assert.True(store.HasRoute(session.SessionId));
    }

    [Fact]
    public async Task Purge_LeavesASessionThatIsStillBeingTrackedPastItsEnd()
    {
        using var factory = new DotWatcherApiFactory();
        using var client = factory.CreateClient();
        var (token, session) = await StartAsync(client);
        var store = factory.Services.GetRequiredService<SessionStore>();
        await PostAsync(client, session, token, DateTimeOffset.UtcNow);
        var later = DateTimeOffset.Parse(session.EndsAt!) + Retention + TimeSpan.FromDays(1);
        await PostAsync(client, session, token, later.AddHours(-1));

        Assert.Equal((0, 0), store.PurgeSessionData(later, Retention));
    }

    [Fact]
    public async Task Purge_NeverDeletesAnImportedRecordingOrItsRoute()
    {
        using var factory = new DotWatcherApiFactory();
        using var client = factory.CreateClient();
        var (_, session) = await StartAsync(client);
        await ImportAsync(client, session.SessionId);
        var store = factory.Services.GetRequiredService<SessionStore>();
        store.SaveRoute(session.SessionId, "<gpx></gpx>");
        var muchLater = DateTimeOffset.UtcNow.AddDays(400);

        Assert.Equal((0, 0), store.PurgeSessionData(muchLater, Retention));
        // The finished-groups cleanup runs straight after, and must keep the session too.
        Assert.Equal(0, store.PurgeFinishedGroups(muchLater, Retention));
        Assert.True(store.HasRecording(session.SessionId));
        Assert.True(store.HasRoute(session.SessionId));
    }

    [Fact]
    public async Task Purge_InAMixedSession_DeletesOnlyTheTrackedPositions()
    {
        using var factory = new DotWatcherApiFactory();
        using var client = factory.CreateClient();
        var (token, session) = await StartAsync(client);
        // Importing replaces what's there, so track afterwards.
        await ImportAsync(client, session.SessionId);
        await PostAsync(client, session, token, DateTimeOffset.UtcNow);
        var store = factory.Services.GetRequiredService<SessionStore>();
        store.SaveRoute(session.SessionId, "<gpx></gpx>");

        Assert.Equal((1, 0), store.PurgeSessionData(DateTimeOffset.UtcNow.AddDays(30), Retention));
        Assert.Contains("Imported", store.GetAllRecordingRowsAsNdjson(session.SessionId));
        Assert.True(store.HasRoute(session.SessionId));
    }

    private static async Task<(string Token, SessionMembership Session)> StartAsync(
        HttpClient client, int maxLengthHours = 2)
    {
        var token = await AuthTestHelpers.RegisterAsync(client, "alice", "Alice");
        return (token, await AuthTestHelpers.CreateSessionAsync(client, token, maxLengthHours: maxLengthHours));
    }

    private static async Task PostAsync(HttpClient client, SessionMembership session, string token, DateTimeOffset at)
    {
        var response = await LocationsApiTests.PostLocationAsync(
            client, LocationsApiTests.TestLocation("Ignored", session.SessionId) with { Timestamp = at }, token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    private static async Task ImportAsync(HttpClient client, string sessionId)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, $"/sessions/{sessionId}/recording");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", "test-token");
        request.Content = new StringContent(
            """{"runnerName":"Imported","latitude":-41.17,"longitude":174.77,"heading":90,"timestamp":"2024-11-15T09:00:00Z"}""",
            Encoding.UTF8, "application/x-ndjson");
        Assert.Equal(HttpStatusCode.OK, (await client.SendAsync(request)).StatusCode);
    }
}
