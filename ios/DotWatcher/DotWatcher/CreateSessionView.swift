import CoreLocation
import SwiftUI
import UIKit

/// What pressing Create group came to, for the New group sheet.
enum CreateGroupOutcome {
    case created(SessionMembership)
    /// The organiser already has a group running (the server's 409): its id, so it can be ended first.
    case alreadyHasGroup(sessionId: String)
    case failed(String)
}

/// The New group sheet (plan: .ai/plans/create-group-sheet.md, mock-up: .ai/mockups/create-group-sheet.html).
/// A preview of the group's start-screen tile, then the name, how long it lasts, nearby joining, who sees who
/// (.ai/plans/group-rules.md) and the join notification; the button at the bottom says what's missing. It stays open while creating, so errors show here,
/// and turns into "Group created" with the invite code to share.
struct CreateSessionView: View {
    /// Group length choices, in hours. The server accepts 1-240; these are the presets offered.
    static let lengthOptions: [(hours: Int, label: String)] = [
        (3, "3 hours"), (6, "6 hours"), (12, "12 hours"), (24, "24 hours"),
        (48, "2 days"), (72, "3 days"), (120, "5 days"), (240, "10 days"),
    ]
    /// Default group length, in hours (also what the picker starts on).
    static let defaultLengthHours = 12
    /// What the tile preview shows before a name is typed (faded), and the name field's placeholder.
    static let sampleName = "Saturday long run"
    private static let ruleAnchor = "who-sees-who"
    private static let shownByAnchor = "shown-by"

    @Binding var name: String
    @Binding var maxLengthHours: Int
    /// The nearby-join choices; only offered when `nearbyAvailable`.
    @Binding var nearby: NearbyCreateDraft
    /// "Get a notification when someone joins (in app)": the organiser gets a notification for each join (see `ServerAlerts`).
    @Binding var alertOnJoin: Bool
    /// "Let people without an account join": the invite code works for a guest too (see `AllowGuestsToggle`).
    @Binding var allowGuests: Bool
    /// "Who sees who": the group's rule (see `GroupRule`).
    @Binding var rule: GroupRule
    /// "People are shown by": initials or number (.ai/plans/scan-and-run.md). Fixed once the group is made.
    @Binding var shownBy: GroupShownBy
    let nearbyAvailable: Bool
    let locationState: NearbyLocationState
    let onAllowLocation: () -> Void
    /// Where the organiser is now, for the nearby range preview map.
    var loadPreviewFix: (() async -> CLLocation?)? = nil
    let isOffline: Bool
    /// For the invite link on "Group created".
    let webBaseURL: URL
    let onCreate: () async -> CreateGroupOutcome
    /// The organiser chose to end the group in the way, then create this one.
    let onEndThenCreate: (_ sessionId: String) async -> CreateGroupOutcome
    /// Opens straight on "Group created" with this group (demo scenes only).
    var initialCreated: SessionMembership? = nil

    @Environment(\.dismiss) private var dismiss
    @State private var created: SessionMembership?
    @State private var isCreating = false
    @State private var errorText: String?
    @State private var conflictSessionId: String?
    /// The name field has the keyboard as soon as the sheet opens, since a name is the one thing it needs.
    @FocusState private var nameFocused: Bool

    private var trimmedName: String { name.trimmingCharacters(in: .whitespacesAndNewlines) }
    private var nearbyIsOn: Bool { nearbyAvailable && nearby.isOn }

    /// The line above Create group: what's stopping it, or nil when it can be pressed.
    private var missing: String? {
        if isOffline { return "No internet connection" }
        if trimmedName.isEmpty { return "Add a name" }
        if nearbyIsOn && locationState != .ready { return "Allow location so people nearby can find you" }
        if nearbyIsOn && !nearby.isEntryCodeValid { return "Finish the entry code" }
        return nil
    }

