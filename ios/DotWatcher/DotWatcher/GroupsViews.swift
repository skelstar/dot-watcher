import SwiftUI

// Groups (see .ai/plans/go-and-groups.md, step 2; mock-ups .ai/mockups/go-and-groups-join.html and
// go-and-groups-before-go.html). Joining a nearby session doesn't
// start tracking in it: you join (before Go, or while out), and everyone in the group sees you by name on the
// Go map while you're out (the server does that).

/// The small line at the top of the start screen's group sign: "GROUP JOINED" for one group someone else organised
/// (.ai/plans/scan-and-run.md), "GROUP" for your own, or how many.
func groupSignHeader(count: Int, joined: Bool = false) -> String {
    count > 1 ? "\(count) GROUPS" : joined ? "GROUP JOINED" : "GROUP"
}

/// The line under a group's name on the group sign: whose it is ("Yours", "Kiri's", or "Joined" when an older
/// server doesn't name the organiser), the joiner's number in a group shown by number, and when it ends
/// ("Kiri's · Number 214 · ends 18:00"). No time when the server didn't say.
func groupSignLine(group: SessionMembership, now: Date = Date()) -> String {
    let organiser = group.ownerDisplayName?.trimmingCharacters(in: .whitespaces) ?? ""
    var line = group.isOwner == true ? "Yours" : organiser.isEmpty ? "Joined" : "\(organiser)'s"
    if let number = group.raceNumber, !number.isEmpty { line += " · Number \(number)" }
    if let ends = groupEndWords(endsAtISO: group.endsAt, now: now) { line += " · ends \(ends)" }
    return line
}

/// When a group ends, for "until it ends, …": the clock time if that's today, else the day too ("Sun 18:00").
/// Nil when the server didn't say or it has already ended.
func groupEndWords(endsAtISO: String?, now: Date, calendar: Calendar = .current) -> String? {
    guard let iso = endsAtISO, let ends = GroupTime.parse(iso), ends > now else { return nil }
    let formatter = DateFormatter()
    formatter.timeZone = calendar.timeZone
    formatter.dateFormat = calendar.isDate(ends, inSameDayAs: now) ? "H:mm" : "EEE H:mm"
    return formatter.string(from: ends)
}

/// A group's entry code: the organiser gives it to entrants so someone passing by can't join a race.
enum EntryCode {
    static let minLength = 4
    static let maxLength = 8

    private static func isAllowed(_ c: Character) -> Bool {
        ("A"..."Z").contains(c) || ("a"..."z").contains(c) || ("0"..."9").contains(c)
    }

    /// What someone types, cleaned the way the server reads it: letters and digits only, upper case, at most 8.
    static func clean(_ typed: String) -> String {
        String(typed.filter(isAllowed).uppercased().prefix(maxLength))
    }

    /// Whether the server accepts `code`: 4-8 letters A-Z or digits, any case.
    static func isValid(_ code: String) -> Bool {
        (minLength...maxLength).contains(code.count) && code.allSatisfy(isAllowed)
    }
}

/// When a group ends, worded for the person: the local clock time and how long is left.
struct GroupTime: Equatable {
    /// e.g. "12:00", in the phone's time zone.
    let endsAt: String
    /// e.g. "2 h 48 m left", "35 m left", or "Ending now" in the last minute.
    let left: String

    /// Nil when `endsAtISO` (the server's `endsAt`) is missing or unreadable (an older server), or the group
    /// has already ended, so the caller simply shows nothing.
    init?(endsAtISO: String?, now: Date, timeZone: TimeZone = .current) {
        guard let iso = endsAtISO, let ends = Self.parse(iso), ends > now else { return nil }
        let formatter = DateFormatter()
        formatter.dateFormat = "H:mm"
        formatter.timeZone = timeZone
        endsAt = formatter.string(from: ends)
        let minutes = Int(ends.timeIntervalSince(now) / 60)
        switch minutes {
        case ..<1: left = "Ending now"
        case ..<60: left = "\(minutes) m left"
        default: left = minutes % 60 == 0 ? "\(minutes / 60) h left" : "\(minutes / 60) h \(minutes % 60) m left"
        }
    }

    /// The server writes times like "2026-11-24T23:00:00.0000000+00:00". `ISO8601DateFormatter` won't read
    /// seven fractional digits, and the end time doesn't need them, so they are dropped first.
    static func parse(_ iso: String) -> Date? {
        let trimmed = iso.replacingOccurrences(of: #"\.\d+"#, with: "", options: .regularExpression)
        return ISO8601DateFormatter().date(from: trimmed)
    }
}

// MARK: - Start screen

/// The group sign above Go (option D in the "Group button on the start screen" mock-up): every group the person
/// is in, one row each with a gear, in the palette's accent colours. A row opens that group's `GroupSheet`, which
/// holds what the big group cards used to: the organiser's controls, or Leave.
struct GroupSign: View {
    let groups: [SessionMembership]
    let onOpen: (SessionMembership) -> Void

