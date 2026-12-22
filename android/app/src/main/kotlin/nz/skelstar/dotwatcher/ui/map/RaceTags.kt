package nz.skelstar.dotwatcher.ui.map

import android.graphics.Bitmap
import android.graphics.Canvas
import android.graphics.Paint
import android.graphics.Path
import kotlin.math.ceil
import kotlin.math.hypot
import kotlin.math.roundToInt
import kotlin.math.sqrt

// Race-number tags on the map (.ai/plans/scan-and-run.md, "Race numbers on the map"): a runner in a group shown by
// number is a small dot on their position with their whole number on a tag running up and to the right at 45°, its
// square point aimed at the dot. When runners are close on screen their tags group together. Matches iOS's
// RaceTagLayout and RaceNumberMapPin in RaceNumbers.swift.

/** A point on screen, in dp. */
data class ScreenPoint(val x: Float, val y: Float)

object RaceTagLayout {
    /** Dots closer than this on screen, in dp, share a group (and anyone close to one of them). */
    const val GROUP_DISTANCE = 40f
    /** The tag's height: also how far apart grouped tags sit, so their long edges touch. */
    const val TAG_HEIGHT = 17f
    /** The small dot's radius, and the gap between it and a tag on its own. */
    const val DOT_RADIUS = 7f
    const val GAP = 3f
    /** How far a group sits from the middle of its dots, up and to the right. */
    const val LIFT = 34f

    private val HALF_ROOT_2 = (1 / sqrt(2.0)).toFloat()
    /** Along a tag (up and to the right). */
    val ALONG = ScreenPoint(HALF_ROOT_2, -HALF_ROOT_2)
    /** Across tags (down and to the right, so later tags sit further right). */
    val ACROSS = ScreenPoint(HALF_ROOT_2, HALF_ROOT_2)
    /** A tag on its own: its point just beside the dot. */
    val ALONE = ScreenPoint(ALONG.x * (DOT_RADIUS + GAP), ALONG.y * (DOT_RADIUS + GAP))

    /** From each dot to where its tag's point goes, for dots at [points] (dp, any origin), by id. */
    fun offsets(points: Map<String, ScreenPoint>): Map<String, ScreenPoint> {
        val result = mutableMapOf<String, ScreenPoint>()
        for (group in groups(points)) {
            if (group.size == 1) {
                result[group[0]] = ALONE
                continue
            }
            // Left to right as the dots are; top to bottom where two are level.
            val ordered = group.sortedWith(compareBy({ points.getValue(it).x }, { points.getValue(it).y }))
            val centreX = group.map { points.getValue(it).x }.average().toFloat()
            val centreY = group.map { points.getValue(it).y }.average().toFloat()
            val baseX = centreX + ALONG.x * LIFT
            val baseY = centreY + ALONG.y * LIFT
            val middle = (group.size - 1) / 2f
            ordered.forEachIndexed { index, id ->
                val shift = (index - middle) * TAG_HEIGHT
                val dot = points.getValue(id)
                result[id] = ScreenPoint(baseX + ACROSS.x * shift - dot.x, baseY + ACROSS.y * shift - dot.y)
            }
        }
        return result
    }

    /** The ids in groups: any two dots within [GROUP_DISTANCE] are in the same one. */
    fun groups(points: Map<String, ScreenPoint>): List<List<String>> {
        val ids = points.keys.sorted()
        val parent = ids.associateWith { it }.toMutableMap()
        fun root(id: String): String {
            var current = id
            while (parent.getValue(current) != current) current = parent.getValue(current)
            return current
        }
        for (i in ids.indices) {
            for (j in i + 1 until ids.size) {
                val p = points.getValue(ids[i])
                val q = points.getValue(ids[j])
                if (hypot(p.x - q.x, p.y - q.y) < GROUP_DISTANCE) parent[root(ids[i])] = root(ids[j])
            }
        }
        return ids.groupBy(::root).values.toList()
    }
}

/**
 * One runner's tag as drawn: [offsetX]/[offsetY] (whole dp) from the dot to the tag's point. [key] doubles as the map
 * style image id, so equal tags share one bitmap.
 */
data class RaceTagSpec(
    val number: String,
    val colorIndex: Int,
    val offsetX: Int,
    val offsetY: Int,
    val stale: Boolean,
    /** The chosen dot size's [MapDotSize.tagScale]; the offsets are in dp before it. */
    val scale: Float = 1f,
) {
    val key: String get() = "tag|$number|$colorIndex|$offsetX|$offsetY|$stale|$scale"

    val grouped: Boolean
        get() = hypot(offsetX.toFloat(), offsetY.toFloat()) > RaceTagLayout.DOT_RADIUS + RaceTagLayout.GAP + 1
}