    var body: some View {
        Group {
            if let created {
                GroupCreatedView(group: created, webBaseURL: webBaseURL) { dismiss() }
            } else {
                form
            }
        }
        .onAppear { if created == nil, let initialCreated { created = initialCreated } }
        .interactiveDismissDisabled(isCreating)
        .alert(
            "You already have a group running",
            isPresented: Binding(get: { conflictSessionId != nil }, set: { if !$0 { conflictSessionId = nil } }),
            presenting: conflictSessionId
        ) { sessionId in
            Button("End it and create this one", role: .destructive) {
                Task { await create { await onEndThenCreate(sessionId) } }
            }
            Button("Cancel", role: .cancel) {}
        } message: { _ in
            Text("Only one group can run at a time. Ending it removes everyone from it.")
        }
    }

    // MARK: - Form

    private var form: some View {
        VStack(spacing: 0) {
            header
            if isOffline {
                Label("No internet connection", systemImage: "wifi.slash")
                    .font(.app(.subheadline, weight: .semibold))
                    .foregroundStyle(.white)
                    .frame(maxWidth: .infinity, alignment: .leading)
                    .padding(.vertical, 8)
                    .padding(.horizontal, 20)
                    .background(Color.red)
            }
            ScrollViewReader { proxy in
                ScrollView {
                    VStack(alignment: .leading, spacing: 24) {
                        nameField
                        lengthField
                        if nearbyAvailable {
                            NearbyCreateSection(
                                draft: $nearby, locationState: locationState, onAllowLocation: onAllowLocation,
                                loadPreviewFix: loadPreviewFix)
                        }
                        GroupRulePicker(rule: $rule)
                            .id(Self.ruleAnchor)
                        ShownByPicker(shownBy: $shownBy)
                            .id(Self.shownByAnchor)
                        guestsField
                        alertField
                    }
                    .padding(.horizontal, 20)
                    .padding(.vertical, 12)
                }
                .scrollDismissesKeyboard(.interactively)
                // Opened with a rule already chosen (the demo scene): show it.
                .onAppear {
                    if rule != .everyone { proxy.scrollTo(Self.ruleAnchor, anchor: .top) }
                    if shownBy != .initials { proxy.scrollTo(Self.shownByAnchor, anchor: .top) }
                }
            }
            footer
        }
        .disabled(isCreating)
        // The keyboard covers most of the sheet, and the map under it pans rather than scrolls, so give it a way out.
        .toolbar {
            ToolbarItemGroup(placement: .keyboard) {
                Spacer()
                Button("Done") { Self.hideKeyboard() }
                    .font(.app(.body, weight: .semibold))
            }
        }
        // The name has the keyboard as soon as the sheet opens. Not when it opens on a chosen rule (the demo scene),
        // which scrolls to the rule instead.
        .onAppear { if rule == .everyone && shownBy == .initials { nameFocused = true } }
    }

