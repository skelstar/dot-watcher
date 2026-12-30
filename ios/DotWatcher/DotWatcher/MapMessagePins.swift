import CoreLocation
import SwiftUI
import UIKit

/// A message pin dropped on the map: by someone in a named session (`GET /sessions/{id}/pins`), or on a
/// Go run by this person or their crew (inside `GET /casual/live`). `isMine` and `canDelete` are
/// worked out by the server for this viewer. See .ai/plans/session-map-pins.md.
struct MapMessagePin: Decodable, Identifiable, Equatable {
    let id: String
    /// The name this viewer knows the author by.
    let author: String
    let latitude: Double
    let longitude: Double
    let message: String
    let createdAt: String
    let isMine: Bool?
    let canDelete: Bool?
    /// Dropped by the group's organiser. Absent from an older server.
    let isOrganiser: Bool?
    /// The author's number, when their group shows people by number. Absent otherwise, and from an older server.
    let raceNumber: String?

    var coordinate: CLLocationCoordinate2D { CLLocationCoordinate2D(latitude: latitude, longitude: longitude) }

    /// The message as the opened card shows it, ending with its author's initials: "Water here - SK".
    /// In a group shown by number it is the whole number: "Water here - 214".
    var signedMessage: String {
        if let raceNumber { return "\(message) - \(raceNumber)" }
        let words = author.split(whereSeparator: \.isWhitespace)
        guard let first = words.first, let last = words.last else { return message }
        let initials = words.count == 1 ? String(first.prefix(2)) : String([first.prefix(1), last.prefix(1)].joined())
        return "\(message) - \(initials.uppercased())"
    }

    /// The server sends fractional seconds (up to seven digits), which `ISO8601DateFormatter` can't
    /// always read, so they are dropped first: second precision is plenty for "5 min ago".
    var createdDate: Date? {
        let whole = createdAt.replacingOccurrences(of: #"\.\d+"#, with: "", options: .regularExpression)
        return positionTimestampParser.date(from: whole)
    }

    static let maxMessageLength = 140
}

/// What the map shell needs to show and manage one source's message pins.
/// The "map-pins" feature: message pins are shown, and can be dropped, only for accounts granted it. Off for the
/// App Store until a pin can be reported (guideline 1.2).
let mapPinsFeature = "map-pins"

struct MessagePinActions {
    let pins: [MapMessagePin]
    /// Whether press-and-hold drops a pin (runners only, and only while out on Go).
    let canDrop: Bool
    /// Who will see a new pin, for the drop sheet.
    let audience: String
    let drop: (CLLocationCoordinate2D, String) async throws -> Void
    /// How many more pins this person can drop.
    let pinsLeft: Int
    let delete: (MapMessagePin) async throws -> Void
    /// Whether these are a group's pins, which are coloured by role rather than like their owners' dots.
    var inGroup = true
}

/// How many pins one person may have on a map: the server's `MapPinRules`, which is what enforces them.
/// The count worked out from these doesn't know about a session's 50 altogether.
enum MapPinAllowance {
    static let organiser = 10
    static let member = 1
    static let go = 3

    static func left(of allowance: Int, after pins: [MapMessagePin]) -> Int {
        max(0, allowance - pins.filter { $0.isMine == true }.count)
    }
}

/// A coordinate the person pressed and held on, waiting for the message.
struct PendingMessagePin: Identifiable {
    let id = UUID()
    let coordinate: CLLocationCoordinate2D
}

/// How big message pins are drawn on the maps. A per-device preference; never sent to the server.
enum MessagePinSize: String, CaseIterable, Identifiable {
    case small
    case medium
    case large

    var id: String { rawValue }

    var label: String {
        switch self {
        case .small: return "Small"
        case .medium: return "Medium"
        case .large: return "Large"
        }
    }

    /// Medium is the size pins were before this setting existed.
    var scale: CGFloat {
        switch self {
        case .small: return 0.75
        case .medium: return 1
        case .large: return 1.4
        }
    }
}

/// A pin on the map: a drawing pin with a coloured head (see `color(for:)`), its needle's tip on the spot. Drawn above the runners' dots.
/// The marker frame is centred on the coordinate, so the pin sits in its top half.
struct MessagePinMarker: View {
    static let headSize: CGFloat = 18
    static let needleLength: CGFloat = 12
    static let pinHeight: CGFloat = headSize + needleLength
    var size: MessagePinSize = .medium
    /// Off for the picture in Settings, which sits in the middle of its tile.
    var isOnMap = true

    /// Tall enough that the needle's tip lands on the frame's centre.
    static func markerSize(for size: MessagePinSize) -> CGSize {
        CGSize(width: 40 * size.scale, height: pinHeight * size.scale * 2 + 4)
    }

