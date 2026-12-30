import CoreLocation
import Foundation
import Network
import Security
import SwiftUI
import UIKit

struct AppUser: Codable {
    let userId: String
    let username: String
    let displayName: String
    /// Server-driven settings (the start-screen palette). Only read from a response: not saved with the
    /// signed-in user, since `PaletteStore` keeps the palette.
    let config: UserConfig?
    /// What the account can use (e.g. "map-pins"). Only read from a response; `LocationManager.features` keeps it.
    let features: [String]?
    /// How many server notifications are waiting (GET /me only); see `ServerAlerts`. Not saved.
    let alerts: Int?
    /// A guest account, made by joining a race without signing up (.ai/plans/scan-and-run.md). Saved, so the app
    /// still knows after a restart. Nil (an ordinary account) from older servers and for everyone else.
    let isGuest: Bool?
    /// True for a full account without a confirmed email, so it can't reset its password (.ai/plans/password-reset.md).
    /// Saved, so the app knows after a restart; kept in step with the server by `refreshPalette`. Nil from older servers.
    let needsEmail: Bool?
    /// The address on file, confirmed or not (so the app can say "Confirm" rather than "Add"). Saved. Nil when none.
    let email: String?
    /// The providers they can sign in with ("apple", "google"; .ai/plans/sso-sign-in.md). Saved. Nil when none.
    let identities: [String]?

    private enum CodingKeys: String, CodingKey {
        case userId, username, displayName, config, features, alerts, isGuest, needsEmail, email, identities
    }

    private init(
        userId: String, username: String, displayName: String, config: UserConfig?, features: [String]?, alerts: Int?,
        isGuest: Bool?, needsEmail: Bool?, email: String?, identities: [String]?
    ) {
        self.userId = userId
        self.username = username
        self.displayName = displayName
        self.config = config
        self.features = features
        self.alerts = alerts
        self.isGuest = isGuest
        self.needsEmail = needsEmail
        self.email = email
        self.identities = identities
    }

    /// The same account with what the server now says about its email and how it signs in.
    func withSignIn(needsEmail: Bool?, email: String?, identities: [String]?) -> AppUser {
        AppUser(
            userId: userId, username: username, displayName: displayName, config: config, features: features,
            alerts: alerts, isGuest: isGuest, needsEmail: needsEmail, email: email, identities: identities)
    }

    init(from decoder: Decoder) throws {
        let c = try decoder.container(keyedBy: CodingKeys.self)
        userId = try c.decode(String.self, forKey: .userId)
        username = try c.decode(String.self, forKey: .username)
        displayName = try c.decode(String.self, forKey: .displayName)
        config = try? c.decodeIfPresent(UserConfig.self, forKey: .config)
        features = try? c.decodeIfPresent([String].self, forKey: .features)
        alerts = try? c.decodeIfPresent(Int.self, forKey: .alerts)
        isGuest = try? c.decodeIfPresent(Bool.self, forKey: .isGuest)
        needsEmail = try? c.decodeIfPresent(Bool.self, forKey: .needsEmail)
        email = try? c.decodeIfPresent(String.self, forKey: .email)
        identities = try? c.decodeIfPresent([String].self, forKey: .identities)
    }

    func encode(to encoder: Encoder) throws {
        var c = encoder.container(keyedBy: CodingKeys.self)
        try c.encode(userId, forKey: .userId)
        try c.encode(username, forKey: .username)
        try c.encode(displayName, forKey: .displayName)
        try c.encodeIfPresent(isGuest, forKey: .isGuest)
        try c.encodeIfPresent(needsEmail, forKey: .needsEmail)
        try c.encodeIfPresent(email, forKey: .email)
        try c.encodeIfPresent(identities, forKey: .identities)
    }
}

enum AppearanceMode: String, CaseIterable, Identifiable {
    case system
    case light
    case dark

    var id: String { rawValue }

    var label: String {
        switch self {
        case .system: return "System"
        case .light: return "Light"
        case .dark: return "Dark"
        }
    }

    var colorScheme: ColorScheme? {
        switch self {
        case .system: return nil
        case .light: return .light
        case .dark: return .dark
        }
    }
}

/// How big runner dots are drawn on the maps. A per-device preference; never sent to the server.
enum MapDotSize: String, CaseIterable, Identifiable {
    case small
    case medium
    case large

    var id: String { rawValue }

    var label: String {
        switch self {
        case .small: return "Small"
        case .medium: return "Medium"
        case .large: return "Large"
        }
    }

    /// The `RunnerMapPin` size. Small is the size dots were before this setting existed.
    /// How much a race-number tag is scaled by: 1 at Medium.
    var tagScale: CGFloat { pinSize / MapDotSize.medium.pinSize }

    var pinSize: CGFloat {
        switch self {
        case .small: return 36
        case .medium: return 44
        case .large: return 54
        }
    }
}

struct AuthSession: Codable {
    let accessToken: String
    let user: AppUser
}

/// `POST /me/email`'s reply: the address, and whether it was already confirmed (then nothing was sent).
struct AddEmailReply: Decodable {
    let email: String
    let confirmed: Bool
}

/// `POST /auth/guest`'s reply: a guest account's sign-in and the group it joined.
struct GuestJoinReply: Decodable {
    let accessToken: String
    let user: AppUser
    let session: SessionMembership
}

struct SessionRunner: Codable, Hashable {
    let userId: String
    let displayName: String
}

struct SessionMembership: Codable, Identifiable {
    var id: String { sessionId }

    let sessionId: String
    let sessionName: String
    let inviteCode: String
    let role: String
    let displayName: String
    /// The organiser's name in the session; nil from older servers.
    var ownerDisplayName: String? = nil
    /// Only present on the join-session response (`POST /session-invites/{code}/join`); nil for
    /// membership objects that don't carry it (e.g. `GET /me/sessions`).
    let participants: [SessionRunner]?
    /// ISO-8601 UTC times the session was created and ends (created plus its event length). Nil from older servers.
    var createdAt: String? = nil
    var endsAt: String? = nil
    /// Whether this account organised the session; nil from older servers.
    var isOwner: Bool? = nil
    /// The organiser's view of whether people nearby can find it; nil for everyone else and older servers.
    var nearby: Bool? = nil
    /// The organiser's nearby radius in metres while it's shown nearby; nil for everyone else and older servers.
    var nearbyRadiusMeters: Int? = nil
    /// The group's rule for who sees whom ("everyone", "anon", "organiser"); nil from older servers. Read it as
    /// `rule` (see `GroupRule`).
    var visibility: String? = nil
    /// How the group shows people ("initials" or "number"); nil from older servers. Read it as `shownByChoice`.
    var shownBy: String? = nil
    /// The caller's number in a group shown by number; nil otherwise and from older servers.
    var raceNumber: String? = nil
    /// A race's watch code, for family to watch on the web (its invite code then only joins). Nil for a group
    /// watched by its invite code, and from older servers. See .ai/plans/scan-and-run.md, step 3.
    var watchCode: String? = nil
}

/// A group's public details from its code (`GET /session-invites/{code}`). Every field after the name and organiser
/// is newer than some servers, so each has a default that matches what an older server meant.
struct InviteDetails: Decodable {
    let sessionName: String
    let ownerDisplayName: String
    var ended: Bool? = nil
    /// False for a race's watch code, which can only watch (.ai/plans/scan-and-run.md, step 3).
    var canJoin: Bool? = nil
    /// Whether people can join without an account (a race); nil (no) from older servers.
    var allowGuests: Bool? = nil
    var shownBy: String? = nil
    var visibility: String? = nil
    var endsAt: String? = nil

    /// The details as the join sheet's group, so joining by code uses the same sheet as joining nearby.
    func asEvent(code: String) -> NearbyEvent {
        NearbyEvent(
            id: "code-\(code)", eyebrow: "Group code \(code)", title: sessionName,
            subtitle: "Organised by \(ownerDisplayName)", sessionId: nil, organiser: ownerDisplayName,
            endsAt: endsAt, visibility: visibility, shownBy: shownBy)
    }
}

/// What a joiner typed for a group shown by number: their number and an optional name.
struct RaceEntryDraft {
    var number: String
    var name: String

    func add(to body: inout [String: Any]) {
        body["raceNumber"] = number
        let trimmed = name.trimmingCharacters(in: .whitespacesAndNewlines)
        if !trimmed.isEmpty { body["name"] = trimmed }
    }
}

/// A group's rule, as the server returns it to the organiser after changing it.
struct VisibilityBody: Decodable {
    let visibility: String
}

struct BlockedUser: Codable, Identifiable, Hashable {
    var id: String { userId }

    let userId: String
    let displayName: String
    let blockedAt: String
}

private struct LocationPostResponse: Codable {
    let participants: [String]
    /// Latest position for every runner in the session, included so the app can eventually
    /// render a native map without a separate `GET /locations/{sessionId}` round-trip. Each
    /// inner array holds exactly one position (the runner's latest), matching the shape
    /// `GET /locations/{sessionId}` already returns. Unused today — reserved for a future
    /// native map view.
    let positions: [[RunnerPositionResponse]]?
    /// Server notifications waiting (Go posts only); absent when none. See `ServerAlerts`.
    let alerts: Int?
}

/// "Get a notification when someone joins (in app)", as the server returns it to the organiser.
struct AlertOnJoinBody: Decodable {
    let enabled: Bool
}

/// "Let people without an account join", as the server returns it to the organiser.
struct AllowGuestsBody: Decodable {
    let enabled: Bool
}

/// A group's entry code, as the server returns it to the organiser.
struct EntryCodeBody: Decodable {
    let entryCode: String?
}

private struct ServerErrorBody: Decodable {
    let error: String
    /// Only on the 409 for "you already have an active session": that session's id.
    let sessionId: String?
    /// Why, for the refusals the app acts on (e.g. "needs_initials").
    let reason: String?
    /// With "needs_initials": an account already has this person's address.
    let existingAccount: Bool?
}

enum DotWatcherAPIError: LocalizedError {
    case missingToken
    case badResponse(Int, String?)
    /// Creating a session was refused because the person already has one running (409). Ending that
    /// session, `sessionId`, lets them create another.
    case activeSessionExists(sessionId: String, message: String?)
    /// Signing in with Apple or Google made nothing yet: this person is new, so ask for their initials (409).
    case needsInitials(existingAccount: Bool)
    /// The request never got a usable answer from the server (unlike `badResponse`, where the server answered
    /// with an error). `detail` says in words what went wrong; nil gives the generic message.
    case network(String? = nil)

    var errorDescription: String? {
        switch self {
        case .missingToken:
            return "Sign in required."
        case .badResponse(_, let message):
            return message ?? "Something went wrong. Please try again."
        case .activeSessionExists(_, let message):
            return message ?? "You already have an active session. End it to create another."
        case .needsInitials:
            return "Choose your initials."
        case .network(let detail):
            return detail ?? "Network error."
        }
    }
}

/// What `POST /me/activity` accepts (see server/Activity/activity-events.json).
enum AppActivityKind: String {
    case opened = "app_opened"
    case backgrounded = "app_backgrounded"
}

@Observable
@MainActor
final class LocationManager {
    private static let tokenAccount = "DotWatcherUserAccessToken"
    private static let deviceIdAccount = "DotWatcherDeviceId"

    // Bump when a change could break old clients — renamed fields, changed validation,
    // reinterpreted values — not just additions. Paired with server config MinimumApiVersion.
    private let apiVersion = 1

