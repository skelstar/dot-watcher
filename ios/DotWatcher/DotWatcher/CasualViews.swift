import CoreLocation
import SwiftUI

// Casual tracking screens: the Go button on the start screen, "Before you go", "Who can see me", and
// the casual map. State and calls live in `CasualStore`. Laid out like the Android app's casual
// screens, which follow the "Casual Go Button" design. See .ai/plans/casual-tracking.md.

private let goGreen = Color(red: 0x34 / 255, green: 0xC7 / 255, blue: 0x59 / 255)
let stopRed = Color(red: 1, green: 0x3B / 255, blue: 0x30 / 255)
let stopRedFill = Color(red: 0xB3 / 255, green: 0x26 / 255, blue: 0x1E / 255)

/// How long Go must be held. Long enough to ignore a press in a pocket, short enough that
/// nobody has to try twice.
private let holdDuration: TimeInterval = 0.9

private func durationLabel(_ duration: TimeInterval) -> String { "\(Int(duration / 3600))h" }

// MARK: - Press and hold

/// The press-and-hold for Go: `progress` fills over `holdDuration` while the finger is
/// down, then `onComplete` runs with a firm tap. Letting go early drains it and does nothing. VoiceOver
/// users get a plain activation instead of a held press.
private struct HoldToComplete: ViewModifier {
    @Binding var progress: CGFloat
    let onComplete: () -> Void
    @State private var holdTask: Task<Void, Never>?
    // True only while a finger is down. Unlike onEnded, it also goes back to false when the system
    // cancels the touch (a scroll taking over, a sheet appearing under the finger), so a hold can't
    // carry on, or stay stuck, after the finger has gone.
    @GestureState private var isPressed = false

    func body(content: Content) -> some View {
        content
            .gesture(
                DragGesture(minimumDistance: 0)
                    .updating($isPressed) { _, state, _ in state = true }
                    .onChanged { _ in begin() }
                    .onEnded { _ in cancel() }
            )
            .onChange(of: isPressed) { _, pressed in
                if !pressed { cancel() }
            }
            .accessibilityAddTraits(.isButton)
            .accessibilityAction { onComplete() }
    }

    private func begin() {
        guard holdTask == nil else { return }
        UIImpactFeedbackGenerator(style: .light).impactOccurred()
        withAnimation(.linear(duration: holdDuration)) { progress = 1 }
        holdTask = Task {
            try? await Task.sleep(for: .seconds(holdDuration))
            guard !Task.isCancelled else { return }
            UIImpactFeedbackGenerator(style: .rigid).impactOccurred()
            onComplete()
            progress = 0
            holdTask = nil
        }
    }

    private func cancel() {
        guard let task = holdTask else { return }
        task.cancel()
        holdTask = nil
        withAnimation(.easeOut(duration: 0.15)) { progress = 0 }
    }
}

extension View {
    func holdToComplete(progress: Binding<CGFloat>, onComplete: @escaping () -> Void) -> some View {
        modifier(HoldToComplete(progress: progress, onComplete: onComplete))
    }
}

// MARK: - Sheets

/// A close button in the corner of a sheet. A phone dismisses a sheet by dragging it down; a Mac window has
/// no such gesture, so without this the sheet could not be closed there.
private struct SheetCloseButton: ViewModifier {
    @Environment(\.dismiss) private var dismiss

    func body(content: Content) -> some View {
        content.overlay(alignment: .topTrailing) {
            Button { dismiss() } label: {
                Image(systemName: "xmark.circle.fill")
                    .font(.app(size: 28))
                    .symbolRenderingMode(.hierarchical)
                    .foregroundStyle(.secondary)
            }
            .buttonStyle(.plain)
            .padding(16)
            .accessibilityLabel("Close")
        }
    }
}

extension View {
    func sheetCloseButton() -> some View { modifier(SheetCloseButton()) }
}

// MARK: - Start screen


// MARK: - Before you go

/// Shown every time Go is held, before anything starts, and asks how long to share for (sharing always stops on
/// its own, the same choices as the session consent screen).
///
/// Who can see the person is short (mock-up "Before you go" in .ai/mockups/group-rules.html): a line each for crew,
/// each group and people nearby, which already says what they chose, and "Change who can see me", which opens the
/// "Who can see me" switches in place.
struct BeforeYouGoSheet: View {
    var casual: CasualStore
    let me: String
    let crew: [CrewMember]
    /// The groups the person is in: shown as the yellow circle and a line each.
    var groups: [SessionMembership] = []
    /// A guest (joined a race without an account): no crew or switches, only their race sees them.
    var isGuest = false
    /// Where the phone's location permission stands, so the sheet can explain it before the phone asks, and say how
    /// to fix it when it's off (.ai/plans/scan-and-run.md).
    var locationStatus: CLAuthorizationStatus = .authorizedAlways
    @State private var duration = CasualStore.defaultDuration
    /// Normal every time: a long trip is chosen for each run, so a short one never gets it by accident.
    @State private var pace = UpdatePace.normal
    @State private var expanded = false
    let onGo: (TimeInterval, UpdatePace) -> Void

    var body: some View {
        ScrollView {
            VStack(alignment: .leading, spacing: 16) {
                Text("Before you go")
                    .font(.app(.largeTitle, weight: .bold))

                VStack(alignment: .leading, spacing: 14) {
                    sectionHeader("WHO CAN SEE ME")
                    if expanded && !isGuest {
                        WhoCanSeeMeControls(casual: casual, me: me, crew: crew, groups: groups)
                    } else {
                        WhoSeesYouSummary(casual: casual, me: me, crew: crew, groups: groups, isGuest: isGuest) {
                            withAnimation(.easeOut(duration: 0.2)) { expanded = true }
                        }
                    }
                }

                VStack(alignment: .leading, spacing: 6) {
                    sectionHeader("SHARE FOR")
                    Picker("Share for", selection: $duration) {
                        ForEach(LocationManager.trackingDurationOptions, id: \.self) { option in
                            Text(durationLabel(option)).tag(option)
                        }
                    }
                    .pickerStyle(.segmented)
                    Text("Sharing always stops on its own. This picks how soon. Tap the red Stop to end it sooner.")
                        .font(.app(.caption))
                        .foregroundStyle(.secondary)
                }

                VStack(alignment: .leading, spacing: 6) {
                    sectionHeader("UPDATES")
                    UpdatePacePicker(pace: $pace)
                }

                LocationPermissionNote(status: locationStatus)

                Button {
                    onGo(duration, pace)
                } label: {
                    Text("Go")
                        .font(.app(.headline))
                        .frame(maxWidth: .infinity)
                }
                .buttonStyle(.borderedProminent)
                .tint(goGreen)
                .controlSize(.large)
                .disabled(LocationPermissionNote.isOff(locationStatus))
            }
            .padding(24)
        }
        .sheetCloseButton()
    }

    private func sectionHeader(_ text: String) -> some View {
        Text(text)
            .font(.app(.caption, weight: .semibold))
            .foregroundStyle(.secondary)
    }
}

/// "Before you go"'s word about location (.ai/plans/scan-and-run.md): what to choose before the phone first asks, a
/// warning when it's only allowed while the app is open (the dot may stop with the phone locked), and how to turn it
/// back on when it's off. Nothing once it's Always.
struct LocationPermissionNote: View {
    let status: CLAuthorizationStatus
    @Environment(\.openURL) private var openURL

