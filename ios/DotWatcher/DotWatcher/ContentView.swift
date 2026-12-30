import SwiftUI
import UIKit

struct ContentView: View {
    @Environment(\.scenePhase) private var scenePhase
    @State private var location = LocationManager()
    /// Crew (the people you have chosen). Self-contained: see `CrewStore` and `CrewViews.swift`.
    @State private var crew = CrewStore()
    /// Casual tracking (start tracking with no session). Self-contained: see `CasualStore` and `CasualViews.swift`.
    @State private var casual = CasualStore()
    /// Public events near the person; the start screen shows a sign for the first one. See `EventsStore`.
    @State private var events = EventsStore()
    /// The start screen's tile layout and edit mode. See `TileLibrary.swift`.
    @State private var startTiles = StartTilesModel()
    @State private var batteryLevel: Float = UIDevice.current.batteryLevel
    @State private var showNameEntry: Bool = false
    @State private var nameInput: String = ""
    @State private var showHelp: Bool = false
    @State private var showAuth: Bool = false
    @State private var showSettings: Bool = false
    @State private var showUpdateRequired: Bool = false
    @State private var showShareConsent: Bool = false
    @State private var showCreateSession: Bool = false
    /// "Add your email" (.ai/plans/password-reset.md): asked of a full account with no confirmed email, once a day.
    @State private var showAddEmail: Bool = false
    /// "Sign in with one tap next time" (.ai/plans/sso-sign-in.md): asked of someone who signs in with a password.
    @State private var showAddSso: Bool = false
    /// The New group sheet's name (one name, nearby or not).
    @State private var noSessionCreateName = ""
    /// Set when the New group sheet created a group, so closing it carries on (back to the Go map if out on Go).
    @State private var createdGroupFromSheet = false
    /// Demo scenes only: the New group sheet opens on "Group created" with this group.
    @State private var demoCreatedGroup: SessionMembership?
    #if DEBUG
    @State private var demoShowsTripSheet = false
    #endif
    @State private var noSessionCreateLengthHours = CreateSessionView.defaultLengthHours
    @State private var noSessionNearbyDraft = NearbyCreateDraft()
    /// The Create sheet's "Get a notification when someone joins (in app)" (off by default).
    @State private var noSessionAlertOnJoin = false
    /// The Create sheet's "Let people without an account join" (off by default).
    @State private var noSessionAllowGuests = false
    @State private var noSessionRule = GroupRule.everyone
    @State private var noSessionShownBy = GroupShownBy.initials
    /// A nearby run the person tapped, showing its join sheet; nil when none is up.
    @State private var nearbyCandidate: NearbyEvent?
    /// A group found by its invite code, waiting on the join sheet (the same sheet as a nearby group).
    @State private var codeCandidate: CodeJoinCandidate?
    /// The group whose row on the group sign was tapped, showing its sheet; nil when none is up.
    @State private var openGroup: SessionMembership?
    @State private var showGroupList = false
    /// The nearby tile, with several runs: whether their rows are showing.
    @State private var nearbyOpen = false
    @State private var noSessionInviteCode = ""
    @State private var showJoinSheet = false
    /// Invite code from a tapped `/join/{CODE}` link (see `InviteLink`), held until it's been prefilled
    /// or confirmed. Survives the sign-in sheet and the initial sessions load.
    @State private var pendingLinkCode: String?
    @State private var isBusy = false
    @State private var formError: String?
    /// What the button under `formError` offers, when the error came from joining by code (.ai/plans/scan-and-run.md).
    @State private var formErrorAction: CodeLookupRetry?
    /// Counts consecutive taps on the build/SHA label (`headerSection`) toward the hidden
    /// gesture that unlocks the Developer section in Settings (`LocationManager.developerOptionsUnlocked`)
    /// — the only way to reach satellite-mode testing on a TestFlight/Release build.
    @State private var versionTapCount = 0
    @State private var lastVersionTap: Date?
    /// For the groups' end times on the start screen; ticks once a minute.
    @State private var now = Date()

    /// Whether the session map covers the screen; the same test `SessionMapCover` uses. The crew sheet is then
    /// presented by that map, since a sheet can't present from beneath a full-screen cover.
    private var isSessionMapPresented: Bool {
        location.activeMembership != nil && (location.isTracking || showShareConsent) && !casual.isMapPresented
            && !location.isCasualTracking
    }