    var body: some View {
        let colors = SignColors.current
        VStack(alignment: .leading, spacing: 0) {
            Text(groupSignHeader(count: groups.count, joined: groups.count == 1 && groups[0].isOwner != true))
                .font(SignFont.font(size: 11))
                .tracking(1)
                .padding(.horizontal, 16)
                .padding(.top, 10)
                .padding(.bottom, 2)
                .accessibilityAddTraits(.isHeader)
            ForEach(Array(groups.enumerated()), id: \.element.id) { index, group in
                if index > 0 {
                    colors.accentInk.opacity(0.25)
                        .frame(height: 2)
                        .padding(.horizontal, 16)
                }
                Button { onOpen(group) } label: {
                    row(group, ink: colors.accentInk)
                }
                .buttonStyle(.signTile(SignColors.current.accentInk))
                .accessibilityElement(children: .ignore)
                .accessibilityLabel("\(group.sessionName). \(groupSignLine(group: group))")
                .accessibilityHint("Opens the group's settings")
                .accessibilityAddTraits(.isButton)
            }
        }
        .padding(.bottom, 6)
        .frame(maxWidth: .infinity, alignment: .leading)
        .background(colors.accent)
        .signEdge(colors.edge(for: .accent))
        .foregroundStyle(colors.accentInk)
    }

    private func row(_ group: SessionMembership, ink: Color) -> some View {
        HStack(spacing: 12) {
            VStack(alignment: .leading, spacing: 2) {
                Text(group.sessionName)
                    .font(SignFont.font(size: 20))
                    .lineLimit(1)
                    .truncationMode(.tail)
                Text(groupSignLine(group: group))
                    .font(SignFont.font(size: 12))
            }
            .frame(maxWidth: .infinity, alignment: .leading)
            // About the size of the Join and Create icons; no frame, since the whole row is the button.
            Image(systemName: "gearshape.fill")
                .resizable()
                .scaledToFit()
                .frame(width: 36, height: 36)
        }
        .padding(.leading, 16)
        .padding(.trailing, 14)
        .padding(.vertical, 6)
        .contentShape(Rectangle())
    }
}

/// The group sign at 6x1, 4x2 and 2x2 (.ai/mockups/tile-library.html, Group sign): the one group's name, or how many
/// there are. One group opens its sheet, several open the list. With no groups it's edit mode's sample.
struct GroupTile: View {
    let groups: [SessionMembership]
    let span: TileSpan
    let onOpen: (SessionMembership) -> Void
    let onOpenList: () -> Void

    private var isOne: Bool { groups.count == 1 }
    private var title: String {
        groups.isEmpty ? "Your groups" : isOne ? groups[0].sessionName : "\(groups.count) groups"
    }

    var body: some View {
        let colors = SignColors.current
        Button {
            if isOne { onOpen(groups[0]) } else { onOpenList() }
        } label: {
            VStack(spacing: 0) {
                Group {
                    if span.h == 1 { row } else if span.w < 4 { square } else { wide }
                }
                .frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .leading)
            }
            .background(colors.accent)
            .signEdge(colors.edge(for: .accent))
            .foregroundStyle(colors.accentInk)
            .contentShape(Rectangle())
        }
        .buttonStyle(.signTile(SignColors.current.accentInk))
        .accessibilityElement(children: .ignore)
        .accessibilityLabel(isOne ? "Group. \(title)" : "You're in \(title)")
        .accessibilityHint(isOne ? "Opens the group's settings" : "Opens the list of your groups")
        .accessibilityAddTraits(.isButton)
    }

    private var row: some View {
        HStack(spacing: 12) {
            icon(20)
            line(18)
            Image(systemName: isOne ? "gearshape.fill" : "chevron.right")
                .font(.system(size: isOne ? 20 : 15, weight: .semibold))
        }
        .padding(.horizontal, 14)
    }

    private var wide: some View {
        HStack(spacing: 12) {
            VStack(alignment: .leading, spacing: 4) {
                Text(isOne ? "GROUP" : "YOUR GROUPS")
                    .font(SignFont.font(size: 11))
                    .tracking(1)
                    .lineLimit(1)
                    .minimumScaleFactor(0.6)
                line(20)
            }
            if isOne { Image(systemName: "gearshape.fill").font(.system(size: 30)) } else { icon(30) }
        }
        .padding(.horizontal, 16)
    }

    private var square: some View {
        VStack(alignment: .leading, spacing: 4) {
            icon(26)
                .frame(maxWidth: .infinity, alignment: .trailing)
            Spacer(minLength: 0)
            Text(title)
                .font(SignFont.font(size: 16))
                .lineLimit(2)
                .minimumScaleFactor(0.7)
        }
        .padding(10)
    }

    private func line(_ size: CGFloat) -> some View {
        Text(title)
            .font(SignFont.font(size: size))
            .lineLimit(1)
            .minimumScaleFactor(0.7)
            .truncationMode(.tail)
            .frame(maxWidth: .infinity, alignment: .leading)
    }

    private func icon(_ size: CGFloat) -> some View {
        Image(systemName: "person.2.fill").font(.system(size: size))
    }
}

/// One group, opened from its row on the group sign: the organiser's controls on their own group, Leave on
/// anyone else's. Follows the live membership, so it closes when the group ends or the person leaves.
struct GroupSheet: View {
    var location: LocationManager
    let sessionId: String
    let isOut: Bool
    let now: Date
    @Environment(\.dismiss) private var dismiss
    @State private var errorText: String?

    private var group: SessionMembership? {
        location.groupMemberships.first { $0.sessionId == sessionId }
    }

    var body: some View {
        Group {
            if let group, group.isOwner == true {
                OrganiserGroupForm(location: location, group: group, now: now) { dismiss() }
            } else {
                memberView
            }
        }
        .onChange(of: group == nil) { _, gone in
            if gone { dismiss() }
        }
    }

