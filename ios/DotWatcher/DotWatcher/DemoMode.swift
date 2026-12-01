#if DEBUG
import Foundation

/// Screenshots for CI's iOS preview (`.github/workflows/ios-preview.yml`). Launched with `-demoScene <name>`, the
/// start screen fills with sample data and never reaches the server: the account counts as signed in but has no
/// token (see `LocationManager.applyDemo`). Debug builds only, so it can't ship.
enum DemoMode {
    enum Scene: String, CaseIterable {
        /// The starting layout (today's look), nobody out.
        case start
        /// A tester's layout: Account and Help beside the wordmark, Join and Create above Go.
        case edited
        /// Edit mode, Go selected.
        case editing
        /// Two runs nearby (one needs a code), two of the crew out, one new crew member.
        case nearby
        /// Crew at 2x2 beside the small tiles: two out, one new member and two invites waiting (both badges).
        case crewSmall
        /// Crew at 4x2, the same crew news.
        case crewWide
        /// Go at 2x2 beside Create, two of the crew out (the badge inside Go).
        case goSmall
        /// Go at 4x2, no sand bar, two of the crew out.
        case goWide
    }

    /// The crew scenes' news: whether a scene shows new members and waiting invites on the Crew tile.
    static func hasCrewNews(_ scene: Scene) -> Bool {
        scene == .crewSmall || scene == .crewWide
    }

    /// Whether a scene has two of the crew out (the badges on Go and Crew).
    static func hasCrewOut(_ scene: Scene) -> Bool {
        scene == .nearby || hasCrewNews(scene) || scene == .goSmall || scene == .goWide
    }

    /// The scene asked for at launch, or nil for a normal launch.
    static let scene: Scene? = {
        let arguments = ProcessInfo.processInfo.arguments
        guard let i = arguments.firstIndex(of: "-demoScene"), i + 1 < arguments.count else { return nil }
        return Scene(rawValue: arguments[i + 1])
    }()

    static let crew: [CrewMember] = [
        ("demo-pp", "Pip Parker"), ("demo-ad", "Ana Diaz"), ("demo-cm", "Cam Moore"),
        ("demo-mb", "Mo Bell"), ("demo-jt", "Jo Tane"),
    ].map { CrewMember(userId: $0.0, nickname: nil, displayName: $0.1, since: "2026-06-01T00:00:00Z") }

    static let nearbyRuns: [NearbyEvent] = [
        NearbyEvent(
            id: "demo-run-1", eyebrow: "Near you · 1.2 km", title: "Sunday long run",
            subtitle: "Organised by Ana Diaz", sessionId: "demo-session-1", organiser: "Ana Diaz"
        ),
        NearbyEvent(
            id: "demo-run-2", eyebrow: "Near you · 3.4 km", title: "Hill reps",
            subtitle: "Organised by Mo Bell", sessionId: "demo-session-2", organiser: "Mo Bell", needsCode: true
        ),
    ]

    static var editedLayout: TileLayout {
        func tile(_ kind: TileKind, _ zone: TileZone, _ x: Int, _ y: Int, _ w: Int, _ h: Int) -> PlacedTile {
            PlacedTile(kind: kind, zone: zone, span: TileSpan(x: x, y: y, w: w, h: h))
        }
        return TileLayout(checking: [
            tile(.wordmark, .top, 0, 0, 4, 1), tile(.account, .top, 4, 0, 1, 1), tile(.help, .top, 5, 0, 1, 1),
            tile(.settings, .top, 0, 1, 1, 1), tile(.crew, .top, 0, 2, 6, 1),
            tile(.join, .bottom, 0, 0, 3, 2), tile(.create, .bottom, 3, 0, 3, 2), tile(.go, .bottom, 0, 2, 6, 3),
            tile(.event, .bottom, 0, 5, 6, 2),
        ])
    }

    /// The starting layout with Crew at `w`x2 at the start of the small tiles' row; the rest pack around it.
    static func crewLayout(w: Int) -> TileLayout {
        var layout = TileLayout.starting
        layout.cycleSize(of: .crew)
        if w == 4 { layout.cycleSize(of: .crew) }
        layout.move(.crew, to: .top, span: TileSpan(x: 0, y: 1, w: w, h: 2))
        return layout
    }

    /// The starting layout with Go at `w`x2 in the bottom zone's top-left corner, the bottom tiles placed around it
    /// by hand (tiles no longer slide up): at 2x2, Create beside Go and Join under it; at 4x2, Join and Create under.
    /// The event slot sits under Go; with nothing nearby its rows close up.
    static func goLayout(w: Int) -> TileLayout {
        let bottom: [TileKind: TileSpan] = w == 2
            ? [.go: TileSpan(x: 0, y: 0, w: 2, h: 2), .create: TileSpan(x: 3, y: 0, w: 3, h: 2),
               .event: TileSpan(x: 0, y: 2, w: 6, h: 2), .join: TileSpan(x: 0, y: 4, w: 3, h: 2)]
            : [.go: TileSpan(x: 0, y: 0, w: 4, h: 2), .event: TileSpan(x: 0, y: 2, w: 6, h: 2),
               .join: TileSpan(x: 0, y: 4, w: 3, h: 2), .create: TileSpan(x: 3, y: 4, w: 3, h: 2)]
        return TileLayout(checking: TileLayout.starting.tiles.map { tile in
            guard let span = bottom[tile.kind] else { return tile }
            return PlacedTile(kind: tile.kind, zone: .bottom, span: span)
        })
    }
}
#endif