    /// Location is off for DotWatcher: Go can't move anyone's dot, so it waits until it's on.
    static func isOff(_ status: CLAuthorizationStatus) -> Bool { status == .denied || status == .restricted }

    var body: some View {
        if let words {
            VStack(alignment: .leading, spacing: 10) {
                Label {
                    Text(words)
                        .fixedSize(horizontal: false, vertical: true)
                } icon: {
                    Image(systemName: Self.isOff(status) ? "location.slash" : "location")
                }
                if status != .notDetermined && status != .restricted {
                    Button("Open Settings") {
                        if let url = URL(string: UIApplication.openSettingsURLString) { openURL(url) }
                    }
                    .buttonStyle(.bordered)
                }
            }
            .font(.app(.subheadline))
            .padding(12)
            .frame(maxWidth: .infinity, alignment: .leading)
            .background(
                (Self.isOff(status) ? Color.red : Color.orange).opacity(status == .notDetermined ? 0.0 : 0.12),
                in: RoundedRectangle(cornerRadius: 12))
        }
    }

    private var words: String? {
        switch status {
        case .notDetermined:
            "Next, your phone asks to use your location. Choose Allow While Using App, then Change to Always Allow when it asks, so your dot keeps moving with the phone locked."
        case .authorizedWhenInUse:
            "Location is set to While Using the App, so your dot may stop when the phone is locked. In Settings, choose Location, then Always."
        case .denied:
            "Location is off for DotWatcher, so your dot can't move. In Settings, choose Location, then Always."
        case .restricted:
            "Location is turned off on this phone (Screen Time or a work profile), so your dot can't move."
        default:
            nil
        }
    }
}

// MARK: - Who can see me

/// Who can see a casual run. Crew can, unless the person turns "My crew" off, which also stops them seeing
/// their crew. The nearby switch controls
/// strangers: off until the person turns it on, then remembered. Only people who have also turned it on
/// can be seen, and they see each other, so turning it off also stops showing them others. With both off
/// the person is private: nobody sees them on the map, but a "Share your run" link still works.
struct WhoCanSeeMeSheet: View {
    var casual: CasualStore
    let me: String
    let crew: [CrewMember]
    var groups: [SessionMembership] = []

    var body: some View {
        ScrollView {
            VStack(alignment: .leading, spacing: 18) {
                Text("Who can see me")
                    .font(.app(.largeTitle, weight: .bold))
                WhoCanSeeMeControls(casual: casual, me: me, crew: crew, groups: groups)
            }
            .padding(24)
            .frame(maxWidth: .infinity, alignment: .leading)
        }
        .sheetCloseButton()
        .task {
            casual.clearLinkErrors()
            await casual.loadTripLinks()
        }
    }
}

/// The "Who can see me" switches, shared by that sheet (from the map) and "Before you go". A small picture
/// of who sees you sits above them and follows each switch. Each switch saves as soon as it changes.
///
/// In a group (mock-up "Before you go · in a group" on the "Group button on the start screen" canvas) the
/// picture puts this person inside a yellow circle with the group, a key explains it, and each group gets a
/// line under "My crew": the group sees them by name whatever the switches say, until it ends or they leave.
/// "Hide my start area" isn't shown then (groups start at a meeting point); the saved setting still applies.
struct WhoCanSeeMeControls: View {
    var casual: CasualStore
    /// This person's runner name, for the initials on their own dot.
    let me: String
    let crew: [CrewMember]
    var groups: [SessionMembership] = []
    var now = Date()

    private var inGroup: Bool { !groups.isEmpty }
    /// How the one group sees this person, for the key. Members see the organiser by name under No names; under
    /// Organiser only nobody sees them. Several groups: the key just says "your groups", by name.
    private var keyRule: GroupRule {
        guard groups.count == 1 else { return GroupRule.everyone }
        let group = groups[0]
        if group.isOwner == true && group.rule == GroupRule.anon { return GroupRule.everyone }
        return group.rule
    }

    /// A group whose Organiser only rule hides this person from their crew (one they don't organise).
    private var organiserOnlyGroup: SessionMembership? {
        groups.first { $0.rule == .organiser && $0.isOwner != true }
    }

    /// "who aren't in your crew" is underlined: it is the group the setting is about.
    private static let hideStartAreaCaption: AttributedString = {
        var text = AttributedString("People who aren't in your crew don't see you until you are 300 m from where you started.")
        if let range = text.range(of: "who aren't in your crew") {
            text[range].underlineStyle = .single
        }
        return text
    }()

    /// Only while nearby is on does "Hide my start area" matter, so only then can the start be exposed.
    private var startExposed: Bool { casual.visibleToNonCrew && !casual.hideStartArea }

    var body: some View {
        VStack(alignment: .leading, spacing: 18) {
            WhoSeesYouStrip(
                me: me,
                crew: crew,
                crewVisible: casual.visibleToCrew,
                nearbyVisible: casual.visibleToNonCrew,
                startHidden: !inGroup && casual.visibleToNonCrew && casual.hideStartArea,
                inGroup: inGroup
            )
            if inGroup {
                WhoSeesYouKey(
                    groupName: groups.count == 1 ? groups[0].sessionName : "your groups",
                    // The first crew dot's colour, as drawn in the picture.
                    crewColor: crew.first.map { RunnerColorPalette.color(for: $0.nickname ?? $0.displayName) } ?? .orange,
                    rule: keyRule,
                    isOrganiser: groups.count == 1 && groups[0].isOwner == true
                )
            }
            Toggle(isOn: Binding(
                get: { casual.visibleToCrew },
                set: { visible in Task { await casual.setVisibleToCrew(visible) } }
            )) {
                VStack(alignment: .leading, spacing: 2) {
                    Text("My crew").font(.app(.headline))
                    if let hiding = organiserOnlyGroup {
                        // Organiser only hides members from their crew too (see GroupRule.organiser).
                        Text("Not while you're in \(hiding.sessionName)").font(.app(.subheadline)).foregroundStyle(.secondary)
                    } else if inGroup {
                        Text("By name, anywhere").font(.app(.subheadline)).foregroundStyle(.secondary)
                    }
                }
            }
            ForEach(groups) { group in
                GroupSeesYouLine(group: group, now: now)
            }
            TripLinkSeesYouLine(casual: casual)
            Toggle(isOn: Binding(
                get: { casual.visibleToNonCrew },
                set: { visible in Task { await casual.setVisibleToNonCrew(visible) } }
            )) {
                VStack(alignment: .leading, spacing: 2) {
                    Text("Show me to people nearby").font(.app(.headline))
                    if inGroup {
                        Text("Anyone else within 5 km, as a dot with no name")
                            .font(.app(.subheadline)).foregroundStyle(.secondary)
                    }
                }
            }
            if !inGroup {
                Toggle(isOn: Binding(
                    get: { casual.hideStartArea },
                    set: { hide in Task { await casual.setHideStartArea(hide) } }
                )) {
                    VStack(alignment: .leading, spacing: 2) {
                        Text("Hide my start area").font(.app(.headline))
                        if startExposed {
                            Label {
                                Text("Anyone nearby can see where you set off from, which may be your home.")
                            } icon: {
                                Image(systemName: "exclamationmark.circle.fill")
                            }
                            .font(.app(.subheadline))
                            .foregroundStyle(.orange)
                        } else {
                            Text(Self.hideStartAreaCaption)
                                .font(.app(.subheadline)).foregroundStyle(.secondary)
                        }
                    }
                }
                .disabled(!casual.visibleToNonCrew)
            }
            // In a group they're never private: the group always sees them.
            if casual.isPrivate, !inGroup {
                Label {
                    Text("You're private: nobody sees you on the map, and you don't see your crew. You can still send someone a link to watch you. On the map, tap \(Image(systemName: "square.and.arrow.up")) Share.")
                } icon: {
                    Image(systemName: "eye.slash")
                }
                .font(.app(.footnote))
                .padding(12)
                .frame(maxWidth: .infinity, alignment: .leading)
                .background(Color.secondary.opacity(0.12), in: RoundedRectangle(cornerRadius: 10))
            }
            if let error = casual.settingsError {
                Text(error).font(.app(.footnote)).foregroundStyle(.red)
            }
        }
        .frame(maxWidth: .infinity, alignment: .leading)
    }
}

