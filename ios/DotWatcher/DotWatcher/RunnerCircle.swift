import SwiftUI

struct RunnerCircle: View {
    let name: String
    /// What the label is drawn from, when that isn't `name` (a crew nickname, say). Defaults to `name`.
    var label: String?
    var size: CGFloat = 40
    var isHighlighted: Bool = false
    /// Overrides the label's font size, decoupling it from `size` (the circle's diameter).
    /// Defaults to the usual proportional sizing.
    var fontSize: CGFloat?
    /// Overrides the circle's fill color (and switches the label to white for contrast).
    /// Defaults to the usual accent/gray behavior driven by `isHighlighted`.
    var fillColor: Color?
    /// Overrides the label's colour (white on `fillColor` otherwise): the full colour on a faint fill.
    var labelColor: Color?
    /// When true, renders a dashed outline with a transparent fill instead of `fillColor` —
    /// signals this runner hasn't sent a position in a while (see `MapPinAge.disconnectedAfter`).
    /// The initials stay visible, colored with `fillColor`, so who-is-who is still readable.
    var isDisconnected: Bool = false
    /// Draws the whole label, shrunk to fit, rather than two letters: a race number (.ai/plans/scan-and-run.md), where
    /// 1032 cut to "10" would be someone else.
    var showsWholeLabel: Bool = false

    private static let highlightColor = Color.accentColor

    /// The tag drawn on a dot. Accounts should hold 2-letter initials, but ones registered through
    /// a free-text field can hold a whole name or handle, so reduce it like the web client's
    /// `initialsFor` and the server do: one word → first two letters; several → first and last
    /// word initials; blank → "?".
    static func initials(for name: String) -> String {
        let words = name.split(whereSeparator: { $0.isWhitespace })
        guard let first = words.first, let last = words.last else { return "?" }
        if words.count == 1 { return String(first.prefix(2)).uppercased() }
        return "\(first.prefix(1))\(last.prefix(1))".uppercased()
    }

    var body: some View {
        let color = fillColor ?? (isHighlighted ? Self.highlightColor : Color(.systemGray4))
        ZStack {
            if isDisconnected {
                Circle()
                    .fill(Color.clear)
                    .overlay(Circle().stroke(color, style: StrokeStyle(lineWidth: 2, dash: [4, 4])))
                    .frame(width: size, height: size)
            } else {
                Circle()
                    .fill(color)
                    .frame(width: size, height: size)
            }
            Text(showsWholeLabel ? (label ?? name) : RunnerCircle.initials(for: label ?? name))
                .font(.app(size: fontSize ?? size * 0.3, weight: .bold))
                .lineLimit(1)
                .minimumScaleFactor(showsWholeLabel ? 0.4 : 1)
                .frame(maxWidth: showsWholeLabel ? size - 4 : nil)
                .foregroundStyle(isDisconnected ? color : (labelColor ?? (fillColor != nil || isHighlighted ? .white : .primary)))
        }
    }
}

#Preview("Participants Dots") {
    let names = ["SKE", "JOH", "CHQ", "ALI", "ROS", "TOM", "BEA", "WIL", "ZOE", "MAX"]
    VStack(alignment: .leading, spacing: 10) {
        Text("PARTICIPANTS")
            .font(.app(.caption, weight: .semibold))
            .foregroundStyle(.secondary)
        LazyVGrid(columns: [GridItem(.adaptive(minimum: 56))], spacing: 10) {
            ForEach(names, id: \.self) { name in
                RunnerCircle(name: name, size: 56, isHighlighted: name == "SKE")
            }
        }
    }
    .frame(maxWidth: .infinity, alignment: .topLeading)
    .padding(16)
    .background(Color(.secondarySystemBackground))
    .clipShape(RoundedRectangle(cornerRadius: 14))
    .padding()
}
