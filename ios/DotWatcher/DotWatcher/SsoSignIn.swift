import AuthenticationServices
import CryptoKit
import Foundation
import SwiftUI

/// Sign in with Apple and Google (.ai/plans/sso-sign-in.md). The phone gets an ID token from the provider and sends it
/// to the server, which checks it. Nothing here shows until the server lists a provider (`GET /auth/providers`), which
/// it does only while an admin has the "sso" switch on.
enum SsoProvider: String, CaseIterable, Identifiable {
    case apple
    case google

    var id: String { rawValue }

    var name: String {
        switch self {
        case .apple: "Apple"
        case .google: "Google"
        }
    }

    /// Whether this build can use it: Google needs a client id (`GOOGLE_IOS_CLIENT_ID` in `DotWatcher.xcconfig`).
    var isSetUp: Bool {
        switch self {
        case .apple: true
        case .google: GoogleSignInFlow.clientId != nil
        }
    }

    /// The server's names as providers, leaving out any this build doesn't know.
    static func known(_ names: [String]?) -> [SsoProvider] {
        allCases.filter { names?.contains($0.rawValue) == true }
    }

    /// "Apple", or "Apple and Google".
    static func names(_ providers: [SsoProvider]) -> String {
        providers.map(\.name).joined(separator: " and ")
    }
}

/// What a provider gave us, for the server to check.
struct SsoCredential: Equatable {
    let provider: SsoProvider
    let idToken: String
    /// Apple only: lets the server end the Apple sign-in when the account is deleted. Sent every time.
    var authorizationCode: String? = nil

    func body(displayName: String? = nil) -> [String: Any] {
        var body: [String: Any] = ["idToken": idToken]
        if let authorizationCode { body["authorizationCode"] = authorizationCode }
        if let displayName { body["displayName"] = displayName }
        return body
    }
}

/// How a sign-in with Apple or Google went.
enum SsoSignInResult {
    case signedIn
    /// Nobody has this sign-in yet, and no account was made: ask for initials first. `existingAccount` when an account
    /// already has their address, so signing in to that one should be offered first.
    case needsInitials(existingAccount: Bool)
}

struct SsoProvidersReply: Decodable {
    let providers: [String]
}

struct SsoIdentitiesReply: Decodable {
    let identities: [String]
}

enum SsoError: LocalizedError {
    case noConnection
    case failed(SsoProvider)

    var errorDescription: String? {
        switch self {
        case .noConnection: "No internet connection."
        case .failed(.apple): "Couldn't sign in with Apple. Check you're signed in to your Apple Account in Settings, then try again."
        case .failed(.google): "Couldn't sign in with Google. Try again."
        }
    }
}

// MARK: - Getting a credential

enum AppleSignInFlow {
    /// Shows Apple's sheet. Nil when the person cancelled.
    static func credential(_ controller: AuthorizationController) async throws -> SsoCredential? {
        let request = ASAuthorizationAppleIDProvider().createRequest()
        request.requestedScopes = [.email]
        do {
            guard case .appleID(let credential) = try await controller.performRequest(request) else {
                throw SsoError.failed(.apple)
            }
            return try Self.credential(from: credential)
        } catch {
            return try cancelledOrThrow(error)
        }
    }

    /// The answer from Apple's own button. Nil when the person cancelled.
    static func credential(_ result: Result<ASAuthorization, any Error>) throws -> SsoCredential? {
        switch result {
        case .success(let authorization):
            guard let credential = authorization.credential as? ASAuthorizationAppleIDCredential else {
                throw SsoError.failed(.apple)
            }
            return try Self.credential(from: credential)
        case .failure(let error):
            return try cancelledOrThrow(error)
        }
    }

    private static func credential(from credential: ASAuthorizationAppleIDCredential) throws -> SsoCredential {
        guard let token = credential.identityToken.flatMap({ String(data: $0, encoding: .utf8) }) else {
            throw SsoError.failed(.apple)
        }
        return SsoCredential(
            provider: .apple, idToken: token,
            authorizationCode: credential.authorizationCode.flatMap { String(data: $0, encoding: .utf8) })
    }

    private static func cancelledOrThrow(_ error: any Error) throws -> SsoCredential? {
        if (error as? ASAuthorizationError)?.code == .canceled { return nil }
        print("[sso] Apple: \(error)")
        throw SsoError.failed(.apple)
    }
}

