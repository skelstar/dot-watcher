package nz.skelstar.dotwatcher.ui.start

import nz.skelstar.dotwatcher.ui.landing.SignEdgeKind
import nz.skelstar.dotwatcher.ui.landing.edgeFor
import nz.skelstar.dotwatcher.ui.landing.signEdge
import androidx.compose.animation.core.FastOutSlowInEasing
import androidx.compose.animation.core.RepeatMode
import androidx.compose.animation.core.animateFloat
import androidx.compose.animation.core.infiniteRepeatable
import androidx.compose.animation.core.rememberInfiniteTransition
import androidx.compose.animation.core.tween
import androidx.compose.foundation.background
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.BoxWithConstraints
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.State
import androidx.compose.runtime.remember
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.drawBehind
import androidx.compose.ui.geometry.CornerRadius
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.geometry.Size
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.drawscope.DrawScope
import androidx.compose.ui.graphics.lerp
import androidx.compose.ui.platform.LocalDensity
import androidx.compose.ui.semantics.clearAndSetSemantics
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.text.TextStyle
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.rememberTextMeasurer
import androidx.compose.ui.unit.Dp
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import nz.skelstar.dotwatcher.ui.landing.animationsEnabled
import nz.skelstar.dotwatcher.ui.theme.SignBoldFontFamily
import nz.skelstar.dotwatcher.ui.theme.SignFontFamily
import nz.skelstar.dotwatcher.ui.theme.animatedSignColors

private val ReadyGreen = Color(0xFF2E9E5B)

/** Behind "ready": about as dark as the small tiles' cream, and the same in every palette. */
private val ReadyLightGreen = Color(0xFFCDEBD6)
private val TrackingRed = Color(0xFFD0282F)
private val TrackingDarkRed = Color(0xFFA81E25)

/**
 * Whether the app is tracking, as on iOS (.ai/mockups/tile-library.html, Status). At 2x1 one centred word on rounded
 * corners: "ready" in bold green on light green, or "tracking" in white on red. At 1x1 ([isSmall]) a dot on the small
 * tiles' cream, green or red. While tracking the red (the tile at 2x1, the dot at 1x1) pulses and glows, and holds still when
 * animations are off. Not a button.
 */
@Composable
fun StatusTile(isTracking: Boolean, isSmall: Boolean) {
    val corner = if (isSmall) 0.dp else 8.dp
    val colors = animatedSignColors()
    val background = if (isSmall) colors.smallTileBg() else ReadyLightGreen
    val edge = if (isSmall) colors.edgeFor(SignEdgeKind.Small) else null
    // Read only while drawing, so the pulse doesn't recompose the tile.
    val dim: State<Float>? = if (isTracking && animationsEnabled()) {
        rememberInfiniteTransition(label = "status pulse").animateFloat(
            initialValue = 0f,
            targetValue = 1f,
            animationSpec = infiniteRepeatable(tween(900, easing = FastOutSlowInEasing), RepeatMode.Reverse),
            label = "status pulse dim",
        )
    } else {
        null
    }
    Box(
        modifier = Modifier
            .fillMaxSize()
            .signEdge(edge)
            .drawBehind {
                if (isTracking && !isSmall) {
                    drawTracking(corner, dim?.value ?: 0f)
                } else {
                    drawRoundRect(background, cornerRadius = CornerRadius(corner.toPx()))
                }
            }
            .clearAndSetSemantics { contentDescription = if (isTracking) "Status: tracking" else "Status: ready" },
        contentAlignment = Alignment.Center,
    ) {
        when {
            !isSmall -> StatusWord(isTracking, if (isTracking) Color.White else ReadyGreen)
            // Corners of half its size make it a circle.
            isTracking -> Box(Modifier.size(18.dp).drawBehind { drawTracking(9.dp, dim?.value ?: 0f) })
            else -> Box(Modifier.size(18.dp).background(ReadyGreen, CircleShape))
        }
    }
}

/** Both words at the size "tracking" fits the tile at, so the lettering doesn't change size with the status. */
@Composable
private fun StatusWord(isTracking: Boolean, ink: Color) {
    BoxWithConstraints(Modifier.fillMaxSize(), contentAlignment = Alignment.Center) {
        val style = TextStyle(fontFamily = SignFontFamily, fontSize = 18.sp, lineHeight = 23.sp, letterSpacing = 0.sp)
        val measurer = rememberTextMeasurer()
        val longest = remember(measurer) { measurer.measure("tracking", style, maxLines = 1).size }
        val scale = with(LocalDensity.current) {
            minOf(1f, (maxWidth - 24.dp) / longest.width.toDp(), (maxHeight - 8.dp) / longest.height.toDp())
        }
        Text(
            text = if (isTracking) "tracking" else "ready",
            color = ink,
            style = style.copy(
                fontFamily = if (isTracking) SignFontFamily else SignBoldFontFamily,
                fontWeight = if (isTracking) style.fontWeight else FontWeight.Bold,
                fontSize = style.fontSize * scale.coerceAtLeast(0.1f),
            ),
            maxLines = 1,
            softWrap = false,
        )
    }
}

/** The tracking red, glowing; [dim] runs from 0 (bright) to 1 (dark). */
private fun DrawScope.drawTracking(corner: Dp, dim: Float) {
    drawGlow(corner, 1f - dim * 0.8f)
    drawRoundRect(lerp(TrackingRed, TrackingDarkRed, dim), cornerRadius = CornerRadius(corner.toPx()))
}

/** A soft red halo within the grid's 8dp gap: rings that fade as they go out. */
private fun DrawScope.drawGlow(corner: Dp, strength: Float) {
    for (ring in 6 downTo 1) {
        val out = ring.dp.toPx()
        drawRoundRect(
            color = TrackingRed.copy(alpha = 0.14f * strength),
            topLeft = Offset(-out, -out),
            size = Size(size.width + out * 2, size.height + out * 2),
            cornerRadius = CornerRadius(corner.toPx() + out),
        )
    }
}