/// A small map strip above the "Who can see me" switches: this person at their start, up to three of their
/// crew along a route, and two anonymous nearby dots. Turning a switch off fades its dots away, which shows
/// the two-way part (with "My crew" off you don't see them either). With the start hidden, a dashed ring
/// circles the start and this person's dot is half see-through. Decorative: the switches carry the meaning.
///
/// With `inGroup`, a yellow circle around this person and two stand-in members shows the group, which sees
/// them by name whatever the switches say; the nearby dots move outside it.
struct WhoSeesYouStrip: View {
    let me: String
    let crew: [CrewMember]
    let crewVisible: Bool
    let nearbyVisible: Bool
    let startHidden: Bool
    var inGroup = false

    /// Drawn on a 300 × 84 grid, scaled to the width it is given.
    private static let grid = CGSize(width: 300, height: 84)
    private static let start = CGPoint(x: 36, y: 66)
    private static let crewSpots = [CGPoint(x: 132, y: 46), CGPoint(x: 164, y: 40), CGPoint(x: 262, y: 20)]
    private static let nearbySpots = [CGPoint(x: 94, y: 24), CGPoint(x: 212, y: 64)]
    /// In a group: the circle around the start, two members in it, and the nearby dots clear of it.
    private static let groupCenter = CGPoint(x: 58, y: 50)
    private static let groupRadius: CGFloat = 38
    private static let groupMemberSpots = [CGPoint(x: 66, y: 30), CGPoint(x: 80, y: 56)]
    private static let groupMemberColors = [Color(red: 0x37 / 255, green: 0x47 / 255, blue: 0x4F / 255),
                                            Color(red: 0x00 / 255, green: 0x79 / 255, blue: 0x6B / 255)]
    private static let groupNearbySpots = [CGPoint(x: 200, y: 18), CGPoint(x: 212, y: 64)]
    /// The join-area yellow (as on the organiser's map), for the group circle and its key.
    static let groupFill = Color(red: 0xFA / 255, green: 0xCC / 255, blue: 0x15 / 255).opacity(0.35)
    static let groupStroke = Color(red: 0xCA / 255, green: 0x8A / 255, blue: 0x04 / 255)
    /// Stand-ins when the person has no crew yet, drawn without initials.
    private static let placeholderCrewColors: [Color] = [.orange, .green, .purple]
    private static let nearbyGrey = Color(red: 0x9A / 255, green: 0xA3 / 255, blue: 0xAB / 255)

    var body: some View {
        GeometryReader { geometry in
            let scale = geometry.size.width / Self.grid.width
            ZStack(alignment: .topLeading) {
                RoundedRectangle(cornerRadius: 12).fill(Color.green.opacity(0.14))
                Path { path in
                    path.move(to: point(16, 70, scale))
                    path.addCurve(to: point(150, 44, scale), control1: point(70, 64, scale), control2: point(100, 48, scale))
                    path.addCurve(to: point(286, 14, scale), control1: point(200, 40, scale), control2: point(240, 24, scale))
                }
                .stroke(Color(.systemGray3), style: StrokeStyle(lineWidth: 5 * scale, lineCap: .round))

                if inGroup {
                    Circle()
                        .fill(Self.groupFill)
                        .overlay(Circle().stroke(Self.groupStroke, lineWidth: 1.5))
                        .frame(width: Self.groupRadius * 2 * scale, height: Self.groupRadius * 2 * scale)
                        .position(point(Self.groupCenter.x, Self.groupCenter.y, scale))
                    ForEach(Self.groupMemberSpots.indices, id: \.self) { index in
                        dot(color: Self.groupMemberColors[index], label: nil, scale: scale)
                            .position(point(Self.groupMemberSpots[index].x, Self.groupMemberSpots[index].y, scale))
                    }
                }

                Circle()
                    .stroke(Color.secondary, style: StrokeStyle(lineWidth: 1.5, dash: [3, 3]))
                    .frame(width: 48 * scale, height: 48 * scale)
                    .position(point(Self.start.x, Self.start.y, scale))
                    .opacity(startHidden ? 1 : 0)
                    .scaleEffect(startHidden ? 1 : 0.4, anchor: anchor(Self.start))

                let nearbySpots = inGroup ? Self.groupNearbySpots : Self.nearbySpots
                ForEach(nearbySpots.indices, id: \.self) { index in
                    dot(color: Self.nearbyGrey, label: "?", scale: scale)
                        .position(point(nearbySpots[index].x, nearbySpots[index].y, scale))
                        .opacity(nearbyVisible ? 1 : 0)
                        .scaleEffect(nearbyVisible ? 1 : 0.4, anchor: anchor(nearbySpots[index]))
                }

                ForEach(Self.crewSpots.indices, id: \.self) { index in
                    crewDot(index, scale: scale)
                        .position(point(Self.crewSpots[index].x, Self.crewSpots[index].y, scale))
                        .opacity(crewVisible ? 1 : 0)
                        .scaleEffect(crewVisible ? 1 : 0.4, anchor: anchor(Self.crewSpots[index]))
                }

                dot(color: RunnerColorPalette.currentUser, label: RunnerCircle.initials(for: me), scale: scale)
                    .position(point(Self.start.x, Self.start.y, scale))
                    .opacity(startHidden ? 0.5 : 1)
            }
        }
        .aspectRatio(Self.grid.width / Self.grid.height, contentMode: .fit)
        .animation(.easeOut(duration: 0.25), value: crewVisible)
        .animation(.easeOut(duration: 0.25), value: nearbyVisible)
        .animation(.easeOut(duration: 0.25), value: startHidden)
        .accessibilityHidden(true)
    }

    /// A crew dot coloured and labelled as on the map: colour from the name the map uses (nickname, else
    /// display name), letters from the display name.
    @ViewBuilder
    private func crewDot(_ index: Int, scale: CGFloat) -> some View {
        if index < crew.count {
            let member = crew[index]
            dot(color: RunnerColorPalette.color(for: member.nickname ?? member.displayName),
                label: RunnerCircle.initials(for: member.displayName), scale: scale)
        } else if crew.isEmpty {
            dot(color: Self.placeholderCrewColors[index], label: nil, scale: scale)
        }
    }

