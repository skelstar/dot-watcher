package nz.skelstar.dotwatcher.ui.start

import androidx.compose.runtime.Composable
import androidx.compose.ui.Modifier
import androidx.compose.ui.layout.Layout
import androidx.compose.ui.unit.Constraints

/**
 * Shows the first of [content]'s children that fits the height it's given; if none does, the last. Each child is
 * measured at the full width and as tall as it wants, so a tile on [StartTileGrid], which is exactly its squares,
 * can step down to a smaller look instead of spilling out. Like SwiftUI's `ViewThatFits(in: .vertical)` on iOS.
 */
@Composable
fun FirstThatFits(modifier: Modifier = Modifier, content: @Composable () -> Unit) {
    Layout(content = content, modifier = modifier) { measurables, constraints ->
        val placeables = measurables.map { it.measure(constraints.copy(minHeight = 0, maxHeight = Constraints.Infinity)) }
        val chosen = placeables.firstOrNull { it.height <= constraints.maxHeight } ?: placeables.lastOrNull()
        val width = (chosen?.width ?: 0).coerceIn(constraints.minWidth, constraints.maxWidth)
        val height = (chosen?.height ?: 0).coerceIn(constraints.minHeight, constraints.maxHeight)
        layout(width, height) { chosen?.placeRelative(0, 0) }
    }
}
