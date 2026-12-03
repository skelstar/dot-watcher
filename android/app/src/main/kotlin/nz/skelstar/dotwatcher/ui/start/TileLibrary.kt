package nz.skelstar.dotwatcher.ui.start

// The start screen's tiles as data, kept free of Compose so the rules can be unit tested. The readable copy is
// .ai/plans/whats-new.md, "Tile library"; iOS's is TileLibrary.swift.

/** Testers with this feature can edit the start screen, and see the What's new tile. */
const val TILE_EDIT_FEATURE = "tile-edit"

const val TILE_COLUMNS = 6

enum class TileKind { Wordmark, Status, News, Help, Account, Settings, Crew, Group, Go, Event, Join, Create }

/** Where a tile sits, in squares: column [x] and row [y] from the top left, [w] across and [h] down. */
data class TileSpan(val x: Int, val y: Int, val w: Int, val h: Int) {
    fun overlaps(other: TileSpan) =
        x < other.x + other.w && other.x < x + w && y < other.y + other.h && other.y < y + h

    fun covers(row: Int) = row >= y && row < y + h
}

/** A tile as drawn right now. [index] is 0, or for the event tile's rows, which nearby run, from 1. */
data class ShownTile(val kind: TileKind, val index: Int, val span: TileSpan)

/** The starting layout, the same as iOS's. */
val StartingLayout: Map<TileKind, TileSpan> = mapOf(
    TileKind.Wordmark to TileSpan(0, 0, 4, 1),
    TileKind.Status to TileSpan(4, 0, 2, 1),
    TileKind.News to TileSpan(2, 1, 1, 1),
    TileKind.Help to TileSpan(3, 1, 1, 1),
    TileKind.Account to TileSpan(4, 1, 1, 1),
    TileKind.Settings to TileSpan(5, 1, 1, 1),
    TileKind.Crew to TileSpan(0, 2, 6, 1),
    TileKind.Group to TileSpan(0, 3, 6, 1),
    TileKind.Go to TileSpan(0, 4, 6, 3),
    TileKind.Event to TileSpan(0, 7, 6, 1),
    TileKind.Join to TileSpan(0, 8, 3, 2),
    TileKind.Create to TileSpan(3, 8, 3, 2),
)

/**
 * What to draw from [layout]: the tiles [isPresent] says are here, with [nearbyRows] full-width rows
 * straight under the event tile (one per nearby run, while it's open), pushing what's under them down. [goIsShort] makes a 6x3 Go one row shorter, for "Back to the
 * map". A 6x2 group sign is one row taller for each of [groupCount] after the first, so it stays on the grid; like
 * the extra nearby runs, it pushes what's under it down by whole rows. Rows left empty only because a tile is missing
 * or shorter close up.
 */
fun shownTiles(
    layout: Map<TileKind, TileSpan>,
    nearbyRows: Int,
    goIsShort: Boolean,
    groupCount: Int = 1,
    isPresent: (TileKind) -> Boolean,
): List<ShownTile> {
    val fixed = mutableListOf<ShownTile>()
    val others = mutableListOf<ShownTile>()
    layout.forEach { (kind, span) ->
        when {
            !isPresent(kind) -> Unit
            kind == TileKind.Event && nearbyRows > 0 -> {
                fixed += ShownTile(kind, 0, span)
                repeat(nearbyRows) { n ->
                    fixed += ShownTile(kind, n + 1, TileSpan(0, span.y + span.h + n, TILE_COLUMNS, 1))
                }
            }
            kind == TileKind.Group && groupCount > 1 && span.w == 6 && span.h == 2 ->
                fixed += ShownTile(kind, 0, span.copy(h = span.h + groupCount - 1))
            kind == TileKind.Go && goIsShort && span.h == 3 -> others += ShownTile(kind, 0, span.copy(h = 2))
            else -> others += ShownTile(kind, 0, span)
        }
    }
    return closeRows(pushDown(others, fixed), layout.values)
}

/** [fixed] stay where they are; each of [tiles] that covers one moves straight down until it doesn't. */
private fun pushDown(tiles: List<ShownTile>, fixed: List<ShownTile>): List<ShownTile> {
    val placed = fixed.toMutableList()
    tiles.sortedWith(compareBy({ it.span.y }, { it.span.x })).forEach { tile ->
        var span = tile.span
        while (placed.any { it.span.overlaps(span) }) span = span.copy(y = span.y + 1)
        placed += tile.copy(span = span)
    }
    return placed
}

/** Takes out each row with nothing drawn in it that a tile of the layout ([saved]) covers. Other empty rows stay. */
private fun closeRows(tiles: List<ShownTile>, saved: Collection<TileSpan>): List<ShownTile> {
    val bottom = (tiles.map { it.span } + saved).maxOfOrNull { it.y + it.h } ?: 0
    val closed = (0 until bottom).filter { row ->
        tiles.none { it.span.covers(row) } && saved.any { it.covers(row) }
    }
    return tiles.map { tile ->
        tile.copy(span = tile.span.copy(y = tile.span.y - closed.count { it < tile.span.y }))
    }
}