    private func dot(color: Color, label: String?, scale: CGFloat) -> some View {
        Circle()
            .fill(color)
            .overlay(Circle().stroke(Color.white, lineWidth: 2))
            .overlay {
                if let label {
                    Text(label)
                        .font(.app(size: (label == "?" ? 11 : 9) * scale, weight: .bold))
                        .foregroundStyle(.white)
                }
            }
            .frame(width: 22 * scale, height: 22 * scale)
    }

    private func point(_ x: CGFloat, _ y: CGFloat, _ scale: CGFloat) -> CGPoint {
        CGPoint(x: x * scale, y: y * scale)
    }

    private func anchor(_ spot: CGPoint) -> UnitPoint {
        UnitPoint(x: spot.x / Self.grid.width, y: spot.y / Self.grid.height)
    }
}

/// Under the picture while in a group: what the circle, the crew colour and the grey dots mean.
struct WhoSeesYouKey: View {
    let groupName: String
    let crewColor: Color
    /// How the group sees this person under its rule (see `GroupRule`); the organiser counts as a member here.
    var rule: GroupRule = .everyone
    var isOrganiser = false

    var body: some View {
        // Wraps onto two lines on a narrow phone or with large text.
        ViewThatFits(in: .horizontal) {
            HStack(spacing: 14) { items }
            VStack(alignment: .leading, spacing: 4) { items }
        }
        .font(.app(.footnote))
        .foregroundStyle(.secondary)
    }

    @ViewBuilder
    private var items: some View {
        item(Circle().fill(WhoSeesYouStrip.groupFill).overlay(Circle().stroke(WhoSeesYouStrip.groupStroke, lineWidth: 1.5)),
             groupText)
        item(Circle().fill(crewColor), "Crew, by name")
        item(Circle().fill(Color(.systemGray)), "Others, no name")
    }

    private var groupText: String {
        switch rule {
        case .everyone: "In \(groupName), by name"
        case .anon: "In \(groupName), no name"
        case .organiser: isOrganiser ? "In \(groupName), nobody" : "In \(groupName), its organiser only"
        }
    }

    private func item(_ swatch: some View, _ text: String) -> some View {
        HStack(spacing: 6) {
            swatch.frame(width: 11, height: 11)
            Text(text).lineLimit(1)
        }
    }
}

/// One group under "My crew": everyone in it sees this person by name until it ends. Not a switch: joining was
/// the consent, and leaving (from the group sign) is the way out.
struct GroupSeesYouLine: View {
    let group: SessionMembership
    let now: Date

    var body: some View {
        HStack(alignment: .top, spacing: 12) {
            Image(systemName: "person.2")
                .font(.app(.headline))
                .frame(width: 26)
            VStack(alignment: .leading, spacing: 2) {
                Text(group.sessionName).font(.app(.headline))
                Text(summary)
                    .font(.app(.subheadline))
                    .foregroundStyle(.secondary)
                    .fixedSize(horizontal: false, vertical: true)
            }
            Spacer(minLength: 0)
        }
        .padding(12)
        .background(WhoSeesYouStrip.groupFill.opacity(0.6), in: RoundedRectangle(cornerRadius: 12))
        .accessibilityElement(children: .combine)
    }

    private var summary: String {
        "\(Self.seesYou(group, now: now))\(group.isOwner == true ? "" : " Leave it from the group sign.")"
    }

    /// Who in the group sees this person, under its rule, until it ends.
    static func seesYou(_ group: SessionMembership, now: Date, isGuest: Bool = false) -> String {
        let until = groupEndWords(endsAtISO: group.endsAt, now: now).map { "until it ends, \($0)" } ?? "until it ends"
        // The organiser: members see them by name, except under Organiser only, where nobody in it does.
        if group.isOwner == true {
            return group.rule == .organiser
                ? "Nobody in it sees you \(until). You see everyone in it."
                : "Everyone in it sees you by name \(until)."
        }
        return group.rule.memberLine(organiser: group.ownerDisplayName, until: until, isGuest: isGuest)
    }
}

/// "Before you go" when nothing changed since the last Go: who sees this person, one line per audience, each ending
/// in a small drawing of how they see you (.ai/plans/scan-and-run.md, step 4), and a way to the switches. Each line
/// follows the same rules as the switches and the groups' rules.
///
/// In a group shown by number the group sees your number tag; in any other group, your initials dot. A guest
/// (joined a race without an account) has no crew or switches: nobody outside the group sees them.
struct WhoSeesYouSummary: View {
    var casual: CasualStore
    /// This person's runner name, for the initials on their own dot.
    var me: String = ""
    let crew: [CrewMember]
    var groups: [SessionMembership] = []
    var isGuest = false
    var now = Date()
    let onChange: () -> Void

    /// A group whose Organiser only rule hides this person from everyone but its organiser.
    private var hidingGroup: SessionMembership? {
        groups.first { $0.rule == .organiser && $0.isOwner != true }
    }

    var body: some View {
        VStack(alignment: .leading, spacing: 12) {
            ForEach(groups) { group in
                groupLine(group)
            }
            if !isGuest && !crew.isEmpty {
                crewLine
            }
            if isGuest {
                line("Nobody outside the group sees you.") {
                    Image(systemName: "eye.slash")
                        .foregroundStyle(.secondary)
                }
            } else {
                nearbyLine
                if let until = casual.tripLinkUntil {
                    line("Anyone with your trip link sees you, until \(WatchLinkLength.endText(until)).") {
                        Image(systemName: "link").foregroundStyle(.secondary)
                    }
                }
            }
            if !isGuest {
                Button(action: onChange) {
                    Text("Change who can see me \(Image(systemName: "chevron.right"))")
                        .font(.app(.subheadline, weight: .semibold))
                }
            }
        }
        .padding(14)
        .frame(maxWidth: .infinity, alignment: .leading)
        .overlay(RoundedRectangle(cornerRadius: 14).stroke(Color(.systemGray4), lineWidth: 1.5))
    }

    // MARK: Lines

    @ViewBuilder
    private func groupLine(_ group: SessionMembership) -> some View {
        let organiser = group.ownerDisplayName ?? "the organiser"
        VStack(alignment: .leading, spacing: 3) {
            if group.isOwner == true && group.rule == .organiser {
                line("Nobody in \(group.sessionName) sees you.") { EmptyView() }
            } else if group.isOwner != true && group.rule == .organiser {
                line("Only \(organiser) in \(group.sessionName) sees you, as") { selfMark(group) }
            } else if group.isOwner != true && group.rule == .anon {
                line("Everyone in \(group.sessionName) sees you as") { PlainDot(color: myColor) }
            } else {
                line("Everyone in \(group.sessionName) sees you as") { selfMark(group) }
            }
            Text(GroupSeesYouLine.seesYou(group, now: now, isGuest: isGuest))
                .font(.app(.footnote))
                .foregroundStyle(.secondary)
                .fixedSize(horizontal: false, vertical: true)
        }
    }

    @ViewBuilder
    private var crewLine: some View {
        if let hidingGroup {
            line("Your crew don't see you while you're in \(hidingGroup.sessionName).") { EmptyView() }
        } else if casual.visibleToCrew {
            line("Your crew sees you as") { MiniInitialsDot(initials: me, color: myColor) }
        } else {
            line("Your crew don't see you, and you don't see them.") { EmptyView() }
        }
    }

