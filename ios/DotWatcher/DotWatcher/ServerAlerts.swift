import Foundation
import UserNotifications

/// A notification the server decided this person should get (see .ai/plans/server-notifications.md).
struct ServerAlert: Decodable {
    let id: String
    let kind: String
    let title: String
    let body: String
    /// What a tap opens: "go_map", "group:{sessionId}", "join:{sessionId}", or nil for just the app.
    let tap: String?
}

private struct TakeAlertsResponse: Decodable {
    let alerts: [ServerAlert]
}

/// Server notifications on this phone. A reply the phone already gets (the Go post, `GET /casual/live`, `GET /me`)
/// carries `alerts`, the number waiting; this takes them from the server and shows each one as a local notification,
/// with the alert's id as its identifier so it can't show twice. No push service. The phone's own switches decide
/// which kinds are shown: the server sends them all.
@MainActor
final class ServerAlerts {
    static let shared = ServerAlerts()

    /// Identifier prefix: a tap on one of these is routed by `SatelliteAlerts`' delegate (the app's only one).
    nonisolated static let identifierPrefix = "server-"
    /// The `tap` value, in the notification's userInfo.
    nonisolated static let tapKey = "tap"
    /// The alert's id, in the notification's userInfo, for reporting the tap.
    nonisolated static let idKey = "alertId"

    private var isTaking = false

    /// A reply said `count` alerts are waiting. Takes them unless that's already happening.
    func handle(count: Int?, location: LocationManager) {
        guard let count, count > 0, !isTaking else { return }
        Task { await take(location: location) }
    }

    private func take(location: LocationManager) async {
        isTaking = true
        defer { isTaking = false }
        guard let response: TakeAlertsResponse = try? await location.send(path: "/me/alerts/take", method: "POST") else {
            return
        }
        for alert in response.alerts where wants(alert.kind, location: location) {
            show(alert)
            await report(alert.id, seen: "shown", location: location)
        }
    }

    /// The phone's switches: Crew alerts for `crew_joined`, Groups near you for `group_nearby`. Everything else,
    /// including `group_joined` (which the organiser chose for that group), is shown.
    private func wants(_ kind: String, location: LocationManager) -> Bool {
        switch kind {
        case "crew_joined": return location.crewOutAlertsEnabled
        case "group_nearby": return location.groupsNearbyAlertsEnabled
        default: return true
        }
    }

    private func show(_ alert: ServerAlert) {
        let content = UNMutableNotificationContent()
        content.title = alert.title
        content.body = alert.body
        content.sound = .default
        var info: [String: String] = [Self.idKey: alert.id]
        if let tap = alert.tap { info[Self.tapKey] = tap }
        content.userInfo = info
        UNUserNotificationCenter.current().add(
            UNNotificationRequest(identifier: Self.identifierPrefix + alert.id, content: content, trigger: nil))
    }

    /// Tells the server the alert was shown or tapped. Best effort: a failure changes nothing on the phone.
    func report(_ id: String, seen: String, location: LocationManager) async {
        guard let body = try? JSONSerialization.data(withJSONObject: ["seen": seen]) else { return }
        _ = try? await location.sendAuthorizedData(
            path: "/me/alerts/\(id)/seen", method: "POST", body: body, contentType: "application/json")
    }
}

extension Notification.Name {
    /// Posted when someone taps a server notification. `object` is its `tap` value (a String), or nil.
    nonisolated static let serverAlertTapped = Notification.Name("serverAlertTapped")
}