/** The bitmap, and where its top-left corner sits from the dot, in dp (for the layer's icon offset). */
class RaceTagBitmap(val bitmap: Bitmap, val leftDp: Float, val topDp: Float)

/** The tag's text paint at [density], for measuring and drawing. */
private fun tagTextPaint(density: Float) = Paint(Paint.ANTI_ALIAS_FLAG).apply {
    color = android.graphics.Color.WHITE
    textSize = 12f * density
    typeface = android.graphics.Typeface.create(android.graphics.Typeface.MONOSPACE, android.graphics.Typeface.BOLD)
}

/**
 * The dot, the thin line to a grouped tag, and the tag, in one bitmap only as big as they need. The dot is at (0, 0)
 * in dp; the bitmap's top-left corner is at ([RaceTagBitmap.leftDp], [RaceTagBitmap.topDp]) from it.
 */
fun raceTagBitmap(spec: RaceTagSpec, density: Float): RaceTagBitmap {
    val text = tagTextPaint(density)
    val h = RaceTagLayout.TAG_HEIGHT
    val pointLength = h / 2
    val bodyLength = text.measureText(spec.number) / density + 10f
    val length = pointLength + bodyLength
    val tipX = spec.offsetX.toFloat()
    val tipY = spec.offsetY.toFloat()
    val along = RaceTagLayout.ALONG
    val across = RaceTagLayout.ACROSS

    // The tag's corners on screen, from its point: along it by up to `length`, across it by half its height.
    val corners = listOf(0f to -h / 2, 0f to h / 2, length to -h / 2, length to h / 2).map { (a, c) ->
        tipX + along.x * a + across.x * c to tipY + along.y * a + across.y * c
    }
    val r = RaceTagLayout.DOT_RADIUS + 1
    val xs = corners.map { it.first } + listOf(-r, r)
    val ys = corners.map { it.second } + listOf(-r, r)
    val margin = 2f
    val left = xs.min() - margin
    val top = ys.min() - margin
    val width = ceil((xs.max() + margin - left) * density).toInt().coerceAtLeast(1)
    val height = ceil((ys.max() + margin - top) * density).toInt().coerceAtLeast(1)

    val bitmap = Bitmap.createBitmap(width, height, Bitmap.Config.ARGB_8888)
    val canvas = Canvas(bitmap)
    canvas.scale(density, density)
    canvas.translate(-left, -top)
    val color = RunnerColorPalette.colorAt(spec.colorIndex).toInt()
    val alpha = if (spec.stale) 128 else 255
    val fill = Paint(Paint.ANTI_ALIAS_FLAG).apply {
        this.color = color
        this.alpha = alpha
    }

    if (spec.grouped) {
        val line = Paint(Paint.ANTI_ALIAS_FLAG).apply {
            this.color = color
            this.alpha = alpha
            strokeWidth = 1.2f
            style = Paint.Style.STROKE
        }
        canvas.drawLine(0f, 0f, tipX, tipY, line)
    }

    // The tag: drawn level from its point, then turned 45° about it.
    canvas.save()
    canvas.translate(tipX, tipY)
    canvas.rotate(-45f)
    val point = Path().apply {
        moveTo(0f, 0f)
        lineTo(pointLength, -h / 2)
        lineTo(pointLength, h / 2)
        close()
    }
    canvas.drawPath(point, fill)
    canvas.drawRect(pointLength - 0.5f, -h / 2, length, h / 2, fill)
    canvas.save()
    canvas.scale(1 / density, 1 / density)
    text.alpha = alpha
    val baseline = -(text.descent() + text.ascent()) / 2
    canvas.drawText(spec.number, (pointLength + 5f) * density, baseline, text)
    canvas.restore()
    canvas.restore()

    // The dot, edged in white, on top of the line.
    canvas.drawCircle(0f, 0f, RaceTagLayout.DOT_RADIUS, fill)
    val edge = Paint(Paint.ANTI_ALIAS_FLAG).apply {
        this.color = android.graphics.Color.WHITE
        this.alpha = alpha
        style = Paint.Style.STROKE
        strokeWidth = 2f
    }
    canvas.drawCircle(0f, 0f, RaceTagLayout.DOT_RADIUS, edge)

    return RaceTagBitmap(bitmap, left, top)
}

/** [value] in dp, rounded to a whole dp so nearly equal tags share a bitmap. */
internal fun wholeDp(value: Float): Int = value.roundToInt()