    /// This person's own pins, the organiser's, and everyone else's.
    static let mineColor = Color(red: 0x1F / 255, green: 0x6F / 255, blue: 0xEB / 255)
    static let organiserColor = Color(red: 0xE0 / 255, green: 0x2D / 255, blue: 0x2D / 255)
    static let otherColor = Color(red: 0x4B / 255, green: 0x55 / 255, blue: 0x63 / 255)

    /// In a group, by role; your own stay blue even when you are the organiser. Outside one, the colour of the
    /// owner's dot.
    static func color(for pin: MapMessagePin, inGroup: Bool) -> Color {
        if !inGroup {
            return pin.isMine == true ? RunnerColorPalette.currentUser : RunnerColorPalette.color(for: pin.author)
        }
        if pin.isMine == true { return mineColor }
        return pin.isOrganiser == true ? organiserColor : otherColor
    }

    /// The head's colour; the picture in Settings shows your own.
    var color: Color = MessagePinMarker.mineColor

    var body: some View {
        VStack(spacing: -1) {
            ZStack {
                Circle().fill(color)
                Circle().stroke(.white.opacity(0.9), lineWidth: 1.5)
                // The shine: a short white arc on the upper left of the head.
                Circle()
                    .trim(from: 0.56, to: 0.72)
                    .stroke(.white, style: StrokeStyle(lineWidth: 2, lineCap: .round))
                    .frame(width: Self.headSize * 0.6, height: Self.headSize * 0.6)
            }
            .frame(width: Self.headSize, height: Self.headSize)
            .zIndex(1)
            PinNeedle()
                .fill(Color(white: 0.15))
                .frame(width: 4, height: Self.needleLength)
        }
        .shadow(color: .black.opacity(0.3), radius: 1.5, y: 1)
        .frame(height: Self.pinHeight)
        // Scaled from the needle's tip on the map, so the tip stays on the spot at every size.
        .scaleEffect(size.scale, anchor: isOnMap ? .bottom : .center)
        .offset(y: isOnMap ? -Self.pinHeight / 2 : 0)
        .accessibilityLabel("Message pin")
    }
}

/// The drawing pin's needle: a narrow bar ending in a point.
private struct PinNeedle: Shape {
    func path(in rect: CGRect) -> Path {
        let point = min(rect.width, rect.height / 3)
        var path = Path()
        path.move(to: CGPoint(x: rect.minX, y: rect.minY))
        path.addLine(to: CGPoint(x: rect.maxX, y: rect.minY))
        path.addLine(to: CGPoint(x: rect.maxX, y: rect.maxY - point))
        path.addLine(to: CGPoint(x: rect.midX, y: rect.maxY))
        path.addLine(to: CGPoint(x: rect.minX, y: rect.maxY - point))
        path.closeSubpath()
        return path
    }
}

/// Typing the message for a pin about to be dropped where the person pressed.
struct DropMessagePinSheet: View {
    let audience: String
    let pinsLeft: Int
    let onDrop: (String) async throws -> Void

    @Environment(\.dismiss) private var dismiss
    @State private var message = ""
    @State private var isSending = false
    @State private var error: String?
    @FocusState private var isFocused: Bool

    private var trimmed: String { message.trimmingCharacters(in: .whitespacesAndNewlines) }

    var body: some View {
        NavigationStack {
            Form {
                Section {
                    TextField("Water here, turn left…", text: $message, axis: .vertical)
                        .lineLimit(2...5)
                        .focused($isFocused)
                        .onChange(of: message) { _, new in
                            if new.count > MapMessagePin.maxMessageLength {
                                message = String(new.prefix(MapMessagePin.maxMessageLength))
                            }
                        }
                } footer: {
                    VStack(alignment: .leading, spacing: 4) {
                        HStack(alignment: .top) {
                            Text(audience)
                            Spacer()
                            Text("\(message.count)/\(MapMessagePin.maxMessageLength)")
                                .monospacedDigit()
                        }
                        Text(pinsLeft == 0 ? "No pins left" : pinsLeft == 1 ? "1 pin left" : "\(pinsLeft) pins left")
                            .fontWeight(.semibold)
                    }
                }
                if let error {
                    Section { Text(error).foregroundStyle(.red) }
                }
            }
            .navigationTitle("Drop a pin")
            .navigationBarTitleDisplayMode(.inline)
            .toolbar {
                ToolbarItem(placement: .cancellationAction) {
                    Button("Cancel") { dismiss() }
                }
                ToolbarItem(placement: .confirmationAction) {
                    Button("Drop") { Task { await send() } }
                        .disabled(trimmed.isEmpty || isSending || pinsLeft == 0)
                }
            }
            .onAppear { isFocused = true }
        }
    }

