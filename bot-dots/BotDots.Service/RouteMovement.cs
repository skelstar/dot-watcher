namespace BotDots.Service;

public enum BotPhase
{
    /// <summary>Before the start time: at the start of the route.</summary>
    Waiting,
    Running,
    /// <summary>At the end of the route, standing still.</summary>
    Standing,
    Done,
}

public readonly record struct BotPose(LatLon Position, double Heading, BotPhase Phase);

/// <summary>
/// The "route" instruction type: walk a path at a steady pace, then stand still at the end. A pure function of the
/// route, the pace, the start time and the clock, so a bot started again after a restart is where it should be.
/// </summary>
public sealed class RouteMovement(RoutePath path, double paceSecPerKm, DateTimeOffset startAt, TimeSpan endStill)
{
    public DateTimeOffset StartAt => startAt;

    /// <summary>How long the walk takes.</summary>
    public TimeSpan RunDuration => TimeSpan.FromSeconds(path.LengthMeters / 1000.0 * paceSecPerKm);

    /// <summary>When the bot is finished: the end of the walk plus the stand.</summary>
    public DateTimeOffset EndsAt => startAt + RunDuration + endStill;

    public BotPose At(DateTimeOffset now)
    {
        var elapsed = now - startAt;
        if (elapsed <= TimeSpan.Zero)
        {
            var (here, heading) = path.At(0);
            return new BotPose(here, heading, BotPhase.Waiting);
        }

        var meters = elapsed.TotalSeconds / paceSecPerKm * 1000.0;
        var (position, bearing) = path.At(meters);
        var phase = meters < path.LengthMeters ? BotPhase.Running
            : elapsed < RunDuration + endStill ? BotPhase.Standing
            : BotPhase.Done;
        return new BotPose(position, bearing, phase);
    }
}