    private var memberView: some View {
        ScrollView {
            VStack(alignment: .leading, spacing: 12) {
                HStack {
                    Spacer()
                    Button("Done") { dismiss() }
                        .font(.headline)
                }
                if let group {
                    GroupInCard(group: group, isOut: isOut, now: now, onLeave: {
                        Task { await leave() }
                    }, organiser: location)
                } else {
                    Text("You're not in this group any more.")
                }
                if let errorText {
                    Text(errorText)
                        .font(.subheadline.weight(.semibold))
                        .foregroundStyle(.red)
                }
            }
            .padding(24)
        }
    }

    private func leave() async {
        do {
            try await location.leaveGroup(sessionId: sessionId)
            errorText = nil
        } catch {
            errorText = "Couldn't leave the group. Check your connection and try again."
        }
    }
}

/// The organiser's own group, opened from the group tile (mock-up .ai/mockups/group-sheet-tidy.html): the name and
/// when it ends, then a section each for who can join, who sees who and notifications, and End group on its own at
/// the bottom. Holds what `GroupInCard`'s organiser controls do, grouped; "Your groups" on the Go map still uses the
/// card.
struct OrganiserGroupForm: View {
    var location: LocationManager
    let group: SessionMembership
    let now: Date
    let onDone: () -> Void
    /// A nearby group's entry code; nil when there's none (or before it has loaded, see `codeLoaded`).
    @State private var entryCode: String?
    @State private var codeLoaded = false
    @State private var showPicker = false
    @State private var confirmEnd = false
    @State private var message: String?
    @State private var isBusy = false

    private var isNearby: Bool { group.nearby == true }

    var body: some View {
        NavigationStack {
            Form {
                Section {
                    heading
                        .listRowBackground(Color.clear)
                        .listRowInsets(EdgeInsets(top: 0, leading: 4, bottom: 4, trailing: 4))
                }
                Section {
                    if isNearby { nearbyRows }
                    inviteCodeRow
                    // A group shown by number is a race, set up by an admin: guests are already in or out of it.
                    if group.shownByChoice != .number {
                        AllowGuestsToggle(location: location, sessionId: group.sessionId)
                    }
                    if let message {
                        Text(message)
                            .font(.app(.subheadline, weight: .semibold))
                            .fixedSize(horizontal: false, vertical: true)
                    }
                } header: {
                    Text("Who can join")
                } footer: {
                    Text(joinFooter)
                }
                Section("Who sees who") {
                    GroupRuleRow(group: group, organiser: location, inForm: true)
                }
                Section("Notifications") {
                    AlertOnJoinToggle(location: location, sessionId: group.sessionId, label: "When someone joins")
                }
                Section {
                    Button(role: .destructive) { confirmEnd = true } label: {
                        Text("End group")
                            .font(.app(.body, weight: .semibold))
                            .frame(maxWidth: .infinity)
                    }
                    .disabled(isBusy)
                }
            }
            .toolbar {
                ToolbarItem(placement: .confirmationAction) {
                    Button("Done", action: onDone)
                }
            }
        }
        .sheet(isPresented: $showPicker) {
            JoinLocationPickerSheet(location: location, group: group) { message = "Join location set on the map" }
                .presentationDetents([.large])
                .preferredColorScheme(location.appearanceMode.colorScheme)
        }
        .task(id: group.sessionId) {
            guard isNearby else { codeLoaded = true; return }
            entryCode = try? await location.entryCode(sessionId: group.sessionId)
            codeLoaded = true
        }
        .confirmationDialog("End \(group.sessionName)?", isPresented: $confirmEnd, titleVisibility: .visible) {
            Button("End group", role: .destructive) {
                Task { await end() }
            }
            Button("Keep it", role: .cancel) {}
        } message: {
            Text("It ends for everyone and nobody new can join. Anyone out keeps tracking.")
        }
    }

    /// The name, and one line for when it ends.
    private var heading: some View {
        VStack(alignment: .leading, spacing: 2) {
            Text(group.sessionName)
                .font(.app(.title2, weight: .bold))
                .accessibilityAddTraits(.isHeader)
            if let time = GroupTime(endsAtISO: group.endsAt, now: now) {
                Text("\(Text("Ends \(time.endsAt)").fontWeight(.semibold)) · \(time.left)")
                    .font(.app(.subheadline))
            }
        }
    }

    /// The map of the join area with the two ways to move it, the area's size, and the entry code.
    @ViewBuilder
    private var nearbyRows: some View {
        VStack(spacing: 10) {
            if let center = location.nearbyMeetingPoints[group.sessionId] {
                NearbyRangePreview(center: center, radiusMeters: GroupAreaSection.radius(location: location, group: group))
            }
            HStack {
                Button("Use my location") {
                    Task {
                        isBusy = true
                        message = await location.pingGroup(sessionId: group.sessionId)
                        isBusy = false
                    }
                }
                .frame(maxWidth: .infinity)
                Divider()
                Button("Choose on map") { showPicker = true }
                    .frame(maxWidth: .infinity)
            }
            // Two buttons in one row: borderless, so each takes only its own taps.
            .buttonStyle(.borderless)
            .font(.app(.body, weight: .semibold))
            .disabled(isBusy)
        }
        .padding(.vertical, 4)
        GroupAreaSection(location: location, group: group, showsMap: false)
        NavigationLink {
            ScrollView {
                EntryCodeSection(location: location, sessionId: group.sessionId, onChanged: { entryCode = $0 })
                    .padding(20)
            }
            .navigationBarTitleDisplayMode(.inline)
        } label: {
            LabeledContent("Entry code") {
                if !codeLoaded {
                    ProgressView()
                } else if let entryCode {
                    Text(entryCode)
                        .font(.system(.body, design: .monospaced).weight(.bold))
                        .kerning(2)
                } else {
                    Text("Off")
                }
            }
        }
    }

