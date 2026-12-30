package nz.skelstar.dotwatcher.ui.map

import android.graphics.Bitmap
import android.graphics.Canvas
import android.graphics.Paint
import android.graphics.Path
import androidx.compose.ui.graphics.asAndroidPath
import androidx.compose.ui.graphics.vector.PathParser
import androidx.compose.ui.unit.Dp
import androidx.compose.ui.unit.dp
import nz.skelstar.dotwatcher.route.WaypointKind

// How a GPX waypoint is drawn on the map: a white square tile with a dark glyph, so it reads as a map symbol rather
// than a person or a message. A tent for an aid station, a fork and knife for food, a drop for water, and an "i" for
// anything else. Follows the Pin size setting. The Android twin of WaypointIcon.swift; see .ai/plans/gpx-waypoints.md.

private const val TILE_DP = 22f
/** Clear space between the tile's edge and its glyph. */
private const val TILE_PADDING_DP = 4f
private const val GLYPH_VIEW_BOX = 24f
private val WAYPOINT_INK = 0xFF3C4149.toInt()

/** The glyphs on a 24 x 24 box, filled even-odd: the same paths as the web's (client/src/useWaypointLayer.ts). */
private fun waypointGlyph(kind: WaypointKind): String = when (kind) {
    WaypointKind.AID -> "M12 3 L22.5 21 H1.5 Z M12 12.5 L7.5 21 H16.5 Z"
    WaypointKind.FOOD -> "M11 9H9V2H7v7H5V2H3v7c0 2.12 1.66 3.84 3.75 3.97V22h2.5v-9.03C11.34 12.84 13 11.12 13 9V2h-2v7z " +
        "M16 6v8h2.5v8H21V2c-2.76 0-5 2.24-5 4z"
    WaypointKind.WATER -> "M12 2 C12 2 5 10.4 5 15 a7 7 0 0 0 14 0 C19 10.4 12 2 12 2 Z"
    WaypointKind.OTHER -> "M12 2 a2.7 2.7 0 1 0 0 5.4 a2.7 2.7 0 1 0 0 -5.4 Z M9.6 9.8 H14.4 V22 H9.6 Z"
}

/** The image's name in the map's style. */
internal fun waypointImageId(kind: WaypointKind, size: MessagePinSize) = "waypoint-${kind.name}-${size.name}"

/** How far above the waypoint's spot, which its tile is centred on, its card ends. */
internal fun waypointCardLift(size: MessagePinSize): Dp = (TILE_DP / 2).dp * size.scale + PIN_CARD_GAP

internal fun waypointBitmap(kind: WaypointKind, density: Float): Bitmap {
    val side = (TILE_DP * density).toInt()
    val bitmap = Bitmap.createBitmap(side, side, Bitmap.Config.ARGB_8888)
    val canvas = Canvas(bitmap)
    val paint = Paint(Paint.ANTI_ALIAS_FLAG)

    val edge = density
    val corner = 4 * density
    paint.color = 0xFFFFFFFF.toInt()
    canvas.drawRoundRect(edge / 2, edge / 2, side - edge / 2, side - edge / 2, corner, corner, paint)
    paint.color = WAYPOINT_INK
    paint.style = Paint.Style.STROKE
    paint.strokeWidth = edge
    canvas.drawRoundRect(edge / 2, edge / 2, side - edge / 2, side - edge / 2, corner, corner, paint)

    val glyph = PathParser().parsePathString(waypointGlyph(kind)).toPath().asAndroidPath()
    glyph.fillType = Path.FillType.EVEN_ODD
    val padding = TILE_PADDING_DP * density
    val scale = (side - 2 * padding) / GLYPH_VIEW_BOX
    paint.style = Paint.Style.FILL
    canvas.translate(padding, padding)
    canvas.scale(scale, scale)
    canvas.drawPath(glyph, paint)
    return bitmap
}
