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
    // Apple and Google (.ai/plans/sso-sign-in.md): someone new, between the provider's sheet and choosing initials.
    @State private var newSso: SsoCredential?
    /// An account already has the new person's address, so signing in to it is offered first.
    @State private var newSsoHasAccount = false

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
        /// Someone new signed in with Apple or Google: their initials, or signing in to an account they already have.
        case ssoInitials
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
                switch mode {
                case .forgotPassword: ForgotPasswordView(location: location, initialEmail: username)
                case .ssoInitials: ssoInitialsForm
                case .signIn, .register: credentialsForm(mode)
                }
            }
            .task(id: linkCode) {
                guard let code = linkCode, code != handledLinkCode, !location.isAuthenticated else { return }
                handledLinkCode = code
                raceCode = code
                await lookUpRace()
            }
            .task { await location.loadSsoProviders() }
            .onChange(of: location.isAuthenticated) { _, _ in authPath = [] }
            .onChange(of: authPath) { _, path in
                // Back on the welcome screen, which shows this error too: what went wrong on a form stays with the form.
                if path.isEmpty, !location.isAuthenticated { error = nil }
            }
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
                    onHaveAccount: { openForm(.signIn) },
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
                    : "This deletes your account and where you've been, and takes you out of your groups and crew. It also removes you from past replays, and deletes any groups you organise. This can't be undone.")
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
                    // An account made with Apple or Google has a username the server made up, which means nothing to them.
                    if location.currentUser?.username.hasPrefix("sso-") != true {
                        LabeledContent("User", value: location.currentUser?.username ?? "")
                    } else if !location.ssoIdentities.isEmpty {
                        LabeledContent("Signed in with", value: SsoProvider.names(location.ssoIdentities))
                    }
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
                SsoAccountSection(location: location)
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
                if !location.ssoProviders.isEmpty {
                    ssoButtons
                        .padding(.top, 8)
                    // Only while it's this screen's: a form pushed over it shows its own.
                    if let error, authPath.isEmpty {
                        Text(error)
                            .font(.app(.subheadline, weight: .semibold))
                            .foregroundStyle(.red)
                            .fixedSize(horizontal: false, vertical: true)
                    }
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
        newSso = nil
        authPath = [mode]
    }

    private var ssoButtons: some View {
        SsoButtons(providers: location.ssoProviders) { credential in
            await signIn(with: credential)
        } onError: { error = $0 }
        .disabled(isBusy)
    }

    /// Someone new to DotWatcher signed in with Apple or Google. Nothing is made until they say so here, because the
    /// likeliest mistake is someone who has an account with a password starting an empty one.
    private var ssoInitialsForm: some View {
        Form {
            if newSsoHasAccount {
                existingAccountSection(title: "You may already have an account")
                newAccountSection
            } else {
                newAccountSection
                existingAccountSection(title: "Already have an account?")
            }
            if let error {
                Section { Text(error).foregroundStyle(.red) }
            }
            Section {
                Link("Privacy Policy", destination: LegalLinks.privacy)
                Link("Terms of Use", destination: LegalLinks.terms)
            }
        }
        .navigationTitle("One more step")
    }

    private var newAccountSection: some View {
        Section {
            VStack(alignment: .leading, spacing: 6) {
                Text("Choose your initials")
                    .font(.app(.caption))
                    .foregroundStyle(.secondary)
                CodeBoxField(text: $displayName, length: 2, lettersOnly: true)
            }
            .padding(.vertical, 4)
            Button(newSsoHasAccount ? "Make a new account" : "Create Account") {
                guard let credential = newSso else { return }
                Task { await signIn(with: credential, displayName: displayName) }
            }
            .disabled(isBusy || displayName.count != 2)
        } header: {
            Text("New to DotWatcher?")
        }
    }

    private func existingAccountSection(title: String) -> some View {
        Section {
            Button("Sign in with your password") {
                error = nil
                authPath.append(.signIn)
            }
            .disabled(isBusy)
        } header: {
            Text(title)
        } footer: {
            Text("Sign in with your password first, or you'll start again with no groups or crew. We'll add \(newSso?.provider.name ?? "it") to your account for next time.")
        }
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

            // Not on the way to adding one: they came here to use their password.
            if !location.ssoProviders.isEmpty, newSso == nil {
                Section("Or") {
                    ssoButtons
                        .listRowInsets(EdgeInsets())
                        .listRowBackground(Color.clear)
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
            case .forgotPassword, .ssoInitials:
                // Their own screens do the work; this form never submits them.
                break
            }
            if let credential = newSso {
                newSso = nil
                do {
                    try await location.linkSso(credential)
                } catch {
                    // They're signed in, so the sheet now shows their account, where it can be tried again.
                    self.error = "You're signed in, but \(credential.provider.name) couldn't be added. \(error.localizedDescription)"
                    isBusy = false
                    return
                }
            }
            dismiss()
        } catch {
            self.error = error.localizedDescription
        }
        isBusy = false
    }

    /// Apple or Google said who this is. Signs in, or asks for initials when they're new.
    private func signIn(with credential: SsoCredential, displayName: String? = nil) async {
        isBusy = true
        error = nil
        defer { isBusy = false }
        do {
            switch try await location.signIn(with: credential, displayName: displayName) {
            case .signedIn:
                newSso = nil
                dismiss()
            case .needsInitials(let existingAccount):
                newSso = credential
                newSsoHasAccount = existingAccount
                self.displayName = ""
                authPath = [.ssoInitials]
            }
        } catch {
            self.error = error.localizedDescription
        }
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
                        Task {
                            await submit {
                                try await location.makeAccount(
                                    username: email.trimmingCharacters(in: .whitespaces), password: password,
                                    displayName: initials)
                            }
                        }
                    }
                    .disabled(isBusy || initials.count != 2 || !isValidEmail || password.count < 8)
                }
                if !location.ssoProviders.isEmpty {
                    Section {
                        SsoButtons(providers: location.ssoProviders) { credential in
                            await submit { try await location.makeAccount(with: credential, displayName: initials) }
                        } onError: { error = $0 }
                        .disabled(isBusy || initials.count != 2)
                        .listRowInsets(EdgeInsets())
                        .listRowBackground(Color.clear)
                    } header: {
                        Text("Or, with no password")
                    } footer: {
                        if initials.count != 2 { Text("Enter your initials first.") }
                    }
                }
            }
            .task { await location.loadSsoProviders() }
            .navigationTitle("Make an account")
            .toolbar {
                ToolbarItem(placement: .cancellationAction) {
                    Button("Cancel") { dismiss() }
                }
            }
        }
    }

    private func submit(_ makeAccount: () async throws -> Void) async {
        isBusy = true
        error = nil
        defer { isBusy = false }
        do {
            try await makeAccount()
            dismiss()
            onDone()
        } catch {
            self.error = error.localizedDescription
        }
    }
}
