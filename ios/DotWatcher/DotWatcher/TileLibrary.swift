import SwiftUI

// The start screen's tiles as data: every kind of tile, where it starts and the sizes it may take (the register;
// .ai/plans/whats-new.md, "Tile library", is the readable copy, so change both together), the layout the phone
// saves, and how tiles pack. Drawing is in `StartTiles.swift` and `ContentView`.

/// The "tile-edit" feature: testers can move and resize the start screen's tiles. Only hides or shows the controls;
/// the layout never leaves the phone.
let tileEditFeature = "tile-edit"

/// Every tile is on one grid, in one scroll (decided 2026-12-02; there used to be a top and a bottom zone, with the
/// group sign between them).
enum TileKind: String, CaseIterable {
    case wordmark, status, news, help, account, settings, crew, group, go, event, join, create
}

struct TileSize: Equatable {
    let w: Int
    let h: Int
}

struct TileSpec {
    /// What VoiceOver calls the tile in edit mode.
    let name: String
    let start: TileSpan
    /// The sizes the edit handle cycles through, in order. Only the plan's sizes that have a look built so far.
    let sizes: [TileSize]
}

enum TileLibrary {
    static func spec(_ kind: TileKind) -> TileSpec {
        func span(_ x: Int, _ y: Int, _ w: Int, _ h: Int) -> TileSpan { TileSpan(x: x, y: y, w: w, h: h) }
        let small = [TileSize(w: 1, h: 1), TileSize(w: 2, h: 2)]
        let sign = [TileSize(w: 1, h: 1), TileSize(w: 2, h: 2), TileSize(w: 3, h: 2), TileSize(w: 4, h: 2)]
        switch kind {
        case .wordmark: return TileSpec(name: "Wordmark", start: span(0, 0, 4, 1), sizes: [TileSize(w: 4, h: 1)])
        case .status:
            // Beside the wordmark, filling the top row.
            return TileSpec(
                name: "Status", start: span(4, 0, 2, 1), sizes: [TileSize(w: 2, h: 1), TileSize(w: 1, h: 1)]
            )
        case .news: return TileSpec(name: "What's new", start: span(2, 1, 1, 1), sizes: small)
        case .help: return TileSpec(name: "Help", start: span(3, 1, 1, 1), sizes: small)
        case .account: return TileSpec(name: "Account", start: span(4, 1, 1, 1), sizes: small)
        case .settings: return TileSpec(name: "Settings", start: span(5, 1, 1, 1), sizes: small)
        case .crew:
            // No 1x1: too small for a crew.
            return TileSpec(
                name: "Crew", start: span(0, 2, 6, 1),
                sizes: [TileSize(w: 6, h: 1), TileSize(w: 2, h: 2), TileSize(w: 4, h: 2)]
            )
        case .group:
            // The group sign, only while you're in a group; while you aren't, its rows close up. At 6x2 one group fits,
            // and each group after that adds a row (`TileLayout.shown`); the other sizes don't grow.
            return TileSpec(
                name: "Group sign", start: span(0, 3, 6, 1),
                sizes: [TileSize(w: 2, h: 2), TileSize(w: 4, h: 2), TileSize(w: 6, h: 1), TileSize(w: 6, h: 2)]
            )
        case .go:
            return TileSpec(
                name: "Go", start: span(0, 4, 6, 3),
                sizes: [TileSize(w: 2, h: 2), TileSize(w: 4, h: 2), TileSize(w: 6, h: 2), TileSize(w: 6, h: 3)]
            )
        case .event:
            return TileSpec(
                name: "Nearby runs", start: span(0, 7, 6, 1),
                sizes: [TileSize(w: 2, h: 2), TileSize(w: 4, h: 2), TileSize(w: 6, h: 1), TileSize(w: 6, h: 2)]
            )
        case .join: return TileSpec(name: "Join", start: span(0, 8, 3, 2), sizes: sign)
        case .create: return TileSpec(name: "Create", start: span(3, 8, 3, 2), sizes: sign)
        }
    }
}

// MARK: - Packing

