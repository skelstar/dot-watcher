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
 * Lays [tiles] out on 6 columns of squares, 8dp apart. Every row is exactly one square tall and every tile is exactly
 * the size of the squares it spans, whatever its content: the grid never grows to fit. A tile's content has to fit
 * its squares (the Go sign and the wordmark step down to smaller looks with [FirstThatFits] when they don't). Matches
 * iOS's `StartTileGrid`.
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
            span to measurable.measure(Constraints.fixed(tileWidth, squares(span.h)))
        }

        val rowCount = maxOf(minRows, placed.maxOfOrNull { (span, _) -> span.y + span.h } ?: 0)
        val tops = List(rowCount) { row -> (cell + gap) * row }
        val height = if (rowCount == 0) 0 else squares(rowCount)

        onMetrics(GridMetrics((width + gap) / TILE_COLUMNS.toFloat(), gap.toFloat(), tops))
        layout(width, height) {
            placed.forEach { (span, placeable) -> placeable.placeRelative(left(span.x), tops[span.y]) }
        }
    }
}