    /// The first half of `body`'s modifier chain. Split from `body` because one chain this long
    /// exceeds the Swift type-checker's budget ("unable to type-check this expression in
    /// reasonable time").
    private var bodyWithSheets: some View {
        mainContent
            .modifier(CrewHost(crew: crew, location: location, yieldsToCasualMap: casual.isMapPresented || isSessionMapPresented))
            .modifier(CasualHost(casual: casual, crew: crew, location: location))
            .modifier(EventsHost(events: events, location: location))
            .modifier(SessionMapCover(
                location: location,
                crew: crew,
                casualMapPresented: casual.isMapPresented,
                showShareConsent: $showShareConsent
            ))
            #if DEBUG
            .sheet(isPresented: $demoShowsTripSheet) {
                if DemoMode.scene == .whoTrip {
                    WhoCanSeeMeSheet(casual: casual, me: "SK", crew: crew.members)
                } else {
                    ShareRunSheet(casual: casual, length: .week)
                }
            }
            #endif
            .preferredColorScheme(location.appearanceMode.colorScheme)
            .onAppear {
                #if DEBUG
                if let scene = DemoMode.scene {
                    applyDemo(scene)
                    return
                }
                #endif
                UIDevice.current.isBatteryMonitoringEnabled = true
                batteryLevel = UIDevice.current.batteryLevel
                location.startConnectivityPolling()
                if location.isAuthenticated {
                    if location.runnerName.trimmingCharacters(in: .whitespaces).isEmpty {
                        showNameEntry = true
                    }
                    Task {
                        await location.loadSessions()
                    }
                    fetchPalette()
                    // A cold launch doesn't always count as a change of scene phase. Not when iOS starts
                    // the app in the background.
                    if UIApplication.shared.applicationState != .background {
                        location.reportAppActivity(.opened)
                    }
                } else {
                    showAuth = true
                }
            }
            .onReceive(NotificationCenter.default.publisher(for: UIDevice.batteryLevelDidChangeNotification)) { _ in
                batteryLevel = UIDevice.current.batteryLevel
            }
            .onChange(of: scenePhase) { _, newPhase in
                if newPhase == .active {
                    location.startConnectivityPolling()
                    // Groups change on other phones (an organiser ends one); pick that up on coming back.
                    Task { await location.loadSessions() }
                    // Use the palette the last fetch saved, then fetch the server's and fade it in if it changed.
                    PaletteStore.apply()
                    fetchPalette()
                    location.reportAppActivity(.opened)
                } else {
                    location.stopConnectivityPolling()
                    // Not .inactive: a system prompt or the app switcher hasn't put the app away.
                    if newPhase == .background { location.reportAppActivity(.backgrounded) }
                }
            }
            .sheet(isPresented: $showHelp) {
                HelpView()
                    .preferredColorScheme(location.appearanceMode.colorScheme)
            }
            .sheet(isPresented: $showAddEmail) {
                AddEmailSheet(location: location)
                    .preferredColorScheme(location.appearanceMode.colorScheme)
            }
            .onChange(of: showAuth) { _, shown in
                // The sign-in sheet has gone: ask for an email now, once it's out of the way (a sheet presented while
                // another is leaving is dropped).
                guard !shown else { return }
                Task {
                    try? await Task.sleep(for: .seconds(0.6))
                    askAboutAccountIfNeeded()
                }
            }
            .sheet(isPresented: $showSettings) {
                SettingsSheet(
                    location: location,
                    onEditTiles: canEditTiles ? { startTiles.startEditing() } : nil
                )
                .preferredColorScheme(location.appearanceMode.colorScheme)
            }
            .sheet(isPresented: $showNameEntry) {
                NameEntryView(
                    name: $nameInput,
                    isFirstLaunch: location.runnerName.trimmingCharacters(in: .whitespaces).isEmpty
                ) {
                    location.runnerName = nameInput.trimmingCharacters(in: .whitespaces)
                    showNameEntry = false
                }
                .interactiveDismissDisabled(location.runnerName.trimmingCharacters(in: .whitespaces).isEmpty)
                .preferredColorScheme(location.appearanceMode.colorScheme)
            }
            .sheet(isPresented: $showCreateSession, onDismiss: {
                if createdGroupFromSheet {
                    createdGroupFromSheet = false
                    afterNearbyJoin()
                }
            }) {
                CreateSessionView(
                    name: $noSessionCreateName,
                    maxLengthHours: $noSessionCreateLengthHours,
                    nearby: $noSessionNearbyDraft,
                    alertOnJoin: $noSessionAlertOnJoin,
                    allowGuests: $noSessionAllowGuests,
                    rule: $noSessionRule,
                    shownBy: $noSessionShownBy,
                    nearbyAvailable: events.isAvailable,
                    locationState: location.nearbyLocationState,
                    onAllowLocation: { location.requestWhenInUseAuthorizationIfNeeded() },
                    loadPreviewFix: { await location.currentFix() },
                    isOffline: location.isOffline,
                    webBaseURL: location.webBaseURL,
                    onCreate: { await noSessionCreateSession() },
                    onEndThenCreate: { sessionId in await endActiveSessionThenCreate(sessionId) },
                    initialCreated: demoCreatedGroup
                )
                .presentationDetents([.large])
                .preferredColorScheme(location.appearanceMode.colorScheme)
            }
            .sheet(isPresented: $showJoinSheet) {
                JoinCodeSheet(code: $noSessionInviteCode, isBusy: isBusy) {
                    Task { await noSessionJoinSession() }
                }
                .presentationDetents([.height(380)])
                .preferredColorScheme(location.appearanceMode.colorScheme)
            }
            .fullScreenCover(isPresented: $showAuth) {
                AuthSheet(location: location, crew: crew, linkCode: pendingLinkCode)
                    .preferredColorScheme(location.appearanceMode.colorScheme)
            }
            .onChange(of: location.isAuthenticated) { _, isAuthenticated in
                guard isAuthenticated else {
                    showAuth = true
                    return
                }
                if location.runnerName.trimmingCharacters(in: .whitespaces).isEmpty {
                    showNameEntry = true
                }
                Task {
                    await location.loadSessions()
                }
                resolvePendingLink()
            }
    }

    var body: some View {
        bodyWithSheets
            .sheet(isPresented: $showAddSso) {
                AddSsoSheet(location: location)
                    .preferredColorScheme(location.appearanceMode.colorScheme)
            }
            // A guest's group has ended (.ai/plans/scan-and-run.md): say so, and offer another code or deleting now.
            .modifier(GuestGroupEnded(location: location, onEnterCode: {
                noSessionInviteCode = ""
                showJoinSheet = true
            }))
            .onOpenURL { url in
                // A crew link (https://…/crew/{CODE}): from a tap, or the camera app scanning a crew QR
                // code. Only leads to the "Add X to your crew?" confirmation; never adds anyone itself.
                if let crewCode = CrewLink.code(from: url) {
                    crew.attach(location)
                    crew.onLink(crewCode, signedIn: location.isAuthenticated)
                    return
                }
                guard let code = InviteLink.code(from: url) else { return }
                pendingLinkCode = code
                resolvePendingLink()
            }
            // Keeps the route in step with the active session (switching, joining, leaving).
            .task(id: location.activeMembership?.inviteCode) {
                await location.loadRoute()
            }
            .fullScreenCover(isPresented: $showUpdateRequired) {
                UpdateRequiredView()
                    .preferredColorScheme(location.appearanceMode.colorScheme)
            }
            .onChange(of: location.updateRequired) { _, updateRequired in
                if updateRequired { showUpdateRequired = true }
            }
            // A tap on a server notification (`ServerAlerts`). "go_map" is opened by the Go map's own handler.
            .onReceive(NotificationCenter.default.publisher(for: .serverAlertTapped)) { note in
                let id = note.userInfo?["id"] as? String
                Task { await openServerAlert(tap: note.object as? String, id: id) }
            }
    }