    @ViewBuilder
    private var nearbyLine: some View {
        if let hidingGroup {
            line("People nearby don't see you while you're in \(hidingGroup.sessionName).") { EmptyView() }
        } else if casual.visibleToNonCrew {
            line("People nearby see you as") { PlainDot(color: GroupRulePicture.greyDot) }
        } else {
            line("People nearby don't see you.") { EmptyView() }
        }
    }

    // MARK: Drawings

    private var myColor: Color { RunnerColorPalette.color(for: me) }

    /// How a group draws this person: their number tag in a group shown by number, else their initials dot.
    @ViewBuilder
    private func selfMark(_ group: SessionMembership) -> some View {
        if group.shownByChoice == .number, let number = group.raceNumber, !number.isEmpty {
            RaceNumberTag(number: number, color: myColor)
                .scaleEffect(0.8, anchor: .bottomLeading)
                .frame(width: 52, height: 40, alignment: .bottomLeading)
        } else {
            MiniInitialsDot(initials: me, color: myColor)
        }
    }

    private func line(_ text: String, @ViewBuilder picture: () -> some View) -> some View {
        HStack(alignment: .center, spacing: 10) {
            Text(text)
                .font(.app(.subheadline))
                .fixedSize(horizontal: false, vertical: true)
            Spacer(minLength: 4)
            picture()
        }
        .accessibilityElement(children: .combine)
    }
}

/// A small initials dot, as the map draws a runner by initials.
struct MiniInitialsDot: View {
    let initials: String
    let color: Color

    var body: some View {
        Text(String(initials.prefix(2)).uppercased())
            .font(.system(size: 10, weight: .bold))
            .foregroundStyle(.white)
            .frame(width: 26, height: 26)
            .background(Circle().fill(color))
            .overlay(Circle().stroke(.white, lineWidth: 1.5))
            .accessibilityHidden(true)
    }
}

/// A small dot with no name: a stranger nearby, or a member under No names.
struct PlainDot: View {
    let color: Color

    var body: some View {
        Circle()
            .fill(color)
            .overlay(Circle().stroke(.white, lineWidth: 1.5))
            .frame(width: 16, height: 16)
            .accessibilityHidden(true)
    }
}

// MARK: - Hosting

/// Presents the casual sheets and map once, at the top of `ContentView`, and keeps the store in step
/// with sign-in and the app coming to the front (as `CrewHost` does for crew).
struct CasualHost: ViewModifier {
    @Bindable var casual: CasualStore
    var crew: CrewStore
    var location: LocationManager
    @Environment(\.scenePhase) private var scenePhase

    func body(content: Content) -> some View {
        content
            .sheet(isPresented: $casual.isBeforeYouGoPresented) {
                BeforeYouGoSheet(casual: casual, me: location.runnerName, crew: crew.members,
                                 groups: location.groupMemberships, isGuest: location.isGuest,
                                 locationStatus: location.locationAuthorization) { duration, pace in
                    casual.isBeforeYouGoPresented = false
                    Task { await casual.start(duration: duration, pace: pace) }
                }
                .presentationDetents([.large])
                .preferredColorScheme(location.appearanceMode.colorScheme)
            }
            .fullScreenCover(isPresented: $casual.isMapPresented) {
                CasualMapScreen(casual: casual, crew: crew, location: location)
                    .preferredColorScheme(location.appearanceMode.colorScheme)
            }
            .task {
                casual.attach(location)
                await casual.refresh()
            }
            .onChange(of: location.isAuthenticated) { _, isAuthenticated in
                if isAuthenticated {
                    Task { await casual.refresh() }
                } else {
                    casual.clear()
                }
            }
            .onChange(of: scenePhase) { _, phase in
                if phase == .active { Task { await casual.refresh() } }
            }
            // Tracking ended (the time ran out, or a battery stop): the map has nothing left to show.
            .onChange(of: location.isTracking) { _, isTracking in
                if !isTracking { casual.isMapPresented = false }
            }
            // A tap on a crew-out alert ("DW: Mia has joined") opens the Go map, if the Go run is still going.
            .onReceive(NotificationCenter.default.publisher(for: .crewOutAlertTapped)) { _ in
                if location.isCasualTracking { casual.isMapPresented = true }
            }
    }
}

// MARK: - Map

/// The map while out casually: `TrackingMapScreen` fed with this person, their crew by name, and (only
/// when both have chosen to be seen) anonymous dots within 5 km. There is no session behind it, so no
/// invite; instead the rail has a watch link, an eye that opens "Who can see me" and the crew button. The
/// bottom-left chip is the dots of this person and their crew who are out, as on the session map: tap one to
/// follow them. Stopping is a tap on Stop, then "Stop tracking?".
///
/// A guest (joined a race without an account, .ai/plans/scan-and-run.md) sees only their race's dots (the server
/// sends no others), when their last position was sent, a share button for the race's watch link, and Stop: no
/// "Who can see me" or crew.
struct CasualMapScreen: View {
    var casual: CasualStore
    @Bindable var crew: CrewStore
    var location: LocationManager

    @Environment(\.scenePhase) private var scenePhase
    @State private var map = TrackingMapController()
    @State private var showWhoCanSeeMe = false
    @State private var showShare = false
    @State private var showRaceShare = false
    @State private var showPeople = false
    /// Who a touch and hold on a dot picked, showing the block or report choice; nil when none is up.
    @State private var blockCandidate: BlockOrReportTarget?
    /// Groups (see .ai/plans/go-and-groups.md): the "Your groups" sheet, and the clock for the chip's time left.
    @State private var showGroups = false
    @State private var now = Date()

    private static let pollInterval: Duration = .seconds(10)

    private var pins: [MapPin] {
        var result: [MapPin] = casual.people
            .filter { $0.isSelf != true }
            .map {
                MapPin(
                    id: $0.runnerName,
                    displayName: $0.displayName,
                    coordinate: CLLocationCoordinate2D(latitude: $0.latitude, longitude: $0.longitude),
                    heading: $0.heading,
                    isLocked: $0.inSession == true,
                    isFaint: $0.inGroup == true,
                    timestamp: positionTimestampParser.date(from: $0.timestamp),
                    ageAllowance: MapPinAge.allowance(timestamp: $0.timestamp, nextExpectedAt: $0.nextExpectedAt),
                    raceNumber: $0.raceNumber
                )
            }
        // This device's own position straight from CoreLocation, so the dot is current without waiting
        // for the server, as in the session map.
        let me = casual.people.first { $0.isSelf == true }
        if let coordinate = location.currentCoordinate
            ?? me.map({ CLLocationCoordinate2D(latitude: $0.latitude, longitude: $0.longitude) }) {
            // In a group shown by number, the group sees this person's number tag, so their own dot is drawn the same way.
            let myNumber = location.groupMemberships.first { $0.shownByChoice == .number }?.raceNumber
            result.append(MapPin(
                id: location.runnerName, coordinate: coordinate,
                heading: location.currentHeading ?? me?.heading, isSelf: true, raceNumber: myNumber))
        }
        return result
    }

    /// Anonymous: an index for an id, nothing that says who it is.
    private var nearby: [MapPin] {
        casual.nearby.enumerated().map { index, dot in
            MapPin(
                id: "\(index)",
                coordinate: CLLocationCoordinate2D(latitude: dot.latitude, longitude: dot.longitude),
                isLocked: dot.inSession == true,
                isInGroup: dot.inGroup == true)
        }
    }