    private(set) var status = "Idle"
    private(set) var lastSent: Date?
    private(set) var isTracking = false
    private(set) var currentUser: AppUser?
    /// The sign-in buttons to show (.ai/plans/sso-sign-in.md). Empty while the server's "sso" switch is off.
    private(set) var ssoProviders: [SsoProvider] = []
    private(set) var memberships: [SessionMembership] = []
    /// What the account can use (e.g. "tile-edit"), as the server last said at sign-in or `GET /me`. Kept across
    /// launches so the start screen is right before the first refresh.
    private(set) var features: [String] = UserDefaults.standard.stringArray(forKey: "features") ?? [] {
        didSet { UserDefaults.standard.set(features, forKey: "features") }
    }
    /// The groups the person is in, newest first.
    var groupMemberships: [SessionMembership] { memberships }
    /// A guest's last group (.ai/plans/scan-and-run.md): its name and when it ends, kept so the start screen can say it
    /// has ended, and when their data goes, once the server no longer lists it.
    private(set) var guestLastGroup: GuestLastGroup? = GuestLastGroup.stored {
        didSet { GuestLastGroup.store(guestLastGroup) }
    }
    /// A guest whose group has ended: the server's list came back with nothing in it. Set by `loadSessions`.
    private(set) var guestGroupHasEnded = false
    /// The active session's GPX route (track points and waypoints), empty when it has none. Kept in sync by
    /// `loadRoute()`.
    private(set) var sessionRoute = GpxRoute()
    var routeCoordinates: [CLLocationCoordinate2D] { sessionRoute.coordinates }
    var hasRoute: Bool { !routeCoordinates.isEmpty }
    private(set) var isOffline = false
    private(set) var rawIsUltraConstrained = false
    // Hidden override for exercising the satellite UI without a real Direct-to-Cell dead zone
    // (there's no way to fake `NWPath.isUltraConstrained` from code otherwise, and TestFlight/App
    // Store builds both compile as Release, so a `#if DEBUG` toggle wouldn't reach testers).
    // Toggled from the Developer section of Settings (`SettingsSheet`), which a hidden 10-tap gesture on
    // the build/SHA label unlocks — intentionally ships in Release builds. Deliberately not persisted
    // (plain in-memory `var`, resets to `false` on relaunch) so it can never get silently stuck on.
    // Runs the same path-change handling as a real switch, so forcing it while tracking fires the
    // satellite alert and an immediate post just as entering a real dead zone would.
    var debugForceUltraConstrained = false {
        didSet {
            guard debugForceUltraConstrained != oldValue else { return }
            handlePathChange(wasOffline: isOffline, wasUltraConstrained: oldValue || rawIsUltraConstrained)
        }
    }
    /// Shows the Developer section in Settings on Release/TestFlight builds (Debug builds always
    /// show it). Unlocked by the hidden 10-tap gesture on the build/SHA label; persisted so it
    /// survives relaunches, and locked again from the section's "Hide developer options" button.
    var developerOptionsUnlocked: Bool = UserDefaults.standard.bool(forKey: "developerOptionsUnlocked") {
        didSet { UserDefaults.standard.set(developerOptionsUnlocked, forKey: "developerOptionsUnlocked") }
    }
    /// True when the only available path is a carrier's satellite Direct-to-Cell connection
    /// (`NWPath.isUltraConstrained`, iOS 26.1+ only — always `false` below that). Reactive-only,
    /// per Apple's guidance: there's no way to pre-check satellite eligibility, only to detect it
    /// after the path is already in use. Drives a slower post cadence (`interval`), skips
    /// `GET /locations` polling (`loadLatestPositions`), and dims/freezes the live map.
    var isUltraConstrained: Bool {
        debugForceUltraConstrained || rawIsUltraConstrained
    }
    /// Set once the server rejects a request with 426 (client below its MinimumApiVersion floor).
    /// Sticky for the rest of the session — the only fix is installing a newer build.
    private(set) var updateRequired = false
    /// The last coming-to-front or going-away reported, and for which sign-in, so each is sent once.
    @ObservationIgnored private var lastAppActivity: (kind: String, token: String)?
    /// Latest known position for every runner in the session, as of the local user's most
    /// recent `POST /location`. Only refreshes on that cadence (every `interval` seconds while
    /// tracking) — there's no separate polling of `GET /locations/{sessionId}`.
    private(set) var runnerPositions: [RunnerPositionResponse] = []
    /// Message pins in the current session, oldest first (`GET /sessions/{id}/pins`).
    private(set) var sessionPins: [MapMessagePin] = []

    var participants: [String] = []
    /// Display name -> userId, for participants learned via a `SessionRunner`-shaped response
    /// (join, `/runners`). Blocking needs the userId; `participants`/`RunnerCircle` stay
    /// name-keyed everywhere else, so this is looked up alongside them rather than replacing them.
    private(set) var participantUserIds: [String: String] = [:]
    private(set) var blockedUsers: Set<BlockedUser> = []
    /// Where location permission stands, for features that need a position before tracking starts
    /// (nearby join). Kept current by the CoreLocation delegate.
    fileprivate(set) var locationAuthorization: CLAuthorizationStatus = .notDetermined
    /// Sessions this device created in this run. Only the creator can Ping or End, and the app leaves old
    /// sessions on relaunch (`ContentView.leaveStaleSessions`), so remembering them here is enough.
    private(set) var ownedSessionIds: Set<String> = []
    /// Nearby settings of sessions this device made nearby in this run, as last reported by the server.
    private(set) var nearbyStatuses: [String: NearbyJoinStatus] = [:]
    /// Where the organiser last set each of those sessions' join location: the fix this device sent, kept only
    /// to draw the range on the map (the server never returns it).
    private(set) var nearbyMeetingPoints: [String: CLLocationCoordinate2D] = [:]
    private var lastParticipantCount = 0
    private var isLoadingSessions = false
    fileprivate var latestLocation: CLLocation?
    private var awaitingFirstFix = false
    fileprivate var oneShotLocationContinuation: CheckedContinuation<CLLocation?, Never>?

    /// The phone's own current position, straight from CoreLocation — not from the last
    /// `POST /location` response. Used to render the local user's own map pin immediately,
    /// without waiting for a round-trip to the server.
    var currentCoordinate: CLLocationCoordinate2D? { latestLocation?.coordinate }
    var currentHeading: Double? {
        guard let course = latestLocation?.course, course >= 0 else { return nil }
        return course
    }

    private let clManager = CLLocationManager()
    private let locationDelegate = LocationDelegate()
    private var trackingTask: Task<Void, Never>?
    private var accessToken: String?
    private let pathMonitor = NWPathMonitor()
    private let pathMonitorQueue = DispatchQueue(label: "DotWatcher.NWPathMonitor")
    private var connectivityPollTimer: Timer?

    let serverBaseURL = LocationManager.configuredServerBaseURL()
    let webBaseURL = LocationManager.configuredWebBaseURL()
    var sessionId = UserDefaults.standard.string(forKey: "sessionId") ?? "" {
        didSet {
            UserDefaults.standard.set(sessionId, forKey: "sessionId")
            participants = []
            participantUserIds = [:]
            runnerPositions = []
            sessionPins = []
            lastParticipantCount = 0
            if isTracking { captureAndPost(trigger: .sessionChange) }
        }
    }

    var runnerName: String = UserDefaults.standard.string(forKey: "runnerName") ?? "" {
        didSet { UserDefaults.standard.set(runnerName, forKey: "runnerName") }
    }

    /// Light only for now: the Appearance picker is hidden and any saved "appearanceMode" choice is
    /// ignored (but left in UserDefaults, so the setting can come back without a migration).
    var appearanceMode: AppearanceMode = .light

    var mapDotSize: MapDotSize = MapDotSize(rawValue: UserDefaults.standard.string(forKey: "mapDotSize") ?? "") ?? .medium {
        didSet { UserDefaults.standard.set(mapDotSize.rawValue, forKey: "mapDotSize") }
    }

    /// How big message pins are drawn on the maps.
    var messagePinSize: MessagePinSize = MessagePinSize(rawValue: UserDefaults.standard.string(forKey: "messagePinSize") ?? "") ?? .medium {
        didSet { UserDefaults.standard.set(messagePinSize.rawValue, forKey: "messagePinSize") }
    }

    /// Local notification when the phone switches to satellite (on by default). The sound is a
    /// separate toggle so the alert can stay as a silent banner.
    var satelliteAlertsEnabled: Bool = UserDefaults.standard.object(forKey: "satelliteAlertsEnabled") as? Bool ?? true {
        didSet {
            UserDefaults.standard.set(satelliteAlertsEnabled, forKey: "satelliteAlertsEnabled")
            if satelliteAlertsEnabled { SatelliteAlerts.shared.requestAuthorizationIfNeeded() }
        }
    }

    var satelliteAlertSound: Bool = UserDefaults.standard.object(forKey: "satelliteAlertSound") as? Bool ?? true {
        didSet { UserDefaults.standard.set(satelliteAlertSound, forKey: "satelliteAlertSound") }
    }

    /// Local notification when someone in your crew starts a Go run while you're on one (on by default).
    /// See `CrewOutAlerts`.
    var crewOutAlertsEnabled: Bool = UserDefaults.standard.object(forKey: "crewOutAlertsEnabled") as? Bool ?? true {
        didSet {
            UserDefaults.standard.set(crewOutAlertsEnabled, forKey: "crewOutAlertsEnabled")
            if crewOutAlertsEnabled { SatelliteAlerts.shared.requestAuthorizationIfNeeded() }
        }
    }

    /// A notification when you walk into a group's join zone while out on Go (on by default). See `ServerAlerts`.
    var groupsNearbyAlertsEnabled: Bool = UserDefaults.standard.object(forKey: "groupsNearbyAlertsEnabled") as? Bool ?? true {
        didSet {
            UserDefaults.standard.set(groupsNearbyAlertsEnabled, forKey: "groupsNearbyAlertsEnabled")
            if groupsNearbyAlertsEnabled { SatelliteAlerts.shared.requestAuthorizationIfNeeded() }
        }
    }

    /// The server sends notifications (`server-alerts`), so the phone takes them from it and doesn't work out crew
    /// alerts itself. Without it (an older server), `CrewOutAlerts` carries on as before.
    var hasServerAlerts: Bool { features.contains("server-alerts") }

    /// Normal post cadence. While `isUltraConstrained` (on satellite), a much longer cadence is
    /// used instead — satellite acquisition/registration is slower than a normal handshake, and
    /// Direct-to-Cell is designed for infrequent, small-payload bursts rather than a steady
    /// stream. Reverts automatically once back on a normal path; `trackingLoop()` re-reads this
    /// every iteration via `nextPostAt()`, so no separate retry/backoff wiring is needed.
    ///
    /// `pace` is the runner's choice for this run (`UpdatePace`); satellite only ever slows it down.
    private let ultraConstrainedInterval: TimeInterval = 90
    private(set) var pace: UpdatePace = .normal
    var interval: TimeInterval {
        isUltraConstrained ? max(ultraConstrainedInterval, pace.interval) : pace.interval
    }

    // Matches the client's CRITICAL_BATTERY_THRESHOLD in useSessionTimelineLogic.ts — same number,
    // kept in sync manually (no shared source between the two codebases). Below this, GPS itself
    // is the dominant battery cost (continuous CLLocationManager tracking, not the POST cadence —
    // see the "Not doing" section of battery-level-reporting.md's cadence-slowdown discussion), so
    // slowing the post interval wouldn't meaningfully help; only actually stopping CLLocationManager
    // does. See .ai/plans/battery-level-reporting.md.
    private static let criticalBatteryThreshold = 10
    /// Above `criticalBatteryThreshold` but at/below this, GPS keeps running at full accuracy
    /// (unlike the critical tier) but is sampled less often — a middle step between the normal
    /// cadence and a full stop, so battery savings start ramping up before the runner hits the
    /// hard pause. A position, when taken, is still precise; there are just fewer of them.
    /// Reverts to the normal distance filter once above this threshold or once charging.
    private static let lowBatteryThreshold = 30
    private static let normalDistanceFilter: CLLocationDistance = 20.0
    /// Also used for the whole of a long trip, where a position goes out only every few minutes.
    private static let lowBatteryDistanceFilter: CLLocationDistance = 50.0
    /// True once battery has dropped to/below `criticalBatteryThreshold` and automatic tracking has
    /// been paused (GPS stopped, no more automatic posts) to save power. Surfaces a banner
    /// (ContentView.runnerRow) offering a one-off manual send or an explicit override back to full
    /// automatic tracking — deliberately not a silent behavior change, matching this app's existing
    /// "never color/state alone" pattern for anything that changes what the runner should expect.
    private(set) var pausedForBattery = false
    /// Set once the runner explicitly chooses to keep automatic tracking on despite critical
    /// battery (`resumeAutomaticTrackingOverridingBattery`). Sticky for the rest of this tracking
    /// session — reset on `start()` — so overriding once doesn't mean re-confirming every tick.
    private var batteryOverrideAcknowledged = false

    // App Store 5.1.2(i): automatic location posting must always be scoped to a bounded,
    // explicitly-started tracking session rather than indefinite background sharing — no
    // "automatic" mode may run without this cap. The user picks a duration up to this ceiling
    // each time they start sharing (see ShareLocationConsentView); 24h covers long races/ultras
    // while still being a hard, finite bound — there is no way to exceed it.
    let maxTrackingDuration: TimeInterval = 24 * 60 * 60
    /// Options offered in the share-consent sheet's duration picker, ascending.
    static let trackingDurationOptions: [TimeInterval] = [2, 4, 8, 24].map { $0 * 60 * 60 }
    private(set) var trackingExpiresAt: Date?
    /// How long this run was set to share for in total (the original choice plus any extensions), so a
    /// countdown can be drawn against the real span.
    private(set) var trackingTotalDuration: TimeInterval = 0