    /// Opens what a server notification points at: a group's sheet ("group:{id}"), or the join sheet for a group
    /// near you ("join:{id}"). Reports the tap either way.
    private func openServerAlert(tap: String?, id: String?) async {
        if let id { Task { await ServerAlerts.shared.report(id, seen: "tapped", location: location) } }
        guard let tap else { return }
        if tap.hasPrefix("group:") {
            let sessionId = String(tap.dropFirst("group:".count))
            if !location.memberships.contains(where: { $0.sessionId == sessionId }) { await location.loadSessions() }
            guard let group = location.memberships.first(where: { $0.sessionId == sessionId }) else { return }
            casual.isMapPresented = false
            openGroup = group
        } else if tap.hasPrefix("join:") {
            let sessionId = String(tap.dropFirst("join:".count))
            await events.refresh()
            guard let event = events.joinable.first(where: { $0.sessionId == sessionId }) else { return }
            // The sheets are on the start screen, which the Go map covers; tracking carries on.
            casual.isMapPresented = false
            nearbyCandidate = event
        }
    }

    // MARK: - Main Content

    /// There is one screen: the landing screen. A session lives on the map, which comes up over it while
    /// tracking (see `SessionMapCover`); stopping, or declining to share, leaves the session and comes back here.
    private var mainContent: some View {
        noSessionView
    }

    // MARK: - No Session View

    private var noSessionView: some View {
        VStack(spacing: 0) {
            if location.isOffline {
                offlineBanner
            }
            if startTiles.isEditing {
                tileEditBar
            }
            // One scroll, everything floating to the top: all the tiles on one grid (the group sign is one of them),
            // then any error. The spare height is left below, and a pull to refresh moves the whole screen.
            ScrollView {
                VStack(spacing: 16) {
                    // No crew-out line under the tiles any more: the Crew and Go tiles show it.
                    noSessionSigns
                    if let error = casual.startError {
                        Text(error)
                            .font(.app(.subheadline, weight: .semibold))
                            .foregroundStyle(.red)
                            .frame(maxWidth: .infinity, alignment: .leading)
                    }
                    if let formError {
                        VStack(alignment: .leading, spacing: 10) {
                            Label(formError, systemImage: "exclamationmark.triangle.fill")
                                .font(.app(.subheadline, weight: .semibold))
                                .foregroundStyle(.red)
                            if let action = formErrorAction {
                                Button(action.title) {
                                    self.formError = nil
                                    formErrorAction = nil
                                    switch action {
                                    case .anotherCode:
                                        noSessionInviteCode = ""
                                        showJoinSheet = true
                                    case .tryAgain:
                                        Task { await noSessionJoinSession() }
                                    }
                                }
                                .buttonStyle(.bordered)
                            }
                        }
                        .frame(maxWidth: .infinity, alignment: .leading)
                        .padding(12)
                        .background(Color.red.opacity(0.12))
                        .clipShape(RoundedRectangle(cornerRadius: 10))
                    }
                }
                .padding()
            }
            // In edit mode a drag on the selected tile moves it and holds the page still; a drag anywhere else, other
            // tiles included, scrolls, so tiles below the screen can always be reached.
            .scrollDisabled(startTiles.drag != nil)
            .refreshable {
                // Detached: `.refreshable` cancels its closure's Task once the pull gesture is released, which
                // cut off every request after the first (see `sessionView`'s refresh).
                await Task {
                    await location.loadSessions()
                    await crew.refresh()
                    await casual.refresh()
                    await events.refresh()
                }.value
            }
        }
        .coordinateSpace(.named(StartTilesModel.space))
        .overlay { tileDragOverlay }
        .background {
            if let screen = AppliedPalette.shared.colors?.screen { screen.ignoresSafeArea() }
        }
        // Signed out, or taken off "tile-edit", the controls go; the layout stays.
        .onChange(of: canEditTiles) { _, canEdit in
            if !canEdit { startTiles.finishEditing() }
        }
        .task {
            while !Task.isCancelled {
                now = Date()
                try? await Task.sleep(for: .seconds(60))
            }
        }
    }

    /// The start screen's grid, with the sheets its tiles open. Inside the scroll, which pads the sides and bottom.
    private var noSessionSigns: some View {
        tileGrid
        .sheet(isPresented: $showGroupList) {
            GroupsOnMapSheet(location: location, isOut: location.isCasualTracking, now: now)
                .presentationDetents([.medium, .large])
                .preferredColorScheme(location.appearanceMode.colorScheme)
        }
        .sheet(item: $openGroup) { group in
            GroupSheet(location: location, sessionId: group.sessionId, isOut: location.isCasualTracking, now: now)
                .presentationDetents([.medium, .large])
                .preferredColorScheme(location.appearanceMode.colorScheme)
        }
        .sheet(item: $nearbyCandidate) { event in
            NearbyJoinSheet(
                event: event, location: location,
                onJoined: { afterNearbyJoin() },
                onJoinAndGo: !location.isCasualTracking && casual.isAvailable
                    ? { goAfterJoin() } : nil
            )
                .presentationDetents([.medium, .large])
                .preferredColorScheme(location.appearanceMode.colorScheme)
        }
        .sheet(item: $codeCandidate) { candidate in
            NearbyJoinSheet(
                event: candidate.event, location: location, inviteCode: candidate.code, asGuest: candidate.asGuest,
                onJoined: {
                    pendingLinkCode = nil
                    afterNearbyJoin()
                },
                onJoinAndGo: !location.isCasualTracking && casual.isAvailable
                    ? {
                        pendingLinkCode = nil
                        goAfterJoin()
                    } : nil,
                onEnterAnotherCode: {
                    pendingLinkCode = nil
                    // After this sheet has gone: a sheet presented while another is leaving is dropped.
                    Task {
                        try? await Task.sleep(for: .seconds(0.5))
                        noSessionInviteCode = ""
                        showJoinSheet = true
                    }
                }
            )
                .presentationDetents([.medium, .large])
                .preferredColorScheme(location.appearanceMode.colorScheme)
        }
    }

    private var offlineBanner: some View {
        Label("No internet connection", systemImage: "wifi.slash")
            .font(.app(.headline))
            .foregroundStyle(.white)
            .frame(maxWidth: .infinity)
            .padding(.vertical, 10)
            .background(Color.red)
    }