    /// The invite code, which anyone can join with from anywhere, and Share.
    @ViewBuilder
    private var inviteCodeRow: some View {
        if !group.inviteCode.isEmpty {
            LabeledContent("Invite code") {
                HStack(spacing: 10) {
                    Text(group.inviteCode)
                        .font(.system(.body, design: .monospaced).weight(.bold))
                        .kerning(2)
                        .foregroundStyle(.primary)
                        .textSelection(.enabled)
                    ShareLink(item: InviteLink.shareMessage(
                        base: location.webBaseURL, code: group.inviteCode, watchCode: group.watchCode)) {
                        Text("Share")
                            .font(.app(.subheadline, weight: .semibold))
                    }
                    .buttonStyle(.borderedProminent)
                    .controlSize(.small)
                }
            }
        }
    }

    private var joinFooter: String {
        guard isNearby else { return "Only people with the invite code can join." }
        let code = entryCode == nil ? "" : " and need the entry code"
        return "People in the yellow area see \(group.sessionName) on their start screen\(code). "
            + "Anyone with the invite code can join from anywhere."
    }

    private func end() async {
        isBusy = true
        defer { isBusy = false }
        do {
            try await location.endSession(sessionId: group.sessionId)
        } catch {
            message = error.localizedDescription
        }
    }
}

/// One group the person is in, on the start screen and in "Your groups". `isOut` is whether they're on a Go
/// run right now: out, the group can see them; not out, nobody can yet.
///
/// For a group the person organised (`group.isOwner`, with `organiser` set) the card carries the organiser's
/// controls, since a group has no session map: Ping here, Choose on map (a join location somewhere else), the
/// entry code, and End group in place of Leave.
struct GroupInCard: View {
    let group: SessionMembership
    let isOut: Bool
    let now: Date
    let onLeave: () -> Void
    /// Enables the organiser's controls on their own group; nil shows Leave only.
    var organiser: LocationManager? = nil
    @State private var confirmLeave = false
    @State private var confirmEnd = false
    @State private var showCode = false
    @State private var showPicker = false
    /// A nearby group's entry code, loaded for the dashed code box; nil while loading or when there's none.
    @State private var entryCode: String?
    @State private var message: String?
    @State private var isBusy = false

    private var isOrganiser: Bool { organiser != nil && group.isOwner == true }

    /// The code joiners need, shown in the dashed box (mock-up `.ai/mockups/go-and-groups-join.html`): a
    /// nearby group's entry code when one is set, otherwise a private group's invite code.
    private var shownCode: (label: String, code: String)? {
        if group.nearby == true {
            return entryCode.map { ("Entry code", $0) }
        }
        return group.inviteCode.isEmpty ? nil : ("Invite code", group.inviteCode)
    }

    var body: some View {
        VStack(alignment: .leading, spacing: 4) {
            Text(eyebrow)
                .font(.caption.weight(.semibold))
                .foregroundStyle(.secondary)
            Text(group.sessionName)
                .font(.title3.bold())
            Text(summary)
                .font(.subheadline)
                .fixedSize(horizontal: false, vertical: true)
            GroupRuleRow(group: group, organiser: isOrganiser ? organiser : nil)
                .padding(.top, 4)
            if isOrganiser, let organiser {
                organiserControls(organiser)
            } else {
                // A standard bordered button (tinted red by the destructive role), so it reads as a button.
                Button("Leave group", role: .destructive) { confirmLeave = true }
                    .font(.subheadline.weight(.semibold))
                    .buttonStyle(.bordered)
                    .padding(.top, 6)
            }
        }
        .frame(maxWidth: .infinity, alignment: .leading)
        .padding(14)
        .overlay(RoundedRectangle(cornerRadius: 12).stroke(Color.secondary.opacity(0.6), lineWidth: 2))
        .confirmationDialog("Leave \(group.sessionName)?", isPresented: $confirmLeave, titleVisibility: .visible) {
            Button("Leave", role: .destructive, action: onLeave)
            Button("Stay in", role: .cancel) {}
        } message: {
            Text("The group stops seeing you by name. Your crew still can.")
        }
        .confirmationDialog("End \(group.sessionName)?", isPresented: $confirmEnd, titleVisibility: .visible) {
            Button("End group", role: .destructive) {
                Task { await end() }
            }
            Button("Keep it", role: .cancel) {}
        } message: {
            Text("It ends for everyone and nobody new can join. Anyone out keeps tracking.")
        }
    }

    private var eyebrow: String {
        let label = isOrganiser ? "YOUR GROUP" : "YOU'RE IN"
        guard let time = GroupTime(endsAtISO: group.endsAt, now: now) else { return label }
        return "\(label) · ENDS \(time.endsAt) · \(time.left.uppercased())"
    }

