import UIKit

/// How a GPX waypoint is drawn on the map: a white square tile with a dark glyph, so it reads as a map symbol rather
/// than a person or a message. A tent for an aid station, a fork and knife for food, a drop for water, and an "i" for
/// anything else. Follows the Pin size setting. See .ai/plans/gpx-waypoints.md.
enum WaypointIcon {
    private static let tileSide: CGFloat = 22
    private static let ink = UIColor(red: 0x3C / 255, green: 0x41 / 255, blue: 0x49 / 255, alpha: 1)

    /// The image's name in the map's style.
    static func name(of kind: GpxWaypointKind, size: MessagePinSize) -> String {
        "waypoint-\(kind)-\(size.rawValue)"
    }

    /// Its width and height on the map.
    static func side(for size: MessagePinSize) -> CGFloat { tileSide * size.scale }

    static func image(of kind: GpxWaypointKind, size: MessagePinSize) -> UIImage {
        let side = side(for: size)
        let bounds = CGRect(x: 0, y: 0, width: side, height: side)
        return UIGraphicsImageRenderer(bounds: bounds).image { _ in
            let tile = UIBezierPath(roundedRect: bounds.insetBy(dx: 0.5, dy: 0.5), cornerRadius: 4 * size.scale)
            UIColor.white.setFill()
            tile.fill()
            ink.setStroke()
            tile.lineWidth = 1
            tile.stroke()

            let configuration = UIImage.SymbolConfiguration(pointSize: 12 * size.scale, weight: .semibold)
            guard let glyph = UIImage(systemName: symbol(for: kind), withConfiguration: configuration)?
                .withTintColor(ink, renderingMode: .alwaysOriginal)
            else { return }
            glyph.draw(at: CGPoint(x: (side - glyph.size.width) / 2, y: (side - glyph.size.height) / 2))
        }
    }

    private static func symbol(for kind: GpxWaypointKind) -> String {
        switch kind {
        case .aid: "tent.fill"
        case .food: "fork.knife"
        case .water: "drop.fill"
        case .other: "info"
        }
    }
}