    /// Fetches the server's start-screen palette and applies it as soon as it arrives, fading the colours in.
    /// Applying an unchanged palette redraws nothing visible.
    private func fetchPalette() {
        Task { @MainActor in
            await location.refreshPalette()
            withAnimation(.easeInOut(duration: 0.6)) { PaletteStore.apply() }
            await location.loadSsoProviders()
            askAboutAccountIfNeeded()
        }
    }

    /// Asks one thing about the account, only when no other sheet is up: to add Apple or Google (`SsoPrompt`), or else
    /// for an email, for a full account without a confirmed one, at most once a day. Never both on one day: adding
    /// Apple or Google usually confirms the email as well.
    private func askAboutAccountIfNeeded() {
        guard !showAuth, !showSettings, !showNameEntry, !showCreateSession, !showJoinSheet, !showHelp, !showAddEmail,
              !showAddSso, nearbyCandidate == nil, codeCandidate == nil, openGroup == nil, !casual.isMapPresented,
              !isSessionMapPresented else { return }
        if SsoPrompt.shouldAsk(
            user: location.currentUser, providers: location.ssoProviders,
            timesAsked: SsoPrompt.timesAsked, lastAsked: SsoPrompt.lastAsked
        ) {
            SsoPrompt.markAsked()
            showAddSso = true
            return
        }
        if let asked = SsoPrompt.lastAsked, Date().timeIntervalSince(asked) < EmailPrompt.interval { return }
        guard EmailPrompt.shouldAsk(user: location.currentUser, lastAsked: EmailPrompt.lastAsked) else { return }
        EmailPrompt.markAsked()
        showAddEmail = true
    }

    // MARK: - Header

    /// The wordmark and version. At its own size when the tile is wide enough; on a narrow phone or at a large text
    /// size, the next size down that fits. Its tile lines the whole block up (see `TileSpan.horizontalAlignment`).
    private func headerSection() -> some View {
        // The first that fits its 4x1 tile both ways: the grid doesn't grow, so a larger text size steps down too.
        ViewThatFits {
            wordmark(.largeTitle, dot: 38, tuck: 7)
            wordmark(.title, dot: 32, tuck: 6)
            wordmark(.title2, dot: 28, tuck: 4)
        }
    }

    /// The version line sits under the right end of the lettering, pulled up by `tuck` into the space a descender
    /// would use (no letter in "dot-watchr" has one), so the block fits in one square's height.
    private func wordmark(_ style: Font.TextStyle, dot: CGFloat, tuck: CGFloat) -> some View {
        VStack(alignment: .trailing, spacing: -tuck) {
            HStack(spacing: 2) {
                Text("d")
                    .font(.app(style, weight: .bold))
                if location.isAuthenticated, !location.runnerName.trimmingCharacters(in: .whitespaces).isEmpty {
                    Button {
                        nameInput = location.runnerName
                        showNameEntry = true
                    } label: {
                        // The palette's accent (the nearby tiles' colour). Initials white where they stand out
                        // enough, else the accent ink (`accentDotInk`). Without a server palette, the built-in orange.
                        Text(location.runnerName.uppercased())
                            .font(.app(.callout, weight: .bold))
                            .foregroundStyle(SignColors.current.accentDotInk)
                            .frame(width: dot, height: dot)
                            .background(Circle().fill(SignColors.current.accent))
                    }
                    .buttonStyle(.plain)
                    .accessibilityLabel("Edit your name")
                } else {
                    Text("o")
                        .font(.app(style, weight: .bold))
                }
                Text("t-watchr")
                    .font(.app(style, weight: .bold))
            }
            .fixedSize()
            // The version and the palette's name, which is the release name for now. No build number or commit.
            let version = Bundle.main.infoDictionary?["CFBundleShortVersionString"] as? String
            let paletteName = AppliedPalette.shared.colors?.name
            if version != nil || paletteName != nil {
                Text([version.map { "v\($0)" }, paletteName].compactMap { $0 }.joined(separator: " · "))
                    .font(.app(.caption2))
                    .foregroundStyle(location.debugForceUltraConstrained ? Color.orange : Color(.tertiaryLabel))
                    .contentShape(Rectangle())
                    .onTapGesture { registerVersionTap() }
            }
        }
    }

    /// The Go tile's dots: the crew who are out, in the crew list's order so they hold still between polls, each in
    /// the colour they have everywhere else.
    private var goCrewDots: [GoCrewDot] {
        guard casual.isAvailable else { return [] }
        let order = Dictionary(uniqueKeysWithValues: crew.members.enumerated().map { ($1.userId, $0) })
        return (casual.crewOutRunners ?? [])
            .sorted { (order[$0.userId] ?? .max, $0.userId) < (order[$1.userId] ?? .max, $1.userId) }
            .map { GoCrewDot(id: $0.userId, initials: RunnerCircle.initials(for: $0.name), color: crew.color(for: $0.userId)) }
    }