    private func send() async {
        isSending = true
        error = nil
        defer { isSending = false }
        do {
            try await onDrop(trimmed)
            dismiss()
        } catch {
            self.error = error.localizedDescription
        }
    }
}

/// A tapped pin's message, or a tapped GPX waypoint's name and description, in a see-through white square above it.
/// It stays until the pin or the card is tapped again, and several can be open at once. The person who dropped the pin also gets a trash can. Pressing
/// and holding a card drags it away from its pin; a thin line then joins them. Map markers take no touches, so the
/// map finds taps on the card and the trash can from `tapArea` and `trashArea`.
struct MessagePinCard: View {
    let message: String
    let canDelete: Bool

    static let maxWidth: CGFloat = 240
    static let fontSize: CGFloat = 15
    static let horizontalPadding: CGFloat = 6
    static let verticalPadding: CGFloat = 5
    static let trashWidth: CGFloat = 32
    /// Between the pin's head and the card's bottom edge.
    static let gap: CGFloat = 6
    /// A card let go closer than this to its usual place goes back there.
    static let snapDistance: CGFloat = 16
    static let ink = Color(red: 0x14 / 255, green: 0x18 / 255, blue: 0x1F / 255)
    static let lineColor = Color(red: 0x3C / 255, green: 0x41 / 255, blue: 0x49 / 255)

    /// The card's size for a message, measured with UIKit in the same font, so the map knows where taps land.
    static func size(message: String, canDelete: Bool) -> CGSize {
        let font = UIFont(name: AppFont.postScriptName(.semibold), size: fontSize)
            ?? .systemFont(ofSize: fontSize, weight: .semibold)
        let trailing = canDelete ? trashWidth : horizontalPadding
        let text = (message as NSString).boundingRect(
            with: CGSize(width: maxWidth - horizontalPadding - trailing, height: .greatestFiniteMagnitude),
            options: [.usesLineFragmentOrigin, .usesFontLeading],
            attributes: [.font: font],
            context: nil)
        // A little slack, so SwiftUI's own measuring never wraps a line UIKit didn't.
        let width = min(maxWidth, horizontalPadding + ceil(text.width) + 2 + trailing)
        return CGSize(width: width, height: max(ceil(text.height), 20) + 2 * verticalPadding)
    }

    /// What a card belongs to: a message pin or a GPX waypoint. Distances are in points from its spot on the map.
    struct Anchor {
        /// How far above the spot the card's bottom edge sits when it hasn't been moved.
        let lift: CGFloat
        /// Where a moved card's line starts.
        let lineStart: CGPoint

        /// Above the pin's head, the line starting at the head's middle (the needle's tip is on the spot).
        static func pin(_ size: MessagePinSize) -> Anchor {
            Anchor(
                lift: MessagePinMarker.pinHeight * size.scale + gap,
                lineStart: CGPoint(x: 0, y: -(MessagePinMarker.pinHeight - MessagePinMarker.headSize / 2) * size.scale))
        }

        /// Above the waypoint's icon, which is centred on the spot.
        static func waypoint(_ kind: GpxWaypointKind, _ size: MessagePinSize) -> Anchor {
            Anchor(lift: WaypointIcon.side(of: kind, size: size) / 2 + gap, lineStart: .zero)
        }
    }

    /// The whole card, in points from the pin's spot on screen, moved by `offset` from just above the pin.
    static func tapArea(card: CGSize, anchor: Anchor, offset: CGSize = .zero) -> CGRect {
        CGRect(x: -card.width / 2, y: -(anchor.lift + card.height), width: card.width, height: card.height)
            .offsetBy(dx: offset.width, dy: offset.height)
    }

    /// The card's marker frame, centred on the pin's spot, big enough for the card wherever it has been moved.
    static func markerSize(card: CGSize, anchor: Anchor, offset: CGSize = .zero) -> CGSize {
        let area = tapArea(card: card, anchor: anchor, offset: offset)
        let head = anchor.lineStart
        return CGSize(
            width: 2 * max(abs(area.minX), abs(area.maxX)),
            height: 2 * max(abs(area.minY), abs(area.maxY), abs(head.y)))
    }

    /// The trash can's end of the card, reaching a little past its top and right edges so a finger finds it on a
    /// slim card. Not past its bottom: on a short message the trash can sits right above the pin, which must still
    /// close the card.
    static func trashArea(card: CGSize, anchor: Anchor, offset: CGSize = .zero) -> CGRect {
        let whole = tapArea(card: card, anchor: anchor, offset: offset)
        let reach: CGFloat = 8
        return CGRect(
            x: whole.maxX - trashWidth - 4, y: whole.minY - reach,
            width: trashWidth + 4 + reach, height: whole.height + reach)
    }

