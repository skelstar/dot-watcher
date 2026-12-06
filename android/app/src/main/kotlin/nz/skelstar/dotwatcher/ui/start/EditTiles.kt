package nz.skelstar.dotwatcher.ui.start

import nz.skelstar.dotwatcher.ui.landing.SignEdgeKind
import nz.skelstar.dotwatcher.ui.landing.edgeFor
import nz.skelstar.dotwatcher.ui.landing.signEdge
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.clickable
import androidx.compose.foundation.gestures.awaitEachGesture
import androidx.compose.foundation.gestures.awaitFirstDown
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.offset
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.filled.OpenInFull
import androidx.compose.material3.Icon
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.runtime.Composable
import androidx.compose.runtime.Stable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.rememberUpdatedState
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.alpha
import androidx.compose.ui.draw.drawBehind
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.geometry.Size
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.PathEffect
import androidx.compose.ui.graphics.drawscope.DrawScope
import androidx.compose.ui.graphics.drawscope.Stroke
import androidx.compose.ui.hapticfeedback.HapticFeedbackType
import androidx.compose.ui.input.pointer.AwaitPointerEventScope
import androidx.compose.ui.input.pointer.PointerEventPass
import androidx.compose.ui.input.pointer.PointerId
import androidx.compose.ui.input.pointer.PointerInputChange
import androidx.compose.ui.input.pointer.changedToDownIgnoreConsumed
import androidx.compose.ui.input.pointer.pointerInput
import androidx.compose.ui.input.pointer.positionChangeIgnoreConsumed
import androidx.compose.ui.platform.LocalHapticFeedback
import androidx.compose.ui.platform.LocalLayoutDirection
import androidx.compose.ui.semantics.CustomAccessibilityAction
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.semantics.clearAndSetSemantics
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.customActions
import androidx.compose.ui.semantics.onClick
import androidx.compose.ui.semantics.role
import androidx.compose.ui.semantics.selected
import androidx.compose.ui.text.TextStyle
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.unit.IntOffset
import androidx.compose.ui.unit.LayoutDirection
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import nz.skelstar.dotwatcher.data.TileLayoutStore
import nz.skelstar.dotwatcher.ui.theme.SignFontFamily
import nz.skelstar.dotwatcher.ui.theme.SignPalette
import nz.skelstar.dotwatcher.ui.theme.animatedScreenColor
import nz.skelstar.dotwatcher.ui.theme.animatedSignColors
import kotlin.math.roundToInt

// Edit mode on the start screen, for testers ("tile-edit"): hold a tile to start, tap to select, drag to move, and a
// round handle that steps through sizes. Matches iOS's StartTiles.swift.

/** A tile being dragged, [offset] from where it started, and where it would land. */
data class TileDrag(val kind: TileKind, val offset: Offset, val target: TileSpan)

/** The layout on this phone and edit mode's state. */
@Stable
class TileEditor(private val store: TileLayoutStore) {
    var layout by mutableStateOf(store.load())
        private set
    var isEditing by mutableStateOf(false)
        private set
    var selected by mutableStateOf<TileKind?>(null)
        private set
    var drag by mutableStateOf<TileDrag?>(null)
        private set
    var metrics by mutableStateOf(GridMetrics())

    fun start(select: TileKind? = null) {
        isEditing = true
        selected = select
    }

    fun finish() {
        isEditing = false
        selected = null
        drag = null
    }

    fun reset() {
        layout = TileLayout.Starting
        selected = null
        store.clear()
    }

    fun toggleSelected(kind: TileKind) {
        selected = if (selected == kind) null else kind
    }

    fun nextSize(kind: TileKind) = change(layout.withNextSize(kind))

    /** [offset] is in the grid's own direction: positive x is towards higher columns. */
    fun dragBy(kind: TileKind, offset: Offset) {
        selected = kind
        drag = TileDrag(kind, offset, dropTarget(layout.spans.getValue(kind), offset.x, offset.y, metrics))
    }

    fun drop() {
        drag?.let { change(layout.withMoved(it.kind, it.target)) }
        drag = null
    }

    fun cancelDrag() {
        drag = null
    }

    private fun change(to: TileLayout) {
        layout = to
        store.save(to)
    }
}

/**
 * One tile on the grid. Outside edit mode it is left alone, except that holding it starts edit mode ([canHoldToEdit]:
 * testers, any tile but Go). In edit mode its own taps and holds are switched off: a tap selects it, and once selected a
 * drag moves it. A drag on any other tile is left to the page, which scrolls. [faded] is a tile that wouldn't be on the screen outside edit mode.
 */
