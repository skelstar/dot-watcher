import Foundation
import Security
import SwiftUI

// Trip links: a watch link that lasts days rather than one run (.ai/plans/trip-links.md). The server keeps only a hash
// of the link, so the phone that made it remembers the address, to share it again the next day. Any phone on the
// account can see that one is on, and turn it off.

/// One of the account's trip links that still works, from `GET /casual/watch-links`.
struct TripLink: Identifiable, Equatable {
    let id: String
    let expiresAt: Date
}

/// The trip link this phone made, with its address.
struct SavedTripLink: Codable, Equatable {
    let id: String
    let url: URL
    let expiresAt: Date
    /// Whose it is, so another account on this phone never gets it.
    let userId: String

    private static let account = "DotWatcherTripLink"
    private static var query: [String: Any] {
        [kSecClass as String: kSecClassGenericPassword, kSecAttrAccount as String: account]
    }

    /// In the Keychain, not UserDefaults: anyone with the address can see where this person is.
    static func read() -> SavedTripLink? {
        var query = query
        query[kSecReturnData as String] = true
        query[kSecMatchLimit as String] = kSecMatchLimitOne
        var item: CFTypeRef?
        guard SecItemCopyMatching(query as CFDictionary, &item) == errSecSuccess, let data = item as? Data else { return nil }
        return try? JSONDecoder().decode(SavedTripLink.self, from: data)
    }

    static func store(_ link: SavedTripLink?) {
        SecItemDelete(query as CFDictionary)
        guard let link, let data = try? JSONEncoder().encode(link) else { return }
        var item = query
        item[kSecValueData as String] = data
        SecItemAdd(item as CFDictionary, nil)
    }
}

/// How long a link from "Share your run" works: until the run ends, or for a number of days (the server takes only these).
enum WatchLinkLength: Int, CaseIterable, Identifiable {
    case run = 0
    case days3 = 3
    case week = 7
    case twoWeeks = 14

    var id: Int { rawValue }

    var label: String {
        switch self {
        case .run: "This run"
        case .days3: "3 days"
        case .week: "1 week"
        case .twoWeeks: "2 weeks"
        }
    }

    /// "Sat 3 Jan, 2:14 pm", as a group's end time is written.
    static func endText(_ date: Date) -> String {
        date.formatted(.dateTime.weekday(.abbreviated).day().month(.abbreviated).hour().minute())
    }
}

/// "Who can see me": a trip link is on, until when, and a button to turn it off. Works when not out, so a link can't be
/// forgotten between runs. Nothing when none is on.
struct TripLinkSeesYouLine: View {
    var casual: CasualStore
    @State private var confirming = false

    var body: some View {
        if let until = casual.tripLinkUntil {
            VStack(alignment: .leading, spacing: 6) {
                HStack(alignment: .center, spacing: 10) {
                    VStack(alignment: .leading, spacing: 2) {
                        Text("Trip link").font(.app(.headline))
                        Text("Anyone with the link, whenever you're out, until \(WatchLinkLength.endText(until))")
                            .font(.app(.subheadline)).foregroundStyle(.secondary)
                            .fixedSize(horizontal: false, vertical: true)
                    }
                    Spacer(minLength: 4)
                    Button("Turn off", role: .destructive) { confirming = true }
                        .buttonStyle(.bordered)
                        .disabled(casual.isTurningOffLinks)
                }
                if let error = casual.turnOffError {
                    Text(error).font(.app(.footnote)).foregroundStyle(.red)
                }
            }
            .turnOffLinksDialog(isPresented: $confirming) { Task { await casual.turnOffWatchLinks() } }
        }
    }
}

extension View {
    /// Asked before turning off a trip link: people may have been sent it for days, and it can't be turned on again.
    func turnOffLinksDialog(isPresented: Binding<Bool>, onTurnOff: @escaping () -> Void) -> some View {
        confirmationDialog("Turn off all your links?", isPresented: isPresented, titleVisibility: .visible) {
            Button("Turn off links", role: .destructive, action: onTurnOff)
        } message: {
            Text("Your trip link and any link to this run stop working for everyone you sent them to. You can make a new one, but it will have a different address.")
        }
    }
}
