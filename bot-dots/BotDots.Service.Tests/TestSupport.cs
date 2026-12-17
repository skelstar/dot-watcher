using System.Globalization;
using System.Text;

namespace BotDots.Service.Tests;

internal sealed class FakeTime(DateTimeOffset start) : TimeProvider
{
    public DateTimeOffset Now { get; set; } = start;

    public override DateTimeOffset GetUtcNow() => Now;
}

internal sealed class FakeServer : IBotServer
{
    public string? JoinError { get; set; }
    public bool StartFails { get; set; }
    public Queue<PostOutcome> Outcomes { get; } = new();
    public List<(LatLon Position, DateTimeOffset At)> Posts { get; } = [];
    public int Joins { get; private set; }
    public int Starts { get; private set; }
    public int Stops { get; private set; }

    public Task<(string? Token, string? Error)> JoinAsync(BotInstruction instruction, CancellationToken cancellationToken)
    {
        Joins++;
        return Task.FromResult<(string?, string?)>(JoinError is null ? ("token", null) : (null, JoinError));
    }

    public Task<string?> StartAsync(string token, CancellationToken cancellationToken)
    {
        Starts++;
        return Task.FromResult<string?>(StartFails ? null : "casual");
    }

    public Task<PostOutcome> PostLocationAsync(
        string token, string sessionId, LatLon position, double heading, DateTimeOffset timestamp,
        DateTimeOffset nextExpectedAt, CancellationToken cancellationToken)
    {
        Posts.Add((position, timestamp));
        return Task.FromResult(Outcomes.Count > 0 ? Outcomes.Dequeue() : PostOutcome.Ok);
    }

    public Task StopAsync(string token, CancellationToken cancellationToken)
    {
        Stops++;
        return Task.CompletedTask;
    }
}

internal static class Routes
{
    public static readonly LatLon Start = new(-41.2865, 174.7762);

    /// <summary>A straight GPX track due north, <paramref name="meters"/> long.</summary>
    public static string NorthGpx(double meters, int points = 11)
    {
        var xml = new StringBuilder("<?xml version=\"1.0\"?><gpx version=\"1.1\" xmlns=\"http://www.topografix.com/GPX/1/1\"><trk><trkseg>");
        for (var i = 0; i < points; i++)
        {
            var p = Geo.Destination(Start, 0, meters * i / (points - 1));
            xml.Append(CultureInfo.InvariantCulture, $"<trkpt lat=\"{p.Lat:F7}\" lon=\"{p.Lon:F7}\"><ele>10</ele></trkpt>");
        }

        return xml.Append("</trkseg></trk></gpx>").ToString();
    }

    public static BotInstruction Instruction(string id = "bot-1", double meters = 1000, double pace = 360, DateTimeOffset? startAt = null,
        int endStill = 120) => new()
    {
        BotId = id,
        Type = "route",
        Initials = "BT",
        JoinCode = "ABC123",
        Gpx = NorthGpx(meters),
        PaceSecPerKm = pace,
        StartAt = startAt,
        EndStillSeconds = endStill,
    };
}
