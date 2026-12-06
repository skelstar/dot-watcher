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

/// Lays its tiles out on 6 columns of squares with an 8pt gap. Every row is exactly one square tall and every tile is
/// exactly the size of the squares it spans, whatever its content: the grid never grows to fit. A tile's content has
/// to fit its squares (the Go sign and the wordmark step down to smaller versions when they don't) and is cut off at
/// the tile's edge if it still doesn't. A view without `.tile(...)` isn't drawn.
struct StartTileGrid: Layout {
    static let columns = 6
    static let gap: CGFloat = 8

    /// The side of one square, for the grid's width.
    private static func cell(width: CGFloat) -> CGFloat {
        max(0, (width - gap * CGFloat(columns - 1)) / CGFloat(columns))
    }

    /// The length of `count` squares and the gaps between them.
    private static func length(_ count: Int, cell: CGFloat) -> CGFloat {
        count == 0 ? 0 : cell * CGFloat(count) + gap * CGFloat(count - 1)
    }

    /// The tile's span, or nil when it has none or one that doesn't fit the grid.
    private func span(of subview: LayoutSubview) -> TileSpan? {
        guard let span = subview[TileSpanKey.self], span.w > 0, span.h > 0, span.x >= 0, span.y >= 0,
              span.x + span.w <= Self.columns else { return nil }
        return span
    }

    func sizeThatFits(proposal: ProposedViewSize, subviews: Subviews, cache: inout ()) -> CGSize {
        let width = proposal.replacingUnspecifiedDimensions().width
        let rows = subviews.compactMap { span(of: $0) }.map { $0.y + $0.h }.max() ?? 0
        return CGSize(width: width, height: Self.length(rows, cell: Self.cell(width: width)))
    }