    private var summary: String {
        if isOrganiser {
            return group.nearby == true
                ? "People near your join location see it on their start screen. You don't need to be out."
                : "Only people with the invite code can join."
        }
        guard isOut else { return "Not out yet. Nobody in the group can see you until you press Go." }
        let owner = group.ownerDisplayName ?? "the organiser"
        return switch group.rule {
        case .everyone: "You're out, so everyone in the group can see you by name."
        case .anon: "You're out, so everyone in the group sees your dot, but not your name."
        case .organiser: "You're out. Only \(owner) sees you; nobody else in the group does."
        }
    }

    @ViewBuilder
    private func organiserControls(_ location: LocationManager) -> some View {
        if let shownCode {
            codeBox(label: shownCode.label, code: shownCode.code)
        }
        // Where people join (Ping here, or a point chosen on the map), then the code; End group comes last.
        if group.nearby == true {
            HStack(spacing: 16) {
                Button("Ping here") {
                    Task {
                        isBusy = true
                        message = await location.pingGroup(sessionId: group.sessionId)
                        isBusy = false
                    }
                }
                .disabled(isBusy)
                Button("Choose on map") { showPicker = true }
                    .disabled(isBusy)
            }
            .font(.subheadline.weight(.semibold))
            .padding(.top, 4)
        }
        HStack(spacing: 16) {
            // With a code set, the box above carries Change; this is only for adding one.
            if group.nearby == true, entryCode == nil {
                Button(showCode ? "Hide code" : "Entry code") { showCode.toggle() }
            }
        }
        .font(.subheadline.weight(.semibold))
        .padding(.top, group.nearby == true ? 0 : 4)
        .sheet(isPresented: $showPicker) {
            JoinLocationPickerSheet(location: location, group: group) { message = "Join location set on the map" }
                .presentationDetents([.large])
                .preferredColorScheme(location.appearanceMode.colorScheme)
        }
        .task(id: group.sessionId) {
            guard group.nearby == true else { return }
            entryCode = try? await location.entryCode(sessionId: group.sessionId)
        }
        // A group shown by number is a race, set up by an admin: guests are already in or out of it.
        if group.shownByChoice != .number {
            AllowGuestsToggle(location: location, sessionId: group.sessionId)
                .padding(.top, 6)
        }
        AlertOnJoinToggle(location: location, sessionId: group.sessionId)
            .padding(.top, 6)
        if showCode {
            EntryCodeSection(location: location, sessionId: group.sessionId, onChanged: { entryCode = $0 })
                .padding(.top, 6)
        }
        if let message {
            Text(message)
                .font(.subheadline.weight(.semibold))
                .fixedSize(horizontal: false, vertical: true)
        }
        if group.nearby == true {
            GroupAreaSection(location: location, group: group)
                .padding(.top, 6)
        }
        // At the bottom, as a bordered red button like a member's Leave group, so it reads as a button.
        Button("End group", role: .destructive) { confirmEnd = true }
            .font(.subheadline.weight(.semibold))
            .buttonStyle(.bordered)
            .disabled(isBusy)
            .padding(.top, 8)
    }

    /// The code inside a dashed box; Change (nearby groups only, since invite codes are fixed) opens the editor.
    private func codeBox(label: String, code: String) -> some View {
        HStack(spacing: 8) {
            Text(label)
                .font(.subheadline)
            Text(code)
                .font(.system(.title3, design: .monospaced).weight(.bold))
                .kerning(2)
                .textSelection(.enabled)
            Spacer(minLength: 0)
            if group.nearby == true {
                Button(showCode ? "Done" : "Change") { showCode.toggle() }
                    .font(.subheadline.weight(.semibold))
            }
        }
        .padding(.horizontal, 10)
        .padding(.vertical, 6)
        .overlay(
            RoundedRectangle(cornerRadius: 8)
                .stroke(Color.primary, style: StrokeStyle(lineWidth: 1.5, dash: [4, 3]))
        )
        .padding(.top, 6)
    }

    private func end() async {
        guard let organiser else { return }
        isBusy = true
        defer { isBusy = false }
        do {
            try await organiser.endSession(sessionId: group.sessionId)
        } catch {
            message = error.localizedDescription
        }
    }
}

/// A group's rule on its card (.ai/plans/group-rules.md): the chip and one line. The organiser can make it stricter,
/// never looser, so nobody who joined is seen more than they agreed to.
struct GroupRuleRow: View {
    let group: SessionMembership
    /// Set on the organiser's own card, to offer the stricter rules.
    var organiser: LocationManager? = nil
    /// In the organiser's group form: the picture with the name and line, and Make stricter as a row of its own.
    var inForm = false
    @State private var pending: GroupRule?
    @State private var errorText: String?
    @State private var isBusy = false

    private var stricter: [GroupRule] { GroupRule.allCases.filter { $0.strictness > group.rule.strictness } }

    var body: some View {
        if inForm {
            formRows
        } else {
            chipRows
        }
    }

    @ViewBuilder
    private var formRows: some View {
        HStack(spacing: 12) {
            GroupRulePicture(rule: group.rule)
                .frame(width: 76)
            VStack(alignment: .leading, spacing: 2) {
                Text(group.rule.name)
                    .font(.app(.body, weight: .semibold))
                Text(line)
                    .font(.app(.footnote))
                    .foregroundStyle(.secondary)
                    .fixedSize(horizontal: false, vertical: true)
            }
        }
        .accessibilityElement(children: .combine)
        if organiser != nil, !stricter.isEmpty {
            confirming(
                Menu {
                    ForEach(stricter) { rule in
                        Button(rule.name) { pending = rule }
                    }
                } label: {
                    Text("Make stricter")
                        .font(.app(.body, weight: .semibold))
                }
                .disabled(isBusy)
            )
        }
        if let errorText {
            Text(errorText)
                .font(.app(.footnote, weight: .semibold))
                .foregroundStyle(.red)
        }
    }