@Composable
fun EditableTile(
    tile: ShownTile,
    editor: TileEditor,
    canHoldToEdit: Boolean,
    faded: Boolean,
    content: @Composable () -> Unit,
) {
    val kind = tile.kind
    val editing = editor.isEditing
    val isSelected = editing && editor.selected == kind
    val drag = editor.drag?.takeIf { it.kind == kind }
    val haptic = LocalHapticFeedback.current
    val canHold by rememberUpdatedState(canHoldToEdit)
    val rtl = LocalLayoutDirection.current == LayoutDirection.Rtl
    val direction = if (rtl) -1f else 1f

    // Always on the tile, so the touch that starts edit mode carries on as that tile's drag and never reaches the
    // tile's own button. It sees touches before the tile does (Initial) and takes them in edit mode.
    val gestures = Modifier.pointerInput(kind, direction) {
        awaitEachGesture {
            val down = awaitFirstDown(requireUnconsumed = false, pass = PointerEventPass.Initial)
            var justStarted = false
            if (!editor.isEditing) {
                if (!canHold || !isHeld(down)) return@awaitEachGesture
                haptic.performHapticFeedback(HapticFeedbackType.LongPress)
                editor.start(select = kind)
                justStarted = true
            } else {
                // Taken, so the tile's own button or hold never starts; scrolling only looks at the moves.
                down.consume()
                if (editor.selected != kind) {
                    if (isTap(down)) editor.toggleSelected(kind)
                    return@awaitEachGesture
                }
            }
            try {
                var moved = Offset.Zero
                var dragging = false
                while (true) {
                    val change = nextChange(down.id) ?: break
                    moved += change.positionChangeIgnoreConsumed()
                    val released = !change.pressed
                    change.consume()
                    if (!dragging && moved.getDistance() > viewConfiguration.touchSlop) dragging = true
                    if (released) {
                        if (dragging) editor.drop() else if (!justStarted) editor.toggleSelected(kind)
                        break
                    }
                    if (dragging) editor.dragBy(kind, Offset(moved.x * direction, moved.y))
                }
            } finally {
                editor.cancelDrag()
            }
        }
    }
    val spoken = if (editing) {
        Modifier.clearAndSetSemantics {
            contentDescription = "${kind.spokenName}, ${tile.span.w} by ${tile.span.h}"
            role = Role.Button
            selected = isSelected
            onClick(label = "Select") { editor.toggleSelected(kind); true }
            if (kind.sizes.size > 1) {
                customActions = listOf(CustomAccessibilityAction("Change size") { editor.nextSize(kind); true })
            }
        }
    } else {
        Modifier
    }
    val follow = Modifier.offset {
        drag?.let { IntOffset((it.offset.x * direction).roundToInt(), it.offset.y.roundToInt()) } ?: IntOffset.Zero
    }

    Box(propagateMinConstraints = true) {
        Box(gestures.then(spoken), propagateMinConstraints = true) {
            Box(
                // Solid behind a faded tile, so the grid's squares don't show through it.
                follow.then(if (faded) Modifier.background(animatedScreenColor()) else Modifier),
                propagateMinConstraints = true,
            ) {
                Box(
                    Modifier.alpha(if (drag != null) 0.8f else if (faded) 0.45f else 1f),
                    propagateMinConstraints = true,
                ) { content() }
            }
        }
        if (isSelected) {
            // Beside the tile, not inside it, so the tile's own touch handling doesn't take the handle's taps.
            Box(Modifier.matchParentSize().then(follow)) {
                Box(Modifier.matchParentSize().border(3.dp, SignPalette.Orange))
                if (kind.sizes.size > 1 && drag == null) {
                    Box(
                        modifier = Modifier
                            .align(Alignment.BottomEnd)
                            .offset(x = 12.dp, y = 12.dp)
                            .size(32.dp)
                            .background(SignPalette.Orange, CircleShape)
                            .clickable { editor.nextSize(kind) }
                            // TalkBack has "Change size" on the tile itself.
                            .clearAndSetSemantics { },
                        contentAlignment = Alignment.Center,
                    ) {
                        Icon(
                            Icons.Filled.OpenInFull,
                            contentDescription = null,
                            tint = Color.White,
                            modifier = Modifier.size(15.dp),
                        )
                    }
                }
            }
        }
    }
}

/** True once [down] has been held still for a long press; false if it lifts, moves or is taken by a scroll first. */
private suspend fun AwaitPointerEventScope.isHeld(down: PointerInputChange): Boolean {
    var moved = Offset.Zero
    val endedEarly = withTimeoutOrNull(viewConfiguration.longPressTimeoutMillis) {
        while (true) {
            val change = nextChange(down.id) ?: break
            moved += change.positionChangeIgnoreConsumed()
            if (!change.pressed || moved.getDistance() > viewConfiguration.touchSlop) break
        }
        true
    }
    return endedEarly == null
}

