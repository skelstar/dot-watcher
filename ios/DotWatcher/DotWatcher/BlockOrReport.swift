import SwiftUI

/// Someone a touch and hold picked on a map, to block or report.
struct BlockOrReportTarget: Identifiable, Equatable {
    /// The name on their dot.
    let name: String
    /// Their account. Nil when the phone doesn't know it yet (an older server, or a list not yet loaded):
    /// then they can still be reported, but not blocked.
    let userId: String?
    var id: String { name }
}

/// The Block / Report choice for someone on the session map or the Go map. Blocking goes through the server
/// (`POST /me/blocks/{userId}`). Reporting opens an email to support with who and where filled in, as the
/// server has no way to send mail (see .ai/plans/app-store-public-release.md, step 4).
struct BlockOrReportDialog: ViewModifier {
    @Binding var target: BlockOrReportTarget?
    /// Where they were seen, for the report email: "the session ABC123", "the Go map".
    let place: String
    /// What blocking does, under the dialog's title.
    let blockMessage: (BlockOrReportTarget) -> String
    let block: (BlockOrReportTarget, String) async throws -> Void

    @Environment(\.openURL) private var openURL
    @State private var blockError: String?

    func body(content: Content) -> some View {
        content
            .confirmationDialog(
                target?.name ?? "",
                isPresented: Binding(get: { target != nil }, set: { if !$0 { target = nil } }),
                titleVisibility: .visible,
                presenting: target
            ) { person in
                if let userId = person.userId {
                    Button("Block \(person.name)", role: .destructive) {
                        Task {
                            do { try await block(person, userId) } catch { blockError = error.localizedDescription }
                        }
                    }
                }
                Button("Report \(person.name)") {
                    if let url = Self.reportURL(for: person, place: place) { openURL(url) }
                }
                Button("Cancel", role: .cancel) {}
            } message: { person in
                Text(person.userId == nil
                     ? "Report them to DotWatcher by email."
                     : blockMessage(person) + " Or report them to DotWatcher by email.")
            }
            .alert("Couldn't block user", isPresented: Binding(
                get: { blockError != nil },
                set: { if !$0 { blockError = nil } }
            )) {
                Button("OK", role: .cancel) {}
            } message: {
                if let blockError { Text(blockError) }
            }
    }

    static let supportEmail = "dotwatchr@skelstar.io"

    /// A `mailto:` link to support with who, where and when, and room to say what happened.
    static func reportURL(for person: BlockOrReportTarget, place: String, now: Date = Date()) -> URL? {
        let when = ISO8601DateFormatter().string(from: now)
        let body = """
            What happened?



            ---
            Name on the map: \(person.name)
            Account: \(person.userId ?? "unknown")
            Seen on: \(place)
            Reported at: \(when)
            """
        var components = URLComponents()
        components.scheme = "mailto"
        components.path = supportEmail
        components.queryItems = [
            URLQueryItem(name: "subject", value: "Report: \(person.name)"),
            URLQueryItem(name: "body", value: body),
        ]
        return components.url
    }
}

extension View {
    func blockOrReportDialog(
        target: Binding<BlockOrReportTarget?>,
        place: String,
        blockMessage: @escaping (BlockOrReportTarget) -> String,
        block: @escaping (BlockOrReportTarget, String) async throws -> Void
    ) -> some View {
        modifier(BlockOrReportDialog(target: target, place: place, blockMessage: blockMessage, block: block))
    }
}
