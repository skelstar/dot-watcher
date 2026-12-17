using System.Globalization;
using System.Xml;
using System.Xml.Linq;

namespace BotDots.Service;

/// <summary>Reads the points of a GPX file: the track points, or the route points when there are none.</summary>
public static class Gpx
{
    public const int MaxPoints = 200_000;

    /// <summary>The points in order, or null with a reason when the text isn't a usable GPX route.</summary>
    public static List<LatLon>? Parse(string xml, out string error)
    {
        error = "";
        XDocument doc;
        try
        {
            var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null };
            using var reader = XmlReader.Create(new StringReader(xml), settings);
            doc = XDocument.Load(reader);
        }
        catch (XmlException)
        {
            error = "The GPX isn't valid XML.";
            return null;
        }

        var elements = doc.Descendants().Where(e => e.Name.LocalName == "trkpt").ToList();
        if (elements.Count == 0)
            elements = doc.Descendants().Where(e => e.Name.LocalName == "rtept").ToList();

        if (elements.Count > MaxPoints)
        {
            error = "The GPX has too many points.";
            return null;
        }

        var points = new List<LatLon>(elements.Count);
        foreach (var e in elements)
        {
            if (!double.TryParse((string?)e.Attribute("lat"), NumberStyles.Float, CultureInfo.InvariantCulture, out var lat)
                || !double.TryParse((string?)e.Attribute("lon"), NumberStyles.Float, CultureInfo.InvariantCulture, out var lon)
                || lat is < -90 or > 90 || lon is < -180 or > 180)
            {
                error = "A point in the GPX has no valid lat and lon.";
                return null;
            }

            points.Add(new LatLon(lat, lon));
        }

        if (points.Count < 2)
            error = "The GPX needs at least two track or route points.";

        return points.Count < 2 ? null : points;
    }
}
