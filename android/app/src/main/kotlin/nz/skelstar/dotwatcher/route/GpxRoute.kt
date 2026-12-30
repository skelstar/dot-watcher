package nz.skelstar.dotwatcher.route

import org.xml.sax.Attributes
import org.xml.sax.helpers.DefaultHandler
import java.io.ByteArrayInputStream
import javax.xml.parsers.SAXParserFactory

/** One point on a GPX route. */
data class RoutePoint(val latitude: Double, val longitude: Double)

/** The server refuses anything larger (SessionStore.CasualRouteMaxLength), so a bigger file is turned
 *  away before it is read into memory and sent. */
const val ROUTE_MAX_BYTES = 5_000_000

/** What a waypoint marks. In order, for when its symbol and type disagree: the first kind that matches wins.
 *  Keep in step with GpxRouteParser.swift and client/src/gpx.ts; tests/gpx/kinds.json checks it. */
enum class WaypointKind(internal val symbols: Set<String>) {
    AID(setOf("aidstation", "aid", "firstaid", "medicalfacility")),
    FOOD(setOf("food", "foodsource", "restaurant", "fastfood", "snack", "energygel")),
    WATER(setOf("water", "watersource", "drinkingwater", "sportsdrink")),
    OTHER(emptySet()),
}

/** A `<wpt>` in a GPX file: somewhere on the route the organiser marked. */
data class RouteWaypoint(
    val point: RoutePoint,
    val kind: WaypointKind,
    val name: String?,
    val description: String?,
) {
    /** The same for the same waypoint in another copy of the file, so its open card survives a restart and crew
     *  sharing one route don't get a card each. */
    val id: String = "waypoint-${kind.name.lowercase()}-${point.latitude},${point.longitude}-${name.orEmpty()}"

    /** What its card says: the name, then the description on a new line. */
    val cardText: String
        get() {
            val details = description?.takeIf { it != name }?.let {
                if (it.length > MAX_CARD_DESCRIPTION) it.take(MAX_CARD_DESCRIPTION) + "…" else it
            }
            return listOfNotNull(name, details).joinToString("\n").ifEmpty { "Waypoint" }
        }
}

/** A description can be any length; the card can't. */
private const val MAX_CARD_DESCRIPTION = 300

/** What the app draws from a GPX file. */
data class GpxRoute(val points: List<RoutePoint>, val waypoints: List<RouteWaypoint>)

/** The most waypoints drawn for one route. */
const val MAX_WAYPOINTS = 200

/** The kind, from the symbol or type name only: what a waypoint is called never changes its icon. */
internal fun waypointKind(sym: String?, type: String?): WaypointKind {
    val symbols = listOfNotNull(sym, type).map { it.lowercase().filter(Char::isLetterOrDigit) }
    return WaypointKind.entries.firstOrNull { kind -> symbols.any { it in kind.symbols } } ?: WaypointKind.OTHER
}

/**
 * Pulls the track points (`<trkpt lat="…" lon="…">`) and waypoints (`<wpt>`) out of a GPX document: the
 * same ones iOS (GpxRouteParser.swift) and the web client (client/src/gpx.ts) read. Route points are
 * ignored, and a namespace prefix (`<gpx:trkpt>`) is tolerated. Anything that isn't readable XML gives
 * an empty route.
 */
fun parseGpx(bytes: ByteArray): GpxRoute {
    val handler = GpxHandler()
    return runCatching {
        val factory = SAXParserFactory.newInstance().apply { isNamespaceAware = false }
        // A GPX file never needs a DTD or external entities; refuse them where the parser lets us.
        runCatching { factory.setFeature("http://apache.org/xml/features/disallow-doctype-decl", true) }
        runCatching { factory.setFeature("http://xml.org/sax/features/external-general-entities", false) }
        runCatching { factory.setFeature("http://xml.org/sax/features/external-parameter-entities", false) }
        factory.newSAXParser().parse(ByteArrayInputStream(bytes), handler)
        GpxRoute(handler.points.toList(), capWaypoints(handler.waypoints))
    }.getOrElse { GpxRoute(emptyList(), emptyList()) }
}

/** Just the track points; empty for a file with no track. */
fun parseGpxTrack(bytes: ByteArray): List<RoutePoint> = parseGpx(bytes).points

/** File order, unless there are too many: then aid, food and water are kept first. */
private fun capWaypoints(waypoints: List<RouteWaypoint>): List<RouteWaypoint> {
    if (waypoints.size <= MAX_WAYPOINTS) return waypoints.toList()
    val (other, known) = waypoints.partition { it.kind == WaypointKind.OTHER }
    return (known + other).take(MAX_WAYPOINTS)
}

private class GpxHandler : DefaultHandler() {
    val points = mutableListOf<RoutePoint>()
    val waypoints = mutableListOf<RouteWaypoint>()

    /** 0 outside a waypoint, 1 in `<wpt>`, 2 in one of its children. */
    private var depth = 0
    private var waypointPoint: RoutePoint? = null
    private val fields = mutableMapOf<String, String>()

    /** The child of `<wpt>` being read, and its text so far. */
    private var field: String? = null
    private val text = StringBuilder()

    override fun startElement(uri: String?, localName: String?, qName: String?, attributes: Attributes) {
        val name = (qName?.takeIf { it.isNotEmpty() } ?: localName.orEmpty()).substringAfter(':')
        when {
            depth > 0 -> {
                depth += 1
                if (depth == 2 && name in FIELDS) {
                    field = name
                    text.clear()
                }
            }
            name == "wpt" -> {
                depth = 1
                fields.clear()
                waypointPoint = pointFrom(attributes)
            }
            name == "trkpt" -> pointFrom(attributes)?.let { points += it }
        }
    }

    override fun characters(ch: CharArray, start: Int, length: Int) {
        if (field != null) text.appendRange(ch, start, start + length)
    }

    override fun endElement(uri: String?, localName: String?, qName: String?) {
        if (depth == 0) return
        depth -= 1
        if (depth == 1) {
            field?.let { fields[it] = text.toString().trim() }
            field = null
        }
        if (depth == 0) addWaypoint()
    }

    private fun addWaypoint() {
        val point = waypointPoint ?: return
        // Out of range counts as unreadable: MapLibre throws on a latitude past the poles.
        if (point.latitude !in -90.0..90.0 || point.longitude !in -180.0..180.0) return
        // gpx.studio leaves stray waypoints at exactly 0, 0.
        if (point.latitude == 0.0 && point.longitude == 0.0) return
        waypoints += RouteWaypoint(
            point = point,
            kind = waypointKind(fields["sym"], fields["type"]),
            name = fields["name"]?.ifEmpty { null },
            description = fields["desc"]?.ifEmpty { null },
        )
    }

    private fun pointFrom(attributes: Attributes): RoutePoint? {
        val lat = attributes.getValue("lat")?.toDoubleOrNull() ?: return null
        val lon = attributes.getValue("lon")?.toDoubleOrNull() ?: return null
        return if (lat.isFinite() && lon.isFinite()) RoutePoint(lat, lon) else null
    }

    private companion object {
        val FIELDS = setOf("name", "desc", "sym", "type")
    }
}

/** A route only draws as a line with two or more points. */
fun List<RoutePoint>.isDrawable(): Boolean = size > 1

/** The message for a file that has no track, the same words as iOS. */
const val NO_TRACK_MESSAGE = "No route found. This GPX file has no track points."
