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

    var coordinate: CLLocationCoordinate2D { CLLocationCoordinate2D(latitude: latitude, longitude: longitude) }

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
    let delete: (MapMessagePin) async throws -> Void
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

/// A pin on the map: a drawing pin with a red head, its needle's tip on the spot. Drawn above the runners' dots.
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

    private static let red = Color(red: 0xE0 / 255, green: 0x2D / 255, blue: 0x2D / 255)

    var body: some View {
        VStack(spacing: -1) {
            ZStack {
                Circle().fill(Self.red)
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
                    HStack(alignment: .top) {
                        Text(audience)
                        Spacer()
                        Text("\(message.count)/\(MapMessagePin.maxMessageLength)")
                            .monospacedDigit()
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
                        .disabled(trimmed.isEmpty || isSending)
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

/// A tapped pin's message, in a see-through white square above the pin. It stays until the pin or the card is
/// tapped again, and several can be open at once. The person who dropped the pin also gets a trash can. Map markers take no touches, so the map
/// finds taps on the card and the trash can from `tapArea(for:)` and `trashArea(for:)`.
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
    private static let ink = Color(red: 0x14 / 255, green: 0x18 / 255, blue: 0x1F / 255)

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

    /// How far above the pin's spot (its needle's tip) the card's bottom edge sits.
    static func lift(for size: MessagePinSize) -> CGFloat { MessagePinMarker.pinHeight * size.scale + gap }

    /// The card's marker frame, centred on the pin's spot: the card fills the top of its upper half.
    static func markerSize(card: CGSize, pinSize: MessagePinSize) -> CGSize {
        CGSize(width: card.width, height: 2 * (lift(for: pinSize) + card.height))
    }

    /// The whole card, in points from the pin's spot on screen.
    static func tapArea(card: CGSize, pinSize: MessagePinSize) -> CGRect {
        CGRect(x: -card.width / 2, y: -(lift(for: pinSize) + card.height), width: card.width, height: card.height)
    }

    /// The trash can's end of the card, reaching a little past its top and right edges so a finger finds it on a
    /// slim card. Not past its bottom: on a short message the trash can sits right above the pin, which must still
    /// close the card.
    static func trashArea(card: CGSize, pinSize: MessagePinSize) -> CGRect {
        let whole = tapArea(card: card, pinSize: pinSize)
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

/// A `MessagePinCard` placed in its marker frame (`MessagePinCard.markerSize`): its bottom edge just above the pin.
struct MessagePinCardMarker: View {
    let pin: MapMessagePin
    let card: CGSize
    let pinSize: MessagePinSize

    var body: some View {
        VStack(spacing: 0) {
            MessagePinCard(message: pin.message, canDelete: pin.isMine == true)
                .frame(width: card.width)
                .frame(height: card.height + MessagePinCard.lift(for: pinSize), alignment: .top)
            Spacer(minLength: 0)
        }
    }
}
