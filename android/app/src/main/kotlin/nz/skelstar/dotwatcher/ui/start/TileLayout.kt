package nz.skelstar.dotwatcher.ui.start

import kotlinx.serialization.Serializable
import kotlinx.serialization.encodeToString
import kotlinx.serialization.json.Json
import kotlin.math.abs
import kotlin.math.roundToInt

// Where the person put each tile, and how it is saved. No Compose or Android here, so the rules can be unit tested.

data class TileSize(val w: Int, val h: Int)

val TileSpan.size: TileSize get() = TileSize(w, h)

private val SmallSizes = listOf(TileSize(1, 1), TileSize(2, 2))
private val SignSizes = listOf(TileSize(1, 1), TileSize(2, 2), TileSize(3, 2), TileSize(4, 2))

/** The sizes a tile may take, in the order the edit handle steps through them. The same as iOS's. */
val TileKind.sizes: List<TileSize>
    get() = when (this) {
        TileKind.Wordmark -> listOf(TileSize(4, 1))
        TileKind.Status -> listOf(TileSize(2, 1), TileSize(1, 1))
        TileKind.News, TileKind.Help, TileKind.Account, TileKind.Settings -> SmallSizes
        // No 1x1: too small for a crew.
        TileKind.Crew -> listOf(TileSize(6, 1), TileSize(2, 2), TileSize(4, 2))
        TileKind.Group -> listOf(TileSize(2, 2), TileSize(4, 2), TileSize(6, 1), TileSize(6, 2))
        TileKind.Go -> listOf(TileSize(2, 2), TileSize(4, 2), TileSize(6, 2), TileSize(6, 3))
        TileKind.Event -> listOf(TileSize(2, 2), TileSize(4, 2), TileSize(6, 1), TileSize(6, 2))
        TileKind.Join, TileKind.Create -> SignSizes
    }

/** What TalkBack calls the tile in edit mode, as VoiceOver does on iOS. */
val TileKind.spokenName: String
    get() = when (this) {
        TileKind.News -> "What's new"
        TileKind.Group -> "Group sign"
        TileKind.Event -> "Nearby runs"
        else -> name
    }

/** The furthest down a saved tile may start, so a bad saved number can't make a screen with millions of rows. */
internal const val MAX_TILE_ROW = 100

/** Every tile's place, one per kind, no two overlapping. Make one with [checked] or [Starting]. */
class TileLayout private constructor(val spans: Map<TileKind, TileSpan>) {

    /** The tile's next size (back to the first after the last). Tiles it now covers move to the first free space. */
    fun withNextSize(kind: TileKind): TileLayout {
        val span = spans.getValue(kind)
        val sizes = kind.sizes
        if (sizes.size < 2) return this
        val next = sizes[(sizes.indexOf(span.size) + 1) % sizes.size]
        return withMoved(kind, span.copy(w = next.w, h = next.h))
    }

    /** The tile at [to], kept on the grid. Tiles it covers move to the first free space; nothing else moves. */
    fun withMoved(kind: TileKind, to: TileSpan): TileLayout =
        TileLayout(settle(spans + (kind to to.onGrid()), pinned = kind))

    override fun equals(other: Any?) = other is TileLayout && other.spans == spans

    override fun hashCode() = spans.hashCode()

    override fun toString() = "TileLayout($spans)"

    companion object {
        val Starting = TileLayout(StartingLayout)

        /**
         * A usable layout from any saved list. A repeated tile is dropped, a size no longer allowed goes back to its
         * starting size, a tile off the grid comes back onto it, and a tile the list doesn't have (new in an update)
         * goes to its starting spot or the first free space.
         */
        fun checked(saved: List<Pair<TileKind, TileSpan>>): TileLayout {
            val result = linkedMapOf<TileKind, TileSpan>()
            saved.forEach { (kind, span) ->
                if (kind !in result) {
                    val start = StartingLayout.getValue(kind)
                    val allowed = if (span.size in kind.sizes) span else span.copy(w = start.w, h = start.h)
                    result[kind] = allowed.onGrid()
                }
            }
            // Settled before the new tiles go in, so a new tile never takes a saved tile's spot.
            result.putAll(settle(result))
            TileKind.entries.filter { it !in result }.forEach { kind ->
                val start = StartingLayout.getValue(kind)
                result[kind] = if (result.values.any(start::overlaps)) firstFit(start, result.values) else start
            }
            return TileLayout(result)
        }
    }
}