    /// The casual session's id while a casual run is being tracked, else nil. Casual has no
    /// membership behind it, so it must not go through `sessionId` (`loadSessions()` clears a
    /// `sessionId` with no matching membership). Set by `startCasual`, cleared by `stop()`.
    private(set) var casualSessionId: String?
    var isCasualTracking: Bool { isTracking && casualSessionId != nil }
    /// What `POST /location` is sent to: the casual session while out casually, else the selected one.
    private var postTargetId: String { casualSessionId ?? sessionId }

    var isAuthenticated: Bool {
        #if DEBUG
        if isDemoSignedIn { return true }
        #endif
        return accessToken != nil && currentUser != nil
    }

    /// Signed in with a guest account, made by joining a race without signing up (.ai/plans/scan-and-run.md).
    var isGuest: Bool {
        #if DEBUG
        if isDemoGuest { return true }
        #endif
        return currentUser?.isGuest == true
    }

    #if DEBUG
    /// Demo mode (`DemoMode`, CI's screenshots): signed in as far as the screens can tell, but with no token.
    private(set) var isDemoSignedIn = false
    /// Demo mode: signed in as a guest (the `guestStart` scene).
    private(set) var isDemoGuest = false
    #endif

    var activeMembership: SessionMembership? {
        memberships.first { $0.sessionId == sessionId }
    }

    var canTrackSelectedSession: Bool {
        activeMembership?.role == "runner"
    }

    // App Store 5.1.2(i): sharing location with other session members needs its own explicit,
    // declinable consent, asked once per session (not once globally, since each session has a
    // different set of viewers) and separate from the OS CoreLocation prompt.
    private static let consentedSessionsKey = "locationSharingConsentedSessionIds"

    func hasConsentedToSharing(sessionId: String) -> Bool {
        Set(UserDefaults.standard.stringArray(forKey: Self.consentedSessionsKey) ?? []).contains(sessionId)
    }

    func recordSharingConsent(sessionId: String) {
        var consented = Set(UserDefaults.standard.stringArray(forKey: Self.consentedSessionsKey) ?? [])
        consented.insert(sessionId)
        UserDefaults.standard.set(Array(consented), forKey: Self.consentedSessionsKey)
    }

    func nextPostAt(from now: Date = Date()) -> Date {
        let seconds = now.timeIntervalSince1970
        let nextEpoch = (floor(seconds / interval) + 1) * interval
        return Date(timeIntervalSince1970: nextEpoch)
    }


