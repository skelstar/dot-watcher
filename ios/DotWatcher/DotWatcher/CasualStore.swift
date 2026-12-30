import CoreLocation
import Foundation
import Observation

// Casual tracking (server: Controllers/CasualController.cs): start tracking without creating or joining
// a session. Crew see you by name; people nearby see an anonymous dot, and only when both of you have
// chosen to be seen. See .ai/plans/casual-tracking.md.

struct CasualStartResponse: Decodable {
    let sessionId: String
    let runId: String
}

private struct CasualWatchLinkResponse: Decodable {
    let token: String
    let path: String
    /// Only for a trip link.
    let id: String?
    let expiresAt: String?
}

private struct TripLinkResponse: Decodable {
    let id: String
    let expiresAt: String
}

private struct CasualSettings: Decodable {
    let visibleToNonCrew: Bool
    /// Absent from an older server, which always hides the start area.
    let hideStartArea: Bool?
    /// Absent from an older server, which always shows you to your crew.
    let visibleToCrew: Bool?
}

/// Yourself or someone in your crew who is out casually. The same fields as `RunnerPositionResponse`
/// plus `inSession` (they are in a named session rather than out casually: the lock) and `isSelf`.
struct CasualPosition: Decodable {
    let runnerName: String
    let latitude: Double
    let longitude: Double
    let heading: Double?
    let timestamp: String
    /// When their phone expects to send next (see `MapPinAge.allowance`). Nil from older clients.
    let nextExpectedAt: String?
    let inSession: Bool?
    let isSelf: Bool?
    /// The account's display name (its initials), for the letters on the dot. `runnerName` can be a crew nickname, which
    /// would be cut down to its first two letters. Absent from older servers.
    let displayName: String?
    /// Shown because the person shares a group with you, not because they're crew: drawn faint. Absent
    /// (false) from older servers and for crew.
    let inGroup: Bool?
    /// The account behind a crew or group dot, so it can be blocked or reported. Absent for your own dot and
    /// from older servers.
    let userId: String?
    /// Shown because of a group shown by number (.ai/plans/scan-and-run.md): drawn as a small dot with this number on a
    /// tag. Nil for crew (who see initials), initials groups, and from older servers.
    var raceNumber: String? = nil
}

/// Someone in your crew who is out right now: whose dot the Go tile shows.
struct CrewOutRunner: Equatable {
    let userId: String
    /// What the dot's initials are drawn from.
    let name: String
}

/// Someone who is not in your crew: a position and nothing else, so there is no name or id to show.
struct CasualNearbyDot: Decodable {
    let latitude: Double
    let longitude: Double
    let heading: Double?
    let inSession: Bool?
    /// Someone in a "No names" group with you (see `GroupRule.anon`), shown at any distance; absent for strangers
    /// and from older servers.
    var inGroup: Bool? = nil
}

/// A GPX route loaded by yourself or a crew member who is out. Only a reference: the file is fetched
/// from `/casual/runs/{runId}/route` when `uploadedAt` changes.
private struct CasualRouteRef: Decodable {
    let runnerName: String
    let runId: String
    let uploadedAt: String
}

/// A group near the person that asks for an entry code: its join area, drawn as a yellow spot on the Go map.
/// Groups without a code keep their meeting point secret, so the server never sends those.
struct CasualGroupArea: Decodable, Equatable {
    let sessionId: String
    let name: String
    let latitude: Double
    let longitude: Double
    let radiusMeters: Int
}

private struct CasualLiveResponse: Decodable {
    let participants: [String]?
    let positions: [[CasualPosition]]?
    let nearby: [CasualNearbyDot]?
    /// Absent from an older server, which has no routes.
    let routes: [CasualRouteRef]?
    /// Message pins of this person and their visible crew. Absent from an older server.
    let pins: [MapMessagePin]?
    /// How many more pins this person can drop, and the group a new one would belong to. Absent from an older
    /// server.
    let pinsLeft: Int?
    let pinGroup: String?
    /// Only sent while the person is out, and absent from an older server.
    let groupAreas: [CasualGroupArea]?
    /// Server notifications waiting; absent when none. See `ServerAlerts`.
    let alerts: Int?
}