    #if DEBUG
    /// Fills the start screen with a demo scene's sample data, for CI's screenshots (see `DemoMode`).
    private func applyDemo(_ scene: DemoMode.Scene) {
        // Signed out: the welcome screen over an empty start screen, as on first launch.
        if scene == .welcome || scene == .welcomeSso {
            if scene == .welcomeSso { location.applyDemoSso() }
            showAuth = true
            return
        }
        if scene == .addSso {
            location.applyDemoSso()
            showAddSso = true
        }
        location.applyDemo(
            initials: scene.isGuest ? "214" : "SK",
            features: [tileEditFeature],
            memberships: DemoMode.groups(scene),
            meetingPoints: scene == .organiserGroup
                ? [DemoMode.organiserGroup.sessionId: DemoMode.organiserGroupPoint] : [:],
            guest: scene.isGuest
        )
        let crewNews = DemoMode.hasCrewNews(scene)
        crew.applyDemo(
            DemoMode.crew, newMembers: scene == .nearby || crewNews ? 1 : 0, pendingInvites: crewNews ? 2 : 0
        )
        casual.applyDemo(crewOut: DemoMode.hasCrewOut(scene) ? Array(DemoMode.crew.prefix(2)) : [])
        events.applyDemo(DemoMode.hasNearby(scene) ? DemoMode.nearbyRuns : [], available: DemoMode.hasNearby(scene))
        let layout: TileLayout = switch scene {
        case .edited: DemoMode.editedLayout
        case .crewSmall: DemoMode.crewLayout(w: 2)
        case .crewWide: DemoMode.crewLayout(w: 4)
        case .goSmall: DemoMode.goLayout(w: 2)
        case .nearbySmall: DemoMode.nearbyLayout(w: 2)
        case .nearbyWide: DemoMode.nearbyLayout(w: 4)
        case .nearbyTall: DemoMode.nearbyLayout(w: 6)
        case .goWide: DemoMode.goLayout(w: 4)
        case .groupSmall: DemoMode.groupLayout(w: 2, h: 2)
        case .groupWide: DemoMode.groupLayout(w: 4, h: 2)
        case .groupsSmall: DemoMode.groupLayout(w: 2, h: 2)
        case .groupsTall: DemoMode.groupLayout(w: 6, h: 2)
        default: .starting
        }
        startTiles.applyDemo(
            layout,
            editing: scene == .editing,
            selected: scene == .editing ? .go : nil
        )
        if DemoMode.opensNewGroup(scene) {
            if scene == .newGroupNearby {
                noSessionCreateName = "Saturday long run"
                noSessionCreateLengthHours = 6
                noSessionNearbyDraft.isOn = true
                noSessionNearbyDraft.askForCode = true
                noSessionNearbyDraft.entryCode = "HILLS"
                noSessionAlertOnJoin = true
            }
            if scene == .newGroupRules {
                noSessionCreateName = "Rogaine, Sunday"
                noSessionRule = .organiser
            }
            if scene == .newGroupNumber {
                noSessionCreateName = "Ridge Run 50k"
                noSessionShownBy = .number
            }
            demoCreatedGroup = scene == .newGroupCreated ? DemoMode.createdGroup : nil
            // After the start screen is up, or the sheet doesn't present.
            DispatchQueue.main.asyncAfter(deadline: .now() + 0.5) { showCreateSession = true }
        }
        if let event = DemoMode.joinEvent(scene) {
            DispatchQueue.main.asyncAfter(deadline: .now() + 0.5) { nearbyCandidate = event }
        }
        if scene == .joinNumber || scene == .joinGuest {
            let code = DemoMode.numberJoinCode
            let event = DemoMode.numberJoinEvent(shownBy: scene == .joinGuest ? .initials : .number).asEvent(code: code)
            DispatchQueue.main.asyncAfter(deadline: .now() + 0.5) {
                codeCandidate = CodeJoinCandidate(code: code, event: event, asGuest: scene == .joinGuest)
            }
        }
        if scene == .organiserGroup {
            DispatchQueue.main.asyncAfter(deadline: .now() + 0.5) { openGroup = DemoMode.organiserGroup }
        }
        if [.beforeGoTrip, .whoTrip, .shareTrip, .shareNewTrip].contains(scene) {
            casual.applyDemoTripLink(on: scene != .shareNewTrip)
        }
        if [.whoTrip, .shareTrip, .shareNewTrip].contains(scene) {
            DispatchQueue.main.asyncAfter(deadline: .now() + 0.5) { demoShowsTripSheet = true }
        }
        if [.beforeGoRace, .beforeGoGuest, .beforeGoTrip].contains(scene) {
            DispatchQueue.main.asyncAfter(deadline: .now() + 0.5) { casual.isBeforeYouGoPresented = true }
        }
    }
    #endif

    // MARK: - Tiles

    /// Whether the account sees the edit controls: testers with "tile-edit", signed in.
    private var canEditTiles: Bool {
        location.isAuthenticated && location.features.contains(tileEditFeature)
    }

    /// What the nearby tile shows: the runs people nearby can join, else the ask to allow location, else the
    /// placeholder while there's no position to look near.
    private enum NearbySign {
        case runs([NearbyEvent])
        case askLocation
        case placeholder(NearbyEvent)
    }

    private var nearbySign: NearbySign? {
        if !events.joinable.isEmpty { return .runs(events.joinable) }
        if events.isAvailable, location.nearbyLocationState == .needsPermission { return .askLocation }
        return events.events.first.map(NearbySign.placeholder)
    }

    /// Which tiles are on the screen right now. In edit mode every tile is, so even one that is hidden today
    /// (no crew, nothing nearby) can be put somewhere; those are drawn faded.
    private func isTilePresent(_ kind: TileKind) -> Bool {
        startTiles.isEditing || isTilePresentOutsideEditing(kind)
    }

    /// The start screen's grid, from the saved layout (or the starting one, today's look). The grid's frame is kept
    /// for edit mode's drops.
    private var tileGrid: some View {
        let shown = startTiles.layout.shown(
            isPresent: { isTilePresent($0) },
            nearbyRows: nearbyOpen && !startTiles.isEditing && events.joinable.count > 1 ? events.joinable.count : 0,
            groupCount: startTiles.isEditing ? 1 : location.groupMemberships.count,
            goIsShort: !startTiles.isEditing && location.isCasualTracking
        )
        // In edit mode, every square a tile can use, behind the tiles: down to the last tile and two rows more, so
        // there's room to drop a tile under the others.
        let rows = startTiles.isEditing ? (shown.map { $0.span.y + $0.span.h }.max() ?? 0) + 2 : 0
        return StartTileGrid {
            ForEach(0..<rows * StartTileGrid.columns, id: \.self) { i in
                TileGridSlot()
                    .tile(x: i % StartTileGrid.columns, y: i / StartTileGrid.columns, w: 1, h: 1)
            }
            ForEach(shown) { tile in
                tileView(tile)
                    // Holding a tile starts edit mode, except Go, where holding starts a run.
                    .modifier(EditableTile(
                        tile: tile, model: startTiles, canHoldToEdit: canEditTiles && tile.kind != .go
                    ))
                    .tile(tile.span)
            }
        }
        .animation(.snappy, value: startTiles.layout)
        .animation(.snappy, value: nearbyOpen)
        // Closed again each time you come back.
        .onDisappear { nearbyOpen = false }
        .onChange(of: scenePhase) { _, phase in
            if phase == .background { nearbyOpen = false }
        }
        .onChange(of: startTiles.isEditing) { nearbyOpen = false }
        .onGeometryChange(for: CGRect.self) { proxy in
            proxy.frame(in: .named(StartTilesModel.space))
        } action: { frame in
            startTiles.gridFrame = frame
        }
    }

