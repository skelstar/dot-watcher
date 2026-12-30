import CoreLocation
import Foundation

/// What a waypoint marks. In order: the first kind that matches wins, so "Aid station (water and food)"
/// is an aid station. Keep in step with `GpxRoute.kt` and `client/src/gpx.ts`; there are no iOS tests, so
/// `tests/gpx/kinds.json` (which those two are tested against) is the reference.
enum GpxWaypointKind: CaseIterable {
    case aid, food, water, other

    private var symbols: Set<String> {
        switch self {
        case .aid: ["aidstation", "aid", "firstaid", "medicalfacility"]
        case .food: ["food", "foodsource", "restaurant", "fastfood", "snack", "energygel"]
        case .water: ["water", "watersource", "drinkingwater", "sportsdrink"]
        case .other: []
        }
    }

    private var words: Set<String> {
        switch self {
        case .aid: ["aid"]
        case .food: ["food", "feed"]
        case .water: ["water"]
        case .other: []
        }
    }

    /// The kind from the symbol or type name, or failing that from a word in the waypoint's name.
    static func matching(sym: String?, type: String?, name: String?) -> GpxWaypointKind {
        let symbols = [sym, type].compactMap { $0?.lowercased().filter { $0.isLetter || $0.isNumber } }
        let words = (name ?? "").lowercased().split { !$0.isLetter }.map(String.init)
        return allCases.first { !$0.symbols.isDisjoint(with: symbols) }
            ?? allCases.first { !$0.words.isDisjoint(with: words) }
            ?? .other
    }
}

/// A `<wpt>` in a GPX file: somewhere on the route the organiser marked.
struct GpxWaypoint: Identifiable {
    /// The same for the same waypoint in another copy of the file, so its open card survives a restart and crew
    /// sharing one route don't get a card each.
    let id: String
    let coordinate: CLLocationCoordinate2D
    let kind: GpxWaypointKind
    let name: String?
    let description: String?

    static let idPrefix = "waypoint-"
    /// A description can be any length; the card can't.
    private static let maxDescriptionLength = 300

    init(coordinate: CLLocationCoordinate2D, kind: GpxWaypointKind, name: String?, description: String?) {
        id = "\(Self.idPrefix)\(kind)-\(coordinate.latitude),\(coordinate.longitude)-\(name ?? "")"
        self.coordinate = coordinate
        self.kind = kind
        self.name = name
        self.description = description
    }

    /// What its card says: the name, then the description on a new line.
    var cardText: String {
        var lines = [name].compactMap { $0 }
        if let description, description != name {
            lines.append(description.count > Self.maxDescriptionLength
                ? description.prefix(Self.maxDescriptionLength) + "…" : description)
        }
        return lines.isEmpty ? "Waypoint" : lines.joined(separator: "\n")
    }
}

/// What the app draws from a GPX file.
struct GpxRoute {
    var coordinates: [CLLocationCoordinate2D] = []
    var waypoints: [GpxWaypoint] = []
}

/// Pulls the track points (`<trkpt lat="…" lon="…">`) and waypoints (`<wpt>`) out of a GPX document —
/// the same ones the web client reads (see `client/src/gpx.ts`). Route points are ignored.
final class GpxRouteParser: NSObject, XMLParserDelegate {
    /// The most waypoints drawn for one route.
    static let maxWaypoints = 200
    private static let fieldNames: Set<String> = ["name", "desc", "sym", "type"]

    private var route = GpxRoute()

    /// 0 outside a waypoint, 1 in `<wpt>`, 2 in one of its children.
    private var depth = 0
    private var waypointCoordinate: CLLocationCoordinate2D?
    private var fields: [String: String] = [:]
    /// The child of `<wpt>` being read, and its text so far.
    private var field: String?
    private var text = ""

    /// Just the track points; empty for a file with no track.
    static func parse(_ data: Data) -> [CLLocationCoordinate2D] {
        parseRoute(data).coordinates
    }

    /// The track points and waypoints. Anything that isn't readable XML gives an empty route.
    static func parseRoute(_ data: Data) -> GpxRoute {
        let delegate = GpxRouteParser()
        let parser = XMLParser(data: data)
        parser.delegate = delegate
        guard parser.parse() else { return GpxRoute() }
        var route = delegate.route
        // File order, unless there are too many: then aid, food and water are kept first.
        if route.waypoints.count > maxWaypoints {
            let known = route.waypoints.filter { $0.kind != .other }
            let other = route.waypoints.filter { $0.kind == .other }
            route.waypoints = Array((known + other).prefix(maxWaypoints))
        }
        return route
    }

    func parser(
        _ parser: XMLParser,
        didStartElement elementName: String,
        namespaceURI: String?,
        qualifiedName qName: String?,
        attributes attributeDict: [String: String] = [:]
    ) {
        // Tolerate a namespace prefix (`<gpx:trkpt>`), like the web parser does.
        let name = elementName.split(separator: ":").last.map(String.init) ?? elementName
        if depth > 0 {
            depth += 1
            if depth == 2, Self.fieldNames.contains(name) {
                field = name
                text = ""
            }
        } else if name == "wpt" {
            depth = 1
            fields = [:]
            waypointCoordinate = Self.coordinate(from: attributeDict)
        } else if name == "trkpt", let coordinate = Self.coordinate(from: attributeDict) {
            route.coordinates.append(coordinate)
        }
    }

    func parser(_ parser: XMLParser, foundCharacters string: String) {
        if field != nil { text += string }
    }

    func parser(_ parser: XMLParser, foundCDATA CDATABlock: Data) {
        if field != nil { text += String(decoding: CDATABlock, as: UTF8.self) }
    }

    func parser(
        _ parser: XMLParser,
        didEndElement elementName: String,
        namespaceURI: String?,
        qualifiedName qName: String?
    ) {
        guard depth > 0 else { return }
        depth -= 1
        if depth == 1, let field {
            let trimmed = text.trimmingCharacters(in: .whitespacesAndNewlines)
            fields[field] = trimmed.isEmpty ? nil : trimmed
            self.field = nil
        }
        if depth == 0 { addWaypoint() }
    }

    private func addWaypoint() {
        // Out of range counts as unreadable, as on Android and the web.
        guard let coordinate = waypointCoordinate, CLLocationCoordinate2DIsValid(coordinate) else { return }
        // gpx.studio leaves stray waypoints at exactly 0, 0.
        if coordinate.latitude == 0, coordinate.longitude == 0 { return }
        route.waypoints.append(GpxWaypoint(
            coordinate: coordinate,
            kind: .matching(sym: fields["sym"], type: fields["type"], name: fields["name"]),
            name: fields["name"],
            description: fields["desc"]
        ))
    }

    private static func coordinate(from attributes: [String: String]) -> CLLocationCoordinate2D? {
        guard let lat = attributes["lat"].flatMap(Double.init),
              let lon = attributes["lon"].flatMap(Double.init),
              lat.isFinite, lon.isFinite
        else { return nil }
        return CLLocationCoordinate2D(latitude: lat, longitude: lon)
    }
}