/// Anything with a place on the grid.
protocol Spanned {
    var span: TileSpan { get set }
}

/// How tiles settle: a tile dropped on others stays, and the ones it covers move to the first free space that fits.
/// Nothing else moves, so gaps the person leaves stay where they are (decided 2026-12-02; tiles used to slide up).
enum TilePacking {
    static func overlaps(_ a: TileSpan, _ b: TileSpan) -> Bool {
        a.x < b.x + b.w && b.x < a.x + a.w && a.y < b.y + b.h && b.y < a.y + a.h
    }

    static func hits(_ span: TileSpan, _ others: [TileSpan]) -> Bool {
        others.contains { overlaps(span, $0) }
    }

    /// The first spot, row by row from the top, where `span`'s size fits without covering `others`.
    static func firstFit(_ span: TileSpan, _ others: [TileSpan]) -> TileSpan {
        let lastX = max(0, StartTileGrid.columns - span.w)
        var y = 0
        while true {
            for x in 0...lastX {
                let candidate = TileSpan(x: x, y: y, w: span.w, h: span.h)
                if !hits(candidate, others) { return candidate }
            }
            y += 1
        }
    }

    private static func readingOrder(_ a: TileSpan, _ b: TileSpan) -> Bool {
        a.y != b.y ? a.y < b.y : a.x < b.x
    }

    /// The item at `pinnedIndex` stays where it is; anything it covers moves to the first free space. The rest stay
    /// put, gaps and all.
    static func settle<T: Spanned>(_ items: [T], pinnedIndex: Int? = nil) -> [T] {
        var items = items
        var placed: [TileSpan] = pinnedIndex.map { [items[$0].span] } ?? []
        let order = items.indices
            .filter { $0 != pinnedIndex }
            .sorted { readingOrder(items[$0].span, items[$1].span) }
        for i in order {
            items[i].span.x = min(items[i].span.x, max(0, StartTileGrid.columns - items[i].span.w))
            if hits(items[i].span, placed) { items[i].span = firstFit(items[i].span, placed) }
            placed.append(items[i].span)
        }
        return items
    }

    /// Closes the rows a missing tile leaves empty: a row with nothing drawn in it, that some saved tile (now
    /// missing, or shorter) covers, is taken out, and everything under it moves up a row. Rows the person left empty
    /// on purpose stay, and so do holes beside other tiles. The saved layout itself never changes.
    static func closeRows<T: Spanned>(_ items: [T], saved: [TileSpan]) -> [T] {
        func covers(_ span: TileSpan, _ row: Int) -> Bool { span.y <= row && row < span.y + span.h }
        let bottom = (items.map(\.span) + saved).map { $0.y + $0.h }.max() ?? 0
        let closed = (0..<bottom).filter { row in
            !items.contains { covers($0.span, row) } && saved.contains { covers($0, row) }
        }
        guard !closed.isEmpty else { return items }
        var items = items
        for i in items.indices {
            items[i].span.y -= closed.filter { $0 < items[i].span.y }.count
        }
        return items
    }

    /// The items at `fixed` stay; every other item that covers one moves straight down until it doesn't, top to
    /// bottom, so it keeps its column and its order. Used to make room under the event tile for more nearby runs.
    static func pushDown<T: Spanned>(_ items: [T], fixed: Set<Int>) -> [T] {
        var items = items
        var placed = fixed.map { items[$0].span }
        let order = items.indices
            .filter { !fixed.contains($0) }
            .sorted { readingOrder(items[$0].span, items[$1].span) }
        for i in order {
            while hits(items[i].span, placed) { items[i].span.y += 1 }
            placed.append(items[i].span)
        }
        return items
    }
}

// MARK: - The saved layout

/// One tile's saved place.
struct PlacedTile: Equatable, Spanned {
    let kind: TileKind
    var span: TileSpan
}

/// A tile as drawn right now: present ones only, with the event tile's rows while it's open.
struct ShownTile: Identifiable, Equatable, Spanned {
    let kind: TileKind
    /// 0, or for the event tile's rows, which nearby run, from 1.
    let index: Int
    var span: TileSpan
    var id: String { "\(kind.rawValue)-\(index)" }
}

