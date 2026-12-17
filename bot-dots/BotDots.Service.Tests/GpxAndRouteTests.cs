using Xunit;

namespace BotDots.Service.Tests;

public class GpxAndRouteTests
{
    [Fact]
    public void Gpx_ReadsTrackPoints_OrRoutePointsWhenThereAreNone()
    {
        var track = Gpx.Parse(Routes.NorthGpx(500), out _);
        Assert.Equal(11, track!.Count);

        var route = Gpx.Parse("<gpx><rte><rtept lat=\"-41.0\" lon=\"174.0\"/><rtept lat=\"-41.001\" lon=\"174.0\"/></rte></gpx>", out _);
        Assert.Equal(2, route!.Count);
        Assert.Equal(-41.001, route[1].Lat, 6);
    }

    [Theory]
    [InlineData("not xml")]
    [InlineData("<gpx><trk><trkseg><trkpt lat=\"-41\" lon=\"174\"/></trkseg></trk></gpx>")]
    [InlineData("<gpx><trk><trkseg><trkpt lat=\"-41\" lon=\"174\"/><trkpt lat=\"999\" lon=\"174\"/></trkseg></trk></gpx>")]
    [InlineData("<gpx><trk><trkseg><trkpt lat=\"x\" lon=\"174\"/><trkpt lat=\"-41\" lon=\"174\"/></trkseg></trk></gpx>")]
    public void Gpx_RefusesWhatIsNotARoute(string xml)
    {
        Assert.Null(Gpx.Parse(xml, out var error));
        Assert.NotEqual("", error);
    }

    [Fact]
    public void Gpx_RefusesADocumentType()
    {
        Assert.Null(Gpx.Parse("<!DOCTYPE gpx [<!ENTITY x \"y\">]><gpx/>", out _));
    }

    [Fact]
    public void RoutePath_GivesPositionAndHeadingAlongTheLine_AndHoldsAtTheEnds()
    {
        var path = RoutePath.Create(Gpx.Parse(Routes.NorthGpx(1000), out _)!)!;

        Assert.InRange(path.LengthMeters, 995, 1005);
        var (mid, heading) = path.At(500);
        Assert.InRange(Geo.DistanceMeters(Routes.Start, mid), 495, 505);
        Assert.InRange(Geo.AngleDifference(heading, 0), 0, 1);
        Assert.Equal(path.Start, path.At(-5).Position);
        Assert.InRange(Geo.DistanceMeters(path.At(99_999).Position, path.At(path.LengthMeters).Position), 0, 0.01);
    }

    [Fact]
    public void RoutePath_IsNullForATinyLine()
    {
        Assert.Null(RoutePath.Create([Routes.Start, Geo.Destination(Routes.Start, 0, 3)]));
    }

    [Fact]
    public void RouteMovement_WaitsThenRunsAtThePaceThenStandsThenIsDone()
    {
        var start = new DateTimeOffset(2026, 12, 20, 8, 0, 0, TimeSpan.Zero);
        var path = RoutePath.Create(Gpx.Parse(Routes.NorthGpx(1000), out _)!)!;
        var movement = new RouteMovement(path, 360, start, TimeSpan.FromSeconds(120)); // 6 min/km: about 6 min for the route

        Assert.Equal(BotPhase.Waiting, movement.At(start.AddMinutes(-5)).Phase);
        Assert.Equal(path.Start, movement.At(start.AddMinutes(-5)).Position);

        var running = movement.At(start.AddSeconds(180)); // half of 6 min
        Assert.Equal(BotPhase.Running, running.Phase);
        Assert.InRange(Geo.DistanceMeters(path.Start, running.Position), 495, 505);

        var standing = movement.At(start.AddSeconds(path.LengthMeters * 0.36 + 60));
        Assert.Equal(BotPhase.Standing, standing.Phase);
        Assert.InRange(Geo.DistanceMeters(path.At(path.LengthMeters).Position, standing.Position), 0, 0.01);

        Assert.Equal(BotPhase.Done, movement.At(movement.EndsAt.AddSeconds(1)).Phase);
    }

    [Fact]
    public void RouteMovement_IsTheSameWhenAskedAgain_SoARestartedBotIsWhereItShouldBe()
    {
        var start = new DateTimeOffset(2026, 12, 20, 8, 0, 0, TimeSpan.Zero);
        var path = RoutePath.Create(Gpx.Parse(Routes.NorthGpx(1000), out _)!)!;
        var a = new RouteMovement(path, 360, start, TimeSpan.FromSeconds(120)).At(start.AddSeconds(100));
        var b = new RouteMovement(path, 360, start, TimeSpan.FromSeconds(120)).At(start.AddSeconds(100));
        Assert.Equal(a, b);
    }
}