/// Casual state and actions for the signed-in account. Shares `LocationManager`'s network stack
/// (headers, token, the 426 version gate) rather than having its own, as `CrewStore` does.
@Observable
@MainActor
final class CasualStore {
    enum Availability { case unknown, available, unavailable }

    /// The one thing kept on this phone: the "show me to people nearby" choice, so the switch is right
    /// the moment the screen opens. The server holds the real value.
    private static let visibleKey = "casualVisibleToNonCrew"

    /// How long a casual run shares for unless the person picks otherwise. Shorter than the 24 hours
    /// a session defaults to: a run is rarely longer than a few hours, and 24 is still one tap away.
    static let defaultDuration: TimeInterval = 4 * 60 * 60

    /// Whether this server has casual. On a server without it `/me/casual/settings` is a 404, and the UI then
    /// shows nothing rather than an error. Re-checked on sign-in and whenever the app comes to the front.
    private(set) var availability: Availability = .unknown
    /// "Show me to people nearby". Off until the person turns it on, then remembered.
    private(set) var visibleToNonCrew = UserDefaults.standard.bool(forKey: CasualStore.visibleKey)
    /// "Hide my start area": people who aren't in the crew don't see the person until they are 300 m from where
    /// the run began. On unless the person turns it off; the server holds the value.
    private(set) var hideStartArea = true
    /// "My crew": whether the person's crew see them. On unless the person turns it off; with this and
    /// `visibleToNonCrew` both off nobody sees them, though a watch link still works.
    private(set) var visibleToCrew = true
    /// Nobody sees this person on the map: neither their crew nor people nearby.
    var isPrivate: Bool { !visibleToCrew && !visibleToNonCrew }
    /// The person's crew who are out right now; nil until first loaded.
    private(set) var crewOutRunners: [CrewOutRunner]?
    /// How many of them there are.
    var crewOut: Int? { crewOutRunners?.count }
    var settingsError: String?
    var startError: String?
    private(set) var isStarting = false

    /// The secret link to the current run that anyone can open in a browser, with no account or app.
    /// Made when the person opens "Share your run" and kept for the run, so reopening the sheet doesn't
    /// make another. Every link stops working when the run ends.
    private(set) var watchLink: URL?
    private(set) var isMakingWatchLink = false
    private(set) var watchLinkError: String?

    /// The account's trip links that still work, whichever phone made them (see `TripLink`).
    private(set) var tripLinks: [TripLink] = []
    /// The trip link this phone made, so it can be shared again. Kept across runs and restarts.
    private(set) var savedTripLink: SavedTripLink?
    /// Whether the server has trip links. Without them "Share your run" offers a link to this run only.
    private(set) var hasTripLinks = false
    private(set) var isMakingTripLink = false
    private(set) var tripLinkError: String?
    private(set) var isTurningOffLinks = false
    /// Why "Turn off links" didn't work. The links still do, so this must be shown.
    private(set) var turnOffError: String?
    /// Goes up when a trip link is made or turned off, so a list asked for before that is ignored.
    @ObservationIgnored private var tripLinkChanges = 0

    /// When the account's last trip link stops working; nil when none is on.
    var tripLinkUntil: Date? { tripLinks.map(\.expiresAt).filter { $0 > Date() }.max() }
    /// This phone's trip link while it still works.
    var activeSavedTripLink: SavedTripLink? { savedTripLink.flatMap { $0.expiresAt > Date() ? $0 : nil } }

    /// What the map shows: this person and their crew by name, and anonymous dots nearby.
    private(set) var people: [CasualPosition] = []
    private(set) var nearby: [CasualNearbyDot] = []
    /// Message pins of this person and their crew, oldest first. They outlast a run (the server expires them).
    private(set) var pins: [MapMessagePin] = []
    /// From the server, which applies the group or Go limit; nil from an older server.
    private(set) var pinsLeft: Int?
    /// The group a pin dropped now would belong to; nil outside any group.
    private(set) var pinGroup: String?
    /// Join areas of coded groups near the person, to draw on the map.
    private(set) var groupAreas: [CasualGroupArea] = []
    var groupJoinRanges: [LinzJoinRange] {
        groupAreas.map {
            LinzJoinRange(
                center: CLLocationCoordinate2D(latitude: $0.latitude, longitude: $0.longitude),
                radiusMeters: Double($0.radiusMeters))
        }
    }

