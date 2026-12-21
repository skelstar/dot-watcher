import SwiftUI

/// Signed in: the Account sheet (who the person is: initials, crew name, blocked users, sign out,
/// delete account), opened from the person icon on the start screen. Signed out: the welcome screen
/// (.ai/mockups/welcome-screen.html), whose Sign in and Create tiles each open their own form. App preferences live
/// in `SettingsSheet`.
struct AuthSheet: View {
    @Bindable var location: LocationManager
    var crew: CrewStore
    /// A `/join/` link (or the camera scanning a poster) that arrived while signed out (.ai/plans/scan-and-run.md,
    /// step 5): looked up as if typed, so a group that takes guests opens its join sheet. It stays pending in
    /// `ContentView` too, for after signing in when the group needs an account.
    var linkCode: String? = nil
    @State private var handledLinkCode: String?
    @State private var showMakeAccount = false
    @State private var showAddEmail = false

    @State private var nicknameDraft = ""
    @State private var isSavingNickname = false
    /// Signed out: the form opened from the welcome screen, if any (Sign in or Create).
    @State private var authPath: [AuthMode] = []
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
        /// "Forgot your password?", pushed on top of the Sign in form.
        case forgotPassword
    }

    var body: some View {
        NavigationStack(path: $authPath) {
            Group {
                if location.isAuthenticated {
                    accountForm
                } else {
                    welcome
                }
            }
            .navigationDestination(for: AuthMode.self) { mode in
                if mode == .forgotPassword {
                    ForgotPasswordView(location: location, initialEmail: username)
                } else {
                    credentialsForm(mode)
                }
            }
            .task(id: linkCode) {
                guard let code = linkCode, code != handledLinkCode, !location.isAuthenticated else { return }
                handledLinkCode = code
                raceCode = code
                await lookUpRace()
            }
            .onChange(of: location.isAuthenticated) { _, _ in authPath = [] }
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
            .sheet(isPresented: $showAddEmail) {
                AddEmailSheet(location: location)
            }
            .sheet(item: $guestCandidate) { candidate in
                NearbyJoinSheet(
                    event: candidate.event, location: location, inviteCode: candidate.code, asGuest: true,
                    onHaveAccount: { authPath = [.signIn] },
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

    /// Signed in (or a guest): who the person is, and signing out or deleting.
    private var accountForm: some View {
        Form {
            if location.isGuest {
                guestSections
            } else {
                Section {
                    LabeledContent("User", value: location.currentUser?.username ?? "")
                    LabeledContent("Initials") {
                        CodeBoxField(text: $location.runnerName, length: 2, lettersOnly: true)
                    }
                    if let email = location.currentUser?.email, location.currentUser?.needsEmail != true {
                        LabeledContent("Email", value: email)
                    }
                }
                if location.currentUser?.needsEmail == true {
                    Section {
                        Button(location.currentUser?.email != nil ? "Confirm your email" : "Add your email") {
                            showAddEmail = true
                        }
                    } footer: {
                        Text("So you can reset your password if you forget it.")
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
            }
            if let error {
                Section {
                    Text(error)
                        .foregroundStyle(.red)
                }
            }
        }
        .navigationTitle("Account")
    }

    /// First launch, signed out (.ai/mockups/welcome-screen.html): one sign saying what the app is, Join a group (no
    /// account needed, .ai/plans/scan-and-run.md) as the usual way in, then Sign in and Create side by side, as Join
    /// and Create sit on the start screen. Pasting a code is on the code sheet, beside the code boxes.
    private var welcome: some View {
        let colors = SignColors.current
        return ScrollView {
            VStack(alignment: .leading, spacing: 8) {
                WelcomeSign(title: "DotWatcher", subtitle: "Live location for the people you choose.")
                EventSignButton(
                    eyebrow: nil, title: "Join a group",
                    subtitle: "With the organiser's code. No account needed.", icon: .enter
                ) {
                    raceCodeError = nil
                    raceCodeRetry = nil
                    showRaceCode = true
                }
                .disabled(isLookingUp)
                if let raceCodeError {
                    VStack(alignment: .leading, spacing: 6) {
                        Text(raceCodeError)
                            .font(.app(.subheadline, weight: .semibold))
                            .foregroundStyle(.red)
                            .fixedSize(horizontal: false, vertical: true)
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
                            .font(.app(.subheadline, weight: .semibold))
                        }
                    }
                    .padding(.vertical, 4)
                }
                HStack(spacing: 8) {
                    SignTile(
                        title: "Sign in", subtitle: "I have an account", spokenSubtitle: "I have an account",
                        icon: .right
                    ) { openForm(.signIn) }
                    .aspectRatio(3 / 2, contentMode: .fit)
                    SignTile(
                        title: "Create", subtitle: "Make an account", spokenSubtitle: "Make an account",
                        icon: .plus
                    ) { openForm(.register) }
                    .aspectRatio(3 / 2, contentMode: .fit)
                }
                Text("Got a poster? Scan its code with your Camera app.")
                    .font(.app(.footnote))
                    .foregroundStyle(.secondary)
                    .padding(.top, 4)
                VStack(spacing: 6) {
                    HStack(spacing: 20) {
                        Link("Privacy Policy", destination: LegalLinks.privacy)
                        Link("Terms of Use", destination: LegalLinks.terms)
                    }
                    .font(.app(.footnote))
                    Text(LegalLinks.disclaimer)
                        .font(.app(.caption))
                        .foregroundStyle(.secondary)
                        .multilineTextAlignment(.center)
                }
                .frame(maxWidth: .infinity)
                .padding(.top, 24)
            }
            .padding(.horizontal, 16)
            .padding(.vertical, 12)
        }
        .background((colors.screen ?? Color(.systemBackground)).ignoresSafeArea())
        // The pushed form's back button says where it goes back to.
        .navigationTitle("Welcome")
        .toolbar(.hidden, for: .navigationBar)
    }

    private func openForm(_ mode: AuthMode) {
        error = nil
        authPath = [mode]
    }

    /// Sign in or Create, opened from the welcome screen already in its mode, with a link to the other one.
    private func credentialsForm(_ mode: AuthMode) -> some View {
        Form {
            Section {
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
                SecureField(mode == .register ? "Password (8 or more characters)" : "Password", text: $password)
                    .textContentType(mode == .register ? .newPassword : .password)
                if mode == .signIn {
                    Button("Forgot your password?") {
                        authPath.append(.forgotPassword)
                    }
                    .font(.app(.footnote))
                }
            }

            if let error {
                Section {
                    Text(error)
                        .foregroundStyle(.red)
                }
            }

            Section {
                Button(mode == .signIn ? "Sign In" : "Create Account") {
                    Task { await submit(mode) }
                }
                .disabled(isBusy || username.trimmingCharacters(in: .whitespaces).isEmpty || password.count < 8 || (mode == .register && (displayName.count != 2 || !isValidEmail)))
            }

            Section {
                Button(mode == .signIn ? "New here? Create an account" : "Already have an account? Sign in") {
                    openForm(mode == .signIn ? .register : .signIn)
                }
            }

            Section {
                Link("Privacy Policy", destination: LegalLinks.privacy)
                Link("Terms of Use", destination: LegalLinks.terms)
            } footer: {
                Text(LegalLinks.disclaimer)
            }
        }
        .navigationTitle(mode == .signIn ? "Sign In" : "Create Account")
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

    private func submit(_ mode: AuthMode) async {
        isBusy = true
        error = nil
        do {
            switch mode {
            case .signIn:
                try await location.signIn(username: username, password: password)
            case .register:
                try await location.register(username: username, password: password, displayName: displayName)
            case .forgotPassword:
                // Its own screen (AccountEmail.swift) does the work; this form never submits it.
                break
            }
            dismiss()
        } catch {
            self.error = error.localizedDescription
        }
        isBusy = false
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
                raceCodeError = "This group needs an account. Sign in or create one, then join with the code."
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