/// Where every tile goes: one entry per kind, exactly where the person put it (no two overlapping).
struct TileLayout: Equatable {
    private(set) var tiles: [PlacedTile]

    static var starting: TileLayout {
        TileLayout(checking: TileKind.allCases.map { kind in
            let spec = TileLibrary.spec(kind)
            return PlacedTile(kind: kind, span: spec.start)
        })
    }

    /// Makes any saved list usable: a repeated kind is dropped, a size no longer in the library goes back to its
    /// starting size, a tile off the grid's side comes back onto it, and a kind the list doesn't have (new in an
    /// update) goes to its starting spot or the first free space; the group sign instead gets new rows of its own,
    /// just above Go, so it lands where it starts out. Then the grid is settled.
    init(checking saved: [PlacedTile]) {
        var result: [PlacedTile] = []
        for tile in saved where !result.contains(where: { $0.kind == tile.kind }) {
            var tile = tile
            let spec = TileLibrary.spec(tile.kind)
            if !spec.sizes.contains(TileSize(w: tile.span.w, h: tile.span.h)) {
                tile.span.w = spec.start.w
                tile.span.h = spec.start.h
            }
            tile.span.x = min(max(tile.span.x, 0), StartTileGrid.columns - tile.span.w)
            tile.span.y = max(tile.span.y, 0)
            result.append(tile)
        }
        for kind in TileKind.allCases where !result.contains(where: { $0.kind == kind }) {
            let spec = TileLibrary.spec(kind)
            var tile = PlacedTile(kind: kind, span: spec.start)
            if kind == .group, let go = result.first(where: { $0.kind == .go }) {
                tile.span = TileSpan(x: 0, y: go.span.y, w: spec.start.w, h: spec.start.h)
                for i in result.indices where result[i].span.y >= go.span.y { result[i].span.y += spec.start.h }
            } else if TilePacking.hits(tile.span, result.map(\.span)) {
                tile.span = TilePacking.firstFit(tile.span, result.map(\.span))
            }
            result.append(tile)
        }
        tiles = TilePacking.settle(result)
    }

    func span(of kind: TileKind) -> TileSpan? {
        tiles.first { $0.kind == kind }?.span
    }

    /// The next size in the tile's list (back to the first after the last), kept on the grid, with the grid settled
    /// around it.
    mutating func cycleSize(of kind: TileKind) {
        guard let i = tiles.firstIndex(where: { $0.kind == kind }) else { return }
        let sizes = TileLibrary.spec(kind).sizes
        guard sizes.count > 1 else { return }
        let current = TileSize(w: tiles[i].span.w, h: tiles[i].span.h)
        let next = sizes[((sizes.firstIndex(of: current) ?? -1) + 1) % sizes.count]
        tiles[i].span.w = next.w
        tiles[i].span.h = next.h
        tiles[i].span.x = min(tiles[i].span.x, StartTileGrid.columns - next.w)
        resettle(pinned: kind)
    }

    /// Puts the tile at `span`, moving what it covers; the spot it left stays empty.
    mutating func move(_ kind: TileKind, to span: TileSpan) {
        guard let i = tiles.firstIndex(where: { $0.kind == kind }) else { return }
        tiles[i].span = span
        resettle(pinned: kind)
    }

    private mutating func resettle(pinned: TileKind?) {
        let pinnedIndex = pinned.flatMap { kind in tiles.firstIndex { $0.kind == kind } }
        tiles = TilePacking.settle(tiles, pinnedIndex: pinnedIndex)
    }

