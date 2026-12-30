package nz.skelstar.dotwatcher.route

import kotlinx.serialization.json.Json
import kotlinx.serialization.json.jsonArray
import kotlinx.serialization.json.jsonObject
import kotlinx.serialization.json.jsonPrimitive
import org.junit.Assert.assertEquals
import org.junit.Assert.assertTrue
import org.junit.Test
import java.io.File

class GpxWaypointTest {
    /** Shared with the web's gpx.test.ts. Unit tests run in the module folder, android/app. */
    private fun sample(file: String): ByteArray = File("../../tests/gpx/$file").readBytes()

    @Test fun `the kind follows the shared table`() {
        val rows = Json.parseToJsonElement(sample("kinds.json").decodeToString()).jsonArray
        assertTrue(rows.isNotEmpty())
        for (row in rows) {
            fun field(name: String) = row.jsonObject[name]?.jsonPrimitive?.content
            val kind = waypointKind(field("sym"), field("type"))
            assertEquals(row.toString(), field("kind"), kind.name.lowercase())
        }
    }

    @Test fun `reads a Garmin course, ignoring names inside extensions`() {
        val route = parseGpx(sample("garmin-course.gpx"))

        assertEquals(
            listOf(
                RouteWaypoint(RoutePoint(-41.2510, 174.7480), WaypointKind.WATER, "Johnsonville Park", null),
                RouteWaypoint(RoutePoint(-41.2700, 174.7300), WaypointKind.FOOD, "Gel 1", null),
                RouteWaypoint(RoutePoint(-41.2890, 174.7210), WaypointKind.AID, "Makara Saddle", "Doctor on site"),
            ),
            route.waypoints,
        )
        assertEquals(listOf(RoutePoint(-41.2510, 174.7480), RoutePoint(-41.2890, 174.7210)), route.points)
    }

    @Test fun `reads a CalTopo export, with CDATA, entities and an empty description`() {
        assertEquals(
            listOf(
                RouteWaypoint(
                    RoutePoint(-41.3001, 174.7001), WaypointKind.OTHER,
                    "Food & drink <hall>", "Soup & toast\nOpen 9–5",
                ),
                RouteWaypoint(RoutePoint(-41.3002, 174.7002), WaypointKind.WATER, "Stream", null),
                RouteWaypoint(RoutePoint(-41.3003, 174.7003), WaypointKind.OTHER, "Lookout", null),
            ),
            parseGpx(sample("caltopo.gpx")).waypoints,
        )
    }

    @Test fun `reads a hand-named file, whose names do not set the kind, skipping comments and bad coordinates`() {
        assertEquals(
            listOf(
                RouteWaypoint(
                    RoutePoint(-41.1001, 174.1001), WaypointKind.OTHER, "Aid Station 1 (water, food)", null,
                ),
                RouteWaypoint(RoutePoint(-41.1002, 174.1002), WaypointKind.OTHER, "Water at the school", null),
                RouteWaypoint(RoutePoint(-41.1003, 174.1003), WaypointKind.OTHER, null, null),
            ),
            parseGpx(sample("hand-named.gpx")).waypoints,
        )
    }

    @Test fun `a file with no waypoints, or that is not XML, gives none`() {
        val track = """<gpx><trk><trkseg><trkpt lat="1" lon="2"/></trkseg></trk></gpx>"""
        assertTrue(parseGpx(track.toByteArray()).waypoints.isEmpty())
        assertTrue(parseGpx("""<gpx><wpt lat="1" lon="2"/>""".toByteArray()).waypoints.isEmpty())
    }

    @Test fun `over the limit, aid, food and water are kept first`() {
        val plain = """<wpt lat="1" lon="2"><name>Gate</name></wpt>""".repeat(MAX_WAYPOINTS)
        val file = """<gpx>$plain<wpt lat="3" lon="4"><sym>Water</sym></wpt></gpx>"""
        val waypoints = parseGpx(file.toByteArray()).waypoints

        assertEquals(MAX_WAYPOINTS, waypoints.size)
        assertEquals(WaypointKind.WATER, waypoints[0].kind)
        assertEquals(WaypointKind.OTHER, waypoints[1].kind)
    }

    private fun waypoint(name: String?, description: String?, kind: WaypointKind = WaypointKind.WATER) =
        RouteWaypoint(RoutePoint(-41.5, 174.5), kind, name, description)

    @Test fun `the card says the name, then the description`() {
        assertEquals("Tap\nBehind the hall", waypoint("Tap", "Behind the hall").cardText)
        assertEquals("Tap", waypoint("Tap", null).cardText)
        assertEquals("Tap", waypoint("Tap", "Tap").cardText)
        assertEquals("Behind the hall", waypoint(null, "Behind the hall").cardText)
        assertEquals("Waypoint", waypoint(null, null).cardText)
    }

    @Test fun `a long description is cut short on the card`() {
        assertEquals("a".repeat(300), waypoint(null, "a".repeat(300)).cardText)
        assertEquals("a".repeat(300) + "…", waypoint(null, "a".repeat(301)).cardText)
    }

    @Test fun `the id is the same for the same waypoint and differs by place, kind and name`() {
        val tap = waypoint("Tap", null)
        assertEquals("waypoint-water--41.5,174.5-Tap", tap.id)
        assertEquals(tap.id, waypoint("Tap", "New details").id)
        val others = listOf(
            waypoint("Tap 2", null),
            waypoint("Tap", null, WaypointKind.FOOD),
            tap.copy(point = RoutePoint(-41.6, 174.5)),
        )
        assertEquals(4, (others + tap).map { it.id }.toSet().size)
    }
}
