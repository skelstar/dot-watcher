import SwiftUI

/// An email address as typed: anything that looks like name@host.tld. The server checks it again.
enum EmailAddress {
    static func isValid(_ text: String) -> Bool {
        text.trimmingCharacters(in: .whitespaces)
            .range(of: #"^[^@\s]+@[^@\s]+\.[^@\s]+$"#, options: .regularExpression) != nil
    }
}

/// "Add your email" (.ai/plans/password-reset.md): without a confirmed address a forgotten password can't be reset, so a
/// full account that has none is asked for one, at most once a day, so "Not now" isn't nagged. People who tapped "Not now"
/// can still add it from the Account sheet.
enum EmailPrompt {
    private static let key = "emailPromptAskedAt"
    static let interval: TimeInterval = 24 * 60 * 60

    static func shouldAsk(user: AppUser?, lastAsked: Date?, now: Date = Date()) -> Bool {
        guard let user, user.isGuest != true, user.needsEmail == true else { return false }
        guard let lastAsked else { return true }
        return now.timeIntervalSince(lastAsked) >= interval
    }

    static var lastAsked: Date? { UserDefaults.standard.object(forKey: key) as? Date }

    static func markAsked(_ now: Date = Date()) {
        UserDefaults.standard.set(now, forKey: key)
    }
}

/// Add an email address to the account, or confirm the one on file (an email username counts as on file but isn't
/// confirmed until its owner opens the link). One tap sends the link.
struct AddEmailSheet: View {
    var location: LocationManager
    @Environment(\.dismiss) private var dismiss
    @State private var email: String
    @State private var error: String?
    @State private var isBusy = false
    @State private var sentTo: String?

    init(location: LocationManager) {
        self.location = location
        _email = State(initialValue: location.currentUser?.email ?? "")
    }

    private var onFile: Bool { location.currentUser?.email != nil }

    var body: some View {
        NavigationStack {
            Form {
                if let sentTo {
                    Section {
                        Text("We've sent a link to \(sentTo). Open it to finish. It works for 24 hours.")
                    }
                    Section {
                        Button("Close") { dismiss() }
                    }
                } else {
                    Section {
                        TextField("Email address", text: $email)
                            .textInputAutocapitalization(.never)
                            .autocorrectionDisabled()
                            .keyboardType(.emailAddress)
                            .textContentType(.emailAddress)
                        if !email.isEmpty && !EmailAddress.isValid(email) {
                            Text("Enter a valid email address")
                                .font(.app(.caption))
                                .foregroundStyle(.orange)
                        }
                    } footer: {
                        Text("So you can reset your password if you forget it.")
                    }
                    if let error {
                        Section { Text(error).foregroundStyle(.red) }
                    }
                    Section {
                        Button(isBusy ? "Sending…" : "Send confirmation link") {
                            Task { await send() }
                        }
                        .disabled(isBusy || !EmailAddress.isValid(email))
                    }
                }
            }
            .navigationTitle(onFile ? "Confirm your email" : "Add your email")
            .navigationBarTitleDisplayMode(.inline)
            .toolbar {
                if sentTo == nil {
                    ToolbarItem(placement: .cancellationAction) {
                        Button("Not now") { dismiss() }
                    }
                }
            }
        }
    }

    private func send() async {
        isBusy = true
        error = nil
        defer { isBusy = false }
        do {
            let reply = try await location.addEmail(email.trimmingCharacters(in: .whitespaces))
            sentTo = reply.email
        } catch {
            self.error = error.localizedDescription
        }
    }
}

/// "Forgot your password?", pushed from the Sign in form. The server's answer never says whether the address has an
/// account, so neither does this. The link in the email opens the DotWatcher web page, where the new password is chosen;
/// then they sign in here with it.
struct ForgotPasswordView: View {
    var location: LocationManager
    @State private var email: String
    @State private var error: String?
    @State private var isBusy = false
    @State private var sent = false

    init(location: LocationManager, initialEmail: String) {
        self.location = location
        _email = State(initialValue: EmailAddress.isValid(initialEmail) ? initialEmail.trimmingCharacters(in: .whitespaces) : "")
    }

    var body: some View {
        Form {
            if sent {
                Section {
                    Text("If that email has an account, we've sent a link to it. It works for an hour. Open it, choose a new password, then sign in here with it.")
                }
            } else {
                Section {
                    TextField("Email address", text: $email)
                        .textInputAutocapitalization(.never)
                        .autocorrectionDisabled()
                        .keyboardType(.emailAddress)
                        .textContentType(.emailAddress)
                } footer: {
                    Text("Enter the email you use for DotWatcher and we'll send you a link.")
                }
                if let error {
                    Section { Text(error).foregroundStyle(.red) }
                }
                Section {
                    Button(isBusy ? "Sending…" : "Send link") {
                        Task { await send() }
                    }
                    .disabled(isBusy || !EmailAddress.isValid(email))
                }
            }
        }
        .navigationTitle("Reset password")
    }

    private func send() async {
        isBusy = true
        error = nil
        defer { isBusy = false }
        do {
            try await location.requestPasswordReset(email: email.trimmingCharacters(in: .whitespaces))
            sent = true
        } catch {
            self.error = error.localizedDescription
        }
    }
}