    private var chipRows: some View {
        confirming(VStack(alignment: .leading, spacing: 6) {
            HStack(spacing: 8) {
                GroupRuleChip(rule: group.rule)
                Spacer(minLength: 0)
                if organiser != nil, !stricter.isEmpty {
                    Menu("Make stricter") {
                        ForEach(stricter) { rule in
                            Button(rule.name) { pending = rule }
                        }
                    }
                    .font(.subheadline.weight(.semibold))
                    .disabled(isBusy)
                }
            }
            Text(line)
                .font(.footnote)
                .foregroundStyle(.secondary)
                .fixedSize(horizontal: false, vertical: true)
            if let errorText {
                Text(errorText)
                    .font(.footnote.weight(.semibold))
                    .foregroundStyle(.red)
            }
        })
    }

    /// Asks before a stricter rule, which can't be undone.
    private func confirming(_ content: some View) -> some View {
        content.confirmationDialog(
            "Change to \(pending?.name ?? "")?",
            isPresented: Binding(get: { pending != nil }, set: { if !$0 { pending = nil } }),
            titleVisibility: .visible,
            presenting: pending
        ) { rule in
            Button("Change to \(rule.name)") { Task { await change(to: rule) } }
            Button("Cancel", role: .cancel) {}
        } message: { rule in
            Text("\(rule.organiserCardLine) You can't change it back.")
        }
    }

    private var line: String {
        if group.isOwner == true { return group.rule.organiserCardLine }
        return group.rule.memberLine(organiser: group.ownerDisplayName, until: "until it ends")
    }

    private func change(to rule: GroupRule) async {
        guard let organiser else { return }
        isBusy = true
        errorText = nil
        defer { isBusy = false }
        do {
            try await organiser.setGroupRule(sessionId: group.sessionId, rule: rule)
        } catch {
            errorText = error.localizedDescription
        }
    }
}

/// On the organiser's card for a nearby group: how big the join area is, and a picker to change it. The join
/// location stays put; only the size changes. A map of the area shows when this phone knows where the join
/// location is (it set it, by creating the group or pressing Ping here, since the app opened).
struct GroupAreaSection: View {
    var location: LocationManager
    let group: SessionMembership
    /// False in the organiser's group form, which shows the map above its buttons.
    var showsMap = true
    @State private var chosen: Int?
    @State private var message: String?
    @State private var isBusy = false

    private var current: Int { Self.radius(location: location, group: group) }

    /// The join area's size as the server last said.
    static func radius(location: LocationManager, group: SessionMembership) -> Int {
        location.nearbyStatuses[group.sessionId]?.radiusMeters ?? group.nearbyRadiusMeters ?? NearbyRadius.defaultMeters
    }

    var body: some View {
        VStack(alignment: .leading, spacing: 6) {
            HStack {
                Text("Join area")
                    .font(.subheadline)
                Spacer()
                Picker("Join area", selection: Binding(get: { chosen ?? current }, set: { change(to: $0) })) {
                    ForEach(NearbyRadius.options, id: \.meters) { option in
                        Text(option.label).tag(option.meters)
                    }
                }
                .pickerStyle(.menu)
                .disabled(isBusy)
            }
            if showsMap, let center = location.nearbyMeetingPoints[group.sessionId] {
                NearbyRangePreview(center: center, radiusMeters: chosen ?? current)
            }
            if let message {
                Text(message)
                    .font(.subheadline.weight(.semibold))
                    .fixedSize(horizontal: false, vertical: true)
            }
        }
    }

    private func change(to radius: Int) {
        guard radius != (chosen ?? current) else { return }
        chosen = radius
        Task {
            isBusy = true
            message = await location.setGroupRadius(sessionId: group.sessionId, radiusMeters: radius)
            // The server's answer (in nearbyStatuses) wins; on a failure the picker goes back to it.
            chosen = nil
            isBusy = false
        }
    }
}

// MARK: - Go map

/// Top-left on the Go map, under the timer: "‹ Home" to reach the start screen while tracking carries on (to
/// join a group while out), and, when the person is in any groups, a chip naming the newest with its time left.
struct GoMapGroupBar: View {
    let groups: [SessionMembership]
    let now: Date
    let onHome: () -> Void
    let onOpenGroups: () -> Void

    var body: some View {
        VStack(alignment: .leading, spacing: 8) {
            Button(action: onHome) {
                Text("‹ Home")
                    .font(.subheadline.weight(.semibold))
                    .foregroundStyle(.black)
                    .padding(.horizontal, 12)
                    .padding(.vertical, 7)
                    .background(Color.white.opacity(0.94), in: RoundedRectangle(cornerRadius: 14))
                    .shadow(color: .black.opacity(0.2), radius: 2, y: 1)
            }
            .buttonStyle(.plain)
            .accessibilityLabel("Back to the start screen")

            if let newest = groups.first {
                Button(action: onOpenGroups) {
                    VStack(alignment: .leading, spacing: 1) {
                        Text(chipLine)
                            .font(.system(size: 9, weight: .semibold))
                            .kerning(0.8)
                            .foregroundStyle(Color(white: 0.35))
                        Text(newest.sessionName)
                            .font(.subheadline.weight(.semibold))
                            .foregroundStyle(.black)
                    }
                    .padding(.horizontal, 12)
                    .padding(.vertical, 7)
                    .background(Color.white.opacity(0.94), in: RoundedRectangle(cornerRadius: 14))
                    .shadow(color: .black.opacity(0.2), radius: 2, y: 1)
                }
                .buttonStyle(.plain)
                .accessibilityLabel("Your groups")
            }
        }
    }