private fun TileSpan.onGrid() = copy(x = x.coerceIn(0, TILE_COLUMNS - w), y = y.coerceIn(0, MAX_TILE_ROW))

/** The first spot, row by row from the top, where [span]'s size fits without covering [others]. */
private fun firstFit(span: TileSpan, others: Collection<TileSpan>): TileSpan {
    var y = 0
    while (true) {
        for (x in 0..TILE_COLUMNS - span.w) {
            val candidate = span.copy(x = x, y = y)
            if (others.none(candidate::overlaps)) return candidate
        }
        y++
    }
}

/** [pinned] stays; each tile that covers another moves to the first free space. The rest stay put, gaps and all. */
private fun settle(spans: Map<TileKind, TileSpan>, pinned: TileKind? = null): Map<TileKind, TileSpan> {
    val placed = linkedMapOf<TileKind, TileSpan>()
    pinned?.let { placed[it] = spans.getValue(it) }
    spans.entries.filter { it.key != pinned }
        .sortedWith(compareBy({ it.value.y }, { it.value.x }))
        .forEach { (kind, span) ->
            placed[kind] = if (placed.values.any(span::overlaps)) firstFit(span, placed.values) else span
        }
    return placed
}

/** The grid as last drawn, in pixels: [step] from one column to the next, and the top of each row. Rows can be taller
 *  than a square, so their tops aren't evenly spaced. */
data class GridMetrics(val step: Float = 0f, val gap: Float = 0f, val tops: List<Int> = emptyList()) {
    val cell: Float get() = step - gap

    fun top(row: Int): Float {
        if (row < tops.size) return tops[row].toFloat()
        val last = tops.lastOrNull() ?: 0
        return last + (row - (tops.size - 1).coerceAtLeast(0)) * step
    }
}

/** Where a tile at [span], dragged by [dx] and [dy] pixels, would land: the square nearest its top left corner. */
fun dropTarget(span: TileSpan, dx: Float, dy: Float, grid: GridMetrics): TileSpan {
    if (grid.step <= 0f) return span
    val x = (span.x + dx / grid.step).roundToInt()
    val y = grid.top(span.y) + dy
    // Two rows past the last one drawn is as far as a drop can reach.
    val row = (0..grid.tops.size + 1).minBy { abs(grid.top(it) - y) }
    return span.copy(x = x, y = row).onGrid()
}

/** The saved form: `{ "version": 2, "tiles": [{ "id", "x", "y", "w", "h" }] }`, the same as iOS's version 2. */
object TileLayoutCodec {
    private const val VERSION = 2
    private val json = Json { ignoreUnknownKeys = true }

    @Serializable
    private data class Wire(val version: Int, val tiles: List<WireTile>)

    @Serializable
    private data class WireTile(val id: String, val x: Int, val y: Int, val w: Int, val h: Int)

    fun encode(layout: TileLayout): String = json.encodeToString(
        Wire(VERSION, layout.spans.map { (kind, s) -> WireTile(kind.id, s.x, s.y, s.w, s.h) }),
    )

    /** Null when [text] can't be read or is another version. A tile this app doesn't know is dropped. */
    fun decode(text: String): TileLayout? {
        val wire = runCatching { json.decodeFromString<Wire>(text) }.getOrNull() ?: return null
        if (wire.version != VERSION) return null
        return TileLayout.checked(
            wire.tiles.mapNotNull { tile ->
                TileKind.entries.firstOrNull { it.id == tile.id }?.let { it to TileSpan(tile.x, tile.y, tile.w, tile.h) }
            },
        )
    }

    private val TileKind.id: String get() = name.lowercase()
}