    /// Ends editing in whichever field has the keyboard: the name or the entry code.
    private static func hideKeyboard() {
        UIApplication.shared.sendAction(#selector(UIResponder.resignFirstResponder), to: nil, from: nil, for: nil)
    }

    /// The tile preview, then Cancel and the title.
    private var header: some View {
        VStack(alignment: .leading, spacing: 6) {
            Text("On your start screen")
                .font(.app(.caption))
                .foregroundStyle(.secondary)
            GroupTile(
                groups: [previewGroup], span: TileSpan(x: 0, y: 0, w: 6, h: 1), onOpen: { _ in }, onOpenList: {}
            )
            .frame(height: 56)
            .opacity(trimmedName.isEmpty ? 0.55 : 1)
            .allowsHitTesting(false)
            .accessibilityElement(children: .ignore)
            .accessibilityLabel("Preview of the group's tile on your start screen: \(previewGroup.sessionName)")

            ZStack {
                Text("New group")
                    .font(.app(.headline))
                    .accessibilityAddTraits(.isHeader)
                HStack {
                    Button("Cancel") { dismiss() }
                    Spacer()
                }
            }
            .padding(.top, 10)
        }
        .padding(.horizontal, 20)
        .padding(.top, 20)
        .padding(.bottom, 4)
        // Tapping the tile or the title puts the keyboard away (Cancel still works: it's a button).
        .contentShape(Rectangle())
        .onTapGesture { Self.hideKeyboard() }
    }

    /// Yours, so the tile shows the gear, as it will on the start screen.
    private var previewGroup: SessionMembership {
        SessionMembership(
            sessionId: "new-group-preview", sessionName: trimmedName.isEmpty ? Self.sampleName : trimmedName,
            inviteCode: "", role: "runner", displayName: "", participants: nil, isOwner: true
        )
    }

    private var nameField: some View {
        VStack(alignment: .leading, spacing: 6) {
            Text("Name")
                .font(.app(.body, weight: .semibold))
            TextField(Self.sampleName, text: $name)
                .textFieldStyle(.roundedBorder)
                .focused($nameFocused)
                .submitLabel(.done)
                .onSubmit { Self.hideKeyboard() }
                .accessibilityLabel("Name")
                .onChange(of: name) { _, typed in
                    if typed.count > NearbyCreateDraft.maxTitleLength {
                        name = String(typed.prefix(NearbyCreateDraft.maxTitleLength))
                    }
                }
        }
    }

    private var lengthField: some View {
        VStack(alignment: .leading, spacing: 6) {
            HStack {
                Text("Ends after")
                    .font(.app(.body, weight: .semibold))
                Spacer()
                Picker("Ends after", selection: $maxLengthHours) {
                    ForEach(Self.lengthOptions, id: \.hours) { option in
                        Text(option.label).tag(option.hours)
                    }
                }
                .pickerStyle(.menu)
            }
            TimelineView(.everyMinute) { context in
                Text("Ends \(endText(from: context.date)). \(rule.afterEnd)")
                    .font(.app(.footnote))
                    .foregroundStyle(.secondary)
                    .fixedSize(horizontal: false, vertical: true)
            }
        }
    }

    /// "Sat 1:29 am" within a day, "Fri 18 Dec, 1:29 am" further out.
    private func endText(from now: Date) -> String {
        let end = now.addingTimeInterval(TimeInterval(maxLengthHours) * 3600)
        let style: Date.FormatStyle = maxLengthHours < 24
            ? .dateTime.weekday(.abbreviated).hour().minute()
            : .dateTime.weekday(.abbreviated).day().month(.abbreviated).hour().minute()
        return end.formatted(style)
    }

    private var guestsField: some View {
        VStack(alignment: .leading, spacing: 6) {
            Toggle(isOn: $allowGuests) {
                Text("Let people without an account join")
                    .font(.app(.body, weight: .semibold))
            }
            Text(allowGuests
                ? "Anyone with the invite code can join, with just their initials. They only see this group."
                : "Off: joining the group needs an account.")
                .font(.app(.footnote))
                .foregroundStyle(.secondary)
                .fixedSize(horizontal: false, vertical: true)
        }
    }

    private var alertField: some View {
        VStack(alignment: .leading, spacing: 6) {
            Toggle(isOn: $alertOnJoin) {
                Text("Get a notification when someone joins (in app)")
                    .font(.app(.body, weight: .semibold))
            }
            .onChange(of: alertOnJoin) { _, on in
                if on { SatelliteAlerts.shared.requestAuthorizationIfNeeded() }
            }
            Text(alertOnJoin
                ? "For example: \"Aroha joined \(trimmedName.isEmpty ? "your group" : trimmedName)\". Several close together come as one."
                : "Off: you won't be told when people join.")
                .font(.app(.footnote))
                .foregroundStyle(.secondary)
                .fixedSize(horizontal: false, vertical: true)
        }
    }

    /// Who sees you, what's missing (or what went wrong), and the button.
    private var footer: some View {
        VStack(spacing: 10) {
            Divider()
            HStack(alignment: .top, spacing: 10) {
                Image(systemName: "person.2.fill")
                    .foregroundStyle(.secondary)
                    .accessibilityHidden(true)
                Text(rule.organiserSeesLine)
                    .font(.app(.subheadline))
                    .fixedSize(horizontal: false, vertical: true)
                Spacer(minLength: 0)
            }
            .padding(.horizontal, 20)
            .padding(.top, 4)

            if let line = errorText ?? missing {
                Text(line)
                    .font(.app(.footnote, weight: .semibold))
                    .foregroundStyle(errorText != nil ? Color.red : Color.orange)
                    .multilineTextAlignment(.center)
                    .fixedSize(horizontal: false, vertical: true)
                    .padding(.horizontal, 20)
            }

            Button {
                Task { await create(onCreate) }
            } label: {
                HStack(spacing: 8) {
                    if isCreating { ProgressView().tint(.white) }
                    Text(isCreating ? "Creating…" : "Create group")
                        .font(.app(.body, weight: .semibold))
                }
                .frame(maxWidth: .infinity)
            }
            .buttonStyle(.borderedProminent)
            .controlSize(.large)
            .disabled(missing != nil || isCreating)
            .padding(.horizontal, 20)
            .padding(.bottom, 12)
        }
    }

    private func create(_ action: () async -> CreateGroupOutcome) async {
        isCreating = true
        errorText = nil
        let outcome = await action()
        isCreating = false
        switch outcome {
        case .created(let group):
            withAnimation { created = group }
        case .alreadyHasGroup(let sessionId):
            conflictSessionId = sessionId
        case .failed(let message):
            errorText = message
        }
    }
}

/// After creating: the invite code to share. Nobody sees anyone until they press Go.
private struct GroupCreatedView: View {
    let group: SessionMembership
    let webBaseURL: URL
    let onDone: () -> Void