    /// What to draw: the tiles that are present, `nearbyRows` full-width rows straight under the
    /// event tile (one per nearby run, while it's open; they push what's under them down), Go one row shorter at 6x3 while "Back to the map" stands
    /// in for it. Rows left empty only because a tile is missing (or Go is shorter) close up while it's missing; the
    /// person's own gaps stay. That's also how the group sign comes and goes: the tiles under it move down while
    /// you're in a group and back up when you aren't. A 6x2 group sign is one row taller for each group after the first
    /// (`groupCount`), so it stays on the grid and the tiles under it move down by whole rows.
    func shown(isPresent: (TileKind) -> Bool, nearbyRows: Int, groupCount: Int, goIsShort: Bool) -> [ShownTile] {
        var items: [ShownTile] = []
        var fixed: Set<Int> = []
        for tile in tiles {
            switch tile.kind {
            case .group:
                guard isPresent(.group) else { continue }
                var span = tile.span
                if span.w == 6, span.h == 2 { span.h += max(0, groupCount - 1) }
                // Taller than saved: like the extra event tiles, it pushes what's under it down.
                if span.h > tile.span.h { fixed.insert(items.count) }
                items.append(ShownTile(kind: .group, index: 0, span: span))
            case .event:
                guard isPresent(.event) else { continue }
                if nearbyRows > 0 { fixed.insert(items.count) }
                items.append(ShownTile(kind: .event, index: 0, span: tile.span))
                for n in 0..<nearbyRows {
                    fixed.insert(items.count)
                    let row = TileSpan(x: 0, y: tile.span.y + tile.span.h + n, w: StartTileGrid.columns, h: 1)
                    items.append(ShownTile(kind: .event, index: n + 1, span: row))
                }
            case .go:
                guard isPresent(.go) else { continue }
                var span = tile.span
                if goIsShort, span.h == 3 { span.h = 2 }
                items.append(ShownTile(kind: .go, index: 0, span: span))
            default:
                guard isPresent(tile.kind) else { continue }
                items.append(ShownTile(kind: tile.kind, index: 0, span: tile.span))
            }
        }
        return TilePacking.closeRows(TilePacking.pushDown(items, fixed: fixed), saved: tiles.map(\.span))
    }
}

/// The layout on this phone, in `UserDefaults` as JSON: `{ "version": 2, "tiles": [{ "id", "x", "y", "w", "h" }] }`.
/// Nothing saved means the starting layout. A tile the app no longer knows is dropped on load. Version 1 had a
/// `zone` per tile, "top" or "bottom", each zone with its own rows from 0; it's read by putting the bottom zone's
/// tiles under the top zone's, so the layout looks as it did.
enum TileLayoutStore {
    private static let key = "startTileLayout"
    private static let version = 2

    private struct Wire: Codable {
        var version: Int
        var tiles: [WireTile]
    }

    private struct WireTile: Codable {
        var id: String
        /// Version 1 only.
        var zone: String?
        var x: Int
        var y: Int
        var w: Int
        var h: Int
    }

    static func load(_ defaults: UserDefaults = .standard) -> TileLayout? {
        guard let data = defaults.data(forKey: key),
              let wire = try? JSONDecoder().decode(Wire.self, from: data),
              wire.version == 1 || wire.version == version else { return nil }
        let known = wire.tiles.filter { TileKind(rawValue: $0.id) != nil }
        // Version 1: the bottom zone starts under the top zone's last row.
        let topRows = wire.version == 1 ? known.filter { $0.zone != "bottom" }.map { $0.y + $0.h }.max() ?? 0 : 0
        return TileLayout(checking: known.compactMap { tile in
            guard let kind = TileKind(rawValue: tile.id) else { return nil }
            let y = tile.y + (wire.version == 1 && tile.zone == "bottom" ? topRows : 0)
            return PlacedTile(kind: kind, span: TileSpan(x: tile.x, y: y, w: tile.w, h: tile.h))
        })
    }

    static func save(_ layout: TileLayout, _ defaults: UserDefaults = .standard) {
        let wire = Wire(version: version, tiles: layout.tiles.map { tile in
            WireTile(id: tile.kind.rawValue, x: tile.span.x, y: tile.span.y, w: tile.span.w, h: tile.span.h)
        })
        if let data = try? JSONEncoder().encode(wire) { defaults.set(data, forKey: key) }
    }

    static func clear(_ defaults: UserDefaults = .standard) {
        defaults.removeObject(forKey: key)
    }
}

// MARK: - Edit mode