/** True if the finger lifts without moving, or the page scrolling. Looks last (Final), after the page has had its turn,
 *  and takes nothing, so the page can scroll. */
private suspend fun AwaitPointerEventScope.isTap(down: PointerInputChange): Boolean {
    var moved = Offset.Zero
    while (true) {
        val change = awaitPointerEvent(PointerEventPass.Final).changes.firstOrNull { it.id == down.id } ?: return false
        // The touch-down itself comes round again here, already taken.
        if (change.changedToDownIgnoreConsumed()) continue
        moved += change.positionChangeIgnoreConsumed()
        if (change.isConsumed || moved.getDistance() > viewConfiguration.touchSlop) return false
        if (!change.pressed) return true
    }
}

/** The next event's change for [id], seen before the tile's own content; null once that finger is gone. */
private suspend fun AwaitPointerEventScope.nextChange(id: PointerId): PointerInputChange? =
    awaitPointerEvent(PointerEventPass.Initial).changes.firstOrNull { it.id == id }

/** Edit mode's dashed squares behind the tiles, and the orange slot where a dragged tile would land. */
@Composable
fun Modifier.tileGridSquares(editor: TileEditor): Modifier {
    if (!editor.isEditing) return this
    val ink = animatedSignColors().altFg
    val rtl = LocalLayoutDirection.current == LayoutDirection.Rtl
    return drawBehind {
        val grid = editor.metrics
        for (row in grid.tops.indices) {
            for (column in 0 until TILE_COLUMNS) {
                val square = TileSpan(column, row, 1, 1)
                drawSlot(square, grid, ink.copy(alpha = 0.3f), ink.copy(alpha = 0.04f), 1.5.dp.toPx(), rtl)
            }
        }
        editor.drag?.let { drawSlot(it.target, grid, SignPalette.Orange, Color.Transparent, 3.dp.toPx(), rtl) }
    }
}

private fun DrawScope.drawSlot(
    span: TileSpan,
    grid: GridMetrics,
    line: Color,
    fill: Color,
    width: Float,
    rtl: Boolean,
) {
    val slot = Size(span.w * grid.step - grid.gap, span.h * grid.step - grid.gap)
    val left = span.x * grid.step
    val topLeft = Offset(if (rtl) size.width - left - slot.width else left, grid.top(span.y))
    drawRect(fill, topLeft, slot)
    val dashes = PathEffect.dashPathEffect(floatArrayOf(4.dp.toPx(), 3.dp.toPx()))
    drawRect(
        line, topLeft + Offset(width / 2, width / 2), Size(slot.width - width, slot.height - width),
        style = Stroke(width, pathEffect = dashes),
    )
}

/** Edit mode's bar across the top. */
@Composable
fun TileEditBar(editor: TileEditor) {
    Column(
        modifier = Modifier
            .fillMaxWidth()
            .background(MaterialTheme.colorScheme.surfaceVariant)
            .padding(horizontal = 8.dp, vertical = 4.dp),
        horizontalAlignment = Alignment.CenterHorizontally,
    ) {
        Row(
            modifier = Modifier.fillMaxWidth(),
            horizontalArrangement = Arrangement.SpaceBetween,
            verticalAlignment = Alignment.CenterVertically,
        ) {
            TextButton(onClick = editor::reset) { Text("Reset") }
            Text(
                "Edit start screen",
                style = MaterialTheme.typography.titleMedium,
                textAlign = TextAlign.Center,
                modifier = Modifier.weight(1f),
            )
            TextButton(onClick = editor::finish) { Text("Done") }
        }
        Text(
            "Tap a tile, then drag it to move it.",
            style = MaterialTheme.typography.bodySmall,
            color = MaterialTheme.colorScheme.onSurfaceVariant,
            modifier = Modifier.padding(bottom = 4.dp),
        )
    }
}

/** The group sign with no groups in it, for edit mode: somewhere to put it before you're in a group. */
@Composable
fun GroupSignSample() {
    val colors = animatedSignColors()
    val text = TextStyle(fontFamily = SignFontFamily, color = colors.accentInk)
    Column(Modifier.fillMaxWidth().background(colors.accent).signEdge(colors.edgeFor(SignEdgeKind.Accent))) {
        Box(Modifier.fillMaxWidth().height(6.dp).background(colors.accentInk))
        Text(
            "YOUR GROUPS",
            style = text.copy(fontSize = 11.sp, letterSpacing = 1.sp),
            modifier = Modifier.padding(start = 16.dp, top = 10.dp, end = 16.dp),
        )
        Text(
            "Shows here while you're in a group",
            style = text.copy(fontSize = 12.sp),
            modifier = Modifier.padding(start = 16.dp, top = 4.dp, end = 16.dp),
        )
    }
}