    /// A tile's look, chosen by its kind and size. Tiles that wouldn't be on the screen outside edit mode are faded.
    @ViewBuilder
    private func tileView(_ tile: ShownTile) -> some View {
        let faded = startTiles.isEditing && !isTilePresentOutsideEditing(tile.kind)
        tileContent(tile)
            .opacity(faded ? 0.45 : 1)
            // Solid behind a faded tile, so edit mode's grid squares don't show through it.
            .background(faded ? (SignColors.current.screen ?? Color(.systemBackground)) : .clear)
    }

    private func isTilePresentOutsideEditing(_ kind: TileKind) -> Bool {
        // A guest (joined a race without an account, .ai/plans/scan-and-run.md) gets their race and Go. Crew, a new
        // group and the groups nearby need an account; the server refuses guests all three.
        if location.isGuest, [.crew, .create, .event].contains(kind) { return false }
        switch kind {
        case .crew: return crew.isAvailable
        case .go: return casual.isAvailable || location.isCasualTracking
        case .event: return nearbySign != nil
        // The groups the person is in: who sees them by name.
        case .group: return !location.groupMemberships.isEmpty
        // Testers only until the list behind it is built; the plan has it always shown after that.
        case .news: return canEditTiles
        // Signed out there's nothing to be ready for.
        case .status: return location.isAuthenticated || location.isTracking
        case .wordmark, .help, .account, .settings, .join, .create: return true
        }
    }