/// Google's sign-in page in the system's web sign-in sheet, using OAuth's code flow with PKCE as Google asks of
/// installed apps. An iOS client has no secret, so there's nothing to hide in the app.
enum GoogleSignInFlow {
    private static let clientIdSuffix = ".apps.googleusercontent.com"

    /// The iOS client id, from `GOOGLE_IOS_CLIENT_ID` through `GoogleClientID` in `Info.plist`. Nil when not set.
    static let clientId: String? = {
        let value = (Bundle.main.object(forInfoDictionaryKey: "GoogleClientID") as? String)?
            .trimmingCharacters(in: .whitespaces) ?? ""
        return value.hasSuffix(clientIdSuffix) ? value : nil
    }()

    /// Nil when the person cancelled.
    static func credential(_ session: WebAuthenticationSession) async throws -> SsoCredential? {
        guard let clientId else { throw SsoError.failed(.google) }
        // Google's scheme for an iOS client: its id, backwards.
        let scheme = "com.googleusercontent.apps." + String(clientId.dropLast(clientIdSuffix.count))
        let redirect = "\(scheme):/oauth2redirect"
        let verifier = randomText()
        let state = randomText()
        let challenge = base64URL(Data(SHA256.hash(data: Data(verifier.utf8))))

        var page = URLComponents(string: "https://accounts.google.com/o/oauth2/v2/auth")!
        page.queryItems = [
            URLQueryItem(name: "client_id", value: clientId),
            URLQueryItem(name: "redirect_uri", value: redirect),
            URLQueryItem(name: "response_type", value: "code"),
            URLQueryItem(name: "scope", value: "openid email"),
            URLQueryItem(name: "code_challenge", value: challenge),
            URLQueryItem(name: "code_challenge_method", value: "S256"),
            URLQueryItem(name: "state", value: state),
            // So someone with two Google accounts can pick, rather than getting whichever Safari used last.
            URLQueryItem(name: "prompt", value: "select_account"),
        ]
        do {
            let callback = try await session.authenticate(using: page.url!, callbackURLScheme: scheme)
            let answer = URLComponents(url: callback, resolvingAgainstBaseURL: false)?.queryItems ?? []
            func value(_ name: String) -> String? { answer.first { $0.name == name }?.value }
            // They pressed Cancel on Google's own page.
            if value("error") == "access_denied" { return nil }
            guard value("state") == state, let code = value("code") else { throw SsoError.failed(.google) }
            return try await exchange(code: code, verifier: verifier, clientId: clientId, redirect: redirect)
        } catch let error as SsoError {
            throw error
        } catch {
            if (error as? ASWebAuthenticationSessionError)?.code == .canceledLogin { return nil }
            print("[sso] Google: \(error)")
            throw (error as? URLError)?.code == .notConnectedToInternet ? SsoError.noConnection : SsoError.failed(.google)
        }
    }

    private struct TokenReply: Decodable {
        let id_token: String
    }

    private static func exchange(
        code: String, verifier: String, clientId: String, redirect: String
    ) async throws -> SsoCredential {
        var form = URLComponents()
        form.queryItems = [
            URLQueryItem(name: "client_id", value: clientId),
            URLQueryItem(name: "code", value: code),
            URLQueryItem(name: "code_verifier", value: verifier),
            URLQueryItem(name: "grant_type", value: "authorization_code"),
            URLQueryItem(name: "redirect_uri", value: redirect),
        ]
        var request = URLRequest(url: URL(string: "https://oauth2.googleapis.com/token")!)
        request.httpMethod = "POST"
        request.setValue("application/x-www-form-urlencoded", forHTTPHeaderField: "Content-Type")
        // URLComponents leaves "+" alone, and a form reads it as a space.
        request.httpBody = form.percentEncodedQuery?.replacingOccurrences(of: "+", with: "%2B").data(using: .utf8)
        let (data, response) = try await URLSession.shared.data(for: request)
        guard (response as? HTTPURLResponse)?.statusCode == 200,
              let reply = try? JSONDecoder().decode(TokenReply.self, from: data) else {
            print("[sso] Google's token reply: HTTP \((response as? HTTPURLResponse)?.statusCode ?? 0)")
            throw SsoError.failed(.google)
        }
        return SsoCredential(provider: .google, idToken: reply.id_token)
    }