    init() {
        accessToken = Self.readToken()
        if let data = UserDefaults.standard.data(forKey: "currentUser"),
           let user = try? JSONDecoder().decode(AppUser.self, from: data) {
            currentUser = user
        }

        // Enabled here rather than relying on ContentView.onAppear (which also sets this, for its
        // own local battery display) — LocationManager shouldn't depend on view lifecycle to
        // capture a correct value on every post. Idempotent to set redundantly.
        UIDevice.current.isBatteryMonitoringEnabled = true

        locationDelegate.owner = self
        clManager.delegate = locationDelegate
        locationAuthorization = clManager.authorizationStatus
        clManager.desiredAccuracy = kCLLocationAccuracyNearestTenMeters
        clManager.distanceFilter = Self.normalDistanceFilter
        clManager.activityType = .fitness
        // Never let iOS pause updates at a standstill (a café stop, an aid station). It doesn't restart
        // them when you move again: Apple leaves that to the app, which can't do it while suspended in
        // the background, so a long stop could end tracking until the app was next opened. Keeping GPS
        // on through stops costs some battery. See .ai/plans/long-trip-mode.md.
        clManager.pausesLocationUpdatesAutomatically = false
        clManager.allowsBackgroundLocationUpdates = true
        clManager.showsBackgroundLocationIndicator = true

        pathMonitor.pathUpdateHandler = { [weak self] path in
            guard let self else { return }
            Task { @MainActor [self] in
                let wasOffline = self.isOffline
                let wasUltraConstrained = self.isUltraConstrained
                self.isOffline = path.status != .satisfied
                if #available(iOS 26.1, *) {
                    self.rawIsUltraConstrained = path.isUltraConstrained
                }
                self.handlePathChange(wasOffline: wasOffline, wasUltraConstrained: wasUltraConstrained)
            }
        }
        pathMonitor.start(queue: pathMonitorQueue)
    }

    // NWPathMonitor's callback can lag behind the real connectivity state (especially in the
    // Simulator), so re-check the live path directly rather than relying on it firing promptly.
    func refreshConnectivity() {
        isOffline = pathMonitor.currentPath.status != .satisfied
        if #available(iOS 26.1, *) {
            rawIsUltraConstrained = pathMonitor.currentPath.isUltraConstrained
        }
    }

    // Polls while the app is in the foreground so someone watching the screen for a signal to
    // come back (e.g. out on a trail) sees it update within a second, not just on app switches.
    func startConnectivityPolling() {
        refreshConnectivity()
        connectivityPollTimer?.invalidate()
        connectivityPollTimer = Timer.scheduledTimer(withTimeInterval: 1, repeats: true) { [weak self] _ in
            guard let self else { return }
            Task { @MainActor [self] in self.refreshConnectivity() }
        }
    }

    func stopConnectivityPolling() {
        connectivityPollTimer?.invalidate()
        connectivityPollTimer = nil
    }

    func signIn(username: String, password: String) async throws {
        do {
            try await authenticate(path: "/auth/login", body: [
                "username": username,
                "password": password,
            ])
        } catch DotWatcherAPIError.badResponse(401, _) {
            // The server answers a failed sign-in with a bare 401 on purpose (it never says whether the
            // username or the password was wrong), which the app would otherwise show as a generic error.
            throw DotWatcherAPIError.badResponse(401, "Wrong username or password.")
        }
    }

    /// Fetches the account and saves its start-screen palette for the next launch. A failed request changes nothing.
    func refreshPalette() async {
        guard isAuthenticated else { return }
        guard let user: AppUser = try? await send(path: "/me") else { return }
        PaletteStore.save(user.config)
        if let features = user.features { self.features = features }
        ServerAlerts.shared.handle(count: user.alerts, location: self)
        applyEmailState(from: user)
    }

    /// Keeps what the account says about its email and sign-ins in step with the server: a link opened on another
    /// device or in the browser changes it behind the app's back. Saved only when it changed.
    private func applyEmailState(from user: AppUser) {
        guard let current = currentUser, current.userId == user.userId,
              current.needsEmail != user.needsEmail || current.email != user.email
                || current.identities != user.identities else { return }
        keep(current.withSignIn(needsEmail: user.needsEmail, email: user.email, identities: user.identities))
    }

    private func keep(_ updated: AppUser) {
        currentUser = updated
        if let data = try? JSONEncoder().encode(updated) {
            UserDefaults.standard.set(data, forKey: "currentUser")
        }
    }

    /// "Forgot your password?" (.ai/plans/password-reset.md): the server emails a reset link to a confirmed address and
    /// always answers the same way, whether or not an account has it. Throws only when it couldn't be asked.
    func requestPasswordReset(email: String) async throws {
        try await sendDiscardingReply(path: "/auth/password-reset", method: "POST", body: ["email": email], authorized: false)
    }

    /// Adds an email address to the signed-in account and has the server send the link that confirms it.
    func addEmail(_ email: String) async throws -> AddEmailReply {
        try await send(path: "/me/email", method: "POST", body: ["email": email])
    }

    func register(username: String, password: String, displayName: String) async throws {
        try await authenticate(path: "/auth/register", body: [
            "username": username,
            "password": password,
            "displayName": displayName,
        ])
    }

    /// A guest makes a full account (.ai/plans/scan-and-run.md, step 6): the same account, now with an email, a password
    /// and initials, so their group and what they sent stay theirs and it's no longer deleted.
    func makeAccount(username: String, password: String, displayName: String) async throws {
        let session: AuthSession = try await send(path: "/me/account", method: "POST", body: [
            "username": username,
            "password": password,
            "displayName": displayName,
        ])
        guestLastGroup = nil
        guestGroupHasEnded = false
        await signedIn(accessToken: session.accessToken, user: session.user)
    }

    // MARK: Apple and Google (.ai/plans/sso-sign-in.md)

    /// The providers on this account.
    var ssoIdentities: [SsoProvider] { SsoProvider.known(currentUser?.identities) }

    /// Asks the server which sign-in buttons to show. A server that refuses (an older one has no such address) shows
    /// none; with no answer at all, what it last said stands.
    func loadSsoProviders() async {
        #if DEBUG
        if DemoMode.scene != nil { return }
        #endif
        do {
            let reply: SsoProvidersReply = try await send(path: "/auth/providers", authorized: false)
            ssoProviders = SsoProvider.known(reply.providers).filter(\.isSetUp)
        } catch DotWatcherAPIError.badResponse {
            ssoProviders = []
        } catch {}
    }

    /// Signs in with Apple or Google. Someone new gets `needsInitials` with nothing made; call again with them.
    func signIn(with credential: SsoCredential, displayName: String? = nil) async throws -> SsoSignInResult {
        do {
            try await authenticate(
                path: "/auth/\(credential.provider.rawValue)", body: credential.body(displayName: displayName))
            return .signedIn
        } catch DotWatcherAPIError.needsInitials(let existingAccount) {
            return .needsInitials(existingAccount: existingAccount)
        } catch DotWatcherAPIError.badResponse(401, _) {
            // A bare 401. The usual reason is waiting too long on the initials step.
            throw DotWatcherAPIError.badResponse(
                401, "That \(credential.provider.name) sign-in didn't work or has expired. Go back and try again.")
        }
    }

    /// `makeAccount(username:password:displayName:)` with Apple or Google in place of an email and password.
    func makeAccount(with credential: SsoCredential, displayName: String) async throws {
        let session: AuthSession = try await send(
            path: "/me/account/\(credential.provider.rawValue)", method: "POST",
            body: credential.body(displayName: displayName))
        guestLastGroup = nil
        guestGroupHasEnded = false
        await signedIn(accessToken: session.accessToken, user: session.user)
    }

    /// Adds Apple or Google to the signed-in account.
    func linkSso(_ credential: SsoCredential) async throws {
        let reply: SsoIdentitiesReply = try await send(
            path: "/me/identities/\(credential.provider.rawValue)", method: "POST", body: credential.body())
        keepIdentities(reply.identities)
        // The provider may have confirmed their email too.
        await refreshPalette()
    }

    /// Removes it again. The server refuses, in its own words, when it's the only way in.
    func unlinkSso(_ provider: SsoProvider) async throws {
        try await sendAuthorizedData(path: "/me/identities/\(provider.rawValue)", method: "DELETE")
        keepIdentities((currentUser?.identities ?? []).filter { $0 != provider.rawValue })
    }

    private func keepIdentities(_ identities: [String]) {
        guard let current = currentUser else { return }
        keep(current.withSignIn(
            needsEmail: current.needsEmail, email: current.email, identities: identities.isEmpty ? nil : identities))
    }

    func signOut(status nextStatus: String = "Signed out") async {
        stop()
        let tokenToRevoke = accessToken
        status = "Signing out..."
        if let tokenToRevoke {
            await revokeToken(tokenToRevoke)
        }
        clearAuthState(status: nextStatus)
    }

    func deleteAccount() async throws {
        stop()
        guard let token = accessToken else { throw DotWatcherAPIError.missingToken }
        status = "Deleting account..."
        try await sendEmpty(path: "/me", method: "DELETE", token: token)
        clearAuthState(status: "Account deleted")
    }

    private func clearAuthState(status nextStatus: String) {
        accessToken = nil
        currentUser = nil
        memberships = []
        guestLastGroup = nil
        guestGroupHasEnded = false
        features = []
        sessionId = ""
        Self.storeToken(nil)
        UserDefaults.standard.removeObject(forKey: "currentUser")
        status = nextStatus
    }

    func loadSessions() async {
        guard isAuthenticated, !isLoadingSessions else { return }
        isLoadingSessions = true
        defer { isLoadingSessions = false }
        do {
            memberships = try await send(path: "/me/sessions")
            if isGuest {
                if let group = memberships.first {
                    guestLastGroup = GuestLastGroup(name: group.sessionName, endsAt: group.endsAt)
                }
                guestGroupHasEnded = memberships.isEmpty
            }
            // An earlier request that failed (a cancelled one at launch, say) leaves "Network error." in the
            // status line. This one got through, so that text is out of date.
            if !isTracking, Self.isNetworkProblemText(status) {
                status = "Signed in"
            }
            if !sessionId.isEmpty && activeMembership == nil {
                sessionId = ""
            }
            // A membership is a group joined ahead of Go, not a session to track in, so nothing is picked: the
            // session map must not come up for it.
        } catch DotWatcherAPIError.badResponse(401, _) {
            await signOut(status: "Sign in required")
        } catch {
            status = error.localizedDescription
        }
    }

    // Manual/refresh-triggered pull of who's joined and their latest positions — unlike
    // `runnerPositions`/`participants`, which otherwise only update as a side effect of this
    // device's own `POST /location`. Includes runners who joined but have never posted (not even
    // the placeholder (0,0) `start()` sends), so they still appear — just with no position yet.
    func loadLatestPositions() async {
        guard !sessionId.isEmpty else { return }
        // Non-essential traffic: while on satellite, let the essential `POST /location` (this
        // device's own position) through and skip this GET-based polling entirely rather than
        // let it fail/time out on the ultra-constrained path — same end state, no wasted attempt.
        guard !isUltraConstrained else { return }
        let targetSessionId = sessionId

        // Run concurrently, not sequentially: when this is awaited from `.refreshable`, SwiftUI
        // ties the pull-to-refresh spinner's lifetime to this function's Task, and a second
        // `await` in tail position can get cancelled once the system decides the gesture-driven
        // refresh is "done" — seen in practice as the /runners call finishing with NSURLErrorDomain
        // -999 "cancelled" while /locations completed fine. Racing them removes that tail-position
        // risk for both.
        async let positionsResult: Result<[[RunnerPositionResponse]], Error> = {
            do {
                return .success(try await send(path: "/locations/\(targetSessionId)"))
            } catch {
                return .failure(error)
            }
        }()
        async let runnersResult: Result<[SessionRunner], Error> = {
            do {
                return .success(try await send(path: "/sessions/\(targetSessionId)/runners"))
            } catch {
                return .failure(error)
            }
        }()

        let (positions, runners) = await (positionsResult, runnersResult)

        guard sessionId == targetSessionId else { return }
        if case .success(let positions) = positions {
            runnerPositions = positions.compactMap(\.last)
        }
        if case .success(let runners) = runners {
            participants = Array(Set(runners.map(\.displayName))).sorted()
            for runner in runners { participantUserIds[runner.displayName] = runner.userId }
        }
        await loadSessionPins()
    }

    // MARK: - Message pins (server: SessionsController; plan: .ai/plans/session-map-pins.md)

    /// Refreshes the current session's message pins. Skipped on satellite, like the other GET polling;
    /// a failure (or an older server without pins) keeps what is shown.
    func loadSessionPins() async {
        guard !sessionId.isEmpty, !isUltraConstrained else { return }
        let targetSessionId = sessionId
        guard let pins: [MapMessagePin] = try? await send(path: "/sessions/\(targetSessionId)/pins"),
              sessionId == targetSessionId
        else { return }
        sessionPins = pins
    }

    /// Drops a pin in the current session for everyone in it.
    func dropSessionPin(at coordinate: CLLocationCoordinate2D, message: String) async throws {
        let targetSessionId = sessionId
        let pin: MapMessagePin = try await send(
            path: "/sessions/\(targetSessionId)/pins", method: "POST",
            body: ["latitude": coordinate.latitude, "longitude": coordinate.longitude, "message": message])
        guard sessionId == targetSessionId else { return }
        if !sessionPins.contains(where: { $0.id == pin.id }) { sessionPins.append(pin) }
    }

    func deleteSessionPin(_ pin: MapMessagePin) async throws {
        let targetSessionId = sessionId
        try await sendAuthorizedEmpty(path: "/sessions/\(targetSessionId)/pins/\(pin.id)", method: "DELETE")
        guard sessionId == targetSessionId else { return }
        sessionPins.removeAll { $0.id == pin.id }
    }

    /// `nearby` lets people near the organiser find and join the session (see `NearbyJoinSettings`). `name` is the
    /// group's name either way: 1-30 characters, kept as typed (servers before that wanted 4-8 for a group not nearby).
    @discardableResult
    func createSession(
        name: String, displayName: String?, maxLengthHours: Int, nearby: NearbyJoinSettings? = nil,
        entryCode: String? = nil, alertOnJoin: Bool = false, rule: GroupRule = .everyone,
        shownBy: GroupShownBy = .initials, allowGuests: Bool = false
    ) async throws -> SessionMembership {
        let requestedName = name.trimmingCharacters(in: .whitespacesAndNewlines)
        let dispName = displayName?.trimmingCharacters(in: .whitespacesAndNewlines)
        var body: [String: Any] = [
            "sessionName": requestedName.isEmpty ? NSNull() : requestedName,
            "displayName": (dispName?.isEmpty ?? true) ? NSNull() : dispName!,
            "maxLengthHours": maxLengthHours,
        ]
        if alertOnJoin { body["alertOnJoin"] = true }
        // Left out when off, so an older server (which doesn't know guests can be let in) still accepts it.
        if allowGuests { body["allowGuests"] = true }
        // Left out for Everyone, so an older server (which doesn't know rules) still accepts it.
        if rule != .everyone { body["visibility"] = rule.rawValue }
        // Likewise left out for Initials, today's behaviour.
        if shownBy != .initials { body["shownBy"] = shownBy.rawValue }
        if let nearby {
            body["nearby"] = true
            body["nearbyRadiusMeters"] = nearby.radiusMeters
            body.merge(Self.positionBody(nearby.fix)) { _, new in new }
            if let entryCode { body["entryCode"] = entryCode }
        }
        let membership: SessionMembership = try await send(path: "/sessions", method: "POST", body: body)
        ownedSessionIds.insert(membership.sessionId)
        if let nearby {
            nearbyStatuses[membership.sessionId] = NearbyJoinStatus(nearby: true, radiusMeters: nearby.radiusMeters)
            nearbyMeetingPoints[membership.sessionId] = nearby.fix.coordinate
        }
        upsertMembership(membership)
        // A created session is a group: nothing is selected, so no session map or tracking in it.
        return membership
    }

    // MARK: - Nearby join (server: SessionsController, EventsController; plan: .ai/plans/nearby-join.md)

    private static func positionBody(_ fix: CLLocation) -> [String: Any] {
        var body: [String: Any] = [
            "latitude": fix.coordinate.latitude,
            "longitude": fix.coordinate.longitude,
        ]
        if fix.horizontalAccuracy >= 0 { body["accuracy"] = fix.horizontalAccuracy }
        return body
    }

    var canUseLocationNow: Bool {
        locationAuthorization == .authorizedWhenInUse || locationAuthorization == .authorizedAlways
    }

    var isLocationDenied: Bool {
        locationAuthorization == .denied || locationAuthorization == .restricted
    }

    /// Whether this device created the session it's in, so it may Ping and End it.
    var ownsActiveSession: Bool { ownedSessionIds.contains(sessionId) }

    /// Asks for the in-use permission, once, when it hasn't been asked yet. The answer arrives through
    /// `locationAuthorization`. Nothing here starts tracking.
    func requestWhenInUseAuthorizationIfNeeded() {
        guard locationAuthorization == .notDetermined else { return }
        clManager.requestWhenInUseAuthorization()
    }

    /// One current position for a nearby-join call, or nil without permission or when none arrives. Only
    /// used on demand while the app is open: it never starts continuous updates.
    func currentFix() async -> CLLocation? {
        guard canUseLocationNow else { return nil }
        if let cached = clManager.location, Self.isFresh(cached) { return cached }
        // Out on a run (joining a group while out): tracking keeps `latestLocation` current. Its timestamp goes
        // stale while standing still, because the distance filter holds back new fixes (see `captureAndPost`),
        // but the position is still where the person is. A one-off request here could wait for ever: while
        // continuous updates run, CoreLocation may never answer it.
        if isTracking, let tracked = latestLocation, tracked.horizontalAccuracy >= 0 { return tracked }
        // One request at a time: a second would replace the first's continuation and leave it waiting forever.
        guard oneShotLocationContinuation == nil else { return nil }
        return await requestOneShotLocation()
    }

    /// Joins a session from the nearby list. The server re-checks the position; a refusal of any kind
    /// comes back as the same 404, except a missing or wrong `entryCode` (403, see `NearbyJoinSheet`).
    ///
    /// The session is only remembered as a group: it isn't selected, so nothing starts tracking in
    /// it and the session map doesn't come up. The group sees the person once they're out on Go.
    func joinNearby(
        sessionId targetId: String, fix: CLLocation, displayName: String?, entryCode: String? = nil,
        entry: RaceEntryDraft? = nil
    ) async throws {
        let name = displayName?.trimmingCharacters(in: .whitespacesAndNewlines)
        var body = Self.positionBody(fix)
        body["displayName"] = (name?.isEmpty ?? true) ? NSNull() : name!
        if let entryCode { body["entryCode"] = entryCode }
        entry?.add(to: &body)
        let membership: SessionMembership = try await send(
            path: "/nearby/sessions/\(targetId)/join", method: "POST", body: body)
        upsertMembership(membership)
    }

    /// The organiser's Ping: a fresh fix becomes the session's join location. `radiusMeters` and `enabled`
    /// change the setting from the same call; switching off needs no fix.
    @discardableResult
    func pingNearby(
        sessionId targetId: String, fix: CLLocation?, radiusMeters: Int? = nil, enabled: Bool? = nil
    ) async throws -> NearbyJoinStatus {
        var body: [String: Any] = fix.map(Self.positionBody) ?? [:]
        if let radiusMeters { body["radiusMeters"] = radiusMeters }
        if let enabled { body["enabled"] = enabled }
        let status: NearbyJoinStatus = try await send(path: "/sessions/\(targetId)/nearby", method: "PUT", body: body)
        nearbyStatuses[targetId] = status
        if let fix { nearbyMeetingPoints[targetId] = fix.coordinate }
        return status
    }

    /// Groups: the organiser's Ping from their group's card. Keeps the range they chose; needs no tracking.
    func pingGroup(sessionId targetId: String) async -> String {
        guard let fix = await currentFix(), isUsableNearbyFix(fix) else {
            return "Couldn't get an accurate location. Try again with a clear view of the sky."
        }
        do {
            try await pingNearby(sessionId: targetId, fix: fix, enabled: true)
            return "Join location set here"
        } catch DotWatcherAPIError.badResponse(410, _) {
            return "This session has ended."
        } catch {
            return error.localizedDescription
        }
    }

    /// Groups: the organiser puts the join location at a point they chose on the map (the crosshair), rather
    /// than where they are. Sent without an accuracy: the point is exact. Keeps the range they chose.
    /// Returns nil when it's set, or what went wrong.
    func setGroupJoinLocation(sessionId targetId: String, at coordinate: CLLocationCoordinate2D) async -> String? {
        let body: [String: Any] = [
            "latitude": coordinate.latitude,
            "longitude": coordinate.longitude,
            "enabled": true,
        ]
        do {
            let status: NearbyJoinStatus = try await send(path: "/sessions/\(targetId)/nearby", method: "PUT", body: body)
            nearbyStatuses[targetId] = status
            nearbyMeetingPoints[targetId] = coordinate
            return nil
        } catch DotWatcherAPIError.badResponse(410, _) {
            return "This session has ended."
        } catch {
            return error.localizedDescription
        }
    }

    /// Groups: the organiser changes the join area's size from their group's card. The join location stays
    /// where it is, so this needs no fix.
    func setGroupRadius(sessionId targetId: String, radiusMeters: Int) async -> String {
        do {
            try await pingNearby(sessionId: targetId, fix: nil, radiusMeters: radiusMeters)
            return "Area set to \(radiusMeters) m"
        } catch DotWatcherAPIError.badResponse(410, _) {
            return "This session has ended."
        } catch {
            return error.localizedDescription
        }
    }

    /// Ends a session for everyone (owner only). Replay stays on the server.
    func endSession(sessionId targetId: String) async throws {
        if isTracking && sessionId == targetId { stop() }
        try await sendAuthorizedEmpty(path: "/sessions/\(targetId)/end", method: "POST")
        ownedSessionIds.remove(targetId)
        nearbyStatuses.removeValue(forKey: targetId)
        nearbyMeetingPoints.removeValue(forKey: targetId)
        memberships.removeAll { $0.sessionId == targetId }
        if sessionId == targetId {
            sessionId = ""
            participants = []
            status = "Idle"
        }
    }

    func joinInvite(code: String, displayName: String?, entry: RaceEntryDraft? = nil) async throws {
        let inviteCode = code.trimmingCharacters(in: .whitespacesAndNewlines).uppercased()
        let name = displayName?.trimmingCharacters(in: .whitespacesAndNewlines)
        var body: [String: Any] = [
            "displayName": (name?.isEmpty ?? true) ? NSNull() : name!,
            "role": "runner",
        ]
        entry?.add(to: &body)
        let membership: SessionMembership = try await send(
            path: "/session-invites/\(inviteCode)/join", method: "POST", body: body)
        upsertMembership(membership)
        // An invite join is a group join, as from a nearby tile: nothing starts tracking.
    }

    /// A group's public details from its code (`GET /session-invites/{code}`), for the join sheet: its name and
    /// organiser, its rule, whether it shows people by number, and whether this code can join it. No sign-in needed.
    func inviteDetails(code: String) async throws -> InviteDetails {
        let inviteCode = code.trimmingCharacters(in: .whitespacesAndNewlines).uppercased()
        return try await send(path: "/session-invites/\(inviteCode)", authorized: false)
    }

    func selectSession(_ membership: SessionMembership) {
        sessionId = membership.sessionId
        status = membership.role == "viewer" ? "Viewer only" : "Ready"
    }

    /// Uploads a GPX file as the active session's route (replacing any), signed in as this account, then
    /// reloads the route. The server returns 403 to non-members. Throws if the file has no track.
    func uploadRoute(gpx: Data) async throws {
        guard let membership = activeMembership else { throw DotWatcherAPIError.badResponse(0, "No active session.") }
        guard GpxRouteParser.parse(gpx).count > 1 else {
            throw DotWatcherAPIError.badResponse(0, "No route found. This GPX file has no track points.")
        }
        try await sendAuthorizedData(
            path: "/sessions/\(membership.sessionId)/route", method: "POST", body: gpx, contentType: "application/gpx+xml")
        await loadRoute()
    }

    /// Deletes the active session's GPX route. A 404 (already gone) counts as success.
    func removeRoute() async throws {
        guard let token = accessToken else { throw DotWatcherAPIError.missingToken }
        guard let membership = activeMembership else { throw DotWatcherAPIError.badResponse(0, "No active session.") }
        do {
            try await sendEmpty(path: "/sessions/\(membership.sessionId)/route", method: "DELETE", token: token)
        } catch DotWatcherAPIError.badResponse(404, _) {
            // Nothing to remove — same end state.
        }
        sessionRoute = GpxRoute()
    }

    /// Fetches the active session's GPX route by invite code (no auth needed). A 404 means the
    /// session has no route; any other failure keeps whatever route is already loaded.
    func loadRoute() async {
        guard let inviteCode = activeMembership?.inviteCode,
              let url = URL(string: serverBaseURL.absoluteString + "/session-invites/\(inviteCode)/route")
        else {
            sessionRoute = GpxRoute()
            return
        }

        var request = URLRequest(url: url)
        request.setValue(UIDevice.current.name, forHTTPHeaderField: "X-Device-Name")
        request.setValue(Self.deviceId, forHTTPHeaderField: "X-Device-Id")
        request.setValue(String(apiVersion), forHTTPHeaderField: "X-Api-Version")
        request.setValue("ios", forHTTPHeaderField: "X-Client-Id")
        request.setValue(Self.appVersion, forHTTPHeaderField: "X-App-Version")

        guard let (data, response) = try? await URLSession.shared.data(for: request),
              let statusCode = (response as? HTTPURLResponse)?.statusCode
        else { return }

        if statusCode == 404 {
            sessionRoute = GpxRoute()
        } else if (200..<300).contains(statusCode) {
            sessionRoute = GpxRouteParser.parseRoute(data)
        }
    }

    func leaveSession(sessionId code: String) async throws {
        if isTracking && sessionId == code { stop() }
        guard let token = accessToken else { throw DotWatcherAPIError.missingToken }
        try await sendEmpty(path: "/me/sessions/\(code)/membership", method: "DELETE", token: token)
        ownedSessionIds.remove(code)
        nearbyStatuses.removeValue(forKey: code)
        nearbyMeetingPoints.removeValue(forKey: code)
        memberships.removeAll { $0.sessionId == code }
        if sessionId == code {
            sessionId = ""
            participants = []
            status = "Idle"
        }
    }

    /// Leaves a group. Unlike `leaveSession`, tracking carries on: the group just stops seeing the person by name.
    func leaveGroup(sessionId code: String) async throws {
        guard let token = accessToken else { throw DotWatcherAPIError.missingToken }
        try await sendEmpty(path: "/me/sessions/\(code)/membership", method: "DELETE", token: token)
        memberships.removeAll { $0.sessionId == code }
    }

    /// The organiser's "Get a notification when someone joins (in app)" for their group.
    func alertOnJoin(sessionId code: String) async throws -> Bool {
        let body: AlertOnJoinBody = try await send(path: "/sessions/\(code)/alert-on-join")
        return body.enabled
    }

    /// Turns "Get a notification when someone joins (in app)" on or off for the organiser's group. Returns the setting now.
    func setAlertOnJoin(sessionId code: String, enabled: Bool) async throws -> Bool {
        let body: AlertOnJoinBody = try await send(
            path: "/sessions/\(code)/alert-on-join", method: "PUT", body: ["enabled": enabled])
        return body.enabled
    }

    /// The organiser's "Let people without an account join" for their group.
    func allowGuests(sessionId code: String) async throws -> Bool {
        let body: AllowGuestsBody = try await send(path: "/sessions/\(code)/allow-guests")
        return body.enabled
    }

    /// Lets people without an account join the organiser's group with its invite code, or stops it. Returns the setting now.
    func setAllowGuests(sessionId code: String, enabled: Bool) async throws -> Bool {
        let body: AllowGuestsBody = try await send(
            path: "/sessions/\(code)/allow-guests", method: "PUT", body: ["enabled": enabled])
        return body.enabled
    }

    /// The organiser's view of their group's entry code; nil when it has none.
    func entryCode(sessionId code: String) async throws -> String? {
        let body: EntryCodeBody = try await send(path: "/sessions/\(code)/entry-code")
        return body.entryCode
    }

    /// Makes the group's rule stricter (owner only; the server refuses a looser one with 409). Updates the
    /// membership so every screen shows the new rule straight away.
    func setGroupRule(sessionId: String, rule: GroupRule) async throws {
        let body: VisibilityBody = try await send(
            path: "/sessions/\(sessionId)/visibility", method: "PUT", body: ["visibility": rule.rawValue])
        if let index = memberships.firstIndex(where: { $0.sessionId == sessionId }) {
            memberships[index].visibility = body.visibility
        }
    }

    /// Sets, changes or (nil) clears the group's entry code (owner only). Returns the code now set.
    func setEntryCode(sessionId code: String, code entry: String?) async throws -> String? {
        let body: EntryCodeBody = try await send(
            path: "/sessions/\(code)/entry-code", method: "PUT", body: ["entryCode": entry ?? NSNull()])
        return body.entryCode
    }

    /// Blocks a user account-level, cross-session. The server immediately ends any session
    /// membership shared with them, so drop them from the local roster right away rather than
    /// waiting for the next poll.
    func blockUser(userId: String, displayName: String) async throws {
        guard let token = accessToken else { throw DotWatcherAPIError.missingToken }
        try await sendEmpty(path: "/me/blocks/\(userId)", method: "POST", token: token)
        blockedUsers.insert(BlockedUser(userId: userId, displayName: displayName, blockedAt: ISO8601DateFormatter().string(from: Date())))
        participants.removeAll { $0 == displayName }
        participantUserIds.removeValue(forKey: displayName)
        runnerPositions.removeAll { $0.runnerName == displayName }
    }

    func unblockUser(userId: String) async throws {
        guard let token = accessToken else { throw DotWatcherAPIError.missingToken }
        try await sendEmpty(path: "/me/blocks/\(userId)", method: "DELETE", token: token)
        if let match = blockedUsers.first(where: { $0.userId == userId }) {
            blockedUsers.remove(match)
        }
    }

    func loadBlockedUsers() async {
        do {
            let blocked: [BlockedUser] = try await send(path: "/me/blocks")
            blockedUsers = Set(blocked)
        } catch {
            // Best-effort — leave the existing list in place.
        }
    }

    func start(duration: TimeInterval? = nil, pace: UpdatePace = .normal) {
        guard !isTracking else { return }
        guard isAuthenticated else {
            status = "Sign in required"
            return
        }
        guard !sessionId.isEmpty else {
            status = "Choose session"
            return
        }
        guard canTrackSelectedSession else {
            status = "Owner/runner required"
            return
        }
        beginTracking(duration: duration, pace: pace)
    }

    /// Starts tracking a casual run (see `CasualStore`): the same loop, cadence, battery and
    /// satellite handling as a session, posting to the casual session `casualId` instead. The
    /// caller has already called `POST /casual/start`. Always bounded by `duration`, like a session.
    func startCasual(sessionId casualId: String, duration: TimeInterval, pace: UpdatePace) {
        guard !isTracking else { return }
        guard isAuthenticated else {
            status = "Sign in required"
            return
        }
        casualSessionId = casualId
        beginTracking(duration: duration, pace: pace)
    }

    private func beginTracking(duration: TimeInterval?, pace: UpdatePace) {
        self.pace = pace
        if satelliteAlertsEnabled || (casualSessionId != nil && crewOutAlertsEnabled) {
            SatelliteAlerts.shared.requestAuthorizationIfNeeded()
        }
        // Every run starts with a silent baseline: crew already out when you start don't alert.
        CrewOutAlerts.shared.reset()

        clManager.requestAlwaysAuthorization()
        clManager.startUpdatingLocation()
        isTracking = true
        status = "Tracking..."
        pausedForBattery = false
        batteryOverrideAcknowledged = false
        let cappedDuration = min(duration ?? maxTrackingDuration, maxTrackingDuration)
        trackingExpiresAt = Date().addingTimeInterval(cappedDuration)
        trackingTotalDuration = cappedDuration
        trackingTask = Task { [weak self] in await self?.trackingLoop() }
        // `latestLocation` isn't updated while not tracking, so whatever it (or CoreLocation's cached
        // `location`) holds can be from wherever the phone last had a fix — e.g. where the session
        // was created. Only accept a recent fix for the first post; otherwise wait for the first
        // real one (see `postFirstFixIfAwaited`) rather than sending a stale or (0, 0) position.
        if let cached = clManager.location, Self.isFresh(cached) {
            latestLocation = cached
            captureAndPost(trigger: .start)
        } else {
            latestLocation = nil
            awaitingFirstFix = true
            status = "Waiting for GPS"
        }
    }

    private static let maxFirstFixAge: TimeInterval = 10

    private static func isFresh(_ loc: CLLocation) -> Bool {
        loc.horizontalAccuracy >= 0 && -loc.timestamp.timeIntervalSinceNow <= maxFirstFixAge
    }

    /// Called from the CoreLocation delegate on every update; sends the deferred `.start` post
    /// once the first fix arrives after `start()` found no fresh position.
    fileprivate func postFirstFixIfAwaited() {
        guard awaitingFirstFix, isTracking, latestLocation != nil else { return }
        awaitingFirstFix = false
        captureAndPost(trigger: .start)
    }

    func stop() {
        // Ending a casual run takes the person off everyone's map now instead of leaving the server
        // to time them out. The token is captured here because sign-out clears it right after.
        if casualSessionId != nil {
            casualSessionId = nil
            if let token = accessToken {
                Task { try? await sendEmpty(path: "/casual/stop", method: "POST", token: token) }
            }
        }
        CrewOutAlerts.shared.reset()
        trackingTask?.cancel()
        trackingTask = nil
        cancelRetries()
        clManager.stopUpdatingLocation()
        isTracking = false
        awaitingFirstFix = false
        trackingExpiresAt = nil
        pausedForBattery = false
        status = "Stopped"
    }

    /// Adds time to the running share, for the countdown's "+30 min / +1 hr / +2 hr". Never past
    /// `maxTrackingDuration` from now: the App Store 5.1.2(i) bound holds however often it is extended.
    func extendTracking(by added: TimeInterval) {
        guard isTracking, let expiresAt = trackingExpiresAt else { return }
        let ceiling = Date().addingTimeInterval(maxTrackingDuration)
        let newExpiry = min(expiresAt.addingTimeInterval(added), ceiling)
        trackingTotalDuration += newExpiry.timeIntervalSince(expiresAt)
        trackingExpiresAt = newExpiry
    }

    /// Explicit override for the runner-facing "Turn on automatic updates" button in the battery-
    /// pause banner (ContentView.runnerRow). Resumes full automatic tracking immediately and, via
    /// `batteryOverrideAcknowledged`, prevents `captureAndPost()` from re-pausing for the rest of
    /// this tracking session even if the level drops further — an explicit choice, once made,
    /// shouldn't need repeating every tick. See .ai/plans/battery-level-reporting.md.
    func resumeAutomaticTrackingOverridingBattery() {
        batteryOverrideAcknowledged = true
        guard pausedForBattery else { return }
        pausedForBattery = false
        clManager.startUpdatingLocation()
        status = "Tracking..."
    }

    /// The battery-pause banner's "Send location now" action — a single manual position, not a
    /// resume of automatic tracking (unlike `resumeAutomaticTrackingOverridingBattery` above).
    /// Uses `requestOneShotLocation()` since `CLLocationManager` is stopped while paused, so
    /// `latestLocation` isn't being kept fresh. Reports the same `nextExpectedAt` cadence math as a
    /// normal post — deliberately not special-cased to omit it — so this runner correctly starts
    /// reading as overdue again shortly after, since no automatic follow-up is coming; that's the
    /// honest state, not a bug to work around.
    func sendLocationNowWhilePaused() async {
        guard pausedForBattery else { return }
        guard let loc = await requestOneShotLocation() else {
            status = "Couldn't get a location fix"
            return
        }
        latestLocation = loc
        let heading: Double? = loc.course >= 0 ? loc.course : nil
        let batteryPercentage = Self.currentBatteryPercentage()
        let now = Date()
        await post(
            lat: loc.coordinate.latitude,
            lon: loc.coordinate.longitude,
            heading: heading,
            timestamp: now,
            nextExpectedAt: nextPostAt(from: now),
            isUltraConstrained: isUltraConstrained,
            batteryLevel: batteryPercentage)
    }

    /// Wires up `oneShotLocationContinuation`/`LocationDelegate.didUpdateLocations` — that
    /// scaffolding already existed (declared, resumed) but had no caller until this feature needed
    /// one. `requestLocation()` delivers through the same delegate callback as continuous updates,
    /// so no delegate changes were needed.
    ///
    /// CoreLocation doesn't always answer `requestLocation()` (stopping updates, for one, cancels it with no
    /// callback), so after `oneShotTimeoutSeconds` this gives up with nil. Without that, the caller waits
    /// forever and every later request returns nil because the old continuation is still there.
    private func requestOneShotLocation() async -> CLLocation? {
        oneShotRequestNumber += 1
        let request = oneShotRequestNumber
        return await withCheckedContinuation { continuation in
            oneShotLocationContinuation = continuation
            clManager.requestLocation()
            // Never wait for ever: if no answer comes, give up with nil (the caller says it couldn't get a
            // location) and free the slot. Only for this request, not a later one that took the slot.
            Task { @MainActor [weak self] in
                try? await Task.sleep(for: .seconds(Self.oneShotTimeoutSeconds))
                guard let self, self.oneShotRequestNumber == request,
                      let waiting = self.oneShotLocationContinuation else { return }
                self.oneShotLocationContinuation = nil
                waiting.resume(returning: nil)
            }
        }
    }

    private static let oneShotTimeoutSeconds = 15
    /// Counts one-off requests, so a timeout only ever ends its own.
    @ObservationIgnored private var oneShotRequestNumber = 0

    /// -1.0 (monitoring disabled/unsupported) becomes nil — shared by every call site that needs
    /// this conversion (captureAndPost, sendLocationNowWhilePaused) rather than duplicating it.
    private static func currentBatteryPercentage() -> Int? {
        let level = UIDevice.current.batteryLevel
        return level >= 0 ? Int((level * 100).rounded()) : nil
    }

    private func trackingLoop() async {
        while !Task.isCancelled {
            if let expiresAt = trackingExpiresAt, Date() >= expiresAt {
                stop()
                break
            }
            let postAt = nextPostAt()
            // Wake for the auto-stop too: on a long trip the next post can be minutes after it.
            let wakeAt = min(postAt, trackingExpiresAt ?? postAt)
            try? await Task.sleep(for: .seconds(wakeAt.timeIntervalSinceNow))
            guard !Task.isCancelled else { break }
            if let expiresAt = trackingExpiresAt, Date() >= expiresAt {
                stop()
                break
            }
            // Woken for an auto-stop that has since been extended: no post is due yet.
            guard wakeAt == postAt else { continue }
            captureAndPost(trigger: .tick)
        }
    }

    /// Why a post is happening. Only `.tick` is the regular epoch-aligned cadence; the rest are
    /// extra attempts between ticks. See .ai/plans/satellite-post-retry.md.
    private enum PostTrigger: String {
        case start, sessionChange, tick, retry, pathChange
    }

    private enum PostOutcome {
        case success
        /// Timeout / not connected / connection lost — the only outcome worth a quick retry.
        case transportFailure
        /// Server answered with a non-2xx (401, 403, 426, ...) — the next tick handles it as before.
        case rejected
        /// The selected session changed while the request was in flight; nothing to report.
        case superseded
    }

    /// Debug-only counters (attempts by network mode) so a real walk shows how many attempts landed
    /// vs failed, and how many were retries or path-change triggers, not just regular ticks.
    struct PostStats {
        var attempts = 0
        var successes = 0
        var transportFailures = 0
        var retries = 0
        var pathTriggers = 0
    }
    private(set) var normalPostStats = PostStats()
    private(set) var satellitePostStats = PostStats()

    private static let retryBaseDelay: TimeInterval = 5
    private static let retryMaxDelay: TimeInterval = 40
    /// On a long trip the next tick is minutes away, so a failed post is retried on any network, but further apart:
    /// 30s -> 60s -> 120s.
    private static let longTripRetryBaseDelay: TimeInterval = 30
    private static let longTripRetryMaxDelay: TimeInterval = 120
    private static let pathTriggerMinSpacing: TimeInterval = 5

    /// At most one automatic post in flight; a hung satellite request must not stack with the
    /// next tick, retry, or path-change trigger.
    private var postInFlight = false
    /// The in-flight post's task, kept so a path-change trigger can supersede it: a request that
    /// hung on a dead path would otherwise swallow the trigger for the length of its timeout,
    /// which can outlast a short satellite window.
    private var postTask: Task<Void, Never>?
    private var retryTask: Task<Void, Never>?
    private var retryAttempt = 0
    private var lastPathTriggerAt: Date?
    /// When the next quick retry will fire, or nil if none is pending. Shown in the satellite
    /// status badge so the runner can see the app is still trying.
    private(set) var nextRetryAt: Date?

    private func cancelRetries() {
        retryTask?.cancel()
        retryTask = nil
        retryAttempt = 0
        nextRetryAt = nil
    }

    /// Quick retry after a failed post, backing off 5s -> 10s -> 20s -> 40s (slower on a long trip). Skipped when the
    /// retry would land at or after the next regular tick — that tick is the retry.
    private func scheduleRetry() {
        guard isTracking else { return }
        let base = pace == .longTrip ? Self.longTripRetryBaseDelay : Self.retryBaseDelay
        let longest = pace == .longTrip ? Self.longTripRetryMaxDelay : Self.retryMaxDelay
        let delay = min(base * pow(2, Double(retryAttempt)), longest)
        guard Date().addingTimeInterval(delay) < nextPostAt() else { return }
        retryAttempt += 1
        retryTask?.cancel()
        nextRetryAt = Date().addingTimeInterval(delay)
        retryTask = Task { [weak self] in
            try? await Task.sleep(for: .seconds(delay))
            guard !Task.isCancelled, let self, self.isTracking else { return }
            self.nextRetryAt = nil
            self.captureAndPost(trigger: .retry)
        }
    }

    /// The path just came back (or just became ultra-constrained) while tracking: post now rather
    /// than waiting up to a full cadence. Free while there's no signal; debounced because path
    /// updates can arrive in bursts.
    private func handlePathChange(wasOffline: Bool, wasUltraConstrained: Bool) {
        guard isTracking else { return }
        let cameBack = wasOffline && !isOffline
        let enteredSatellite = !wasUltraConstrained && isUltraConstrained
        if enteredSatellite, satelliteAlertsEnabled {
            SatelliteAlerts.shared.notifyEnteredSatellite(playSound: satelliteAlertSound)
        }
        guard cameBack || enteredSatellite else { return }
        // On a long trip, signal that comes and goes mustn't bring back frequent posts: only post now if
        // the last one is still owed.
        if pace == .longTrip, !enteredSatellite, !postInFlight, retryAttempt == 0,
           let lastSent, Date().timeIntervalSince(lastSent) < interval { return }
        if let last = lastPathTriggerAt, Date().timeIntervalSince(last) < Self.pathTriggerMinSpacing { return }
        lastPathTriggerAt = Date()
        captureAndPost(trigger: .pathChange)
    }

    private func captureAndPost(trigger: PostTrigger) {
        if trigger == .tick {
            // The regular tick supersedes any pending retry and starts a fresh backoff sequence.
            cancelRetries()
        }
        if postInFlight {
            if trigger == .pathChange {
                // The path just changed, so whatever is in flight was started on the old one and
                // is likely stuck waiting out its timeout. Drop it and send from the new path.
                postTask?.cancel()
                postTask = nil
                postInFlight = false
            } else if trigger != .start, trigger != .sessionChange {
                return
            }
        }

        // Checked first, before the GPS guard below: the whole point of pausing is that
        // `latestLocation` is allowed to go stale (CLLocationManager is stopped), so this can't
        // wait behind a "waiting for GPS" state. See .ai/plans/battery-level-reporting.md.
        let batteryPercentage = Self.currentBatteryPercentage()
        let isCharging = UIDevice.current.batteryState == .charging || UIDevice.current.batteryState == .full
        if pausedForBattery {
            guard isCharging || batteryOverrideAcknowledged else { return }
            // Charging or an override arrived since the last tick (the override method itself
            // already resumes immediately; this covers the "plugged in, no button tap" path,
            // which the tracking loop's own 15s tick is what actually notices).
            pausedForBattery = false
            clManager.startUpdatingLocation()
            status = "Tracking..."
        } else if !batteryOverrideAcknowledged, !isCharging,
                  let level = batteryPercentage, level <= Self.criticalBatteryThreshold {
            pausedForBattery = true
            clManager.stopUpdatingLocation()
            status = "Battery critical — paused"
            return
        }

        let isBatteryLow = !isCharging && (batteryPercentage ?? 100) <= Self.lowBatteryThreshold
        if isBatteryLow || pace == .longTrip {
            clManager.distanceFilter = Self.lowBatteryDistanceFilter
        } else {
            clManager.distanceFilter = Self.normalDistanceFilter
        }

        guard let loc = latestLocation else {
            status = "Waiting for GPS"
            return
        }

        let heading: Double? = loc.course >= 0 ? loc.course : nil
        // Captured once here rather than read fresh inside `post` for the same reason as `now`
        // below: `isUltraConstrained` can flip between this capture and the network call actually
        // landing, and the value that should accompany this specific post is the one that was
        // true when it was decided to send it now, at this cadence.
        let isUltraConstrained = self.isUltraConstrained
        postInFlight = true
        postTask = Task {
            // Post the current time, not loc.timestamp: while stationary, CoreLocation's
            // distanceFilter withholds new fixes entirely, so latestLocation (and its original
            // GPS timestamp) can go stale for as long as the device doesn't move. Re-sending that
            // stale timestamp every heartbeat made the server/web client see no recent activity
            // and incorrectly mark the session as no longer live, even though tracking was still
            // active and posting successfully every interval. A retry likewise captures a fresh
            // position rather than resending the failed one — DotWatcher shows where the runner
            // is *now* (see "Not doing" in satelite-connectivity.md).
            let now = Date()
            let outcome = await post(
                lat: loc.coordinate.latitude,
                lon: loc.coordinate.longitude,
                heading: heading,
                timestamp: now,
                nextExpectedAt: nextPostAt(from: now),
                isUltraConstrained: isUltraConstrained,
                batteryLevel: batteryPercentage)
            // Superseded by a path-change post: that one now owns `postInFlight`, the stats and
            // any retry, so this stale attempt must not touch them.
            guard !Task.isCancelled else { return }
            postInFlight = false
            recordPostAttempt(trigger: trigger, isUltraConstrained: isUltraConstrained, outcome: outcome)
            switch outcome {
            case .success:
                cancelRetries()
            case .transportFailure:
                // Satellite or a long trip only: otherwise the regular 15s tick is already frequent
                // enough, and this keeps dead-zone behaviour there unchanged.
                if isUltraConstrained || self.isUltraConstrained || pace == .longTrip { scheduleRetry() }
            case .rejected, .superseded:
                break
            }
        }
    }

    private func recordPostAttempt(trigger: PostTrigger, isUltraConstrained: Bool, outcome: PostOutcome) {
        var stats = isUltraConstrained ? satellitePostStats : normalPostStats
        stats.attempts += 1
        switch outcome {
        case .success: stats.successes += 1
        case .transportFailure: stats.transportFailures += 1
        case .rejected, .superseded: break
        }
        if trigger == .retry { stats.retries += 1 }
        if trigger == .pathChange { stats.pathTriggers += 1 }
        if isUltraConstrained { satellitePostStats = stats } else { normalPostStats = stats }
        print("[post] trigger=\(trigger.rawValue) satellite=\(isUltraConstrained) outcome=\(outcome)")
    }

    @discardableResult
    private func post(
        lat: Double, lon: Double, heading: Double?, timestamp: Date, nextExpectedAt: Date, isUltraConstrained: Bool,
        batteryLevel: Int?
    ) async -> PostOutcome {
        let targetSessionId = postTargetId
        do {
            var body: [String: Any] = [
                "runnerName": runnerName,
                "sessionId": targetSessionId,
                "latitude": lat,
                "longitude": lon,
                "timestamp": ISO8601DateFormatter().string(from: timestamp),
                // Self-reported heartbeat: when this device expects to post next, at its current
                // cadence (`interval` — normal or the slower satellite one). Absolute timestamp
                // rather than a duration, since it's already clock-aligned via `nextPostAt()` and
                // stays consistent with `timestamp` above. Lets the server (and eventually the web/
                // native clients) tell "on-schedule but slow" apart from "actually stuck/offline"
                // without hardcoding one fixed staleness threshold for every runner.
                "nextExpectedAt": ISO8601DateFormatter().string(from: nextExpectedAt),
                // What NWPath.isUltraConstrained reported at capture time. Named for the OS's own
                // classification rather than "isSatellite" — Apple's own guidance is that this
                // flags "treat this path as ultra-constrained", not a specific medium, satellite
                // just being the only real-world case that currently sets it. Deliberately kept
                // independent of `nextExpectedAt`/`interval` above: a slower cadence could exist
                // for other reasons (e.g. battery-saving) without this being true, and this could
                // in principle be true without the cadence having changed.
                "isUltraConstrained": isUltraConstrained,
            ]
            if let heading { body["heading"] = heading }
            if let batteryLevel { body["batteryLevel"] = batteryLevel }

            let postBody = body
            func sendOnce() async throws -> LocationPostResponse {
                try await send(path: "/location", method: "POST", body: postBody, session: Self.ultraConstrainedSession)
            }
            let response: LocationPostResponse
            do {
                response = try await sendOnce()
            } catch DotWatcherAPIError.badResponse(403, _) where targetSessionId == casualSessionId {
                // A casual post is refused once its run has closed (stopped elsewhere, or closed by
                // the server after a long gap). Starting again is free and idempotent: do it and send
                // this position once more rather than losing it.
                let _: CasualStartResponse = try await send(path: "/casual/start", method: "POST")
                response = try await sendOnce()
            }
            guard postTargetId == targetSessionId else { return .superseded }
            status = "Sent"
            lastSent = Date()
            // `response.participants`/`positions` only cover runners who have actually posted —
            // merge rather than replace, so runners already known to have joined (but still "in
            // lobby") from the last roster refresh aren't wiped out by this device's own post.
            if response.participants.count != lastParticipantCount {
                lastParticipantCount = response.participants.count
                participants = Array(Set(participants).union(response.participants)).sorted()
            }
            let posted = (response.positions ?? []).flatMap { $0 }
            // `uniquingKeysWith:` (keep the later value) rather than `uniqueKeysWithValues:`,
            // which traps if `runnerPositions` ever contains a duplicate runnerName — seen in
            // practice from a duplicated server roster entry.
            var mergedPositions = Dictionary(runnerPositions.map { ($0.runnerName, $0) }, uniquingKeysWith: { _, latest in latest })
            for position in posted {
                mergedPositions[position.runnerName] = position
            }
            runnerPositions = Array(mergedPositions.values)
            // A Go post's reply: the server's notifications when it sends them, else the phone's own crew alerts
            // (anyone newly out in the reply).
            if targetSessionId == casualSessionId {
                if hasServerAlerts {
                    ServerAlerts.shared.handle(count: response.alerts, location: self)
                } else {
                    CrewOutAlerts.shared.handle(positions: posted, enabled: crewOutAlertsEnabled)
                }
            }
            return .success
        } catch {
            guard postTargetId == targetSessionId, !Task.isCancelled else { return .superseded }
            status = error.localizedDescription
            // Only transport failures are worth a quick retry; a 4xx/426 from the server won't
            // fix itself in a few seconds and is handled by the next regular tick as before.
            if case DotWatcherAPIError.network = error { return .transportFailure }
            // On a long trip the next tick is minutes away, so a server hiccup is worth a retry too.
            if pace == .longTrip, case DotWatcherAPIError.badResponse(let code, _) = error, code >= 500 {
                return .transportFailure
            }
            return .rejected
        }
    }

    private func authenticate(path: String, body: [String: Any]) async throws {
        let session: AuthSession = try await send(path: path, method: "POST", body: body, authorized: false)
        await signedIn(accessToken: session.accessToken, user: session.user)
    }

    private func signedIn(accessToken token: String, user: AppUser) async {
        accessToken = token
        currentUser = user
        Self.storeToken(token)
        if let data = try? JSONEncoder().encode(user) {
            UserDefaults.standard.set(data, forKey: "currentUser")
        }
        runnerName = user.displayName.uppercased()
        PaletteStore.save(user.config)
        if let features = user.features { self.features = features }
        status = "Signed in"
        await loadSessions()
    }

    /// Joins a race without an account (.ai/plans/scan-and-run.md, step 1's `POST /auth/guest`): the server makes a
    /// guest account and joins the group in one step, and this signs in with it. `requestId` is the join sheet's,
    /// kept for its retries, so a second tap after a lost reply finds the same account instead of making another.
    /// `initials` for a group shown by initials, `entry` for one shown by number.
    func joinAsGuest(code: String, requestId: String, initials: String?, entry: RaceEntryDraft?) async throws {
        var body: [String: Any] = [
            "inviteCode": code.trimmingCharacters(in: .whitespacesAndNewlines).uppercased(),
            "requestId": requestId,
        ]
        if let initials { body["initials"] = initials }
        entry?.add(to: &body)
        let reply: GuestJoinReply = try await send(path: "/auth/guest", method: "POST", body: body, authorized: false)
        await signedIn(accessToken: reply.accessToken, user: reply.user)
        upsertMembership(reply.session)
    }

    /// Opted in to `allowsUltraConstrainedNetworkAccess` (iOS 26.1+; a plain `.shared`-equivalent
    /// session below that, since the flag doesn't exist to set). Used only for `POST /location` —
    /// the one call essential enough to keep working over satellite. Every other request keeps
    /// using `URLSession.shared`, which isn't opted in and will fail/time out while
    /// ultra-constrained, same as any other no-coverage scenario.
    private static let ultraConstrainedSession: URLSession = {
        let config = URLSessionConfiguration.default
        // Default is 60s. On a flaky satellite link a request can hang rather than fail, so cap it
        // well under the 90s satellite cadence to free the single in-flight slot (and let retries
        // run). Normal cellular posts complete in well under a second, so this is safe there too.
        config.timeoutIntervalForRequest = 25
        if #available(iOS 26.1, *) {
            config.allowsUltraConstrainedNetworkAccess = true
        }
        return URLSession(configuration: config)
    }()

    /// Internal (not private) so features that live in their own files, like crew (`CrewStore`), can make
    /// authorised calls through the same headers, version gate and error handling.
    func send<T: Decodable>(
        path: String,
        method: String = "GET",
        body: [String: Any]? = nil,
        authorized: Bool = true,
        session: URLSession = .shared
    ) async throws -> T {
        let normalizedPath = path.hasPrefix("/") ? path : "/\(path)"
        guard let url = URL(string: serverBaseURL.absoluteString + normalizedPath) else {
            throw DotWatcherAPIError.network()
        }
        var request = URLRequest(url: url)
        request.httpMethod = method
        request.setValue(UIDevice.current.name, forHTTPHeaderField: "X-Device-Name")
        request.setValue(Self.deviceId, forHTTPHeaderField: "X-Device-Id")
        request.setValue(String(apiVersion), forHTTPHeaderField: "X-Api-Version")
        request.setValue("ios", forHTTPHeaderField: "X-Client-Id")
        request.setValue(Self.appVersion, forHTTPHeaderField: "X-App-Version")
        if authorized {
            guard let accessToken else { throw DotWatcherAPIError.missingToken }
            request.setValue("Bearer \(accessToken)", forHTTPHeaderField: "Authorization")
        }
        if let body {
            request.setValue("application/json", forHTTPHeaderField: "Content-Type")
            request.httpBody = try JSONSerialization.data(withJSONObject: body)
        }

        do {
            let (data, response) = try await session.data(for: request)
            let statusCode = (response as? HTTPURLResponse)?.statusCode ?? 0
            guard (200..<300).contains(statusCode) else {
                if statusCode == 426 { updateRequired = true }
                let message = try? JSONDecoder().decode(ServerErrorBody.self, from: data)
                if statusCode == 409, let activeId = message?.sessionId {
                    throw DotWatcherAPIError.activeSessionExists(sessionId: activeId, message: message?.error)
                }
                if statusCode == 409, message?.reason == "needs_initials" {
                    throw DotWatcherAPIError.needsInitials(existingAccount: message?.existingAccount == true)
                }
                throw DotWatcherAPIError.badResponse(statusCode, message?.error)
            }
            do {
                return try JSONDecoder().decode(T.self, from: data)
            } catch {
                print("[net] \(url.path) reply couldn't be read: \(error)")
                throw DotWatcherAPIError.badResponse(statusCode, "The server sent a reply the app couldn't read. Try updating the app.")
            }
        } catch let error as DotWatcherAPIError {
            throw error
        } catch {
            throw Self.networkError(for: error, url: url)
        }
    }

    /// A call whose reply has no body to read (`POST /auth/password-reset` answers 202 with none). Throws the server's
    /// own words for a refusal, as `send` does.
    func sendDiscardingReply(
        path: String,
        method: String = "POST",
        body: [String: Any]? = nil,
        authorized: Bool = true
    ) async throws {
        let normalizedPath = path.hasPrefix("/") ? path : "/\(path)"
        guard let url = URL(string: serverBaseURL.absoluteString + normalizedPath) else {
            throw DotWatcherAPIError.network()
        }
        var request = URLRequest(url: url)
        request.httpMethod = method
        request.setValue(UIDevice.current.name, forHTTPHeaderField: "X-Device-Name")
        request.setValue(Self.deviceId, forHTTPHeaderField: "X-Device-Id")
        request.setValue(String(apiVersion), forHTTPHeaderField: "X-Api-Version")
        request.setValue("ios", forHTTPHeaderField: "X-Client-Id")
        request.setValue(Self.appVersion, forHTTPHeaderField: "X-App-Version")
        if authorized {
            guard let accessToken else { throw DotWatcherAPIError.missingToken }
            request.setValue("Bearer \(accessToken)", forHTTPHeaderField: "Authorization")
        }
        if let body {
            request.setValue("application/json", forHTTPHeaderField: "Content-Type")
            request.httpBody = try JSONSerialization.data(withJSONObject: body)
        }

        do {
            let (data, response) = try await URLSession.shared.data(for: request)
            let statusCode = (response as? HTTPURLResponse)?.statusCode ?? 0
            guard (200..<300).contains(statusCode) else {
                if statusCode == 426 { updateRequired = true }
                let message = try? JSONDecoder().decode(ServerErrorBody.self, from: data)
                throw DotWatcherAPIError.badResponse(statusCode, message?.error)
            }
        } catch let error as DotWatcherAPIError {
            throw error
        } catch {
            throw Self.networkError(for: error, url: url)
        }
    }

    /// Tells the server the app came to the front or went to the background, for the admin Activity tab: no other
    /// request says so. Fire and forget: no retry, nothing shown.
    func reportAppActivity(_ kind: AppActivityKind) {
        guard let accessToken else { return }
        if let last = lastAppActivity, last.kind == kind.rawValue, last.token == accessToken { return }
        lastAppActivity = (kind.rawValue, accessToken)

        // Going away, the app may be suspended before the request is out: ask for a moment to send it.
        var background = UIBackgroundTaskIdentifier.invalid
        func finish() {
            guard background != .invalid else { return }
            UIApplication.shared.endBackgroundTask(background)
            background = .invalid
        }
        background = UIApplication.shared.beginBackgroundTask { finish() }
        Task {
            try? await sendDiscardingReply(path: "/me/activity", body: ["kind": kind.rawValue])
            finish()
        }
    }

    private func revokeToken(_ token: String) async {
        guard let url = URL(string: serverBaseURL.absoluteString + "/auth/logout") else {
            return
        }

        var request = URLRequest(url: url)
        request.httpMethod = "POST"
        request.setValue("Bearer \(token)", forHTTPHeaderField: "Authorization")
        request.setValue(UIDevice.current.name, forHTTPHeaderField: "X-Device-Name")
        request.setValue(Self.deviceId, forHTTPHeaderField: "X-Device-Id")
        request.setValue(String(apiVersion), forHTTPHeaderField: "X-Api-Version")
        request.setValue("ios", forHTTPHeaderField: "X-Client-Id")
        request.setValue(Self.appVersion, forHTTPHeaderField: "X-App-Version")
        _ = try? await URLSession.shared.data(for: request)
    }

    /// A call whose body and/or reply is raw bytes rather than JSON (a GPX file up, a GPX file down),
    /// using the signed-in account's token. Returns the reply body, empty for a 204.
    @discardableResult
    func sendAuthorizedData(
        path: String,
        method: String = "GET",
        body: Data? = nil,
        contentType: String? = nil
    ) async throws -> Data {
        guard let token = accessToken else { throw DotWatcherAPIError.missingToken }
        let normalizedPath = path.hasPrefix("/") ? path : "/\(path)"
        guard let url = URL(string: serverBaseURL.absoluteString + normalizedPath) else {
            throw DotWatcherAPIError.network()
        }

        var request = URLRequest(url: url)
        request.httpMethod = method
        request.setValue("Bearer \(token)", forHTTPHeaderField: "Authorization")
        request.setValue(UIDevice.current.name, forHTTPHeaderField: "X-Device-Name")
        request.setValue(Self.deviceId, forHTTPHeaderField: "X-Device-Id")
        request.setValue(String(apiVersion), forHTTPHeaderField: "X-Api-Version")
        request.setValue("ios", forHTTPHeaderField: "X-Client-Id")
        request.setValue(Self.appVersion, forHTTPHeaderField: "X-App-Version")
        if let body {
            request.httpBody = body
            if let contentType { request.setValue(contentType, forHTTPHeaderField: "Content-Type") }
        }

        do {
            let (data, response) = try await URLSession.shared.data(for: request)
            let statusCode = (response as? HTTPURLResponse)?.statusCode ?? 0
            guard (200..<300).contains(statusCode) else {
                if statusCode == 426 { updateRequired = true }
                let message = try? JSONDecoder().decode(ServerErrorBody.self, from: data)
                throw DotWatcherAPIError.badResponse(statusCode, message?.error)
            }
            return data
        } catch let error as DotWatcherAPIError {
            throw error
        } catch {
            throw Self.networkError(for: error, url: url)
        }
    }

    /// A call with no response body, using the signed-in account's token (`DELETE` and the like).
    func sendAuthorizedEmpty(path: String, method: String) async throws {
        guard let token = accessToken else { throw DotWatcherAPIError.missingToken }
        try await sendEmpty(path: path, method: method, token: token)
    }

    private func sendEmpty(path: String, method: String, token: String) async throws {
        let normalizedPath = path.hasPrefix("/") ? path : "/\(path)"
        guard let url = URL(string: serverBaseURL.absoluteString + normalizedPath) else {
            throw DotWatcherAPIError.network()
        }

        var request = URLRequest(url: url)
        request.httpMethod = method
        request.setValue("Bearer \(token)", forHTTPHeaderField: "Authorization")
        request.setValue(UIDevice.current.name, forHTTPHeaderField: "X-Device-Name")
        request.setValue(Self.deviceId, forHTTPHeaderField: "X-Device-Id")
        request.setValue(String(apiVersion), forHTTPHeaderField: "X-Api-Version")
        request.setValue("ios", forHTTPHeaderField: "X-Client-Id")
        request.setValue(Self.appVersion, forHTTPHeaderField: "X-App-Version")

        do {
            let (_, response) = try await URLSession.shared.data(for: request)
            let statusCode = (response as? HTTPURLResponse)?.statusCode ?? 0
            guard (200..<300).contains(statusCode) else {
                if statusCode == 426 { updateRequired = true }
                throw DotWatcherAPIError.badResponse(statusCode, nil)
            }
        } catch let error as DotWatcherAPIError {
            throw error
        } catch {
            throw Self.networkError(for: error, url: url)
        }
    }

    /// Words for a request that failed below the HTTP level, so the message tells the person what to try.
    /// The host is named because a build pointed at the wrong server (localhost, a LAN machine, staging) looks
    /// exactly like an outage otherwise. The underlying error goes to the console.
    private static func networkError(for error: Error, url: URL) -> DotWatcherAPIError {
        print("[net] \(url.host ?? "?") request failed: \(error)")
        guard let urlError = error as? URLError else { return .network() }
        let host = url.port.map { "\(url.host ?? "the server"):\($0)" } ?? (url.host ?? "the server")
        switch urlError.code {
        case .notConnectedToInternet, .networkConnectionLost, .dataNotAllowed, .internationalRoamingOff:
            return .network("No internet connection.")
        case .cancelled:
            return .network("The request was interrupted. Try again.")
        case .timedOut:
            return .network("\(host) didn't answer in time. Try again.")
        case .cannotFindHost, .cannotConnectToHost, .dnsLookupFailed:
            return .network("Can't reach \(host). Check your connection and try again.")
        case .secureConnectionFailed, .serverCertificateUntrusted, .serverCertificateHasBadDate,
             .serverCertificateHasUnknownRoot, .serverCertificateNotYetValid:
            return .network("Can't make a secure connection to \(host).")
        default:
            return .network()
        }
    }

    /// The status-line texts a failed request leaves behind (see `networkError(for:url:)`).
    private static func isNetworkProblemText(_ text: String) -> Bool {
        text == "Network error." || text == "No internet connection." || text == "The request was interrupted. Try again."
            || text.hasPrefix("Can't reach ") || text.hasPrefix("Can't make a secure connection")
            || text.hasSuffix("didn't answer in time. Try again.")
    }

    private func upsertMembership(_ membership: SessionMembership) {
        memberships.removeAll { $0.sessionId == membership.sessionId }
        memberships.insert(membership, at: 0)
    }

    private static func readToken() -> String? {
        let query: [String: Any] = [
            kSecClass as String: kSecClassGenericPassword,
            kSecAttrAccount as String: tokenAccount,
            kSecReturnData as String: true,
            kSecMatchLimit as String: kSecMatchLimitOne,
        ]
        var item: CFTypeRef?
        guard SecItemCopyMatching(query as CFDictionary, &item) == errSecSuccess,
              let data = item as? Data
        else { return nil }
        return String(data: data, encoding: .utf8)
    }

    private static func storeToken(_ token: String?) {
        let query: [String: Any] = [
            kSecClass as String: kSecClassGenericPassword,
            kSecAttrAccount as String: tokenAccount,
        ]
        SecItemDelete(query as CFDictionary)
        guard let token,
              let data = token.data(using: .utf8)
        else { return }
        let item: [String: Any] = [
            kSecClass as String: kSecClassGenericPassword,
            kSecAttrAccount as String: tokenAccount,
            kSecValueData as String: data,
        ]
        SecItemAdd(item as CFDictionary, nil)
    }

    /// This app's own version and build for the server's request log, e.g. "1.2 (437)" (sent as
    /// `X-App-Version`). Distinct from `apiVersion`, the compatibility integer the server gates on.
    private static let appVersion: String = {
        let info = Bundle.main.infoDictionary
        let version = info?["CFBundleShortVersionString"] as? String ?? "?"
        let build = info?["CFBundleVersion"] as? String ?? "?"
        return "\(version) (\(build))"
    }()

    /// Identifies this app install for log correlation. Stored in Keychain (not UserDefaults) so it
    /// survives app deletion/reinstall on the same device, letting us tell "same device, reinstalled"
    /// apart from "different device" in server logs.
    private static let deviceId: String = readDeviceId() ?? {
        let generated = UUID().uuidString
        storeDeviceId(generated)
        return generated
    }()

    private static func readDeviceId() -> String? {
        let query: [String: Any] = [
            kSecClass as String: kSecClassGenericPassword,
            kSecAttrAccount as String: deviceIdAccount,
            kSecReturnData as String: true,
            kSecMatchLimit as String: kSecMatchLimitOne,
        ]
        var item: CFTypeRef?
        guard SecItemCopyMatching(query as CFDictionary, &item) == errSecSuccess,
              let data = item as? Data
        else { return nil }
        return String(data: data, encoding: .utf8)
    }

    private static func storeDeviceId(_ id: String) {
        guard let data = id.data(using: .utf8) else { return }
        let item: [String: Any] = [
            kSecClass as String: kSecClassGenericPassword,
            kSecAttrAccount as String: deviceIdAccount,
            kSecValueData as String: data,
        ]
        SecItemAdd(item as CFDictionary, nil)
    }

    /// TestFlight and App Store builds both use Production: there is no Staging server.
    private static func configuredServerBaseURL() -> URL {
        configuredBaseURL(
            infoKey: "DotWatcherAPIBaseURL",
            debugEnvKey: "DOTWATCHER_API_BASE_URL",
            fallback: "https://dot-watcher.skelstar.io/api"
        )
    }

    private static func configuredWebBaseURL() -> URL {
        configuredBaseURL(
            infoKey: "DotWatcherWebBaseURL",
            debugEnvKey: "DOTWATCHER_WEB_BASE_URL",
            fallback: "https://dot-watcher.skelstar.io"
        )
    }

    /// `debugEnvKey` lets a Debug run from Xcode point at another server without editing the project:
    /// set it as an environment variable in the scheme (Edit Scheme > Run > Arguments), for example
    /// `DOTWATCHER_API_BASE_URL=https://dot-watcher.skelstar.io/api`. It wins over the
    /// Info.plist value and does nothing in a Release build, so it can't reach TestFlight or the App Store.
    private static func configuredBaseURL(infoKey: String, debugEnvKey: String, fallback: String) -> URL {
        #if DEBUG
        let override = ProcessInfo.processInfo.environment[debugEnvKey]?.trimmingCharacters(in: .whitespacesAndNewlines)
        #else
        let override: String? = nil
        #endif
        let configured = Bundle.main.object(forInfoDictionaryKey: infoKey) as? String
        let rawValue = override.flatMap { $0.isEmpty ? nil : $0 } ?? configured?.trimmingCharacters(in: .whitespacesAndNewlines)
        let urlString: String
        if let rawValue, !rawValue.isEmpty {
            urlString = rawValue
        } else {
            urlString = fallback
        }

        guard let url = URL(string: urlString),
              let scheme = url.scheme?.lowercased(),
              url.host != nil
        else {
            preconditionFailure("\(infoKey) must be a valid absolute URL.")
        }

        if scheme == "https" {
            return url
        }

        #if DEBUG
        if scheme == "http" {
            return url
        }
        #endif

        preconditionFailure("\(infoKey) must use HTTPS outside local development.")
    }
}