    @ViewBuilder
    private func tileContent(_ tile: ShownTile) -> some View {
        let large = tile.span.w > 1
        switch tile.kind {
        case .wordmark:
            // Lines up with where its tile sits: left at column 0, centred at column 1 (the bottom of the screen). The
            // version is tucked under the lettering, so the block is about a square tall.
            headerSection()
                .frame(
                    maxWidth: .infinity, maxHeight: .infinity,
                    alignment: Alignment(horizontal: tile.span.horizontalAlignment, vertical: .top)
                )
        case .status:
            StatusTile(isTracking: location.isTracking, isSmall: tile.span.w == 1)
        case .news:
            // Does nothing yet: the list of changes and its count come later (.ai/plans/whats-new.md). With no count,
            // the 2x2 line is "Recent changes" and there's no badge.
            IconTile(label: "What's new", line: "Recent changes", large: large, action: {}) {
                Image(systemName: "sparkle")
                    .font(.system(size: 22, weight: .semibold))
            }
        case .help:
            IconTile(label: "Help", line: "How it works", large: large, action: { showHelp = true }) {
                Text("?")
                    .font(SignFont.font(size: 26))
            }
        case .account:
            // Who you are; signed out, the sign-in form. Editing the name stays on the initials dot in the wordmark.
            IconTile(
                label: "Account", line: location.isAuthenticated ? "Your account" : "Sign in", large: large,
                action: { showAuth = true }
            ) {
                let initials = location.runnerName.trimmingCharacters(in: .whitespaces).uppercased()
                if location.isAuthenticated, !initials.isEmpty {
                    // The same dot as the wordmark's (initials from `accentDotInk`), at the Crew tile's size.
                    let colors = SignColors.current
                    Text(initials)
                        .font(.app(size: 38 * 0.34, weight: .bold))
                        .foregroundStyle(colors.accentDotInk)
                        .frame(width: 38, height: 38)
                        .background(Circle().fill(colors.accent))
                } else {
                    Image(systemName: "person")
                        .font(.system(size: 22, weight: .semibold))
                }
            }
        case .settings:
            // App preferences; the same sheet as the gear on the map rail.
            IconTile(label: "Settings", line: "This phone", large: large, action: { showSettings = true }) {
                Image(systemName: "gearshape")
                    .font(.system(size: 22, weight: .semibold))
            }
        case .crew:
            if crew.isAvailable {
                CrewTile(crew: crew, crewOut: casual.isAvailable ? casual.crewOut : nil, span: tile.span)
            } else {
                // Edit mode only: somewhere to put Crew before the account has it.
                Text("crew")
                    .font(SignFont.font(size: 17))
                    .foregroundStyle(SignColors.current.altFg)
                    .frame(maxWidth: .infinity, maxHeight: .infinity)
                    .background(CrewTile.tileBackground(SignColors.current))
                    .signEdge(SignColors.current.edge(for: .small))
            }
        case .group:
            if tile.span.w < 6 || tile.span.h == 1 {
                GroupTile(
                    groups: location.groupMemberships, span: tile.span,
                    onOpen: { openGroup = $0 }, onOpenList: { showGroupList = true }
                )
            } else if location.groupMemberships.isEmpty {
                // Edit mode only: somewhere to put the group sign before you're in a group.
                groupSignSample
            } else {
                GroupSign(groups: location.groupMemberships) { openGroup = $0 }
                    .frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .top)
                    .background(SignColors.current.accent)
            }
        case .go:
            if location.isCasualTracking, !startTiles.isEditing {
                // Reached from the Go map's "‹ Home" (groups): tracking carries on.
                BackToMapTile(isSmall: tile.span.w < 4) { casual.isMapPresented = true }
            } else {
                // The sand bar only at 6x3; 2x2 is the title and chevrons. The badge counts crew out.
                HoldSignButton(
                    title: "Go", subtitle: "Hold to start", fillsTile: true,
                    showsBar: tile.span.h >= 3, compact: tile.span.w < 4,
                    crewOut: goCrewDots
                ) {
                    casual.isBeforeYouGoPresented = true
                }
            }
        case .event:
            nearbyTile(tile.index, span: tile.span)
        case .join:
            SignTile(
                title: "Join", subtitle: tile.span.w >= 4 ? "Enter an invite code" : "Invite code",
                spokenSubtitle: "Enter an invite code", icon: .enter, size: signTileSize(tile.span)
            ) {
                showJoinSheet = true
            }
            .disabled(isBusy)
        case .create:
            SignTile(
                title: "Create", subtitle: tile.span.w >= 4 ? "Set up a new group for others" : "New group",
                spokenSubtitle: "Set up a new group for others", icon: .plus, size: signTileSize(tile.span)
            ) {
                showCreateSession = true
            }
            .disabled(isBusy)
        }
    }

    /// How much of Join or Create fits its tile: the icon alone at 1x1, a smaller sign at 2x2, the full one wider.
    private func signTileSize(_ span: TileSpan) -> SignTile.Size {
        span.w == 1 ? .iconOnly : span.w == 2 ? .small : .regular
    }

    /// The group sign's look with no groups in it, for edit mode: the orange sign and a line saying when it shows.
    private var groupSignSample: some View {
        let colors = SignColors.current
        return VStack(alignment: .leading, spacing: 4) {
            Text("YOUR GROUPS")
                .font(SignFont.font(size: 11))
                .tracking(1)
                .padding(.horizontal, 16)
                .padding(.top, 10)
            Text("Shows here while you're in a group")
                .font(SignFont.font(size: 12))
                .padding(.horizontal, 16)
        }
        .frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .topLeading)
        .background(colors.accent)
        .signEdge(colors.edge(for: .accent))
        .foregroundStyle(colors.accentInk)
    }

    /// The nearby tile (`index` 0), or a run's row under it while it's open (from 1). One run: its name, to join.
    /// Several: how many, and a tap opens and closes their rows. In edit mode with nothing nearby, a sample to place.
    @ViewBuilder
    private func nearbyTile(_ index: Int, span: TileSpan) -> some View {
        if index > 0 {
            if index <= events.joinable.count { nearbyRun(events.joinable[index - 1], span: span) }
        } else {
            switch nearbySign {
            case .runs(let runs) where runs.count == 1:
                nearbyRun(runs[0], span: span)
            case .runs(let runs):
                nearbyLook(
                    eyebrow: "Nearby", title: "\(runs.count) runs nearby", short: "\(runs.count) nearby",
                    big: "\(runs.count) runs",
                    subtitle: nearbyOpen ? "Tap to hide them" : "Tap to see them",
                    icon: nearbyOpen ? .up : .down, isOpen: nearbyOpen, span: span
                ) { nearbyOpen.toggle() }
            case .askLocation:
                nearbyLook(
                    eyebrow: "Nearby", title: "Find runs near you", short: "Find runs",
                    subtitle: "Allow location to see them", icon: .right, nudging: true, span: span
                ) { location.requestWhenInUseAuthorizationIfNeeded() }
            case .placeholder(let event):
                nearbyLook(
                    eyebrow: event.eyebrow, title: event.title, subtitle: event.subtitle, icon: .right, span: span
                ) {}
            case nil:
                nearbyLook(
                    eyebrow: "Nearby", title: "A run near you", subtitle: "Shows here when one is close",
                    icon: .right, span: span
                ) {}
            }
        }
    }

    private func nearbyRun(_ event: NearbyEvent, span: TileSpan) -> some View {
        nearbyLook(
            eyebrow: event.needsCode == true ? "\(event.eyebrow) · Code needed" : event.eyebrow,
            // Joining, so the Join sign's arrow into a door, still (only Go's chevrons bounce).
            title: event.title, subtitle: event.subtitle, organiser: event.organiser, icon: .enter, span: span
        ) { nearbyCandidate = event }
    }

    /// The small look at 6x1 and 2x2 (`short` is the 2x2's title), else the sign (`big` is its title), with the line under the title only
    /// at full width (the plan's Tile library).
    @ViewBuilder
    private func nearbyLook(
        eyebrow: String, title: String, short: String? = nil, big: String? = nil, subtitle: String, organiser: String? = nil,
        icon: SignIcon, nudging: Bool = false, isOpen: Bool? = nil, span: TileSpan, action: @escaping () -> Void
    ) -> some View {
        if span.h == 1 || span.w < 4 {
            NearbyTile(
                title: span.h == 1 ? title : short ?? title, spokenLabel: "\(eyebrow). \(title). \(subtitle)",
                icon: icon, isRow: span.h == 1, isOpen: isOpen, organiser: organiser, action: action
            )
        } else {
            EventSignButton(
                eyebrow: eyebrow, title: big ?? title, subtitle: subtitle, organiser: organiser, nudging: nudging,
                icon: icon == .right ? .chevrons : icon, fillsTile: true, showsSubtitle: span.w >= 6, action: action
            )
            .accessibilityValue(isOpen.map { $0 ? "Open" : "Closed" } ?? "")
        }
    }

    /// Edit mode's bar across the top of the start screen.
    private var tileEditBar: some View {
        VStack(spacing: 4) {
            HStack {
                Button("Reset") { withAnimation(.snappy) { startTiles.reset() } }
                Spacer()
                Text("Edit start screen")
                    .font(.app(.headline))
                Spacer()
                Button("Done") { startTiles.finishEditing() }
                    .fontWeight(.semibold)
            }
            Text("Tap a tile, then drag it to move it.")
                .font(.app(.caption))
                .foregroundStyle(.secondary)
        }
        .padding(.horizontal)
        .padding(.vertical, 10)
        .background(.bar)
    }

    /// The copy of the dragged tile that follows the finger, and the dashed slot where it would land. Drawn over
    /// the whole start screen so the scroll view doesn't clip it.
    @ViewBuilder
    private var tileDragOverlay: some View {
        if let drag = startTiles.drag {
            ZStack(alignment: .topLeading) {
                if let target = drag.target, let slot = startTiles.slotFrame(target) {
                    Rectangle()
                        .strokeBorder(SignPalette.orange, style: StrokeStyle(lineWidth: 2, dash: [6, 4]))
                        .frame(width: slot.width, height: slot.height)
                        .offset(x: slot.minX, y: slot.minY)
                }
                tileView(drag.tile)
                    .frame(width: drag.frame.width, height: drag.frame.height)
                    .shadow(radius: 8)
                    .offset(x: drag.frame.minX, y: drag.frame.minY)
            }
            .frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .topLeading)
            .allowsHitTesting(false)
        }
    }

    /// 10 taps within 2s of each other unlocks the Developer section in Settings — a deliberately
    /// undiscoverable way to reach test tools (force satellite mode, test notification, post
    /// stats) on TestFlight/Release builds. A single stray tap resets the count rather than
    /// accumulating forever, so it can't be triggered by accident over unrelated taps spread
    /// through a session.
    private func registerVersionTap() {
        let now = Date()
        if let lastVersionTap, now.timeIntervalSince(lastVersionTap) > 2 {
            versionTapCount = 0
        }
        lastVersionTap = now
        versionTapCount += 1
        guard versionTapCount >= 10 else { return }
        versionTapCount = 0
        location.developerOptionsUnlocked = true
        UINotificationFeedbackGenerator().notificationOccurred(.success)
    }

    // MARK: - No Session Actions

    /// Creates the group the New group sheet describes. The sheet stays open and shows what came of it; what was
    /// entered is kept until it works, so ending a group in the way can carry straight on.
    private func noSessionCreateSession() async -> CreateGroupOutcome {
        var nearbySettings: NearbyJoinSettings?
        if events.isAvailable, noSessionNearbyDraft.isOn {
            guard let fix = await location.currentFix(), isUsableNearbyFix(fix) else {
                return .failed("Couldn't get an accurate location, so the group can't be shown nearby. Try again with a clear view of the sky.")
            }
            nearbySettings = NearbyJoinSettings(radiusMeters: noSessionNearbyDraft.radiusMeters, fix: fix)
        }

        do {
            let group = try await location.createSession(
                name: noSessionCreateName,
                displayName: location.runnerName,
                maxLengthHours: noSessionCreateLengthHours,
                nearby: nearbySettings,
                entryCode: nearbySettings == nil ? nil : noSessionNearbyDraft.entryCodeToSend,
                alertOnJoin: noSessionAlertOnJoin,
                rule: noSessionRule,
                shownBy: noSessionShownBy,
                allowGuests: noSessionAllowGuests)
            noSessionCreateName = ""
            noSessionAlertOnJoin = false
            noSessionAllowGuests = false
            noSessionRule = .everyone
            noSessionShownBy = .initials
            noSessionCreateLengthHours = CreateSessionView.defaultLengthHours
            noSessionNearbyDraft = NearbyCreateDraft()
            createdGroupFromSheet = true
            return .created(group)
        } catch DotWatcherAPIError.activeSessionExists(let sessionId, _) {
            return .alreadyHasGroup(sessionId: sessionId)
        } catch {
            return .failed(error.localizedDescription)
        }
    }

    /// The person chose to end the group that was in the way, then create the new one with what they entered.
    private func endActiveSessionThenCreate(_ sessionId: String) async -> CreateGroupOutcome {
        do {
            try await location.endSession(sessionId: sessionId)
        } catch {
            return .failed(error.localizedDescription)
        }
        return await noSessionCreateSession()
    }

    /// The code was entered: look the group up, then open the join sheet for it, so joining by code says who will see
    /// you and asks for a number just as joining nearby does (.ai/plans/scan-and-run.md, "One join for everyone").
    private func noSessionJoinSession() async {
        isBusy = true
        formError = nil
        formErrorAction = nil
        defer { isBusy = false }
        let code = noSessionInviteCode.trimmingCharacters(in: .whitespacesAndNewlines).uppercased()
        let started = Date()
        do {
            let details = try await location.inviteDetails(code: code)
            // The code sheet is still going away: a sheet presented before it has gone is dropped.
            let wait = 0.45 - Date().timeIntervalSince(started)
            if wait > 0 { try? await Task.sleep(for: .seconds(wait)) }
            if details.canJoin == false {
                formError = "That code is for watching on the web. To join, use the code on the poster or from the organiser."
                formErrorAction = .anotherCode
            } else if details.ended == true {
                formError = "That group has ended."
                formErrorAction = .anotherCode
            } else {
                noSessionInviteCode = ""
                codeCandidate = CodeJoinCandidate(code: code, event: details.asEvent(code: code))
            }
        } catch DotWatcherAPIError.badResponse(404, _) {
            formError = "There's no group with that code. Check it with the organiser."
            formErrorAction = .anotherCode
        } catch {
            // No signal, say: the code stays as typed, so Try again needs nothing more from them.
            formError = location.isOffline ? "No signal. Your code is kept, so try again when you have one." : error.localizedDescription
            formErrorAction = .tryAgain
        }
    }

    /// Acts on a tapped invite link: opens the join sheet with the code filled in, and the person taps Join.
    /// The link never joins on its own. `pendingLinkCode` stays set until then, so the code isn't lost if the
    /// link arrives before sign-in or while the app is still starting.
    private func resolvePendingLink() {
        guard let code = pendingLinkCode, location.isAuthenticated else { return }
        // Already in it: a guest who joined the race from the sign-in screen, say.
        if location.memberships.contains(where: { $0.inviteCode.caseInsensitiveCompare(code) == .orderedSame }) {
            pendingLinkCode = nil
            return
        }
        noSessionInviteCode = code
        showJoinSheet = true
    }

    /// After joining (a nearby tile or an invite code) or creating. Nothing starts: someone already out goes back to the Go map
    /// (where the group now sees them), anyone else stays here with the "You're in" card.
    private func afterNearbyJoin() {
        Task { await events.refresh() }
        if location.isCasualTracking { casual.isMapPresented = true }
    }

    /// "Join and Go now": once the join sheet has gone, carry on to "Before you go" as holding Go would.
    private func goAfterJoin() {
        Task {
            await events.refresh()
            // Wait for the join sheet to finish dismissing, or the next sheet is dropped.
            try? await Task.sleep(for: .milliseconds(400))
            casual.isBeforeYouGoPresented = true
        }
    }
}

#Preview {
    ContentView()
}

#Preview("First Launch") {
    let _ = UserDefaults.standard.removeObject(forKey: "runnerName")
    ContentView()
}

/// A group found by its invite code, for the join sheet.
struct CodeJoinCandidate: Identifiable {
    let code: String
    let event: NearbyEvent
    /// Joining without an account (the sign-in screen's "Join with a code", and the `joinGuest` demo scene).
    var asGuest = false
    var id: String { code }
}