    /// 43 random characters, the length PKCE asks for.
    private static func randomText() -> String {
        base64URL(SymmetricKey(size: .bits256).withUnsafeBytes { Data($0) })
    }

    private static func base64URL(_ data: Data) -> String {
        data.base64EncodedString()
            .replacingOccurrences(of: "+", with: "-")
            .replacingOccurrences(of: "/", with: "_")
            .replacingOccurrences(of: "=", with: "")
    }
}

// MARK: - Views

/// "Continue with Apple" and "Continue with Google", for the welcome screen and the account forms. Shows nothing when
/// the server offers neither.
struct SsoButtons: View {
    let providers: [SsoProvider]
    /// Called with the provider's answer; the buttons stay off until it returns.
    var onCredential: (SsoCredential) async -> Void
    /// What went wrong, or nil as a new try starts. Cancelling says nothing.
    var onError: (String?) -> Void
    @Environment(\.webAuthenticationSession) private var webAuthenticationSession
    @Environment(\.isEnabled) private var isEnabled
    @State private var isBusy = false

    private let height: CGFloat = 48

    var body: some View {
        VStack(spacing: 8) {
            ForEach(providers) { provider in
                switch provider {
                case .apple: appleButton
                case .google: googleButton
                }
            }
        }
        .disabled(isBusy)
        .opacity(isEnabled && !isBusy ? 1 : 0.4)
    }

    private var appleButton: some View {
        SignInWithAppleButton(.continue) { request in
            onError(nil)
            request.requestedScopes = [.email]
        } onCompletion: { result in
            finish { try AppleSignInFlow.credential(result) }
        }
        .signInWithAppleButtonStyle(.black)
        .frame(height: height)
    }

    /// Google's light button: white, a grey edge, its logo in its own colours.
    private var googleButton: some View {
        Button {
            onError(nil)
            finish { try await GoogleSignInFlow.credential(webAuthenticationSession) }
        } label: {
            HStack(spacing: 8) {
                Image("GoogleLogo")
                    .resizable()
                    .frame(width: 18, height: 18)
                Text("Continue with Google")
                    .font(.system(size: 19, weight: .medium))
                    .lineLimit(1)
                    .minimumScaleFactor(0.7)
            }
            .foregroundStyle(Color(red: 0x1F / 255, green: 0x1F / 255, blue: 0x1F / 255))
            .frame(maxWidth: .infinity)
            .frame(height: height)
            .background(.white, in: RoundedRectangle(cornerRadius: 6))
            .overlay(RoundedRectangle(cornerRadius: 6)
                .strokeBorder(Color(red: 0x74 / 255, green: 0x77 / 255, blue: 0x75 / 255)))
        }
        .buttonStyle(.plain)
    }

    private func finish(_ credential: @escaping () async throws -> SsoCredential?) {
        isBusy = true
        Task {
            defer { isBusy = false }
            do {
                if let credential = try await credential() { await onCredential(credential) }
            } catch {
                onError(error.localizedDescription)
            }
        }
    }
}

/// "Add Apple" or "Add Google": links it to the account that's signed in, so it works next time.
struct SsoLinkButton: View {
    let provider: SsoProvider
    var location: LocationManager
    @Binding var isBusy: Bool
    @Binding var error: String?
    var onLinked: () -> Void = {}
    @Environment(\.webAuthenticationSession) private var webAuthenticationSession
    @Environment(\.authorizationController) private var authorizationController

    var body: some View {
        Button("Add \(provider.name)") {
            Task { await link() }
        }
        .disabled(isBusy)
    }

    private func link() async {
        isBusy = true
        error = nil
        defer { isBusy = false }
        do {
            let credential = switch provider {
            case .apple: try await AppleSignInFlow.credential(authorizationController)
            case .google: try await GoogleSignInFlow.credential(webAuthenticationSession)
            }
            guard let credential else { return }
            try await location.linkSso(credential)
            onLinked()
        } catch {
            self.error = error.localizedDescription
        }
    }
}

/// Which sign-ins the account has, on the account sheet: add one, or remove one. The server refuses to remove the only
/// way in.
struct SsoAccountSection: View {
    var location: LocationManager
    @State private var isBusy = false
    @State private var error: String?