    private var chipLine: String {
        var line = groups.count > 1 ? "\(groups.count) GROUPS" : "GROUP"
        if let first = groups.first, let time = GroupTime(endsAtISO: first.endsAt, now: now) {
            line += " · \(time.left.uppercased())"
        }
        return line
    }
}

/// The groups the person is in, from the Go map and the start screen's group tile: each with its end time, and Leave
/// or, for one they organise, the organiser's controls.
struct GroupsOnMapSheet: View {
    var location: LocationManager
    var isOut = true
    let now: Date
    @Environment(\.dismiss) private var dismiss
    @State private var errorText: String?

    var body: some View {
        ScrollView {
            VStack(alignment: .leading, spacing: 12) {
                Text("Your groups")
                    .font(.title2.bold())
                Text(GroupRule.strictest(location.groupMemberships) == .everyone
                     ? "Everyone in these groups sees you by name while you're out."
                     : "Each group's rule says who sees you while you're out.")
                    .foregroundStyle(.secondary)
                if location.groupMemberships.isEmpty {
                    Text("You're not in any groups now.")
                }
                ForEach(location.groupMemberships) { group in
                    GroupInCard(group: group, isOut: isOut, now: now, onLeave: {
                        Task { await leave(group.sessionId) }
                    }, organiser: location)
                }
                if let errorText {
                    Text(errorText)
                        .font(.subheadline.weight(.semibold))
                        .foregroundStyle(.red)
                }
                Button { dismiss() } label: {
                    Text("Done")
                        .font(.headline)
                        .frame(maxWidth: .infinity)
                }
                .buttonStyle(.borderedProminent)
                .controlSize(.large)
                .padding(.top, 8)
            }
            .padding(24)
        }
    }

    private func leave(_ sessionId: String) async {
        do {
            try await location.leaveGroup(sessionId: sessionId)
            errorText = nil
        } catch {
            errorText = "Couldn't leave the group. Check your connection and try again."
        }
    }
}

// MARK: - Organiser

/// The organiser's "Get a notification when someone joins (in app)" for their group: a switch that reads and sets the server's
/// setting. Greyed out until it has loaded (and if it can't load), so a form row never sits empty.
struct AlertOnJoinToggle: View {
    var location: LocationManager
    let sessionId: String
    var label = "Get a notification when someone joins (in app)"
    @State private var enabled: Bool?
    @State private var isBusy = false

    var body: some View {
        Toggle(label, isOn: Binding(
            get: { enabled ?? false },
            set: { on in Task { await change(to: on) } }))
            .font(.subheadline.weight(.semibold))
            .disabled(isBusy || enabled == nil)
            .task(id: sessionId) { enabled = try? await location.alertOnJoin(sessionId: sessionId) }
    }

    private func change(to on: Bool) async {
        isBusy = true
        defer { isBusy = false }
        enabled = on
        if on { SatelliteAlerts.shared.requestAuthorizationIfNeeded() }
        if let saved = try? await location.setAlertOnJoin(sessionId: sessionId, enabled: on) {
            enabled = saved
        } else {
            enabled = !on
        }
    }
}

/// The organiser's "Let people without an account join" for their group: a switch that reads and sets the server's
/// setting, like `AlertOnJoinToggle`. Nobody already in is removed by turning it off; only joins from now on change.
struct AllowGuestsToggle: View {
    var location: LocationManager
    let sessionId: String
    @State private var enabled: Bool?
    @State private var isBusy = false

    var body: some View {
        Toggle("Let people without an account join", isOn: Binding(
            get: { enabled ?? false },
            set: { on in Task { await change(to: on) } }))
            .font(.subheadline.weight(.semibold))
            .disabled(isBusy || enabled == nil)
            .task(id: sessionId) { enabled = try? await location.allowGuests(sessionId: sessionId) }
    }

    private func change(to on: Bool) async {
        isBusy = true
        defer { isBusy = false }
        enabled = on
        if let saved = try? await location.setAllowGuests(sessionId: sessionId, enabled: on) {
            enabled = saved
        } else {
            enabled = !on
        }
    }
}

/// The organiser's entry code, inside their nearby settings sheet: what it is now, and a field to change or
/// remove it. People already in stay in; only joins from now on need the new code.
struct EntryCodeSection: View {
    var location: LocationManager
    let sessionId: String
    /// Told the code after a change, so a card showing it can keep up.
    var onChanged: ((String?) -> Void)? = nil
    @State private var current: String?
    @State private var loaded = false
    @State private var typed = ""
    @State private var message: String?
    @State private var isBusy = false