    var body: some View {
        HStack(alignment: .top, spacing: 0) {
            Text(message)
                .font(.app(size: Self.fontSize, weight: .semibold))
                .foregroundStyle(Self.ink)
                .fixedSize(horizontal: false, vertical: true)
                .frame(maxWidth: .infinity, alignment: .leading)
            if canDelete {
                Image(systemName: "trash")
                    .font(.system(size: 16, weight: .semibold))
                    .foregroundStyle(.red)
                    .frame(width: Self.trashWidth, height: 20)
                    .accessibilityLabel("Delete pin")
            }
        }
        .padding(.leading, Self.horizontalPadding)
        .padding(.trailing, canDelete ? 0 : Self.horizontalPadding)
        .padding(.vertical, Self.verticalPadding)
        .background(Color.white.opacity(0.7))
    }
}

/// A `MessagePinCard` placed in its marker frame (`MessagePinCard.markerSize`): just above the pin, or moved by
/// `offset` with a thin line from the pin's head to the card's nearest edge.
struct MessagePinCardMarker: View {
    let message: String
    let canDelete: Bool
    let card: CGSize
    let anchor: MessagePinCard.Anchor
    var offset: CGSize = .zero

    var body: some View {
        let frame = MessagePinCard.markerSize(card: card, anchor: anchor, offset: offset)
        let centre = CGPoint(x: frame.width / 2, y: frame.height / 2)
        let area = MessagePinCard.tapArea(card: card, anchor: anchor, offset: offset)
            .offsetBy(dx: centre.x, dy: centre.y)
        let head = anchor.lineStart
        let start = CGPoint(x: centre.x + head.x, y: centre.y + head.y)
        ZStack(alignment: .topLeading) {
            if offset != .zero {
                Path { path in
                    path.move(to: start)
                    path.addLine(to: CGPoint(
                        x: min(max(start.x, area.minX), area.maxX),
                        y: min(max(start.y, area.minY), area.maxY)))
                }
                .stroke(MessagePinCard.lineColor, lineWidth: 1)
            }
            MessagePinCard(message: message, canDelete: canDelete)
                .frame(width: card.width)
                .position(x: area.midX, y: area.midY)
        }
        .frame(width: frame.width, height: frame.height)
    }
}

/// Which pins' and waypoints' cards are open and where each was moved to, kept on this phone (UserDefaults) so they
/// come back after leaving the map or restarting the app. Entries untouched for two weeks are dropped; Go pins go when the
/// run ends and session pins with the session, so nothing needs them longer.
struct MessagePinCards: Codable, Equatable {
    struct Entry: Codable, Equatable {
        var isOpen: Bool
        var dx: Double
        var dy: Double
        var touched: Date
    }

    private(set) var entries: [String: Entry] = [:]

    private static let key = "messagePinCards"
    private static let keepFor: TimeInterval = 14 * 24 * 60 * 60

    static func load() -> MessagePinCards {
        guard let data = UserDefaults.standard.data(forKey: key),
              var cards = try? JSONDecoder().decode(MessagePinCards.self, from: data)
        else { return MessagePinCards() }
        let cutoff = Date().addingTimeInterval(-keepFor)
        cards.entries = cards.entries.filter { $0.value.touched > cutoff }
        return cards
    }

    func save() {
        if let data = try? JSONEncoder().encode(self) { UserDefaults.standard.set(data, forKey: Self.key) }
    }

    var openIds: Set<String> { Set(entries.filter { $0.value.isOpen }.keys) }

    func offset(for id: String) -> CGSize {
        entries[id].map { CGSize(width: $0.dx, height: $0.dy) } ?? .zero
    }

    /// Opens a closed card, closes an open one. A card closed and opened again comes back where it was moved to.
    mutating func toggle(_ id: String) {
        var entry = entries[id] ?? Entry(isOpen: false, dx: 0, dy: 0, touched: Date())
        entry.isOpen.toggle()
        entry.touched = Date()
        entries[id] = entry
    }

    mutating func close(_ id: String) {
        guard var entry = entries[id] else { return }
        entry.isOpen = false
        entry.touched = Date()
        entries[id] = entry
    }

    /// Where the card was let go, from just above its pin; close enough to there, it goes back.
    mutating func move(_ id: String, to offset: CGSize) {
        var entry = entries[id] ?? Entry(isOpen: true, dx: 0, dy: 0, touched: Date())
        let snaps = hypot(offset.width, offset.height) < MessagePinCard.snapDistance
        entry.dx = snaps ? 0 : offset.width
        entry.dy = snaps ? 0 : offset.height
        entry.touched = Date()
        entries[id] = entry
    }

    mutating func forget(_ id: String) { entries[id] = nil }
}