struct RunnerPositionResponse: Codable {
    let runnerName: String
    let latitude: Double
    let longitude: Double
    let heading: Double?
    let timestamp: String
    /// When their phone expects to send next, so a slow pace isn't drawn as a lost connection. Nil from older clients.
    let nextExpectedAt: String?
    /// Only in a Go post's reply (a `CasualLiveResponse`): in a named session rather than on a Go run,
    /// and this account's own position. Nil in a session reply.
    let inSession: Bool?
    let isSelf: Bool?
    /// Only in a Go post's reply: shown because they share a group with you, not as crew. No crew alert.
    let inGroup: Bool?

    var parsedTimestamp: Date? {
        positionTimestampParser.date(from: timestamp)
    }
}

/// One shared parser for position timestamps. The maps parse every pin's timestamp on each update, and
/// creating an `ISO8601DateFormatter` per pin is slow enough to hold up the main thread.
let positionTimestampParser = ISO8601DateFormatter()

private final class LocationDelegate: NSObject, CLLocationManagerDelegate {
    weak var owner: LocationManager?

    func locationManager(_ manager: CLLocationManager, didUpdateLocations locations: [CLLocation]) {
        guard let loc = locations.last else { return }
        Task { @MainActor [weak self] in
            self?.owner?.latestLocation = loc
            self?.owner?.postFirstFixIfAwaited()
            self?.owner?.oneShotLocationContinuation?.resume(returning: loc)
            self?.owner?.oneShotLocationContinuation = nil
        }
    }

    func locationManager(_ manager: CLLocationManager, didFailWithError error: Error) {
        Task { @MainActor [weak self] in
            self?.owner?.oneShotLocationContinuation?.resume(returning: nil)
            self?.owner?.oneShotLocationContinuation = nil
        }
    }

    func locationManagerDidChangeAuthorization(_ manager: CLLocationManager) {
        let status = manager.authorizationStatus
        Task { @MainActor [weak self] in
            self?.owner?.locationAuthorization = status
        }
    }
}

#if DEBUG
extension LocationManager {
    /// Demo mode (`DemoMode`): counts as signed in, with these initials and features, but holds no token, so every
    /// request fails before it leaves the phone and nothing loads over the sample data on screen.
    func applyDemo(
        initials: String, features: [String], memberships: [SessionMembership] = [],
        meetingPoints: [String: CLLocationCoordinate2D] = [:], guest: Bool = false
    ) {
        self.memberships = memberships
        nearbyMeetingPoints = meetingPoints
        runnerName = initials
        self.features = features
        isDemoSignedIn = true
        isDemoGuest = guest
    }

    /// Demo mode: the Apple and Google buttons, as with the server's switch on.
    func applyDemoSso() {
        ssoProviders = SsoProvider.allCases
    }
}
#endif