    var body: some View {
        TrackingMapScreen(
            location: location,
            controller: map,
            pins: pins,
            nearby: nearby,
            routes: casual.routeLines,
            waypoints: casual.routeWaypoints,
            joinRange: ownedGroupJoinRange(for: location),
            otherJoinRanges: casual.groupJoinRanges,
            route: routeActions,
            messagePins: messagePinActions,
            // An organiser can drag the map and set their group's join location at the crosshair.
            crosshairActions: MapCrosshairAction.joinLocations(for: location),
            onStop: { casual.stop() },
            railTop: {
                if location.isGuest {
                    MapRailButton(symbol: "square.and.arrow.up", label: "Share a link to watch the race") {
                        showRaceShare = true
                    }
                } else {
                    MapRailButton(symbol: "square.and.arrow.up", label: "Share a link to watch me") {
                        showShare = true
                    }
                }
            },
            railMiddle: {
                // A guest has no crew or switches: only their race sees them.
                if !location.isGuest {
                    MapRailButton(symbol: "eye", label: "Who can see me") { showWhoCanSeeMe = true }
                    // The crew sheet, where crew can be added mid-run (the chip used to open it).
                    if crew.isAvailable {
                        MapRailButton(symbol: "person.2", label: "Crew") { crew.isFlowPresented = true }
                    }
                }
            },
            bottomLeading: {
                if location.isGuest {
                    LastSentChip(lastSent: location.lastSent)
                } else {
                    peopleChip
                }
            }
        )
        // Only while the app is visible: the tracking loop keeps sending this device's position
        // regardless, and nobody is looking at the map with the screen locked. The id restarts the task when
        // that changes; `scenePhase` read inside a running loop can stay at the value it started with.
        .task(id: scenePhase == .active) {
            guard scenePhase == .active else { return }
            while !Task.isCancelled {
                // Skipped on satellite, where the map is frozen and every request costs.
                if !location.isUltraConstrained { await casual.loadLive() }
                try? await Task.sleep(for: Self.pollInterval)
            }
        }
        .sheet(isPresented: $showWhoCanSeeMe) {
            WhoCanSeeMeSheet(casual: casual, me: location.runnerName, crew: crew.members,
                             groups: location.groupMemberships)
                .presentationDetents([.medium, .large])
        }
        .sheet(isPresented: $showShare) {
            ShareRunSheet(casual: casual)
                .presentationDetents([.large])
        }
        .sheet(isPresented: $showRaceShare) {
            ShareRaceSheet(race: location.groupMemberships.first, webBaseURL: location.webBaseURL)
                .presentationDetents([.medium, .large])
        }
        .sheet(isPresented: $showPeople) {
            MapPeopleSheet(
                title: "Out now",
                people: people,
                me: location.runnerName,
                followedId: map.followedId,
                pins: pins,
                onSelect: { person in
                    showPeople = false
                    map.follow(person.id)
                },
                onBlock: { person in
                    showPeople = false
                    blockCandidate = target(for: person.id)
                }
            )
            .presentationDetents([.medium, .large])
        }
        .blockOrReportDialog(
            target: $blockCandidate,
            place: "the Go map",
            blockMessage: { _ in
                "You won't see each other on the map again. They'll be removed from any group you share, and from your crew."
            },
            block: { person, userId in
                try await location.blockUser(userId: userId, displayName: person.name)
                // The server also ends any crew link and shared group, so reload both.
                await crew.refresh()
                await casual.loadLive()
            }
        )
        // The crew sheet lives here, not on `ContentView`, because the map is a full-screen cover. A
        // crew link opened during a run lands here too (`CrewStore` sets the same flag).
        .sheet(isPresented: $crew.isFlowPresented) {
            CrewFlowView(crew: crew, webBaseURL: location.webBaseURL)
                .presentationDetents([.large])
                .preferredColorScheme(location.appearanceMode.colorScheme)
        }
        .modifier(GoMapGroups(location: location, casual: casual, showGroups: $showGroups, now: $now))
    }

    /// Who will see a route added here, said before the file is chosen. A group gets it only from its organiser.
    private var routeAudience: String {
        let groups = location.groupMemberships
        if groups.contains(where: { $0.isOwner == true && $0.rule != .organiser }) {
            return "Everyone in the group sees this route."
        }
        // An Organiser only group hides its members from their crew too.
        let hidden = groups.contains { $0.isOwner != true && $0.rule == .organiser }
        if !location.isGuest && !crew.members.isEmpty && casual.visibleToCrew && !hidden {
            return "You and your crew see this route."
        }
        return "Only you see this route."
    }

    /// This person's own route, shown to their crew and to anyone with their watch link. The store
    /// reports failures in `routeError`; they're handed to the shell's alert instead.
    private var routeActions: RouteActions {
        RouteActions(
            audience: routeAudience,
            hasRoute: casual.hasOwnRoute,
            isUploading: casual.isUploadingRoute,
            removeMessage: location.isGuest
                ? "This removes your route."
                : "This removes your route for you, your crew and anyone watching your link.",
            upload: { data in
                guard await casual.setRoute(gpx: data) else { throw takeRouteError() }
            },
            remove: {
                await casual.removeRoute()
                if casual.routeError != nil { throw takeRouteError() }
            }
        )
    }

    /// Who will see a pin dropped now, and for how long. In a group it's the group's alone, so crew and watch
    /// links don't get it (see the server's SessionStore.MapPins.cs).
    private var pinAudience: String {
        let lasts = "It stays after you stop, until everyone has been stopped for 30 minutes."
        let groups = location.groupMemberships
        let crewSees = !location.isGuest && !crew.members.isEmpty && casual.visibleToCrew
        if let who = casual.pinGroup ?? (groups.count > 1 ? "your groups" : groups.first?.sessionName) {
            // The organiser's pins show to every member; a member's follow the group's rule.
            let group = groups.first { $0.sessionName == who }
            let rule: GroupRule = group?.isOwner == true ? .everyone : (group?.rule ?? .everyone)
            let audience: String = switch rule {
            case .everyone: "Only people in \(who) can see this pin."
            case .anon where crewSees: "Only you, the organiser and your crew in \(who) can see this pin."
            case .anon, .organiser: "Only you and the organiser of \(who) can see this pin."
            }
            return "\(audience)\n\(lasts)"
        }
        let who = crewSees ? "You and your crew (except any in a group)" : "You"
        return "\(who) can see this pin.\n\(lasts)\nAnyone with your watch link sees it until you stop."
    }

    /// Pins are dropped while out; theirs, their crew's and groups' show. The server keeps one until its
    /// owner, crew and groups have all been stopped for 30 minutes.
    /// Nil, so no pins are shown or dropped, without the "map-pins" feature.
    private var messagePinActions: MessagePinActions? {
        guard location.features.contains(mapPinsFeature) else { return nil }
        return MessagePinActions(
            pins: casual.pins,
            canDrop: location.isTracking,
            audience: pinAudience,
            drop: { coordinate, message in try await casual.dropPin(at: coordinate, message: message) },
            pinsLeft: casual.pinsLeft ?? MapPinAllowance.left(of: MapPinAllowance.go, after: casual.pins),
            delete: { pin in try await casual.deletePin(pin) },
            inGroup: casual.pinGroup != nil
        )
    }

