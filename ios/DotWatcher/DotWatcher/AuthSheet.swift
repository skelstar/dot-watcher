import SwiftUI

/// Signed in: the Account sheet (who the person is: initials, crew name, blocked users, sign out,
/// delete account), opened from the person icon on the start screen. Signed out: the sign-in /
/// create-account screen. App preferences live in `SettingsSheet`.
struct AuthSheet: View {
    @Bindable var location: LocationManager
    var crew: CrewStore
    /// A `/join/` link (or the camera scanning a poster) that arrived while signed out (.ai/plans/scan-and-run.md,
    /// step 5): looked up as if typed, so a group that takes guests opens its join sheet. It stays pending in
    /// `ContentView` too, for after signing in when the group needs an account.
    var linkCode: String? = nil
    @State private var handledLinkCode: String?
    @State private var showMakeAccount = false

    @State private var nicknameDraft = ""
    @State private var isSavingNickname = false
    @State private var mode: AuthMode = .signIn
    @State private var username: String = ""
    @State private var password: String = ""
    @State private var displayName: String = ""
    @State private var error: String?
    @State private var isBusy = false
    @State private var showDeleteConfirmation = false
    // Joining a race without an account (.ai/plans/scan-and-run.md): the code, then the guest join sheet.
    @State private var raceCode = ""
    @State private var showRaceCode = false
    @State private var isLookingUp = false
    @State private var raceCodeError: String?
    @State private var raceCodeRetry: CodeLookupRetry?
    @State private var guestCandidate: CodeJoinCandidate?

