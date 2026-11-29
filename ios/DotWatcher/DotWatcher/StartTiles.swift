import SwiftUI

// The start screen's tiles: a 6-wide grid of squares, in the starting layout from .ai/plans/whats-new.md (today's
// start screen, with the header's Help, Account and Settings icons moved into 1x1 tiles). Mock-up:
// .ai/mockups/start-tiles.html. Edit mode and the What's new tile come later.

/// Where a tile sits on the grid, in squares: column `x` (0 to 5) and row `y` from the top, `w` across and `h` down.
struct TileSpan: Equatable {
    var x: Int
    var y: Int
    var w: Int
    var h: Int

    /// How content that doesn't fill its tile (the wordmark) lines up across it: on the left at the grid's left edge,
    /// on the right at its right edge, centred anywhere between (a 4-wide tile at column 1).
    var horizontalAlignment: HorizontalAlignment {
        if x == 0 { return .leading }
        if x + w == StartTileGrid.columns { return .trailing }
        return .center
    }
}

private struct TileSpanKey: LayoutValueKey {
    static let defaultValue: TileSpan? = nil
}

extension View {
    /// Places this view on a `StartTileGrid`. Apply it last, after any other modifiers on the tile.
    func tile(x: Int, y: Int, w: Int, h: Int) -> some View {
        tile(TileSpan(x: x, y: y, w: w, h: h))
    }

    func tile(_ span: TileSpan) -> some View {
        layoutValue(key: TileSpanKey.self, value: span)
    }
}

/// Lays its tiles out on 6 columns of squares with an 8pt gap. Each tile is offered the size of the squares it
/// spans and should fill it (`maxWidth`/`maxHeight: .infinity`). Rows are at least square: when a tile's content
/// needs more height than its squares give (a larger text size, or a sign a little taller than its squares), its
/// bottom row grows, and the rows under it move down rather than overlap. A view without `.tile(...)` isn't drawn.
struct StartTileGrid: Layout {
    static let columns = 6
    static let gap: CGFloat = 8

    private struct Rows {
        let cell: CGFloat
        let heights: [CGFloat]

        var tops: [CGFloat] {
            var top: CGFloat = 0
            return heights.map { height in
                defer { top += height + StartTileGrid.gap }
                return top
            }
        }

        var total: CGFloat {
            heights.isEmpty ? 0 : heights.reduce(0, +) + StartTileGrid.gap * CGFloat(heights.count - 1)
        }

        func width(_ span: TileSpan) -> CGFloat {
            cell * CGFloat(span.w) + StartTileGrid.gap * CGFloat(span.w - 1)
        }

        func height(_ span: TileSpan) -> CGFloat {
            heights[span.y ..< span.y + span.h].reduce(0, +) + StartTileGrid.gap * CGFloat(span.h - 1)
        }
    }

    /// The tile's span, or nil when it has none or one that doesn't fit the grid.
    private func span(of subview: LayoutSubview) -> TileSpan? {
        guard let span = subview[TileSpanKey.self], span.w > 0, span.h > 0, span.x >= 0, span.y >= 0,
              span.x + span.w <= Self.columns else { return nil }
        return span
    }

    private func spans(_ subviews: Subviews) -> [(LayoutSubview, TileSpan)] {
        subviews.compactMap { subview in span(of: subview).map { (subview, $0) } }
    }

    private func rows(width: CGFloat, subviews: Subviews) -> Rows {
        let cell = max(0, (width - Self.gap * CGFloat(Self.columns - 1)) / CGFloat(Self.columns))
        let tiles = spans(subviews)
        let count = tiles.map { $0.1.y + $0.1.h }.max() ?? 0
        var heights = Array(repeating: cell, count: count)
        // Top to bottom by each tile's last row, so a row that grows is settled before the tiles below it.
        for (subview, span) in tiles.sorted(by: { $0.1.y + $0.1.h < $1.1.y + $1.1.h }) {
            let current = Rows(cell: cell, heights: heights)
            let needed = subview.sizeThatFits(ProposedViewSize(width: current.width(span), height: nil)).height
            let have = current.height(span)
            if needed > have { heights[span.y + span.h - 1] += needed - have }
        }
        return Rows(cell: cell, heights: heights)
    }

    func sizeThatFits(proposal: ProposedViewSize, subviews: Subviews, cache: inout ()) -> CGSize {
        let width = proposal.replacingUnspecifiedDimensions().width
        return CGSize(width: width, height: rows(width: width, subviews: subviews).total)
    }

    func placeSubviews(in bounds: CGRect, proposal: ProposedViewSize, subviews: Subviews, cache: inout ()) {
        let rows = rows(width: bounds.width, subviews: subviews)
        let tops = rows.tops
        for subview in subviews {
            // Anything without a span that fits is put away at no size.
            guard let span = span(of: subview) else {
                subview.place(at: bounds.origin, proposal: .zero)
                continue
            }
            subview.place(
                at: CGPoint(x: bounds.minX + CGFloat(span.x) * (rows.cell + Self.gap), y: bounds.minY + tops[span.y]),
                anchor: .topLeading,
                proposal: ProposedViewSize(width: rows.width(span), height: rows.height(span))
            )
        }
    }
}

/// A 1x1 tile: an icon only, on a slightly darker cream than Join and Create, with no frame. Its spoken label is
/// the only text, so it is required.
struct IconTile<Icon: View>: View {
    let label: String
    var badge = 0
    let action: () -> Void
    @ViewBuilder let icon: () -> Icon

    var body: some View {
        let colors = SignColors.current
        Button(action: action) {
            icon()
                .foregroundStyle(colors.altFg)
                .frame(maxWidth: .infinity, maxHeight: .infinity)
                .background(colors.altBg.overlay(colors.altFg.opacity(0.08)))
                .contentShape(Rectangle())
        }
        .buttonStyle(.plain)
        .overlay(alignment: .topTrailing) {
            if badge > 0 { TileBadge(count: badge).offset(x: 7, y: -7) }
        }
        .accessibilityLabel(label)
    }
}

/// A count on a tile's corner: a number only, the Go colours (navy, sand number) with a ring of the screen's
/// colour so it stands off the tile it overlaps. The tile reads the count out itself, so the badge is hidden.
struct TileBadge: View {
    let count: Int

    var body: some View {
        let colors = SignColors.current
        Text("\(count)")
            .font(.app(size: 11, weight: .bold))
            .foregroundStyle(colors.goFg)
            .padding(.horizontal, 5)
            .frame(minWidth: 20, minHeight: 20)
            .background(Capsule().fill(colors.goBg))
            .padding(2)
            .background(Capsule().fill(colors.screen ?? Color(.systemBackground)))
            .accessibilityHidden(true)
    }
}
