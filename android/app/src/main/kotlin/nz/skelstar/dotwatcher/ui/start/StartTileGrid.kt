package nz.skelstar.dotwatcher.ui.start

import androidx.compose.foundation.layout.Box
import androidx.compose.runtime.Composable
import androidx.compose.runtime.key
import androidx.compose.ui.Modifier
import androidx.compose.ui.layout.Layout
import androidx.compose.ui.layout.layoutId
import androidx.compose.ui.unit.Constraints
import androidx.compose.ui.unit.dp
import androidx.compose.ui.zIndex

private val TileGap = 8.dp

/**
 * Lays [tiles] out on 6 columns of squares, 8dp apart. A tile is at least as tall as its squares; one that needs more
 * grows its bottom row and what's under it moves down, while the tiles beside it keep their size. Each tile is
 * measured once with its squares as its smallest height, never by intrinsic height, which the signs don't support:
 * a tile must fill its smallest height itself. Matches iOS's `StartTileGrid`.
 */
@Composable
fun StartTileGrid(
    tiles: List<ShownTile>,
    modifier: Modifier = Modifier,
    /** At least this many rows, for edit mode's spare ones. */
    minRows: Int = 0,
    onMetrics: (GridMetrics) -> Unit = {},
    /** The tile drawn over the others, if any. */
    raised: TileKind? = null,
    content: @Composable (ShownTile) -> Unit,
) {
    Layout(
        modifier = modifier,
        content = {
            tiles.forEach { tile ->
                key(tile.kind, tile.index) {
                    Box(
                        Modifier.layoutId(tile.span).zIndex(if (tile.kind == raised) 1f else 0f),
                        propagateMinConstraints = true,
                    ) { content(tile) }
                }
            }
        },
    ) { measurables, constraints ->
        val width = constraints.maxWidth
        val gap = TileGap.roundToPx()
        fun left(column: Int) = (width + gap) * column / TILE_COLUMNS
        val cell = (left(1) - gap).coerceAtLeast(0)
        fun squares(count: Int) = cell * count + gap * (count - 1)

        val placed = measurables.map { measurable ->
            val span = measurable.layoutId as TileSpan
            val tileWidth = (left(span.x + span.w) - left(span.x) - gap).coerceAtLeast(0)
            span to measurable.measure(
                Constraints(minWidth = tileWidth, maxWidth = tileWidth, minHeight = squares(span.h)),
            )
        }

        val rows = IntArray(maxOf(minRows, placed.maxOfOrNull { (span, _) -> span.y + span.h } ?: 0)) { cell }
        // By last row, so a row that grows is settled before the tiles under it.
        placed.sortedBy { (span, _) -> span.y + span.h }.forEach { (span, placeable) ->
            val have = (span.y until span.y + span.h).sumOf { rows[it] } + gap * (span.h - 1)
            if (placeable.height > have) rows[span.y + span.h - 1] += placeable.height - have
        }
        val tops = IntArray(rows.size)
        for (row in 1 until rows.size) tops[row] = tops[row - 1] + rows[row - 1] + gap
        val height = if (rows.isEmpty()) 0 else tops.last() + rows.last()

        onMetrics(GridMetrics((width + gap) / TILE_COLUMNS.toFloat(), gap.toFloat(), tops.toList()))
        layout(width, height) {
            placed.forEach { (span, placeable) -> placeable.placeRelative(left(span.x), tops[span.y]) }
        }
    }
}