    private var isValidEmail: Bool {
        username.trimmingCharacters(in: .whitespaces)
            .range(of: #"^[^@\s]+@[^@\s]+\.[^@\s]+$"#, options: .regularExpression) != nil
    }
    @Environment(\.dismiss) private var dismiss

    enum AuthMode: Hashable {
        case signIn
        case register
    }

    var body: some View {
        NavigationStack {
            Form {
                if location.isAuthenticated && location.isGuest {
                    guestSections
                } else if location.isAuthenticated {
                    Section {
                        LabeledContent("User", value: location.currentUser?.username ?? "")
                        LabeledContent("Initials") {
                            CodeBoxField(text: $location.runnerName, length: 2, lettersOnly: true)
                        }
                    }
                    crewSection
                    Section("Privacy") {
                        NavigationLink("Blocked Users") {
                            BlockedUsersView(location: location)
                        }
                    }
                    Section {
                        Button("Sign out", role: .destructive) {
                            Task { await location.signOut() }
                        }
                        Button("Delete account", role: .destructive) {
                            showDeleteConfirmation = true
                        }
                        .disabled(isBusy)
                    }
                } else {
                    // First launch (.ai/plans/scan-and-run.md): Paste first, for a code copied on the race's web page,
                    // then typing it, then signing in. iOS's own Paste button reads the clipboard only when tapped, and
                    // without the paste warning; the app never reads it otherwise.
                    Section {
                        HStack {
                            Text("Copied a group code from the web page?")
                            Spacer()
                            PasteButton(payloadType: String.self) { strings in
                                Task { @MainActor in pasted(strings.first ?? "") }
                            }
                            .labelStyle(.titleAndIcon)
                            .buttonBorderShape(.capsule)
                            .disabled(isLookingUp)
                        }
                        Button("Enter a code") { showRaceCode = true }
                            .disabled(isLookingUp)
                        if let raceCodeError {
                            Text(raceCodeError)
                                .foregroundStyle(.red)
                            if let retry = raceCodeRetry {
                                Button(retry.title) {
                                    self.raceCodeError = nil
                                    raceCodeRetry = nil
                                    switch retry {
                                    case .anotherCode:
                                        raceCode = ""
                                        showRaceCode = true
                                    case .tryAgain:
                                        Task { await lookUpRace() }
                                    }
                                }
                            }
                        }
                    } header: {
                        Text("Joining a group?")
                    } footer: {
                        Text("No account needed. Or scan the poster again with your Camera app.")
                    }
                    Section {
                        Picker("Mode", selection: $mode) {
                            Text("Sign In").tag(AuthMode.signIn)
                            Text("Create").tag(AuthMode.register)
                        }
                        .pickerStyle(.segmented)

                        if mode == .register {
                            VStack(alignment: .leading, spacing: 6) {
                                Text("Your initials")
                                    .font(.app(.caption))
                                    .foregroundStyle(.secondary)
                                CodeBoxField(text: $displayName, length: 2, lettersOnly: true)
                            }
                            .padding(.vertical, 4)
                        }
                        TextField(mode == .register ? "Email address" : "Username or email", text: $username)
                            .textInputAutocapitalization(.never)
                            .autocorrectionDisabled()
                            .keyboardType(mode == .register ? .emailAddress : .default)
                            .textContentType(mode == .register ? .emailAddress : .username)
                        if mode == .register {
                            if !username.isEmpty && !isValidEmail {
                                Text("Enter a valid email address")
                                    .font(.app(.caption))
                                    .foregroundStyle(.orange)
                            }
                        } else if !username.isEmpty && username.count < 3 {
                            Text("Username must be at least 3 characters")
                                .font(.app(.caption))
                                .foregroundStyle(.orange)
                        }
                        SecureField("Password", text: $password)
                            .textContentType(.password)
                    } header: {
                        Text(mode == .signIn ? "I already have an account" : "Make an account")
                    }

                    Section {
                        Button(mode == .signIn ? "Sign In" : "Create Account") {
                            Task { await submit() }
                        }
                        .disabled(isBusy || username.trimmingCharacters(in: .whitespaces).isEmpty || password.count < 8 || (mode == .register && (displayName.count != 2 || !isValidEmail)))
                    }
                    Section {
                        Link("Privacy Policy", destination: LegalLinks.privacy)
                        Link("Terms of Use", destination: LegalLinks.terms)
                    } footer: {
                        Text(LegalLinks.disclaimer)
                    }
                }

                if let error {
                    Section {
                        Text(error)
                            .foregroundStyle(.red)
                    }
                }
            }
            .task(id: linkCode) {
                guard let code = linkCode, code != handledLinkCode, !location.isAuthenticated else { return }
                handledLinkCode = code
                raceCode = code
                await lookUpRace()
            }
            .navigationTitle("Account")
            .toolbar {
                if location.isAuthenticated {
                    ToolbarItem(placement: .confirmationAction) {
                        Button("Done") { dismiss() }
                    }
                }
            }
            .sheet(isPresented: $showRaceCode) {
                JoinCodeSheet(code: $raceCode, isBusy: isLookingUp) {
                    Task { await lookUpRace() }
                }
                .presentationDetents([.height(380)])
            }
            .sheet(isPresented: $showMakeAccount) {
                MakeAccountSheet(location: location)
            }
            .sheet(item: $guestCandidate) { candidate in
                NearbyJoinSheet(
                    event: candidate.event, location: location, inviteCode: candidate.code, asGuest: true,
                    onHaveAccount: { mode = .signIn },
                    onJoined: { dismiss() },
                    onEnterAnotherCode: {
                        // After the join sheet has gone: a sheet presented while another is leaving is dropped.
                        Task {
                            try? await Task.sleep(for: .seconds(0.5))
                            raceCode = ""
                            showRaceCode = true
                        }
                    }
                )
                .presentationDetents([.medium, .large])
            }
            .alert(location.isGuest ? "Delete your data now?" : "Delete account?", isPresented: $showDeleteConfirmation) {
                Button("Delete", role: .destructive) {
                    Task { await deleteAccount() }
                }
                Button("Cancel", role: .cancel) {}
            } message: {
                Text(location.isGuest
                    ? "This removes you from your race and deletes where you went. This can't be undone."
                    : "This removes your account, memberships, owned sessions, and stored location rows linked to your account. This cannot be undone.")
            }
        }
    }

    /// A guest's account sheet (.ai/plans/scan-and-run.md): no username, crew or sign out, since a guest account has
    /// no password to sign back in with. They can delete their data now rather than wait.
    @ViewBuilder
    private var guestSections: some View {
        Section {
            LabeledContent("Shown as", value: location.runnerName)
            Button("Make an account") { showMakeAccount = true }
        } header: {
            Text("No account")
        } footer: {
            Text("You joined without an account. Your details and where you went are deleted 30 days after your group ends, unless you make an account.")
        }
        Section("Privacy") {
            NavigationLink("Blocked Users") {
                BlockedUsersView(location: location)
            }
        }
        Section {
            Button("Delete my data now", role: .destructive) {
                showDeleteConfirmation = true
            }
            .disabled(isBusy)
        }
    }

    /// The name the person's crew sees. Only offered once the server has crew.
    @ViewBuilder
    private var crewSection: some View {
        if crew.isAvailable {
            Section {
                TextField("Name your crew sees", text: $nicknameDraft)
                    .textInputAutocapitalization(.words)
                    .onChange(of: nicknameDraft) { _, new in
                        crew.nicknameError = nil
                        if new.count > CrewFormat.maxNicknameLength {
                            nicknameDraft = String(new.prefix(CrewFormat.maxNicknameLength))
                        }
                    }
                Button("Save name") {
                    Task {
                        isSavingNickname = true
                        await crew.setNickname(nicknameDraft)
                        isSavingNickname = false
                    }
                }
                .disabled(isSavingNickname || nicknameDraft.trimmingCharacters(in: .whitespaces) == (crew.nickname ?? ""))
                if let error = crew.nicknameError {
                    Text(error).foregroundStyle(.red)
                }
            } header: {
                Text("Crew")
            } footer: {
                Text("Shown to people in your crew. Leave blank to show your initials.")
            }
            .onAppear { nicknameDraft = crew.nickname ?? "" }
            .onChange(of: crew.nickname) { _, new in nicknameDraft = new ?? "" }
        }
    }

    private func submit() async {
        isBusy = true
        error = nil
        do {
            switch mode {
            case .signIn:
                try await location.signIn(username: username, password: password)
            case .register:
                try await location.register(username: username, password: password, displayName: displayName)
            }
            dismiss()
        } catch {
            self.error = error.localizedDescription
        }
        isBusy = false
    }

    /// Something was pasted: a code (or the link the race's web page copied) looks the group up, as typing it would.
    private func pasted(_ text: String) {
        guard let code = InviteLink.code(fromPasted: text) else {
            raceCodeError = "That isn't a group code. Copy it again on the race's web page, or enter it below."
            raceCodeRetry = .anotherCode
            return
        }
        raceCode = code
        Task { await lookUpRace() }
    }

    /// The race code was entered: look the group up, and open the guest join sheet if it takes guests.
    private func lookUpRace() async {
        isLookingUp = true
        raceCodeError = nil
        raceCodeRetry = nil
        defer { isLookingUp = false }
        let code = raceCode.trimmingCharacters(in: .whitespacesAndNewlines).uppercased()
        let started = Date()
        do {
            let details = try await location.inviteDetails(code: code)
            // The code sheet is still going away: a sheet presented before it has gone is dropped.
            let wait = 0.45 - Date().timeIntervalSince(started)
            if wait > 0 { try? await Task.sleep(for: .seconds(wait)) }
            if details.canJoin == false {
                raceCodeError = "That code is for watching on the web. To join, use the code on the poster."
                raceCodeRetry = .anotherCode
            } else if details.ended == true {
                raceCodeError = "That group has ended."
                raceCodeRetry = .anotherCode
            } else if details.allowGuests != true {
                raceCodeError = "This group needs an account. Sign in or create one below, then join with the code."
            } else {
                raceCode = ""
                guestCandidate = CodeJoinCandidate(code: code, event: details.asEvent(code: code))
            }
        } catch DotWatcherAPIError.badResponse(404, _) {
            raceCodeError = "There's no group with that code. Check it with the organiser."
            raceCodeRetry = .anotherCode
        } catch {
            // No signal, say: the code stays as typed, so Try again needs nothing more from them.
            raceCodeError = location.isOffline ? "No signal. Your code is kept, so try again when you have one." : error.localizedDescription
            raceCodeRetry = .tryAgain
        }
    }

    private func deleteAccount() async {
        isBusy = true
        error = nil
        do {
            try await location.deleteAccount()
            dismiss()
        } catch {
            self.error = error.localizedDescription
        }
        isBusy = false
    }
}

/// A guest makes a full account (.ai/plans/scan-and-run.md, step 6): initials, an email and a password, as Create takes.
/// It's the same account, so their group and what they sent stay theirs, and it's no longer deleted.
struct MakeAccountSheet: View {
    var location: LocationManager
    /// After the account is made, with this sheet gone.
    var onDone: () -> Void = {}
    @Environment(\.dismiss) private var dismiss
    @State private var initials = ""
    @State private var email = ""
    @State private var password = ""
    @State private var error: String?
    @State private var isBusy = false

