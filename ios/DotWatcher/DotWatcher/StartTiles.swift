import SwiftUI
import UIKit

// The start screen's tiles: a 6-wide grid of squares (.ai/plans/whats-new.md; mock-up .ai/mockups/start-tiles.html),
// the small tiles' views, and edit mode on a tile. Which tiles exist, their sizes and the saved layout are in
// `TileLibrary.swift`.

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
/// needs more height than its squares give (a larger text size, the wordmark, or a sign a little taller than its
/// squares), its bottom row grows and the rows under it move down rather than overlap. Only that tile gets the extra
/// height; the rest of the row stays square. A view without `.tile(...)` isn't drawn.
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
            // A tile is as tall as its squares. Only a tile whose content needs more gets the taller rows; the others
            // in those rows keep their size, at the top, rather than stretching (a 1x1 beside the wordmark stays square).
            let width = rows.width(span)
            let squares = rows.cell * CGFloat(span.h) + Self.gap * CGFloat(span.h - 1)
            let needed = subview.sizeThatFits(ProposedViewSize(width: width, height: nil)).height
            subview.place(
                at: CGPoint(x: bounds.minX + CGFloat(span.x) * (rows.cell + Self.gap), y: bounds.minY + tops[span.y]),
                anchor: .topLeading,
                proposal: ProposedViewSize(width: width, height: needed > squares ? rows.height(span) : squares)
            )
        }
    }
}

/// A small tile (What's new, Help, Account, Settings) on a slightly darker cream than Join and Create, with no
/// frame. At 1x1 it is an icon only, so its spoken label is the only text; at 2x2 (`large`) the icon sits in the
/// corner with the label and `line` along the bottom.
struct IconTile<Icon: View>: View {
    let label: String
    var line: String? = nil
    var large = false
    var badge = 0
    let action: () -> Void
    @ViewBuilder let icon: () -> Icon

    var body: some View {
        let colors = SignColors.current
        Button(action: action) {
            Group {
                if large {
                    VStack(alignment: .leading, spacing: 2) {
                        icon()
                        Spacer(minLength: 4)
                        Text(label)
                            .font(SignFont.font(size: 20))
                            .lineLimit(1)
                            .minimumScaleFactor(0.7)
                        if let line {
                            Text(line)
                                .font(SignFont.font(size: 12))
                                .lineLimit(1)
                                .minimumScaleFactor(0.7)
                        }
                    }
                    .padding(10)
                    .frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .leading)
                } else {
                    icon()
                        .frame(maxWidth: .infinity, maxHeight: .infinity)
                }
            }
            .foregroundStyle(colors.altFg)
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

/// One square of the grid, drawn dashed behind the tiles in edit mode so the room the tiles have is visible. Not
/// touchable and not read out.
struct TileGridSlot: View {
    var body: some View {
        let ink = SignColors.current.altFg
        Rectangle()
            .fill(ink.opacity(0.04))
            .overlay(Rectangle().strokeBorder(ink.opacity(0.3), style: StrokeStyle(lineWidth: 1.5, dash: [4, 3])))
            .frame(maxWidth: .infinity, maxHeight: .infinity)
            .allowsHitTesting(false)
            .accessibilityHidden(true)
    }
}

/// Edit mode on one tile: the tile stops working (no taps, no hold on Go), a tap selects it, a drag moves it (the
/// copy that follows the finger is drawn by the start screen, above everything, so it isn't clipped by the scroll
/// view), and the selected tile gets an orange frame and a round handle that steps through its sizes. Outside edit
/// mode the tile is left alone.
struct EditableTile: ViewModifier {
    let tile: ShownTile
    let model: StartTilesModel
    /// Testers (signed in, "tile-edit") on any tile but Go: holding it starts edit mode with it selected.
    var canHoldToEdit = false

    func body(content: Content) -> some View {
        if model.isEditing {
            let spec = TileLibrary.spec(tile.kind)
            let isSelected = model.selected == tile.kind
            let isDragged = model.drag?.tile.id == tile.id
            content
                .allowsHitTesting(false)
                .opacity(isDragged ? 0.25 : 1)
                .overlay {
                    GeometryReader { proxy in
                        Color.clear
                            .contentShape(Rectangle())
                            .onTapGesture { model.selected = isSelected ? nil : tile.kind }
                            .gesture(
                                DragGesture(minimumDistance: 6, coordinateSpace: .named(StartTilesModel.space))
                                    .onChanged { value in
                                        model.dragChanged(
                                            tile, frame: proxy.frame(in: .named(StartTilesModel.space)),
                                            translation: value.translation
                                        )
                                    }
                                    .onEnded { _ in model.dragEnded() }
                            )
                    }
                }
                .overlay {
                    if isSelected { Rectangle().strokeBorder(SignPalette.orange, lineWidth: 3) }
                }
                .overlay(alignment: .bottomTrailing) {
                    if isSelected, spec.sizes.count > 1 {
                        Button { model.cycleSize(of: tile.kind) } label: {
                            Image(systemName: "arrow.up.left.and.arrow.down.right")
                                .font(.system(size: 12, weight: .bold))
                                .foregroundStyle(.white)
                                .frame(width: 28, height: 28)
                                .background(Circle().fill(SignPalette.orange))
                        }
                        .buttonStyle(.plain)
                        .offset(x: 10, y: 10)
                        .accessibilityLabel("Change size")
                    }
                }
                .accessibilityElement(children: .ignore)
                .accessibilityLabel("\(spec.name), \(tile.span.w) by \(tile.span.h)")
                .accessibilityAddTraits(isSelected ? [.isButton, .isSelected] : .isButton)
                .accessibilityAction { model.selected = isSelected ? nil : tile.kind }
                .accessibilityAction(named: "Change size") { model.cycleSize(of: tile.kind) }
        } else if canHoldToEdit {
            // Simultaneous, so a tap still reaches the tile's button and a moving finger still scrolls. Once the
            // hold fires, edit mode swaps this branch for the one above, which drops the button mid-touch, so
            // lifting the finger doesn't also open the tile.
            content
                .simultaneousGesture(
                    LongPressGesture(minimumDuration: 0.5)
                        .onEnded { _ in
                            UIImpactFeedbackGenerator(style: .medium).impactOccurred()
                            model.startEditing()
                            model.selected = tile.kind
                        }
                )
                .accessibilityAction(named: "Edit start screen") {
                    model.startEditing()
                    model.selected = tile.kind
                }
        } else {
            content
        }
    }
}

/// A count on a tile's corner: a number only, with a ring of the screen's colour so it stands off the tile it
/// overlaps. Counts of people out use the Go colours (navy, sand number); news (new crew, invites) uses the accent,
/// with the accent dot's ink so a pale server palette still reads. The tile reads the count out itself, so the
/// badge is hidden.
struct TileBadge: View {
    enum Style {
        case go, accent
    }

    let count: Int
    var style: Style = .go

    var body: some View {
        let colors = SignColors.current
        Text("\(count)")
            .font(.app(size: 11, weight: .bold))
            .foregroundStyle(style == .go ? colors.goFg : colors.accentDotInk)
            .padding(.horizontal, 5)
            .frame(minWidth: 20, minHeight: 20)
            .background(Capsule().fill(style == .go ? colors.goBg : colors.accent))
            .padding(2)
            .background(Capsule().fill(colors.screen ?? Color(.systemBackground)))
            .accessibilityHidden(true)
    }
}