    /// GPX routes to draw: this person's own and those of crew who are out, as lines. Kept in step with
    /// the live poll (`loadLive`), so a route someone adds or removes appears for everyone within a poll.
    var routeLines: [[CLLocationCoordinate2D]] { loadedRoutes.values.map(\.coordinates) }
    /// The waypoints in those routes' files.
    var routeWaypoints: [GpxWaypoint] { loadedRoutes.values.flatMap(\.waypoints) }
    /// Whether this person has a route on their run now (the menu offers Replace and Remove).
    private(set) var hasOwnRoute = false
    var routeError: String?
    private(set) var isUploadingRoute = false

    private struct LoadedRoute {
        let uploadedAt: String
        let coordinates: [CLLocationCoordinate2D]
        let waypoints: [GpxWaypoint]
    }
    /// By run id.
    private var loadedRoutes: [String: LoadedRoute] = [:]
    /// Runs whose route is being fetched, so back-to-back polls don't fetch the same file twice.
    @ObservationIgnored private var fetchingRoutes: Set<String> = []

    /// The sheets and the map are presented once at the top of `ContentView` (see `CasualHost`).
    var isBeforeYouGoPresented = false
    var isMapPresented = false

    var isAvailable: Bool { availability == .available }

    @ObservationIgnored private weak var location: LocationManager?

    func attach(_ location: LocationManager) {
        self.location = location
    }

    // MARK: - Loading

    /// Reloads availability, the setting and the crew-out count. Safe to call often: a network
    /// failure keeps what is already shown.
    func refresh() async {
        guard let location, location.isAuthenticated else { return }
        do {
            let settings: CasualSettings = try await location.send(path: "/me/casual/settings")
            availability = .available
            visibleToNonCrew = settings.visibleToNonCrew
            UserDefaults.standard.set(settings.visibleToNonCrew, forKey: Self.visibleKey)
            hideStartArea = settings.hideStartArea ?? true
            visibleToCrew = settings.visibleToCrew ?? true
            await loadTripLinks()
            await loadLive()
        } catch DotWatcherAPIError.badResponse(let status, _) {
            // 401 means the session ended and 426 is handled app-wide; neither says anything about
            // whether the server has casual. Anything else (404 from a server without it) hides the
            // feature quietly.
            if status == 401 || status == 426 { return }
            availability = .unavailable
            crewOutRunners = nil
        } catch {
            // Network trouble: keep what is already shown.
        }
    }

    /// Who the person can see right now (`GET /casual/live`). The server returns nearby dots only
    /// while the person is out themselves, so there is nothing to scan from here.
    func loadLive() async {
        guard let location, location.isAuthenticated, availability == .available else { return }
        guard let live: CasualLiveResponse = try? await location.send(path: "/casual/live") else { return }
        let everyone = (live.positions ?? []).compactMap(\.first)
        people = everyone
        nearby = live.nearby ?? []
        pins = live.pins ?? []
        pinsLeft = live.pinsLeft
        pinGroup = live.pinGroup
        groupAreas = live.groupAreas ?? []
        if location.hasServerAlerts { ServerAlerts.shared.handle(count: live.alerts, location: location) }
        crewOutRunners = everyone
            .filter { $0.isSelf != true && $0.inGroup != true }
            .map { CrewOutRunner(userId: $0.userId ?? $0.runnerName, name: $0.displayName ?? $0.runnerName) }
        await syncRoutes(live.routes ?? [], selfName: everyone.first { $0.isSelf == true }?.runnerName)
    }

    // MARK: - Routes

