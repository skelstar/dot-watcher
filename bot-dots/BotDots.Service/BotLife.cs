namespace BotDots.Service;

public enum BotStatus
{
    Waiting,
    Joining,
    Running,
    Standing,
    Finished,
    Stopped,
    Failed,
}

/// <summary>
/// One bot's life, the way a guest's phone lives it: join the group, start a Go run, post a position every 15 s while
/// walking the route, stand still at the end, stop. It holds no state worth keeping: a repeat of the instruction after
/// a restart puts the bot back where the clock says it should be.
/// </summary>
public sealed class BotLife(
    BotInstruction instruction,
    RouteMovement movement,
    IBotServer server,
    TimeProvider time,
    BotDotsOptions options,
    Func<TimeSpan, CancellationToken, Task>? delay = null,
    Random? rng = null)
{
    private const int JoinAttempts = 3;
    private const int GiveUpAfterFailedPosts = 20; // about five minutes

    private readonly Func<TimeSpan, CancellationToken, Task> _delay = delay ?? ((span, ct) => Task.Delay(span, ct));
    private readonly Random _rng = rng ?? new Random();
    private double _noiseEast;
    private double _noiseNorth;

    public BotStatus Status { get; private set; } = BotStatus.Waiting;

    public string Detail { get; private set; } = "";

    public bool IsOver => Status is BotStatus.Finished or BotStatus.Stopped or BotStatus.Failed;

    public async Task RunAsync(CancellationToken cancellationToken)
    {
        string? token = null;
        var serverRemovedIt = false;
        try
        {
            // Not earlier than a minute before the start: the server deletes a bot that sits quiet.
            var joinAt = movement.StartAt - TimeSpan.FromSeconds(options.JoinLeadSeconds);
            while (time.GetUtcNow() < joinAt)
                await _delay(Min(joinAt - time.GetUtcNow(), TimeSpan.FromSeconds(30)), cancellationToken);

            Status = BotStatus.Joining;
            string? error = null;
            for (var attempt = 1; attempt <= JoinAttempts && token is null; attempt++)
            {
                (token, error) = await server.JoinAsync(instruction, cancellationToken);
                if (token is null && attempt < JoinAttempts)
                    await _delay(TimeSpan.FromSeconds(5 * attempt), cancellationToken);
            }

            if (token is null)
            {
                Fail(error ?? "Couldn't join.");
                return;
            }

            var sessionId = await server.StartAsync(token, cancellationToken);
            if (sessionId is null)
            {
                Fail("Joined, but the server wouldn't start the run.");
                return;
            }

            var failedPosts = 0;
            while (true)
            {
                var now = time.GetUtcNow();
                var pose = movement.At(now);
                if (pose.Phase == BotPhase.Done)
                    break;

                Status = pose.Phase switch
                {
                    BotPhase.Running => BotStatus.Running,
                    BotPhase.Standing => BotStatus.Standing,
                    _ => BotStatus.Waiting,
                };

                var outcome = await server.PostLocationAsync(
                    token, sessionId, Noisy(pose.Position), pose.Heading, now,
                    now + TimeSpan.FromSeconds(options.PostIntervalSeconds), cancellationToken);

                if (outcome == PostOutcome.SignedOut)
                {
                    serverRemovedIt = true;
                    Status = BotStatus.Stopped;
                    Detail = "The server no longer knows this bot (it was deleted).";
                    return;
                }

                if (outcome == PostOutcome.NoRun)
                {
                    sessionId = await server.StartAsync(token, cancellationToken) ?? sessionId;
                }

                failedPosts = outcome == PostOutcome.Failed ? failedPosts + 1 : 0;
                if (failedPosts >= GiveUpAfterFailedPosts)
                {
                    Fail("The server couldn't be reached for five minutes.");
                    return;
                }

                // A phone's cadence is never exact.
                var wait = TimeSpan.FromSeconds(options.PostIntervalSeconds + (_rng.NextDouble() - 0.5) * 2);
                await _delay(wait, cancellationToken);
            }

            Status = BotStatus.Finished;
            Detail = "Finished the route and stood still.";
        }
        catch (OperationCanceledException)
        {
            Status = BotStatus.Stopped;
            Detail = "Stopped on request.";
        }
        finally
        {
            if (token is not null && !serverRemovedIt)
            {
                // Best effort, and not tied to the cancelled token, so a stopped bot still leaves the map.
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
                try { await server.StopAsync(token, timeout.Token); }
                catch (OperationCanceledException) { }
            }
        }
    }

    private void Fail(string reason)
    {
        Status = BotStatus.Failed;
        Detail = reason;
    }

    private static TimeSpan Min(TimeSpan a, TimeSpan b) => a < b ? a : b;

    // A few metres of slowly wandering error, as a phone's GPS has.
    private LatLon Noisy(LatLon p)
    {
        _noiseEast = _noiseEast * 0.85 + (_rng.NextDouble() - 0.5) * 4;
        _noiseNorth = _noiseNorth * 0.85 + (_rng.NextDouble() - 0.5) * 4;
        var dLat = _noiseNorth / 111_320.0;
        var dLon = _noiseEast / (111_320.0 * Math.Max(0.01, Math.Cos(p.Lat * Math.PI / 180)));
        return new LatLon(p.Lat + dLat, p.Lon + dLon);
    }
}