/// Where a dragged tile would land.
struct TileTarget: Equatable {
    let span: TileSpan
}

struct TileDrag: Equatable {
    let tile: ShownTile
    /// The tile's frame when the drag began, in `StartTilesModel.space`.
    let startFrame: CGRect
    var translation: CGSize = .zero
    var target: TileTarget?

    var frame: CGRect { startFrame.offsetBy(dx: translation.width, dy: translation.height) }
}

/// The start screen's layout and edit mode. Owned by `ContentView`.
@MainActor @Observable
final class StartTilesModel {
    /// The coordinate space the start screen names, which drags and the grid's frame are measured in.
    static let space = "startScreen"

    private(set) var layout = TileLayoutStore.load() ?? .starting
    private(set) var isEditing = false
    var selected: TileKind?
    private(set) var drag: TileDrag?
    /// The grid, in `space`, so a drop can be turned into a spot.
    var gridFrame: CGRect?

    func startEditing() {
        isEditing = true
    }

    func finishEditing() {
        isEditing = false
        selected = nil
        drag = nil
    }

    /// Back to the starting layout, forgetting the saved one.
    func reset() {
        layout = .starting
        selected = nil
        TileLayoutStore.clear()
    }

    func cycleSize(of kind: TileKind) {
        layout.cycleSize(of: kind)
        TileLayoutStore.save(layout)
    }

    func dragChanged(_ tile: ShownTile, frame: CGRect, translation: CGSize) {
        if drag?.tile.id != tile.id {
            drag = TileDrag(tile: tile, startFrame: frame)
            selected = tile.kind
        }
        drag?.translation = translation
        if let current = drag { drag?.target = target(for: current.frame, w: tile.span.w, h: tile.span.h) }
    }

    func dragEnded() {
        guard let finished = drag else { return }
        drag = nil
        guard let target = finished.target else { return }
        layout.move(finished.tile.kind, to: target.span)
        TileLayoutStore.save(layout)
    }

    /// The touch is over. Does nothing after `dragEnded`; otherwise the system took the touch away, so the tile stays.
    func dragCancelled(_ tile: ShownTile) {
        if drag?.tile.id == tile.id { drag = nil }
    }

    private func pitch(_ grid: CGRect) -> (cell: CGFloat, step: CGFloat) {
        let gap = StartTileGrid.gap
        let cell = max(1, (grid.width - gap * CGFloat(StartTileGrid.columns - 1)) / CGFloat(StartTileGrid.columns))
        return (cell, cell + gap)
    }

    /// The spot is the square nearest the tile's top-left corner. Rows that grew make lower rows a little off, which
    /// the packing then sorts out.
    private func target(for frame: CGRect, w: Int, h: Int) -> TileTarget? {
        guard let grid = gridFrame else { return nil }
        let step = pitch(grid).step
        let x = Int(((frame.minX - grid.minX) / step).rounded())
        let y = Int(((frame.minY - grid.minY) / step).rounded())
        return TileTarget(span: TileSpan(x: min(max(x, 0), StartTileGrid.columns - w), y: max(y, 0), w: w, h: h))
    }

    /// Where `target` is on screen, in `space`, for the dashed slot under a drag.
    func slotFrame(_ target: TileTarget) -> CGRect? {
        guard let grid = gridFrame else { return nil }
        let (cell, step) = pitch(grid)
        let span = target.span
        return CGRect(
            x: grid.minX + CGFloat(span.x) * step, y: grid.minY + CGFloat(span.y) * step,
            width: cell * CGFloat(span.w) + StartTileGrid.gap * CGFloat(span.w - 1),
            height: cell * CGFloat(span.h) + StartTileGrid.gap * CGFloat(span.h - 1)
        )
    }
}

#if DEBUG
extension StartTilesModel {
    /// Demo mode (`DemoMode`): show this layout, without saving it, optionally in edit mode with a tile selected.
    func applyDemo(_ layout: TileLayout, editing: Bool, selected: TileKind?) {
        self.layout = layout
        isEditing = editing
        self.selected = selected
    }
}
#endif