    /// Fetches routes that are new or changed and forgets ones that are gone. A route that fails to
    /// download is simply not drawn; the next poll tries again.
    private func syncRoutes(_ refs: [CasualRouteRef], selfName: String?) async {
        guard let location else { return }
        hasOwnRoute = selfName.map { name in refs.contains { $0.runnerName == name } } ?? false

        let live = Set(refs.map(\.runId))
        for runId in Array(loadedRoutes.keys) where !live.contains(runId) { loadedRoutes[runId] = nil }

        for ref in refs where loadedRoutes[ref.runId]?.uploadedAt != ref.uploadedAt {
            guard fetchingRoutes.insert(ref.runId).inserted else { continue }
            defer { fetchingRoutes.remove(ref.runId) }
            guard let data = try? await location.sendAuthorizedData(path: "/casual/runs/\(ref.runId)/route") else { continue }
            let route = GpxRouteParser.parseRoute(data)
            if route.coordinates.count > 1 {
                loadedRoutes[ref.runId] = LoadedRoute(
                    uploadedAt: ref.uploadedAt, coordinates: route.coordinates, waypoints: route.waypoints)
            }
        }
    }

    /// Puts a GPX file on this person's current run. Their crew and anyone with a watch link then see it
    /// too. The file is checked here first so a file with no track gets a clear message.
    /// True when the route was saved.
    @discardableResult
    func setRoute(gpx: Data) async -> Bool {
        guard let location, !isUploadingRoute else { return false }
        guard GpxRouteParser.parse(gpx).count > 1 else {
            routeError = "No route found. This GPX file has no track points."
            return false
        }
        isUploadingRoute = true
        routeError = nil
        defer { isUploadingRoute = false }
        do {
            try await location.sendAuthorizedData(
                path: "/casual/route", method: "POST", body: gpx, contentType: "application/gpx+xml")
            await loadLive()
            return true
        } catch {
            routeError = error.localizedDescription
            return false
        }
    }

    /// Takes the route off this person's run, for everyone who could see it.
    func removeRoute() async {
        guard let location else { return }
        routeError = nil
        do {
            try await location.sendAuthorizedEmpty(path: "/casual/route", method: "DELETE")
            await loadLive()
        } catch {
            routeError = error.localizedDescription
        }
    }

    // MARK: - Message pins

    /// Drops a pin while out, for this person, their crew and (until the run ends) anyone with their watch link.
    func dropPin(at coordinate: CLLocationCoordinate2D, message: String) async throws {
        guard let location else { return }
        let pin: MapMessagePin = try await location.send(
            path: "/casual/pins", method: "POST",
            body: ["latitude": coordinate.latitude, "longitude": coordinate.longitude, "message": message])
        if !pins.contains(where: { $0.id == pin.id }) { pins.append(pin) }
        await loadLive()
    }

    func deletePin(_ pin: MapMessagePin) async throws {
        guard let location else { return }
        try await location.sendAuthorizedEmpty(path: "/casual/pins/\(pin.id)", method: "DELETE")
        pins.removeAll { $0.id == pin.id }
        await loadLive()
    }

    private func forgetRoutes() {
        loadedRoutes = [:]
        hasOwnRoute = false
        routeError = nil
    }

    /// Forgets everything: signing out or deleting the account must not leave this person's choice
    /// behind for whoever signs in next.
    func clear() {
        availability = .unknown
        visibleToNonCrew = false
        UserDefaults.standard.removeObject(forKey: Self.visibleKey)
        hideStartArea = true
        visibleToCrew = true
        crewOutRunners = nil
        people = []
        nearby = []
        pins = []
        pinsLeft = nil
        pinGroup = nil
        groupAreas = []
        forgetRoutes()
        watchLink = nil
        watchLinkError = nil
        tripLinkChanges += 1
        tripLinks = []
        savedTripLink = nil
        SavedTripLink.store(nil)
        hasTripLinks = false
        tripLinkError = nil
        turnOffError = nil
        settingsError = nil
        startError = nil
        isBeforeYouGoPresented = false
        isMapPresented = false
    }

    // MARK: - Settings