    func placeSubviews(in bounds: CGRect, proposal: ProposedViewSize, subviews: Subviews, cache: inout ()) {
        let cell = Self.cell(width: bounds.width)
        for subview in subviews {
            // Anything without a span that fits is put away at no size.
            guard let span = span(of: subview) else {
                subview.place(at: bounds.origin, proposal: .zero)
                continue
            }
            subview.place(
                at: CGPoint(
                    x: bounds.minX + CGFloat(span.x) * (cell + Self.gap),
                    y: bounds.minY + CGFloat(span.y) * (cell + Self.gap)
                ),
                anchor: .topLeading,
                proposal: ProposedViewSize(width: Self.length(span.w, cell: cell), height: Self.length(span.h, cell: cell))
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
            .signEdge(colors.edge(for: .small))
            .contentShape(Rectangle())
        }
        .buttonStyle(.signTile(SignColors.current.altFg))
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

/// Edit mode on one tile: the tile stops working (no taps, no hold on Go), a tap selects it, a drag moves it
/// once it is selected (the copy that follows the finger is drawn by the start screen, above everything, so it isn't clipped by the scroll
/// view), and the selected tile gets an orange frame and a round handle that steps through its sizes. Outside edit
/// mode the tile is left alone.
struct EditableTile: ViewModifier {
    let tile: ShownTile
    let model: StartTilesModel
    /// Testers (signed in, "tile-edit") on any tile but Go: holding it starts edit mode with it selected.
    var canHoldToEdit = false
    /// True while a finger drags this tile. Unlike the drag's `onEnded`, it also goes false when the system cancels the
    /// touch, so a tile can't be left stuck mid-drag.
    @GestureState private var isDragging = false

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
                            // High priority, and a shorter distance than the scroll view needs, so the tile's drag wins.
                            .highPriorityGesture(
                                DragGesture(minimumDistance: 6, coordinateSpace: .named(StartTilesModel.space))
                                    .updating($isDragging) { _, state, _ in state = true }
                                    .onChanged { value in
                                        model.dragChanged(
                                            tile, frame: proxy.frame(in: .named(StartTilesModel.space)),
                                            translation: value.translation
                                        )
                                    }
                                    .onEnded { _ in model.dragEnded() },
                                // Only the selected tile moves; a drag on any other is left to the scroll view.
                                including: isSelected ? .all : .subviews
                            )
                            .onChange(of: isDragging) { _, dragging in
                                if !dragging { model.dragCancelled(tile) }
                            }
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

/// Whether the app is tracking (.ai/mockups/tile-library.html, Status). At 2x1 one centred word on rounded corners:
/// "ready" in bold green on light green, or "tracking" in white on red. At 1x1 a dot on the small tiles' cream, green
/// or red.
/// While tracking the red (the tile at 2x1, the dot at 1x1) pulses and glows; it holds still under Reduce Motion. Not a
/// button.
struct StatusTile: View {
    let isTracking: Bool
    /// 1x1.
    var isSmall = false
    @Environment(\.accessibilityReduceMotion) private var reduceMotion

    private static let green = Color(red: 46 / 255, green: 158 / 255, blue: 91 / 255)
    /// Behind "ready": about as dark as the small tiles' cream (relative luminance 0.77).
    private static let lightGreen = Color(red: 205 / 255, green: 235 / 255, blue: 214 / 255)
    private static let red = Color(red: 208 / 255, green: 40 / 255, blue: 47 / 255)
    private static let darkRed = Color(red: 168 / 255, green: 30 / 255, blue: 37 / 255)

    private var shape: RoundedRectangle { RoundedRectangle(cornerRadius: isSmall ? 0 : 8) }

    var body: some View {
        ZStack {
            background
            if isSmall {
                Group {
                    if isTracking { pulsing(Circle()) } else { Circle().fill(Self.green) }
                }
                .frame(width: 18, height: 18)
            } else {
                word
            }
        }
        .frame(maxWidth: .infinity, maxHeight: .infinity)
        .contentShape(Rectangle())
        .accessibilityElement(children: .ignore)
        .accessibilityLabel(isTracking ? "Status: tracking" : "Status: ready")
    }

    @ViewBuilder
    private var background: some View {
        let colors = SignColors.current
        if isTracking, !isSmall {
            pulsing(shape)
        } else if !isSmall {
            shape.fill(Self.lightGreen)
        } else {
            shape.fill(colors.altBg).overlay(shape.fill(colors.altFg.opacity(0.08)))
                .signEdge(colors.edge(for: .small))
        }
    }

    /// `shape` in the tracking red, pulsing and glowing.
    @ViewBuilder
    private func pulsing(_ shape: some Shape) -> some View {
        if reduceMotion {
            lit(shape, dim: false)
        } else {
            Color.clear.phaseAnimator([false, true]) { _, dim in
                lit(shape, dim: dim)
            } animation: { _ in
                .easeInOut(duration: 0.9)
            }
        }
    }

    private func lit(_ shape: some Shape, dim: Bool) -> some View {
        shape
            .fill(dim ? Self.darkRed : Self.red)
            .shadow(color: Self.red.opacity(dim ? 0.2 : 0.75), radius: dim ? 1 : 6)
    }

    /// Both words at the size "tracking" fits the tile at, so the lettering doesn't change size with the status.
    private var word: some View {
        GeometryReader { proxy in
            let font = SignFont.uiFont(size: 18)
            let longest = ("tracking" as NSString).size(withAttributes: [.font: font]).width
            let scale = max(0.1, min(1, (proxy.size.width - 24) / longest, (proxy.size.height - 8) / font.lineHeight))
            // The bold has the same character width, so it fits wherever the regular does.
            let shown = isTracking ? font : SignFont.uiFont(size: 18, bold: true)
            Text(isTracking ? "tracking" : "ready")
                .font(Font(shown.withSize(shown.pointSize * scale)))
                .foregroundStyle(isTracking ? .white : Self.green)
                .lineLimit(1)
                .fixedSize()
                .frame(width: proxy.size.width, height: proxy.size.height)
        }
    }
}
