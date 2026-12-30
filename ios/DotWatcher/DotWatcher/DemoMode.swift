#if DEBUG
import CoreLocation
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
        /// The same runs nearby, the nearby tile at 2x2, 4x2 and 6x2.
        case nearbySmall, nearbyWide, nearbyTall
        /// Crew at 2x2 beside the small tiles: two out, one new member and two invites waiting (both badges).
        case crewSmall
        /// Crew at 4x2, the same crew news.
        case crewWide
        /// Go at 2x2 beside Create, two of the crew out (the badge inside Go).
        case goSmall
        /// Go at 4x2, no sand bar, two of the crew out.
        case goWide
        /// In one group: the group tile at its starting 6x1, at 2x2 and at 4x2.
        case groupRow, groupSmall, groupWide
        /// In three groups: 6x1, 2x2, and 6x2 grown to four rows.
        case groupsRow, groupsSmall, groupsTall
        /// The New group sheet: just opened (no name yet), filled in with nearby on and a code, and "Group created".
        case newGroup, newGroupNearby, newGroupCreated
        /// The New group sheet scrolled to "Who sees who", Organiser only chosen (.ai/plans/group-rules.md).
        case newGroupRules
        /// The join sheet for a nearby group under No names, and under Organiser only.
        case joinNoNames, joinOrganiser
        /// The join sheet for a group shown by number, found by its code (.ai/plans/scan-and-run.md).
        case joinNumber
        /// The same sheet for a guest (no account) joining a group shown by initials.
        case joinGuest
        /// A guest's start screen after joining a race by number: their race and Go, no crew or new group.
        case guestStart
        /// "Before you go" in a race shown by number: signed in (crew and people nearby too), and as a guest.
        case beforeGoRace, beforeGoGuest
        /// A trip link (.ai/plans/trip-links.md): "Before you go", "Who can see me" and "Share your run" with one on,
        /// and "Share your run" about to make one.
        case beforeGoTrip, whoTrip, shareTrip, shareNewTrip

        /// Whether the scene is a guest's.
        var isGuest: Bool { self == .guestStart || self == .beforeGoGuest }
        /// The New group sheet with "People are shown by: Number" chosen.
        case newGroupNumber
        /// The organiser's sheet for their own nearby group (.ai/mockups/group-sheet-tidy.html).
        case organiserGroup
        /// First launch, signed out: the welcome screen (.ai/mockups/welcome-screen.html). The one scene that doesn't
        /// count as signed in; it shows the welcome screen and loads nothing.
        case welcome
        /// The same with the Apple and Google buttons, as when the server's switch is on (.ai/plans/sso-sign-in.md).
        case welcomeSso
        /// "Sign in with one tap next time", over the start screen.
        case addSso
    }

    /// Whether a scene opens the New group sheet.
    static func opensNewGroup(_ scene: Scene) -> Bool {
        [.newGroup, .newGroupNearby, .newGroupCreated, .newGroupRules, .newGroupNumber].contains(scene)
    }

    /// The group a join scene opens the join sheet for, or nil.
    static func joinEvent(_ scene: Scene) -> NearbyEvent? {
        let rule: GroupRule
        switch scene {
        case .joinNoNames: rule = .anon
        case .joinOrganiser: rule = .organiser
        default: return nil
        }
        let endsAt = ISO8601DateFormatter().string(from: Date().addingTimeInterval(5 * 3600))
        return NearbyEvent(
            id: "demo-join", eyebrow: "Happening near you · 300 m", title: "Rogaine, Sunday",
            subtitle: "Organised by Mia", sessionId: "demo-join-session", organiser: "Mia",
            endsAt: endsAt, visibility: rule.rawValue
        )
    }

    /// The group `joinNumber` opens the join sheet for, as if its code had been typed, and that code.
    static let numberJoinCode = "KMRTWX"
    static func numberJoinEvent(shownBy: GroupShownBy = .number) -> InviteDetails {
        InviteDetails(
            sessionName: "Ridge Run 50k", ownerDisplayName: "Mia", canJoin: true, allowGuests: true,
            shownBy: shownBy.rawValue,
            visibility: GroupRule.everyone.rawValue,
            endsAt: ISO8601DateFormatter().string(from: Date().addingTimeInterval(9 * 3600)))
    }

    /// The group "Group created" shows.
    static let createdGroup = SessionMembership(
        sessionId: "demo-created", sessionName: "Saturday long run", inviteCode: "KMRTWX", role: "runner",
        displayName: "SK", participants: nil, isOwner: true
    )

    /// The organiser's own nearby group in `organiserGroup`, and where people join it.
    static let organiserGroup = SessionMembership(
        sessionId: "demo-own-group", sessionName: "KP runs", inviteCode: "KMRTWX", role: "runner",
        displayName: "SK", ownerDisplayName: "SK", participants: nil,
        endsAt: ISO8601DateFormatter().string(from: Date().addingTimeInterval(10 * 3600 + 40 * 60)),
        isOwner: true, nearby: true, nearbyRadiusMeters: 100, visibility: GroupRule.everyone.rawValue
    )
    static let organiserGroupPoint = CLLocationCoordinate2D(latitude: -41.2920, longitude: 174.7787)

    /// The groups a scene is in.
    static func groups(_ scene: Scene) -> [SessionMembership] {
        if scene == .organiserGroup { return [organiserGroup] }
        if [.guestStart, .beforeGoRace, .beforeGoGuest].contains(scene) {
            return [SessionMembership(
                sessionId: "demo-race", sessionName: "Ridge Run 50k", inviteCode: "KMRTWX", role: "runner",
                displayName: "214", ownerDisplayName: "Mia", participants: nil,
                endsAt: ISO8601DateFormatter().string(from: Date().addingTimeInterval(9 * 3600)),
                isOwner: false, visibility: GroupRule.everyone.rawValue, shownBy: GroupShownBy.number.rawValue,
                raceNumber: "214")]
        }
        let names: [String] = switch scene {
        case .groupRow, .groupSmall, .groupWide: ["Sunday crew"]
        case .groupsRow, .groupsSmall, .groupsTall: ["Sunday crew", "Hutt River relay with a long name", "Trail mates"]
        default: []
        }
        return names.enumerated().map { index, name in
            SessionMembership(
                sessionId: "demo-group-\(index)", sessionName: name, inviteCode: "DEMO\(index)", role: "runner",
                displayName: "SK", ownerDisplayName: "Ana", participants: nil, isOwner: index == 0
            )
        }
    }

    /// The crew scenes' news: whether a scene shows new members and waiting invites on the Crew tile.
    static func hasCrewNews(_ scene: Scene) -> Bool {
        scene == .crewSmall || scene == .crewWide
    }

    static func hasNearby(_ scene: Scene) -> Bool {
        [.nearby, .nearbySmall, .nearbyWide, .nearbyTall, .newGroupNearby].contains(scene)
    }

    /// Whether a scene has two of the crew out (their dots on Go, and the Crew tile's line).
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
        func tile(_ kind: TileKind, _ x: Int, _ y: Int, _ w: Int, _ h: Int) -> PlacedTile {
            PlacedTile(kind: kind, span: TileSpan(x: x, y: y, w: w, h: h))
        }
        return TileLayout(checking: [
            tile(.wordmark, 0, 0, 4, 1), tile(.account, 4, 0, 1, 1), tile(.help, 5, 0, 1, 1),
            tile(.settings, 0, 1, 1, 1), tile(.crew, 0, 2, 6, 1),
            tile(.join, 0, 3, 3, 2), tile(.create, 3, 3, 3, 2), tile(.group, 0, 5, 6, 2), tile(.go, 0, 7, 6, 3),
            tile(.event, 0, 10, 6, 2),
        ])
    }

    /// The starting layout with Crew at `w`x2 at the start of the small tiles' row; the rest pack around it.
    static func crewLayout(w: Int) -> TileLayout {
        var layout = TileLayout.starting
        layout.cycleSize(of: .crew)
        if w == 4 { layout.cycleSize(of: .crew) }
        layout.move(.crew, to: TileSpan(x: 0, y: 1, w: w, h: 2))
        return layout
    }

    /// The starting layout with the group tile at this size in its starting spot; what it covers moves.
    static func groupLayout(w: Int, h: Int) -> TileLayout {
        var layout = TileLayout.starting
        let start = TileLibrary.spec(.group).start
        layout.move(.group, to: TileSpan(x: 0, y: start.y, w: w, h: h))
        return layout
    }

    /// The starting layout with the nearby tile at `w`x2 in its starting spot; what it covers moves.
    static func nearbyLayout(w: Int) -> TileLayout {
        var layout = TileLayout.starting
        layout.move(.event, to: TileSpan(x: 0, y: TileLibrary.spec(.event).start.y, w: w, h: 2))
        return layout
    }

    /// The starting layout with Go at `w`x2 in its starting spot's top-left corner, the tiles under it placed by
    /// hand (tiles don't slide up): at 2x2, Create beside Go and Join under it; at 4x2, Join and Create under. The
    /// event slot sits under Go; with nothing nearby its rows close up, and so do the group sign's.
    static func goLayout(w: Int) -> TileLayout {
        let y = TileLibrary.spec(.go).start.y
        let placed: [TileKind: TileSpan] = w == 2
            ? [.go: TileSpan(x: 0, y: y, w: 2, h: 2), .create: TileSpan(x: 3, y: y, w: 3, h: 2),
               .event: TileSpan(x: 0, y: y + 2, w: 6, h: 2), .join: TileSpan(x: 0, y: y + 4, w: 3, h: 2)]
            : [.go: TileSpan(x: 0, y: y, w: 4, h: 2), .event: TileSpan(x: 0, y: y + 2, w: 6, h: 2),
               .join: TileSpan(x: 0, y: y + 4, w: 3, h: 2), .create: TileSpan(x: 3, y: y + 4, w: 3, h: 2)]
        return TileLayout(checking: TileLayout.starting.tiles.map { tile in
            guard let span = placed[tile.kind] else { return tile }
            return PlacedTile(kind: tile.kind, span: span)
        })
    }
}
#endif