    /// Turns "Show me to people nearby" on or off. Shown at once and remembered on this phone; put
    /// back if the server refuses it.
    func setVisibleToNonCrew(_ visible: Bool) async {
        guard let location else { return }
        let before = visibleToNonCrew
        visibleToNonCrew = visible
        UserDefaults.standard.set(visible, forKey: Self.visibleKey)
        settingsError = nil
        do {
            let _: CasualSettings = try await location.send(
                path: "/me/casual/settings", method: "PUT", body: ["visibleToNonCrew": visible])
        } catch {
            visibleToNonCrew = before
            UserDefaults.standard.set(before, forKey: Self.visibleKey)
            settingsError = error.localizedDescription
        }
    }

    /// Turns "Hide my start area" on or off. Shown at once; put back if the server refuses it.
    func setHideStartArea(_ hide: Bool) async {
        guard let location else { return }
        let before = hideStartArea
        hideStartArea = hide
        settingsError = nil
        do {
            let _: CasualSettings = try await location.send(
                path: "/me/casual/settings", method: "PUT", body: ["hideStartArea": hide])
        } catch {
            hideStartArea = before
            settingsError = error.localizedDescription
        }
    }

    /// Turns "My crew" on or off. Shown at once; put back if the server refuses it.
    func setVisibleToCrew(_ visible: Bool) async {
        guard let location else { return }
        let before = visibleToCrew
        visibleToCrew = visible
        settingsError = nil
        do {
            let _: CasualSettings = try await location.send(
                path: "/me/casual/settings", method: "PUT", body: ["visibleToCrew": visible])
        } catch {
            visibleToCrew = before
            settingsError = error.localizedDescription
        }
    }

    // MARK: - Watch link

    /// Makes a link to the current run (if there isn't one yet). The server gives a path, which is
    /// joined to the web site's address here, as the invite links are.
    func makeWatchLink() async {
        #if DEBUG
        if DemoMode.scene != nil { return } // the phone may be signed in for real
        #endif
        guard let location, watchLink == nil, !isMakingWatchLink else { return }
        isMakingWatchLink = true
        watchLinkError = nil
        defer { isMakingWatchLink = false }
        do {
            let link: CasualWatchLinkResponse = try await location.send(path: "/casual/watch-link", method: "POST")
            watchLink = webURL(link.path, location)
            if watchLink == nil { watchLinkError = "Couldn't make a link." }
        } catch {
            watchLinkError = error.localizedDescription
        }
    }

    private func webURL(_ path: String, _ location: LocationManager) -> URL? {
        URL(string: location.webBaseURL.absoluteString.trimmingCharacters(in: CharacterSet(charactersIn: "/")) + path)
    }

    /// Makes a link that lasts `length` rather than this run, and remembers it on this phone.
    func makeTripLink(_ length: WatchLinkLength) async {
        #if DEBUG
        if DemoMode.scene != nil { return } // the phone may be signed in for real
        #endif
        guard let location, let userId = location.currentUser?.userId, length != .run, !isMakingTripLink else { return }
        isMakingTripLink = true
        tripLinkError = nil
        defer { isMakingTripLink = false }
        do {
            let link: CasualWatchLinkResponse = try await location.send(
                path: "/casual/watch-link?days=\(length.rawValue)", method: "POST")
            // Signed out or switched account while it was being made: it isn't theirs to keep.
            guard location.currentUser?.userId == userId else { return }
            guard let id = link.id, let expiresAt = link.expiresAt.flatMap(CrewFormat.parseServerDate),
                  let url = webURL(link.path, location) else {
                tripLinkError = "Couldn't make a trip link."
                return
            }
            tripLinkChanges += 1
            let saved = SavedTripLink(id: id, url: url, expiresAt: expiresAt, userId: userId)
            savedTripLink = saved
            SavedTripLink.store(saved)
            tripLinks.append(TripLink(id: id, expiresAt: expiresAt))
        } catch {
            tripLinkError = error.localizedDescription
        }
    }

