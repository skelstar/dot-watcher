package nz.skelstar.dotwatcher.ui.start

import nz.skelstar.dotwatcher.ui.landing.SignEdgeKind
import nz.skelstar.dotwatcher.ui.landing.edgeFor
import nz.skelstar.dotwatcher.ui.landing.signEdge
import androidx.compose.foundation.Canvas
import androidx.compose.foundation.background
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.BoxWithConstraints
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxHeight
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clipToBounds
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.Path
import androidx.compose.ui.graphics.PathEffect
import androidx.compose.ui.graphics.StrokeCap
import androidx.compose.ui.graphics.drawscope.Stroke
import androidx.compose.ui.graphics.drawscope.withTransform
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.semantics.clearAndSetSemantics
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.TextStyle
import androidx.compose.ui.text.rememberTextMeasurer
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import nz.skelstar.dotwatcher.ui.landing.BarHeight
import nz.skelstar.dotwatcher.ui.landing.SignGlyph
import nz.skelstar.dotwatcher.ui.landing.SignIcon
import nz.skelstar.dotwatcher.ui.landing.animationsEnabled
import nz.skelstar.dotwatcher.ui.landing.nudge
import nz.skelstar.dotwatcher.ui.theme.SignFontFamily
import nz.skelstar.dotwatcher.ui.theme.SignPalette
import nz.skelstar.dotwatcher.ui.theme.animatedSignColors

private val Land = Color(0xFFF6EFE2)
private val Street = Color(0xFFE2D6BF)

/**
 * "Back to the map", in Go's spot and size while out on a Go run: the orange sign with a drawn slice of map, not the
 * real route (option D in .ai/mockups/tile-library.html, as on iOS). The Status tile says "tracking", so this doesn't.
 * At 2x2 ([isSmall]) the map fills the tile, with Go's nudging chevrons in the corner; TalkBack still reads the words.
 */
@Composable
fun BackToMapTile(isSmall: Boolean, onClick: () -> Unit) {
    val colors = animatedSignColors()
    Column(
        Modifier
            .fillMaxSize()
            .background(colors.accent)
            .signEdge(colors.edgeFor(SignEdgeKind.Accent))
            .clickable(role = Role.Button, onClick = onClick)
            .semantics { contentDescription = "You're out. Back to the map. Tracking carries on while you're here" },
    ) {
        Box(Modifier.fillMaxWidth().height(BarHeight).background(colors.accentInk))
        if (isSmall) {
            Box(Modifier.weight(1f).fillMaxWidth()) {
                MapPeek(Modifier.fillMaxSize())
                SignGlyph(
                    SignIcon.Chevrons,
                    SignPalette.Ink,
                    25.dp,
                    Modifier
                        .align(Alignment.BottomEnd)
                        .padding(end = 16.dp, bottom = 12.dp)
                        .then(if (animationsEnabled()) Modifier.nudge() else Modifier),
                )
            }
        } else {
            Row(Modifier.weight(1f).fillMaxWidth()) {
                MapPeek(Modifier.weight(0.3f).fillMaxHeight())
                Words(colors.accentInk, Modifier.weight(0.7f).fillMaxHeight().padding(horizontal = 12.dp))
            }
        }
    }
}

/** One line when it fits (6x2), else two (4x2), stepping down in size. */
private val Looks = listOf(
    "back to the map" to 26,
    "back to the map" to 22,
    "back to\nthe map" to 26,
    "back to\nthe map" to 22,
    "back to\nthe map" to 18,
    "back to\nthe map" to 14,
    "back to\nthe map" to 10,
)

@Composable
private fun Words(ink: Color, modifier: Modifier) {
    BoxWithConstraints(modifier.clearAndSetSemantics { }, contentAlignment = Alignment.CenterStart) {
        val measurer = rememberTextMeasurer()
        fun style(size: Int) = TextStyle(
            fontFamily = SignFontFamily, fontSize = size.sp, lineHeight = (size * 1.25f).sp, letterSpacing = 0.sp,
        )
        val (text, size) = Looks.firstOrNull { (text, size) ->
            val needed = measurer.measure(text, style(size), softWrap = false).size
            needed.width <= constraints.maxWidth && needed.height <= constraints.maxHeight
        } ?: Looks.last()
        Text(text, color = ink, style = style(size), softWrap = false, overflow = TextOverflow.Clip)
    }
}

/**
 * A drawn slice of map: streets, a dotted route and your dot. Fills its space, cropped like a photo. Its colours are
 * fixed, so it reads as a map under any palette.
 */
@Composable
private fun MapPeek(modifier: Modifier) {
    Canvas(modifier.clipToBounds().background(Land)) {
        val side = maxOf(size.width, size.height)
        val unit = side / 100f
        // The drawing is 100 units square, centred.
        withTransform({
            translate((size.width - side) / 2, (size.height - side) / 2)
            scale(unit, unit, pivot = Offset.Zero)
        }) {
            listOf(30f, 74f).forEach { drawLine(Street, Offset(-10f, it), Offset(110f, it), strokeWidth = 7f) }
            listOf(34f, 78f).forEach { drawLine(Street, Offset(it, -10f), Offset(it, 110f), strokeWidth = 7f) }
            val route = Path().apply {
                moveTo(-6f, 96f)
                cubicTo(10f, 92f, 20f, 86f, 28f, 80f)
                cubicTo(36f, 74f, 40f, 68f, 46f, 64f)
            }
            drawPath(
                route,
                SignPalette.Ink,
                style = Stroke(5f, cap = StrokeCap.Round, pathEffect = PathEffect.dashPathEffect(floatArrayOf(1f, 9f))),
            )
            drawCircle(SignPalette.Navy, radius = 11f, center = Offset(48f, 62f))
            drawCircle(Color.White, radius = 11f, center = Offset(48f, 62f), style = Stroke(4f))
        }
    }
}