    var body: some View {
        ScrollView {
            VStack(spacing: 14) {
                Image(systemName: "checkmark.circle.fill")
                    .font(.system(size: 52))
                    .foregroundStyle(.green)
                    .accessibilityHidden(true)
                Text("Group created")
                    .font(.app(.title2, weight: .bold))
                    .accessibilityAddTraits(.isHeader)
                Text(group.sessionName)
                    .font(.app(.body))
                    .foregroundStyle(.secondary)
                    .multilineTextAlignment(.center)

                Text("Invite code")
                    .font(.app(.footnote))
                    .foregroundStyle(.secondary)
                    .padding(.top, 18)
                Text(group.inviteCode)
                    .font(.system(size: 34, weight: .bold, design: .monospaced))
                    .kerning(4)
                    .textSelection(.enabled)
                    .frame(maxWidth: .infinity)
                    .padding(.vertical, 14)
                    .overlay(
                        RoundedRectangle(cornerRadius: 14)
                            .stroke(Color.secondary, style: StrokeStyle(lineWidth: 2, dash: [6, 4]))
                    )
                    .accessibilityLabel("Invite code \(group.inviteCode.map(String.init).joined(separator: " "))")

                ShareLink(item: InviteLink.shareMessage(base: webBaseURL, code: group.inviteCode)) {
                    Text("Share invite")
                        .font(.app(.body, weight: .semibold))
                        .frame(maxWidth: .infinity)
                }
                .buttonStyle(.borderedProminent)
                .controlSize(.large)
                .padding(.top, 8)

                Button("Done", action: onDone)
                    .font(.app(.body, weight: .semibold))
                    .frame(maxWidth: .infinity)
                    .padding(.vertical, 6)

                Text("Nobody sees you until you press Go.")
                    .font(.app(.footnote))
                    .foregroundStyle(.secondary)
                    .padding(.top, 8)
            }
            .padding(.horizontal, 24)
            .padding(.vertical, 40)
        }
    }
}