    private func takeRouteError() -> MapActionError {
        let message = casual.routeError ?? "Couldn't update the route."
        casual.routeError = nil
        return MapActionError(message: message)
    }

    /// You first, then your crew who are out: named as on their pins, lettered from their initials. Anonymous nearby dots are
    /// never in it: they have no name.
    private var people: [MapPerson] {
        [MapPerson(id: location.runnerName)] + casual.people
            .filter { $0.isSelf != true }
            .map {
                MapPerson(id: $0.runnerName, dotLabel: $0.raceNumber ?? $0.displayName, isFaint: $0.inGroup == true,
                          isRaceNumber: $0.raceNumber != nil)
            }
    }

    /// Someone on the map by name, with their account if the server sent it.
    private func target(for name: String) -> BlockOrReportTarget {
        BlockOrReportTarget(name: name, userId: casual.people.first { $0.runnerName == name && $0.isSelf != true }?.userId)
    }

    /// The same dot chip as the session map: tap to follow, hold to block or report.
    private var peopleChip: some View {
        MapPeopleChip(
            people: people,
            me: location.runnerName,
            pins: pins,
            controller: map,
            countLabel: "You and " + (people.count == 2 ? "1 crew member" : "\(people.count - 1) crew") + " out",
            onHold: { blockCandidate = target(for: $0.id) },
            onShowAll: { showPeople = true }
        )
    }
}

// MARK: - Map pieces

/// A guest's share button (.ai/plans/scan-and-run.md): the race's watch link, for family. It shows the whole race,
/// and opens on this entrant's number (`follow`, for the web page to pick up). A race's join code can't watch, so the
/// link uses its watch code; any other group is watched by its invite code.
struct ShareRaceSheet: View {
    let race: SessionMembership?
    let webBaseURL: URL
    @Environment(\.openURL) private var openURL

    /// The watch link, with `?follow=214` when the entrant has a number.
    static func watchURL(race: SessionMembership, base: URL) -> URL {
        let url = InviteLink.watchURL(base: base, code: race.watchCode ?? race.inviteCode)
        guard let number = race.raceNumber, !number.isEmpty,
              var parts = URLComponents(url: url, resolvingAgainstBaseURL: false) else { return url }
        parts.queryItems = [URLQueryItem(name: "follow", value: number)]
        return parts.url ?? url
    }

    var body: some View {
        ScrollView {
            VStack(alignment: .leading, spacing: 16) {
                Text("Share the race")
                    .font(.app(.largeTitle, weight: .bold))
                if let race {
                    let url = Self.watchURL(race: race, base: webBaseURL)
                    Text(explanation(race))
                        .font(.app(.subheadline))
                        .foregroundStyle(.secondary)
                        .fixedSize(horizontal: false, vertical: true)
                    ShareLink(item: url, message: Text(message(race))) {
                        Text("Share link")
                            .font(.app(.headline))
                            .frame(maxWidth: .infinity)
                    }
                    .buttonStyle(.borderedProminent)
                    .tint(goGreen)
                    .controlSize(.large)
                    Button { openURL(url) } label: {
                        Text("Open in browser").frame(maxWidth: .infinity)
                    }
                    .buttonStyle(.bordered)
                    .controlSize(.large)
                    Button { UIPasteboard.general.string = url.absoluteString } label: {
                        Text("Copy link").frame(maxWidth: .infinity)
                    }
                    .buttonStyle(.bordered)
                    .controlSize(.large)
                } else {
                    Text("You're not in a race right now.")
                        .font(.app(.subheadline))
                        .foregroundStyle(.secondary)
                }
            }
            .padding(24)
        }
        .sheetCloseButton()
    }

    private func explanation(_ race: SessionMembership) -> String {
        let you = race.raceNumber.map { " You're number \($0)." } ?? ""
        return "Send this to family and friends. It shows the whole of \(race.sessionName) live on a web map, every "
            + "runner, not only you.\(you) No app and no account needed."
    }

    private func message(_ race: SessionMembership) -> String {
        let number = race.raceNumber.map { " I'm number \($0)." } ?? ""
        return "Follow \(race.sessionName) live.\(number) This link shows the whole race."
    }
}

/// A guest's chip on the Go map: when their last position reached the server.
struct LastSentChip: View {
    let lastSent: Date?

    var body: some View {
        // A fixed start: `.periodic(from: .now, …)` would restart every time the map redraws (each second), and never
        // tick (see TrackingMapScreen's timelineStart).
        TimelineView(.periodic(from: Date(timeIntervalSinceReferenceDate: 0), by: 5)) { context in
            Label(text(now: context.date), systemImage: "dot.radiowaves.up.forward")
                .font(.app(size: 13.5, weight: .semibold))
                .foregroundStyle(.black)
                .padding(.horizontal, 12)
                .frame(height: 40)
                .background(Color.white.opacity(0.92), in: Capsule())
                .shadow(color: .black.opacity(0.18), radius: 2, y: 1)
        }
    }

    private func text(now: Date) -> String {
        guard let lastSent else { return "Not sent yet" }
        let seconds = max(0, Int(now.timeIntervalSince(lastSent)))
        if seconds < 10 { return "Sent just now" }
        if seconds < 60 { return "Sent \(seconds) s ago" }
        return "Sent \(seconds / 60) min ago"
    }
}

/// "Share your run": a secret link to a web map of just this person, for someone with no app or account.
/// It can be sent through the share sheet, opened in the browser, or copied. The person picks how long it works: this
/// run, or a trip link for a number of days (see `TripLink`). "Turn off links" ends them all sooner.
struct ShareRunSheet: View {
    var casual: CasualStore
    @Environment(\.openURL) private var openURL
    @Environment(\.dismiss) private var dismiss
    @State private var length: WatchLinkLength
    /// With a trip link on, the sheet opens on it and the choice is that or this run.
    @State private var showsTripLink: Bool
    @State private var confirmingTurnOff = false

    init(casual: CasualStore, length: WatchLinkLength = .run) {
        self.casual = casual
        _length = State(initialValue: length)
        _showsTripLink = State(initialValue: casual.activeSavedTripLink != nil)
    }

    private var savedTrip: SavedTripLink? { casual.activeSavedTripLink }
    /// Whether the sheet is on a link to this run, which is made as soon as it's shown.
    private var isRunLink: Bool { savedTrip != nil ? !showsTripLink : length == .run }

    var body: some View {
        ScrollView {
            VStack(alignment: .leading, spacing: 16) {
                Text("Share your run")
                    .font(.app(.largeTitle, weight: .bold))
                Text("Send this link to someone who isn't in the app. They watch your position on a web map. No app and no account.")
                    .font(.app(.subheadline))
                    .foregroundStyle(.secondary)

                if casual.hasTripLinks || savedTrip != nil {
                    lengthPicker
                }

                if isRunLink {
                    runLink
                } else if let savedTrip {
                    linkButtons(savedTrip.url, message: "Watch my trip on Dot Watcher")
                    tripPoints(until: savedTrip.expiresAt)
                } else {
                    newTripLink
                }

                point("Shows only you", "Not your crew, and not anyone nearby.")

                if savedTrip == nil, let until = casual.tripLinkUntil {
                    point("A trip link is already on",
                          "It was made on another phone and works until \(WatchLinkLength.endText(until)). Only that phone can show it again, but you can turn it off here.")
                }

                if let error = casual.turnOffError {
                    Text(error).font(.app(.subheadline, weight: .semibold)).foregroundStyle(.red)
                }
                if casual.watchLink != nil || casual.tripLinkUntil != nil {
                    Button(role: .destructive) {
                        if casual.tripLinkUntil != nil { confirmingTurnOff = true } else { turnOff() }
                    } label: {
                        Text("Turn off links").frame(maxWidth: .infinity)
                    }
                    .disabled(casual.isTurningOffLinks)
                    .turnOffLinksDialog(isPresented: $confirmingTurnOff, onTurnOff: turnOff)
                }
            }
            .padding(24)
        }
        .sheetCloseButton()
        .task(id: isRunLink) {
            if isRunLink { await casual.makeWatchLink() }
        }
        .task {
            casual.clearLinkErrors()
            await casual.loadTripLinks()
        }
        // One just made shows at once, in place of the button that made it.
        .onChange(of: savedTrip?.id) { _, id in showsTripLink = id != nil }
    }