    private var isValidEmail: Bool {
        email.trimmingCharacters(in: .whitespaces)
            .range(of: #"^[^@\s]+@[^@\s]+\.[^@\s]+$"#, options: .regularExpression) != nil
    }

    var body: some View {
        NavigationStack {
            Form {
                Section {
                    VStack(alignment: .leading, spacing: 6) {
                        Text("Your initials")
                            .font(.app(.caption))
                            .foregroundStyle(.secondary)
                        CodeBoxField(text: $initials, length: 2, lettersOnly: true)
                    }
                    .padding(.vertical, 4)
                    TextField("Email address", text: $email)
                        .textInputAutocapitalization(.never)
                        .autocorrectionDisabled()
                        .keyboardType(.emailAddress)
                        .textContentType(.emailAddress)
                    if !email.isEmpty && !isValidEmail {
                        Text("Enter a valid email address")
                            .font(.app(.caption))
                            .foregroundStyle(.orange)
                    }
                    SecureField("Password (8 or more characters)", text: $password)
                        .textContentType(.newPassword)
                } footer: {
                    Text("You keep your group and where you went, and nothing is deleted after 30 days.")
                }
                if let error {
                    Section { Text(error).foregroundStyle(.red) }
                }
                Section {
                    Button(isBusy ? "Making your account…" : "Make account") {
                        Task { await submit() }
                    }
                    .disabled(isBusy || initials.count != 2 || !isValidEmail || password.count < 8)
                }
            }
            .navigationTitle("Make an account")
            .toolbar {
                ToolbarItem(placement: .cancellationAction) {
                    Button("Cancel") { dismiss() }
                }
            }
        }
    }

    private func submit() async {
        isBusy = true
        error = nil
        defer { isBusy = false }
        do {
            try await location.makeAccount(
                username: email.trimmingCharacters(in: .whitespaces), password: password, displayName: initials)
            dismiss()
            onDone()
        } catch {
            self.error = error.localizedDescription
        }
    }
}