    /// Which trip links are on. This phone's is forgotten once the server no longer has it (it ran out, or another
    /// phone turned it off). A network failure keeps what is already shown.
    func loadTripLinks() async {
        #if DEBUG
        if DemoMode.scene != nil { return } // the phone may be signed in for real
        #endif
        guard let location, location.isAuthenticated, !location.isGuest else { return }
        if savedTripLink == nil, let saved = SavedTripLink.read(), saved.userId == location.currentUser?.userId {
            savedTripLink = saved
        }
        let changes = tripLinkChanges
        do {
            let links: [TripLinkResponse] = try await location.send(path: "/casual/watch-links")
            guard changes == tripLinkChanges else { return }
            hasTripLinks = true
            tripLinks = links.compactMap { link in
                CrewFormat.parseServerDate(link.expiresAt).map { TripLink(id: link.id, expiresAt: $0) }
            }
            if let saved = savedTripLink, !tripLinks.contains(where: { $0.id == saved.id }) {
                savedTripLink = nil
                SavedTripLink.store(nil)
            }
        } catch DotWatcherAPIError.badResponse(404, _) {
            hasTripLinks = false // an older server
        } catch {
            // Keep what is already shown.
        }
    }

    /// Ends every watch link now: this run's and any trip link. False when the server couldn't be told, and then the
    /// links still work, so nothing is forgotten here.
    @discardableResult
    func turnOffWatchLinks() async -> Bool {
        #if DEBUG
        if DemoMode.scene != nil { return false } // the phone may be signed in for real
        #endif
        guard let location, !isTurningOffLinks else { return false }
        isTurningOffLinks = true
        turnOffError = nil
        defer { isTurningOffLinks = false }
        do {
            try await location.sendAuthorizedEmpty(path: "/casual/watch-link", method: "DELETE")
        } catch {
            turnOffError = "Your links are still on. \(error.localizedDescription)"
            return false
        }
        tripLinkChanges += 1
        watchLink = nil
        watchLinkError = nil
        tripLinks = []
        savedTripLink = nil
        SavedTripLink.store(nil)
        tripLinkError = nil
        return true
    }

    /// The sheets show an error from the last try only until they are next opened.
    func clearLinkErrors() {
        turnOffError = nil
        tripLinkError = nil
    }

    // MARK: - Starting and stopping

    /// Holding Go, then Go on "Before you go": start the casual run on the server, then tracking,
    /// then show the map. A failure stays on the start screen with the reason.
    func start(duration: TimeInterval, pace: UpdatePace) async {
        guard let location, !isStarting else { return }
        isStarting = true
        startError = nil
        defer { isStarting = false }
        do {
            let started: CasualStartResponse = try await location.send(path: "/casual/start", method: "POST")
            location.startCasual(sessionId: started.sessionId, duration: duration, pace: pace)
            guard location.isTracking else { return }
            people = []
            nearby = []
            pins = []
            pinsLeft = nil
            pinGroup = nil
            groupAreas = []
            forgetRoutes()
            watchLink = nil
            watchLinkError = nil
            isMapPresented = true
        } catch {
            startError = error.localizedDescription
        }
    }

    /// Ends the casual run. `LocationManager.stop()` tells the server, which takes the person off
    /// everyone's map at once.
    func stop() {
        location?.stop()
        isMapPresented = false
        forgetRoutes()
        watchLink = nil
        watchLinkError = nil
        Task { await refresh() }
    }
}

#if DEBUG
extension CasualStore {
    /// Demo mode (`DemoMode`): Go is on for the account, with these crew out.
    func applyDemo(crewOut: [CrewMember]) {
        availability = .available
        crewOutRunners = crewOut.map { CrewOutRunner(userId: $0.userId, name: $0.displayName) }
    }

    /// Demo mode: trip links are offered, and one made on this phone is on when `on`.
    func applyDemoTripLink(on: Bool) {
        hasTripLinks = true
        guard on, let url = URL(string: "https://dot-watcher.skelstar.io/watch/demo-trip-link-000000") else { return }
        let expiresAt = Date().addingTimeInterval(5 * 24 * 3600)
        savedTripLink = SavedTripLink(id: "demo", url: url, expiresAt: expiresAt, userId: "demo")
        tripLinks = [TripLink(id: "demo", expiresAt: expiresAt)]
    }
}
#endif