    private func turnOff() {
        Task { if await casual.turnOffWatchLinks() { dismiss() } }
    }

    @ViewBuilder
    private var lengthPicker: some View {
        if savedTrip != nil {
            Picker("Which link", selection: $showsTripLink) {
                Text("Trip link").tag(true)
                Text("This run").tag(false)
            }
            .pickerStyle(.segmented)
        } else {
            Picker("Link works for", selection: $length) {
                ForEach(WatchLinkLength.allCases) { Text($0.label).tag($0) }
            }
            .pickerStyle(.segmented)
            .disabled(casual.isMakingTripLink)
        }
    }

    @ViewBuilder
    private var runLink: some View {
        if let url = casual.watchLink {
            linkButtons(url, message: "Watch my run on Dot Watcher")
        } else if let error = casual.watchLinkError {
            Text(error).font(.app(.subheadline, weight: .semibold)).foregroundStyle(.red)
            Button { Task { await casual.makeWatchLink() } } label: {
                Text("Try again").frame(maxWidth: .infinity)
            }
            .buttonStyle(.bordered)
            .controlSize(.large)
        } else {
            ProgressView().frame(maxWidth: .infinity)
        }
        point("Works until you stop", "The link goes dead when your run ends. A new run gets a new link.")
    }

    /// Before a trip link is made: what it does, then the button. Looking at the choices makes nothing.
    @ViewBuilder
    private var newTripLink: some View {
        tripPoints(until: Date().addingTimeInterval(TimeInterval(length.rawValue) * 24 * 3600))
        if let error = casual.tripLinkError {
            Text(error).font(.app(.subheadline, weight: .semibold)).foregroundStyle(.red)
        }
        Button { Task { await casual.makeTripLink(length) } } label: {
            Group {
                if casual.isMakingTripLink { ProgressView() } else { Text("Make link").font(.app(.headline)) }
            }
            .frame(maxWidth: .infinity)
        }
        .buttonStyle(.borderedProminent)
        .tint(goGreen)
        .controlSize(.large)
        .disabled(casual.isMakingTripLink)
    }

    @ViewBuilder
    private func tripPoints(until: Date) -> some View {
        point("Works until \(WatchLinkLength.endText(until))",
              "Anyone with this link sees you whenever you're out on Go until then, on every run.")
        point("Nothing between runs", "When you stop, your dot goes and they see that you're not out.")
    }

    @ViewBuilder
    private func linkButtons(_ url: URL, message: String) -> some View {
        Text(url.absoluteString)
            .font(.system(.subheadline, design: .monospaced))
            .textSelection(.enabled)
        ShareLink(item: url, message: Text(message)) {
            Text("Share link")
                .font(.app(.headline))
                .frame(maxWidth: .infinity)
        }
        .buttonStyle(.borderedProminent)
        .tint(goGreen)
        .controlSize(.large)
        Button { openURL(url) } label: {
            Text("Open in browser").frame(maxWidth: .infinity)
        }
        .buttonStyle(.bordered)
        .controlSize(.large)
        Button { UIPasteboard.general.string = url.absoluteString } label: {
            Text("Copy link").frame(maxWidth: .infinity)
        }
        .buttonStyle(.bordered)
        .controlSize(.large)
    }

    private func point(_ title: String, _ body: String) -> some View {
        VStack(alignment: .leading, spacing: 2) {
            Text(title).font(.app(.headline))
            Text(body).font(.app(.subheadline)).foregroundStyle(.secondary)
                .fixedSize(horizontal: false, vertical: true)
        }
    }
}

/// Opened by tapping the countdown: add time to the current auto-stop, or stop now.
struct ExtendSheet: View {
    let onExtend: (TimeInterval) -> Void
    let onStopNow: () -> Void
    var location: LocationManager

    private static let options: [(String, TimeInterval)] = [
        ("+30 min", 30 * 60), ("+1 hr", 60 * 60), ("+2 hr", 2 * 60 * 60),
    ]

    var body: some View {
        VStack(alignment: .leading, spacing: 14) {
            TimelineView(.periodic(from: .now, by: 1)) { context in
                let remaining = max(0, (location.trackingExpiresAt ?? context.date).timeIntervalSince(context.date))
                Text(remaining >= 3600
                     ? "Auto-stops in \(Int(remaining / 3600)) hr \(Int(remaining / 60) % 60) min"
                     : "Auto-stops in \(Int((remaining + 59) / 60)) min")
                    .font(.app(.headline))
            }
            HStack(spacing: 8) {
                ForEach(Self.options, id: \.0) { option in
                    Button { onExtend(option.1) } label: {
                        Text(option.0).frame(maxWidth: .infinity)
                    }
                    .buttonStyle(.bordered)
                    .controlSize(.large)
                }
            }
            Button(action: onStopNow) {
                Text("Stop now").font(.app(.body, weight: .bold)).frame(maxWidth: .infinity)
            }
            .buttonStyle(.borderedProminent)
            .tint(stopRed)
            .controlSize(.large)
        }
        .padding(24)
        .sheetCloseButton()
    }
}

/// What the Go map adds for groups: "‹ Home" (to the start screen with tracking carrying on, to join a group
/// while out), the group chip under the timer, and the "Your groups" sheet. A modifier of its own so the map's
/// long chain of sheets stays within the type-checker's budget.
private struct GoMapGroups: ViewModifier {
    var location: LocationManager
    var casual: CasualStore
    @Binding var showGroups: Bool
    @Binding var now: Date

    func body(content: Content) -> some View {
        Group {
            content
                .overlay(alignment: .topLeading) {
                    GoMapGroupBar(
                        groups: location.groupMemberships,
                        now: now,
                        onHome: { casual.isMapPresented = false },
                        onOpenGroups: { showGroups = true }
                    )
                    // Below the timer pill, in the map's top-left corner.
                    .padding(.leading, 14)
                    .padding(.top, 78)
                }
                .sheet(isPresented: $showGroups) {
                    GroupsOnMapSheet(location: location, now: now)
                        .presentationDetents([.medium, .large])
                        .preferredColorScheme(location.appearanceMode.colorScheme)
                }
                .task {
                    // The list changes rarely (join, leave, end): fetch it as the map opens, then tick the clock.
                    await location.loadSessions()
                    while !Task.isCancelled {
                        now = Date()
                        try? await Task.sleep(for: .seconds(60))
                    }
                }
        }
    }
}
