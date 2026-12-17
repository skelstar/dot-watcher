namespace BotDots.Service;

/// <summary>A route as a line: where you are, and which way you face, after walking a distance along it.</summary>
public sealed class RoutePath
{
    private readonly LatLon[] _points;
    private readonly double[] _distanceTo;

    /// <summary>Points closer together than this to the one before are dropped.</summary>
    private const double MinSpacingMeters = 0.5;

    private RoutePath(LatLon[] points, double[] distanceTo)
    {
        _points = points;
        _distanceTo = distanceTo;
    }

    public double LengthMeters => _distanceTo[^1];

    public LatLon Start => _points[0];

    /// <summary>Null when the points make a line shorter than 10 m.</summary>
    public static RoutePath? Create(IReadOnlyList<LatLon> points)
    {
        var kept = new List<LatLon>(points.Count);
        var distances = new List<double>(points.Count);
        foreach (var p in points)
        {
            if (kept.Count == 0)
            {
                kept.Add(p);
                distances.Add(0);
                continue;
            }

            var step = Geo.DistanceMeters(kept[^1], p);
            if (step < MinSpacingMeters)
                continue;

            kept.Add(p);
            distances.Add(distances[^1] + step);
        }

        return kept.Count < 2 || distances[^1] < 10 ? null : new RoutePath([.. kept], [.. distances]);
    }

    /// <summary>The position and compass heading after <paramref name="meters"/> along the route (held at either end).</summary>
    public (LatLon Position, double Heading) At(double meters)
    {
        var d = Math.Clamp(meters, 0, LengthMeters);
        var i = Array.BinarySearch(_distanceTo, d);
        if (i < 0)
            i = ~i - 1;
        i = Math.Clamp(i, 0, _points.Length - 2);

        var a = _points[i];
        var b = _points[i + 1];
        var span = _distanceTo[i + 1] - _distanceTo[i];
        var f = span <= 0 ? 0 : (d - _distanceTo[i]) / span;
        return (new LatLon(a.Lat + (b.Lat - a.Lat) * f, a.Lon + (b.Lon - a.Lon) * f), Geo.BearingDegrees(a, b));
    }
}