    var body: some View {
        let linked = location.ssoIdentities
        // One already added can be removed even while the server's switch is off.
        let shown = SsoProvider.allCases.filter { linked.contains($0) || location.ssoProviders.contains($0) }
        if !shown.isEmpty {
            Section {
                ForEach(shown) { provider in
                    if linked.contains(provider) {
                        HStack {
                            Text(provider.name)
                            Spacer()
                            Button("Remove", role: .destructive) {
                                Task { await remove(provider) }
                            }
                            .buttonStyle(.borderless)
                            .disabled(isBusy)
                            .accessibilityLabel("Remove \(provider.name)")
                        }
                    } else {
                        SsoLinkButton(provider: provider, location: location, isBusy: $isBusy, error: $error)
                    }
                }
                if let error {
                    Text(error).foregroundStyle(.red)
                }
            } header: {
                Text("Sign in with")
            } footer: {
                if linked.isEmpty {
                    Text("Sign in with one tap next time. You keep your groups and crew.")
                }
            }
        }
    }

    private func remove(_ provider: SsoProvider) async {
        isBusy = true
        error = nil
        defer { isBusy = false }
        do {
            try await location.unlinkSso(provider)
        } catch {
            self.error = error.localizedDescription
        }
    }
}

/// When to show "Sign in with one tap next time" to someone who signs in with a password. Adding Apple or Google now
/// keeps them on this account; pressing "Continue with Apple" while signed out could start an empty one. Asked once,
/// then once more after 30 days, then never.
enum SsoPrompt {
    private static let askedAtKey = "ssoPromptAskedAt"
    private static let countKey = "ssoPromptCount"
    static let interval: TimeInterval = 30 * 24 * 60 * 60

    static func shouldAsk(
        user: AppUser?, providers: [SsoProvider], timesAsked: Int, lastAsked: Date?, now: Date = Date()
    ) -> Bool {
        guard let user, user.isGuest != true, SsoProvider.known(user.identities).isEmpty, !providers.isEmpty else {
            return false
        }
        guard timesAsked > 0, let lastAsked else { return true }
        return timesAsked < 2 && now.timeIntervalSince(lastAsked) >= interval
    }

    static var lastAsked: Date? { UserDefaults.standard.object(forKey: askedAtKey) as? Date }
    static var timesAsked: Int { UserDefaults.standard.integer(forKey: countKey) }

    static func markAsked(_ now: Date = Date()) {
        UserDefaults.standard.set(now, forKey: askedAtKey)
        UserDefaults.standard.set(timesAsked + 1, forKey: countKey)
    }
}

/// The card itself.
struct AddSsoSheet: View {
    var location: LocationManager
    @Environment(\.dismiss) private var dismiss
    @State private var isBusy = false
    @State private var error: String?

    var body: some View {
        let providers = location.ssoProviders
        ScrollView {
            VStack(alignment: .leading, spacing: 12) {
                Text("Sign in with one tap next time")
                    .font(.app(.title2, weight: .bold))
                    .accessibilityAddTraits(.isHeader)
                Text("Add \(providers.map(\.name).joined(separator: " or ")) to this account now, and you'll keep your groups and crew.")
                if let error {
                    Text(error).foregroundStyle(.red)
                }
                ForEach(providers) { provider in
                    SsoLinkButton(
                        provider: provider, location: location, isBusy: $isBusy, error: $error, onLinked: { dismiss() }
                    )
                    .buttonStyle(WideButtonStyle())
                }
                Button("Not now") { dismiss() }
                    .frame(maxWidth: .infinity, minHeight: 44)
            }
            .font(.app(.body))
            .fixedSize(horizontal: false, vertical: true)
            .padding(24)
        }
        .presentationDetents([.medium, .large])
    }

    private struct WideButtonStyle: ButtonStyle {
        @Environment(\.isEnabled) private var isEnabled

        func makeBody(configuration: Configuration) -> some View {
            configuration.label
                .font(.app(.headline))
                .foregroundStyle(Color(.systemBackground))
                .frame(maxWidth: .infinity, minHeight: 48)
                .background(Color(.label), in: RoundedRectangle(cornerRadius: 6))
                .opacity(!isEnabled ? 0.4 : configuration.isPressed ? 0.7 : 1)
        }
    }
}
