using Xunit;

namespace BotDots.Service.Tests;

public class BotLifeTests
{
    private static readonly DateTimeOffset Start = new(2026, 12, 20, 8, 0, 0, TimeSpan.Zero);
    private static readonly BotDotsOptions Options = new() { ServiceSecret = "s", ServiceToken = "t" };

    private static (BotLife Life, FakeServer Server, FakeTime Time) Make(
        BotInstruction? instruction = null, DateTimeOffset? now = null)
    {
        var time = new FakeTime(now ?? Start);
        var server = new FakeServer();
        var instr = instruction ?? Routes.Instruction(startAt: Start, endStill: 60);
        var movement = instr.Validate(time.Now, out _)!;
        var life = new BotLife(instr, movement, server, time, Options,
            delay: (span, _) => { time.Now += span; return Task.CompletedTask; }, rng: new Random(1));
        return (life, server, time);
    }

    [Fact]
    public async Task ItJoins_Starts_PostsEvery15Seconds_WalksTheRoute_StandsStill_ThenStops()
    {
        var (life, server, time) = Make(); // 1 km at 6 min/km: 360 s, then 60 s still

        await life.RunAsync(CancellationToken.None);

        Assert.Equal(BotStatus.Finished, life.Status);
        Assert.Equal((1, 1, 1), (server.Joins, server.Starts, server.Stops));
        Assert.InRange(server.Posts.Count, 26, 30); // about 420 s / 15 s
        Assert.True(server.Posts.Zip(server.Posts.Skip(1)).All(p => p.Second.At > p.First.At));
        Assert.InRange(Geo.DistanceMeters(Routes.Start, server.Posts[^1].Position), 990, 1010);
        Assert.True(time.Now >= Start.AddSeconds(420));
    }

    [Fact]
    public async Task ItWaitsForItsStartTime_AndOnlyJoinsAMinuteBefore()
    {
        var instruction = Routes.Instruction(startAt: Start.AddHours(3), endStill: 0);
        var (life, server, time) = Make(instruction);
        var joinedAt = DateTimeOffset.MinValue;
        var inner = new FakeServerWatcher(server, () => joinedAt = time.Now);
        var movement = instruction.Validate(time.Now, out _)!;
        var watched = new BotLife(instruction, movement, inner, time, Options,
            delay: (span, _) => { time.Now += span; return Task.CompletedTask; }, rng: new Random(1));

        await watched.RunAsync(CancellationToken.None);

        Assert.InRange((joinedAt - Start.AddHours(3)).TotalSeconds, -61, -59);
        Assert.Equal(BotStatus.Finished, watched.Status);
    }

    [Fact]
    public async Task AFailedJoin_IsRetriedThenGivenUp_WithTheReason()
    {
        var (life, server, _) = Make();
        server.JoinError = "The server refused the join (403): This group needs an account to join.";

        await life.RunAsync(CancellationToken.None);

        Assert.Equal(BotStatus.Failed, life.Status);
        Assert.Contains("needs an account", life.Detail);
        Assert.Equal(3, server.Joins);
        Assert.Empty(server.Posts);
        Assert.Equal(0, server.Stops);
    }

    [Fact]
    public async Task WhenTheServerHasDeletedTheBot_ItStopsAtOnce_WithoutCallingStop()
    {
        var (life, server, _) = Make();
        server.Outcomes.Enqueue(PostOutcome.Ok);
        server.Outcomes.Enqueue(PostOutcome.SignedOut);

        await life.RunAsync(CancellationToken.None);

        Assert.Equal(BotStatus.Stopped, life.Status);
        Assert.Equal(2, server.Posts.Count);
        Assert.Equal(0, server.Stops);
    }

    [Fact]
    public async Task WhenTheRunWasClosed_ItStartsAgainAndCarriesOn()
    {
        var (life, server, _) = Make();
        server.Outcomes.Enqueue(PostOutcome.NoRun);

        await life.RunAsync(CancellationToken.None);

        Assert.Equal(BotStatus.Finished, life.Status);
        Assert.Equal(2, server.Starts);
    }

    [Fact]
    public async Task ItGivesUp_WhenTheServerCantBeReachedForAWhile()
    {
        var (life, server, _) = Make();
        for (var i = 0; i < 100; i++)
            server.Outcomes.Enqueue(PostOutcome.Failed);

        await life.RunAsync(CancellationToken.None);

        Assert.Equal(BotStatus.Failed, life.Status);
        Assert.Equal(1, server.Stops);
    }

    [Fact]
    public async Task Cancelling_StopsTheBotAndTakesItOffTheMap()
    {
        var instruction = Routes.Instruction(startAt: Start);
        var time = new FakeTime(Start);
        var server = new FakeServer();
        using var cancel = new CancellationTokenSource();
        var life = new BotLife(instruction, instruction.Validate(Start, out _)!, server, time, Options,
            delay: (span, ct) =>
            {
                time.Now += span;
                if (server.Posts.Count == 3)
                    cancel.Cancel();
                ct.ThrowIfCancellationRequested();
                return Task.CompletedTask;
            }, rng: new Random(1));

        await life.RunAsync(cancel.Token);

        Assert.Equal(BotStatus.Stopped, life.Status);
        Assert.Equal(1, server.Stops);
    }

    // Records when the bot joined.
    private sealed class FakeServerWatcher(FakeServer inner, Action onJoin) : IBotServer
    {
        public Task<(string? Token, string? Error)> JoinAsync(BotInstruction i, CancellationToken ct) { onJoin(); return inner.JoinAsync(i, ct); }
        public Task<string?> StartAsync(string token, CancellationToken ct) => inner.StartAsync(token, ct);
        public Task<PostOutcome> PostLocationAsync(string token, string sessionId, LatLon position, double heading,
            DateTimeOffset timestamp, DateTimeOffset nextExpectedAt, CancellationToken ct) =>
            inner.PostLocationAsync(token, sessionId, position, heading, timestamp, nextExpectedAt, ct);
        public Task StopAsync(string token, CancellationToken ct) => inner.StopAsync(token, ct);
    }
}