    var body: some View {
        VStack(alignment: .leading, spacing: 10) {
            Text("Entry code")
                .font(.headline)
            Text(summary)
                .foregroundStyle(.secondary)
                .fixedSize(horizontal: false, vertical: true)
            TextField(current == nil ? "New code" : "Change to", text: $typed)
                .textFieldStyle(.roundedBorder)
                .textInputAutocapitalization(.characters)
                .autocorrectionDisabled()
                .onChange(of: typed) { _, value in
                    let cleaned = EntryCode.clean(value)
                    if cleaned != value { typed = cleaned }
                }
            Text("4 to 8 letters or numbers. People already in stay in.")
                .font(.footnote)
                .foregroundStyle(.secondary)
            HStack {
                Button(current == nil ? "Ask for code" : "Change code") {
                    Task { await change(to: typed) }
                }
                .buttonStyle(.borderedProminent)
                .disabled(isBusy || !loaded || !EntryCode.isValid(typed))
                if current != nil {
                    Button("Remove code") {
                        Task { await change(to: nil) }
                    }
                    .buttonStyle(.bordered)
                    .disabled(isBusy)
                }
            }
            if let message {
                Text(message)
                    .font(.subheadline.weight(.semibold))
                    .fixedSize(horizontal: false, vertical: true)
            }
        }
        .task { await load() }
    }

    private var summary: String {
        if !loaded { return "Loading…" }
        if let current {
            return "People need \(current) to join. Give it to entrants; anyone walking past can't join without it."
        }
        return "None. Anyone nearby can join with one tap."
    }

    private func load() async {
        do {
            current = try await location.entryCode(sessionId: sessionId)
        } catch {
            message = error.localizedDescription
        }
        loaded = true
    }

    private func change(to code: String?) async {
        isBusy = true
        defer { isBusy = false }
        do {
            current = try await location.setEntryCode(sessionId: sessionId, code: code)
            onChanged?(current)
            message = code == nil ? "Anyone nearby can join now" : "Code changed to \(code!.uppercased())"
            typed = ""
        } catch DotWatcherAPIError.badResponse(410, _) {
            message = "This session has ended."
        } catch {
            message = error.localizedDescription
        }
    }
}

// MARK: - A guest's group has ended

/// A guest's start screen once their group has ended (.ai/plans/scan-and-run.md, "After the race"): it says so, what
/// an account adds, and when their data goes, with Delete my data now and another code. Shown once per launch; the
/// server stops listing an ended group, which is how the phone knows.
struct GuestGroupEnded: ViewModifier {
    var location: LocationManager
    /// Opens the code sheet, after this one has gone.
    let onEnterCode: () -> Void
    @State private var dismissed = false
    @State private var confirmDelete = false
    @State private var deleteError: String?
    @State private var showMakeAccount = false

    func body(content: Content) -> some View {
        content.sheet(isPresented: Binding(
            get: { location.isGuest && location.guestGroupHasEnded && !dismissed },
            set: { if !$0 { dismissed = true } }
        )) {
            sheet
                .presentationDetents([.large])
                .preferredColorScheme(location.appearanceMode.colorScheme)
        }
    }

    private var sheet: some View {
        let group = location.guestLastGroup
        return ScrollView {
            VStack(alignment: .leading, spacing: 16) {
                Text("\(group?.name ?? "Your group") has ended")
                    .font(.app(.title2, weight: .bold))
                Text("Thanks for joining. An account adds:")
                VStack(alignment: .leading, spacing: 12) {
                    row("person.2", "Your crew, who see you by name whenever you hold Go.")
                    row("bell", "An alert when someone in your crew starts tracking, while you're tracking too.")
                    row("plus.circle", "Your own groups, for a club outing or a race, and you pick who sees who.")
                    row("star", "Other groups nearby, or with a code.")
                }
                Button {
                    showMakeAccount = true
                } label: {
                    Text("Make an account")
                        .frame(maxWidth: .infinity)
                }
                .buttonStyle(.borderedProminent)

                Button {
                    dismissed = true
                    // After this sheet has gone: a sheet presented while another is leaving is dropped.
                    Task {
                        try? await Task.sleep(for: .seconds(0.5))
                        onEnterCode()
                    }
                } label: {
                    Text("Join another group")
                        .frame(maxWidth: .infinity)
                }
                .buttonStyle(.bordered)

                Button("Delete my data now", role: .destructive) { confirmDelete = true }
                    .frame(maxWidth: .infinity)
                if let deleteError {
                    Text(deleteError).foregroundStyle(.red)
                }
                Text(deletionLine(group?.deletedOn))
                    .font(.app(.footnote))
                    .foregroundStyle(.secondary)
                    .frame(maxWidth: .infinity)
                    .multilineTextAlignment(.center)
            }
            .padding(24)
        }
        .sheetCloseButton()
        .sheet(isPresented: $showMakeAccount) {
            MakeAccountSheet(location: location) { dismissed = true }
        }
        .alert("Delete your data now?", isPresented: $confirmDelete) {
            Button("Delete", role: .destructive) {
                Task {
                    do {
                        try await location.deleteAccount()
                    } catch {
                        deleteError = error.localizedDescription
                    }
                }
            }
            Button("Cancel", role: .cancel) {}
        } message: {
            Text("This deletes where you went and your place in the group. This can't be undone.")
        }
    }

    private func row(_ symbol: String, _ text: String) -> some View {
        HStack(alignment: .top, spacing: 12) {
            Image(systemName: symbol)
                .frame(width: 24)
                .foregroundStyle(Color.accentColor)
            Text(text)
                .fixedSize(horizontal: false, vertical: true)
        }
    }

    private func deletionLine(_ date: Date?) -> String {
        guard let date else { return "Otherwise your data is deleted 30 days after the group ended." }
        return "Otherwise your data is deleted on \(date.formatted(.dateTime.day().month(.wide)))."
    }
}
