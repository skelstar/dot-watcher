package nz.skelstar.dotwatcher.ui.landing

import androidx.compose.ui.geometry.Rect as PinTop
import androidx.compose.ui.semantics.stateDescription
import androidx.compose.ui.geometry.Offset
import androidx.compose.foundation.layout.fillMaxSize
import android.graphics.Paint
import android.graphics.Rect
import android.graphics.Typeface
import android.provider.Settings
import androidx.compose.animation.core.Animatable
import androidx.compose.animation.core.FastOutSlowInEasing
import androidx.compose.animation.core.animateFloat
import androidx.compose.animation.core.infiniteRepeatable
import androidx.compose.animation.core.keyframes
import androidx.compose.animation.core.rememberInfiniteTransition
import androidx.compose.foundation.Canvas
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.clickable
import androidx.compose.ui.draw.drawWithContent
import androidx.compose.foundation.interaction.collectIsPressedAsState
import androidx.compose.foundation.interaction.MutableInteractionSource
import androidx.compose.foundation.LocalIndication
import androidx.compose.foundation.gestures.detectTapGestures
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.BoxWithConstraints
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.material3.LocalTextStyle
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.derivedStateOf
import androidx.compose.runtime.getValue
import androidx.compose.runtime.remember
import androidx.compose.runtime.rememberCoroutineScope
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.drawBehind
import androidx.compose.ui.geometry.Size
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.Path
import androidx.compose.ui.graphics.StrokeCap
import androidx.compose.ui.graphics.StrokeJoin
import androidx.compose.ui.graphics.drawscope.DrawScope
import androidx.compose.ui.graphics.drawscope.Stroke
import androidx.compose.ui.graphics.drawscope.scale
import androidx.compose.ui.graphics.graphicsLayer
import androidx.compose.ui.graphics.luminance
import androidx.compose.ui.input.pointer.pointerInput
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.platform.LocalDensity
import androidx.compose.ui.platform.LocalFontFamilyResolver
import androidx.compose.ui.platform.LocalHapticFeedback
import androidx.compose.ui.platform.LocalLayoutDirection
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.semantics.clearAndSetSemantics
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.onLongClick
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.TextStyle
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.rememberTextMeasurer
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.Dp
import androidx.compose.ui.unit.LayoutDirection
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.em
import androidx.compose.ui.unit.sp
import nz.skelstar.dotwatcher.ui.casual.holdToComplete
import nz.skelstar.dotwatcher.ui.map.initialsFor
import nz.skelstar.dotwatcher.ui.start.FirstThatFits
import nz.skelstar.dotwatcher.ui.start.smallTileBg
import nz.skelstar.dotwatcher.ui.theme.SignColors
import nz.skelstar.dotwatcher.ui.theme.SignFontFamily
import nz.skelstar.dotwatcher.ui.theme.UiFontFamily
import nz.skelstar.dotwatcher.ui.theme.animatedSignColors

internal val BarHeight = 12.dp
private val FrameWidth = 2.dp

/** How much of Join or Create fits its tile: the icon alone (1x1), everything smaller (2x2), or the full sign. */
enum class SignTileSize { IconOnly, Small, Regular }

/**
 * The cream, framed sign (Join, Create) on the start screen's grid: the icon in the top corner, the title and a short
 * line under it along the bottom. TalkBack reads [spokenSubtitle], the longer line. Matches iOS's `SignTile`.
 */
@Composable
fun SignTile(
    title: String,
    subtitle: String,
    spokenSubtitle: String,
    icon: SignIcon,
    onClick: () -> Unit,
    modifier: Modifier = Modifier,
    enabled: Boolean = true,
    size: SignTileSize = SignTileSize.Regular,
) {
    val colors = animatedSignColors()
    val small = size == SignTileSize.Small
    val frame = modifier
        .fillMaxWidth()
        .background(colors.altBg)
        // The frame only when the tile is too close to the screen to stand out, like the other tiles' edges.
        .signEdge(colors.edgeFor(SignEdgeKind.Alt), FrameWidth)
        .signClickable(colors.altFg, enabled = enabled, onClick = onClick)
    if (size == SignTileSize.IconOnly) {
        Box(frame.semantics { contentDescription = "$title. $spokenSubtitle" }, contentAlignment = Alignment.Center) {
            SignGlyph(icon, colors.altFg, 22.dp)
        }
        return
    }
    Column(
        modifier = frame.padding(horizontal = if (small) 10.dp else 14.dp, vertical = if (small) 8.dp else 10.dp),
        // The grid gives the smallest height; SpaceBetween spreads the rest without squashing the text.
        verticalArrangement = Arrangement.SpaceBetween,
    ) {
        SignGlyph(icon, colors.altFg, if (small) 18.dp else 22.dp, Modifier.align(Alignment.End))
        Column(
            Modifier
                .padding(top = if (small) 4.dp else 6.dp)
                .clearAndSetSemantics { contentDescription = "$title. $spokenSubtitle" },
        ) {
            FittedSignLine(
                title.lowercase(), colors.altFg, size = if (small) 20 else 26,
                minimum = if (small) 14 else SignTitleMinimumSize,
            )
            FittedSignLine(
                subtitle, colors.altFg, size = if (small) 11 else 13, minimum = if (small) 7 else 13,
                modifier = Modifier.padding(top = SubtitleGap),
            )
        }
    }
}

/** A sign's icon on its own, [height] tall. */
@Composable
internal fun SignGlyph(icon: SignIcon, ink: Color, height: Dp, modifier: Modifier = Modifier) {
    val mirrored = LocalLayoutDirection.current == LayoutDirection.Rtl && icon != SignIcon.Plus
    Canvas(modifier.size(width = height * (icon.boxWidth / IconBoxHeight), height = height)) {
        drawSignIcon(icon, ink, mirrored)
    }
}

/** One line in the signs' font, shrunk from [size] towards [minimum] to fit, then cut with "…". */
@Composable
internal fun FittedSignLine(text: String, color: Color, size: Int, minimum: Int, modifier: Modifier = Modifier) {
    val style = LocalTextStyle.current.merge(
        TextStyle(fontFamily = SignFontFamily, fontWeight = FontWeight.Normal, fontSize = size.sp),
    )
    FittedSignTitle(text, color, style, modifier, minimum, shown = text, lineHeightScale = 1.25f)
}

/**
 * The Go sign, filling its tile, with a sand bar across the top when [showsBar] (6x3 only). [compact] (2x2) is the
 * title and chevrons, smaller; TalkBack still reads [subtitle]. Held rather than tapped, as the round Go button
 * was: a lighter fill sweeps across while it is pressed and [onComplete] runs when full, so a pocket can't start
 * tracking. TalkBack gets a long-press action. [crewOut] is your crew who are out, as their dots stacked in the top
 * corner; empty hides them.
 */
@Composable
fun HoldSignButton(
    title: String,
    subtitle: String,
    onComplete: () -> Unit,
    modifier: Modifier = Modifier,
    crewOut: List<GoCrewDot> = emptyList(),
    showsBar: Boolean = true,
    compact: Boolean = false,
) {
    val progress = remember { Animatable(0f) }
    val scope = rememberCoroutineScope()
    val haptic = LocalHapticFeedback.current
    val colors = animatedSignColors()
    // Read through derivedStateOf so the fill's frames don't recompose the sign, only the start and end.
    val held by remember { derivedStateOf { progress.value > 0f } }
    val crewOutSpoken = if (crewOut.isNotEmpty()) "${crewOut.size} of your crew out" else null

    Box(
        modifier = modifier
            .fillMaxWidth()
            .background(colors.goBg)
            // On a light Go sign, a 1dp edge in the bar's colour, so it still stands out from the screen.
            .signEdge(colors.edgeFor(SignEdgeKind.Go))
            .drawBehind {
                drawRect(colors.goFg.copy(alpha = 0.28f), size = Size(size.width * progress.value, size.height))
            }
            .pointerInput(Unit) {
                detectTapGestures(onPress = { holdToComplete(progress, scope, haptic, onComplete) })
            }
            .semantics {
                contentDescription = listOfNotNull(title, subtitle, crewOutSpoken).joinToString(". ") + "."
                onLongClick(label = "Start tracking") { onComplete(); true }
            },
        propagateMinConstraints = true,
    ) {
        // The bar at the top and the sign along the bottom of whatever height the grid gives.
        val compactSign = @Composable {
            Row(
                modifier = Modifier.fillMaxWidth().padding(horizontal = 12.dp, vertical = 10.dp),
                horizontalArrangement = Arrangement.SpaceBetween,
                verticalAlignment = Alignment.CenterVertically,
            ) {
                FittedSignLine(title.lowercase(), colors.goFg, size = 28, minimum = 14, Modifier.weight(1f))
                SignGlyph(
                    SignIcon.Chevrons, colors.goFg, 25.dp,
                    if (!held && animationsEnabled()) Modifier.nudge() else Modifier,
                )
            }
        }
        val fullSign = @Composable { verticalPadding: Dp ->
            SignContent(
                title = title,
                subtitle = subtitle,
                titleSize = 44,
                icon = SignIcon.Chevrons,
                ink = colors.goFg,
                modifier = Modifier.fillMaxWidth().padding(horizontal = 20.dp, vertical = verticalPadding),
                nudging = !held,
            )
        }
        Column(verticalArrangement = if (showsBar) Arrangement.SpaceBetween else Arrangement.Bottom) {
            if (showsBar) Box(Modifier.fillMaxWidth().height(GoBarHeight).background(colors.goBar))
            if (compact) {
                compactSign()
            } else {
                // The grid never grows, so the sign fits its tile: full, then with less padding top and bottom (the
                // 4x2 tile is a little short for the full one), then the compact title and chevrons.
                FirstThatFits {
                    fullSign(18.dp)
                    fullSign(10.dp)
                    compactSign()
                }
            }
        }
        if (crewOut.isNotEmpty()) {
            Row(
                modifier = Modifier.padding(top = if (showsBar) GoBarHeight + 13.dp else 13.dp, end = 12.dp).clearAndSetSemantics { },
                horizontalArrangement = Arrangement.End,
                verticalAlignment = Alignment.Top,
            ) {
                GoCrewStack(crewOut, colors.goBg, colors.goFg)
            }
        }
    }
}

/** One crew dot on the Go sign. */
data class GoCrewDot(val initials: String, val color: Color)

private const val MAX_GO_DOTS = 5

/** Small overlapping crew dots: up to five, then a "+N" dot for the rest. The edge in the sign's ink keeps them
 *  apart, and dark dots clear of a dark Go colour. */
@Composable
private fun GoCrewStack(dots: List<GoCrewDot>, goBg: Color, goFg: Color) {
    val face = @Composable { text: String, fill: Color, ink: Color ->
        Box(
            modifier = Modifier.background(goFg, CircleShape).padding(1.5.dp).size(24.dp).background(fill, CircleShape),
            contentAlignment = Alignment.Center,
        ) {
            Text(
                text = text,
                color = ink,
                maxLines = 1,
                style = TextStyle(fontFamily = UiFontFamily, fontSize = 10.sp, fontWeight = FontWeight.Bold),
            )
        }
    }
    val extra = dots.size - MAX_GO_DOTS
    Row(horizontalArrangement = Arrangement.spacedBy((-8).dp)) {
        dots.take(MAX_GO_DOTS).forEach { face(it.initials, it.color, Color.White) }
        if (extra > 0) face("+$extra", goFg, goBg)
    }
}

private val GoBarHeight = BarHeight * 1.5f

/**
 * The nearby tile at 6x1 and 2x2 (.ai/mockups/tile-library.html, Event), and each run's row while it's open: a pin, the
 * title and, at 6x1, what a tap does. [isOpen] is null unless tapping opens and closes the runs. Matches iOS's
 * `NearbyTile`.
 */
@Composable
fun NearbyTile(
    title: String,
    spokenLabel: String,
    icon: SignIcon,
    isRow: Boolean,
    onClick: () -> Unit,
    isOpen: Boolean? = null,
    /** A nearby run's organiser, drawn as a dot in front of its name. */
    organiser: String? = null,
) {
    val colors = animatedSignColors()
    val ink = colors.accentInk
    Column(
        modifier = Modifier
            .fillMaxSize()
            .background(colors.accent)
            .signEdge(colors.edgeFor(SignEdgeKind.Accent))
            .signClickable(colors.accentInk, onClick = onClick)
            .openState(isOpen)
            .semantics { contentDescription = spokenLabel },
    ) {
        val content = Modifier.fillMaxSize().clearAndSetSemantics { }
        if (isRow) {
            Row(
                modifier = content.padding(horizontal = 14.dp),
                horizontalArrangement = Arrangement.spacedBy(12.dp),
                verticalAlignment = Alignment.CenterVertically,
            ) {
                SignGlyph(SignIcon.Pin, ink, 26.dp)
                organiser?.let { OrganiserDot(it, colors) }
                FittedSignLine(title, ink, size = 18, minimum = 12, Modifier.weight(1f))
                SignGlyph(icon, ink, if (icon == SignIcon.Enter) 24.dp else 26.dp)
            }
        } else {
            Column(content.padding(10.dp)) {
                Row(Modifier.fillMaxWidth()) {
                    if (isOpen != null) SignGlyph(icon, ink, 22.dp)
                    Spacer(Modifier.weight(1f))
                    SignGlyph(SignIcon.Pin, ink, 30.dp)
                }
                Spacer(Modifier.weight(1f))
                Row(horizontalArrangement = Arrangement.spacedBy(6.dp)) {
                    organiser?.let { OrganiserDot(it, colors) }
                    Text(
                        text = title,
                        style = TextStyle(fontFamily = SignFontFamily, color = ink, fontSize = 15.sp, lineHeight = 19.sp),
                        maxLines = 2,
                        overflow = TextOverflow.Ellipsis,
                    )
                }
            }
        }
    }
}

/** Says "Open" or "Closed" after the tile's label; nothing when [isOpen] is null. */
internal fun Modifier.openState(isOpen: Boolean?): Modifier =
    if (isOpen == null) this else semantics { stateDescription = if (isOpen) "Open" else "Closed" }

/**
 * A public event happening near the runner, shown under Go in orange with ink text so it stands out from both
 * the navy Go and the cream signs. No bar along the top (taken off on 6 December 2026, with the nearby and group tiles').
 * No frame: it would make the sign look inset. [eyebrow] is the small caps line above the title
 * ("Happening near you . 2.3 km"). With an [organiser] (nearby runs) their dot goes in front of the title in place
 * of the line under it; TalkBack still reads [subtitle], so the name is spoken in full. [nudging] gives the chevrons the Go
 * sign's "this way" nudge, for a tile that leads somewhere (a run to join); the placeholder stays still.
 */
@Composable
fun EventSignButton(
    eyebrow: String,
    title: String,
    subtitle: String,
    onClick: () -> Unit,
    modifier: Modifier = Modifier,
    organiser: String? = null,
    nudging: Boolean = false,
    /** The chevrons by default; [SignIcon.Enter] (the Join sign's arrow into a door) on a run or group to join. */
    icon: SignIcon = SignIcon.Chevrons,
    /** False at 4x2: no line under the title, so it fits its two rows. TalkBack still reads [subtitle]. */
    showsSubtitle: Boolean = true,
) {
    val colors = animatedSignColors()
    Column(
        modifier = modifier
            .fillMaxWidth()
            .background(colors.accent)
            .signEdge(colors.edgeFor(SignEdgeKind.Accent))
            .signClickable(colors.accentInk, onClick = onClick)
            // The sign can step down and leave lines out, so TalkBack always reads the whole of it from here.
            .semantics { contentDescription = "$eyebrow. $title. $subtitle" },
        verticalArrangement = Arrangement.Center,
    ) {
        val sign = @Composable { withEyebrow: Boolean, withSubtitle: Boolean ->
            SignContent(
                title = title,
                subtitle = subtitle,
                titleSize = 28,
                icon = icon,
                ink = colors.accentInk,
                modifier = Modifier.fillMaxWidth().padding(horizontal = 16.dp, vertical = 8.dp).clearAndSetSemantics { },
                eyebrow = if (withEyebrow) eyebrow else null,
                nudging = nudging,
                organiser = organiser?.let { name -> @Composable { OrganiserDot(name, colors) } },
                showsSubtitle = withSubtitle,
                subtitleMaxLines = 1,
            )
        }
        // The grid never grows, so the sign fits its tile (a nearby run): as asked, then without
        // the subtitle, then the title alone.
        FirstThatFits(Modifier.weight(1f, fill = false)) {
            sign(true, showsSubtitle)
            sign(true, false)
            sign(false, false)
        }
    }
}

/**
 * The organiser of a nearby run, drawn small in front of its name: a dot in the tile's ink with the initials in the
 * Join / Create background, like the wordmark dot. Where those two colours are too close (under 4.5:1, the bar for
 * small text) the initials use the tile's own background instead, which always reads on its ink. The palette editor
 * previews the same rule (`orgInk` in client/public/palette-playground.html), as does iOS (`OrganiserDot`).
 */
@Composable
private fun OrganiserDot(name: String, colors: SignColors) {
    val initialsColor = if (contrastRatio(colors.altBg, colors.accentInk) >= 4.5f) colors.altBg else colors.accent
    Box(
        modifier = Modifier.size(20.dp).background(colors.accentInk, CircleShape),
        contentAlignment = Alignment.Center,
    ) {
        Text(
            text = initialsFor(name),
            color = initialsColor,
            style = TextStyle(fontFamily = UiFontFamily, fontSize = 9.sp, fontWeight = FontWeight.SemiBold, lineHeight = 9.sp),
        )
    }
}

/** The kinds of tile that can have an edge, each set on its own by the palette (see [SignBorders]). */
internal enum class SignEdgeKind { Go, Accent, Alt, Small }

/**
 * The colour for a kind of tile's edge, or null for none. The palette can say always or never; otherwise the tile gets
 * one when it is too close to the screen to stand out (under the 3:1 that buttons need).
 */
internal fun SignColors.edgeFor(kind: SignEdgeKind): Color? {
    val (background, ink, setting) = when (kind) {
        SignEdgeKind.Go -> Triple(goBg, borders.goColor ?: goBar, borders.go)
        SignEdgeKind.Accent -> Triple(accent, borders.accentColor ?: accentInk, borders.accent)
        SignEdgeKind.Alt -> Triple(altBg, borders.altColor ?: altFg, borders.alt)
        SignEdgeKind.Small -> Triple(smallTileBg(), borders.smallColor ?: altFg, borders.small)
    }
    if (setting != null) return if (setting) ink else null
    return if (contrastRatio(background, screen ?: Color.White) < 3f) ink else null
}

/** An edge round the tile in [color], [width] wide; nothing when null. See [SignColors.edgeFor]. */
internal fun Modifier.signEdge(color: Color?, width: Dp = 1.dp): Modifier = if (color == null) this else border(width, color)

/**
 * [clickable] for a tile, with its press feedback: the tile's text colour ([ink]) laid over it at 8% while pressed, so a
 * light tile darkens and a dark one lightens. The ripple stays. The Go sign has its own hold fill instead.
 */
@Composable
internal fun Modifier.signClickable(
    ink: Color,
    enabled: Boolean = true,
    onClickLabel: String? = null,
    onClick: () -> Unit,
): Modifier {
    val source = remember { MutableInteractionSource() }
    val pressed = source.collectIsPressedAsState()
    return this
        .drawWithContent {
            drawContent()
            if (pressed.value) drawRect(ink.copy(alpha = 0.08f))
        }
        .clickable(
            interactionSource = source,
            indication = LocalIndication.current,
            enabled = enabled,
            onClickLabel = onClickLabel,
            role = Role.Button,
            onClick = onClick,
        )
}

/** WCAG contrast ratio between two colours, 1 to 21. */
internal fun contrastRatio(a: Color, b: Color): Float {
    val x = a.luminance()
    val y = b.luminance()
    return (maxOf(x, y) + 0.05f) / (minOf(x, y) + 0.05f)
}

/**
 * The line icon on the right of a sign. All are drawn with the same stroke so they read as a set:
 * chevrons to head off (Go, events), an arrow going in to join a run, a plus to make a new one.
 */
enum class SignIcon {
    Chevrons, Enter, Plus,

    /** [Up] and [Down] open and close the nearby tile, [Right] leads off, [Pin] marks it. */
    Up, Down, Right, Pin,
}

/** The drawings are 56 units tall; chevrons are 40 wide, the others square. */
private const val IconBoxHeight = 56f
private const val IconStroke = 6.5f
private val SignIcon.boxWidth get() = if (this == SignIcon.Chevrons) 40f else 56f

/** How much of the span from title to subtitle the icon fills. The chevrons are drawn smaller
 *  (0.8 x 0.8) so they don't outweigh the lettering, as in .ai/mockups/go-sign-icons.html. */
private val SignIcon.scale get() = if (this == SignIcon.Chevrons) 0.64f else 0.8f

/** Draws [icon] filling the canvas, inset by half the stroke so the ink fills it exactly. */
private fun DrawScope.drawSignIcon(icon: SignIcon, color: Color, mirrored: Boolean) {
    val unit = size.height / IconBoxHeight
    val s = IconStroke / 2
    val stroke = Stroke(width = IconStroke * unit, cap = StrokeCap.Round, join = StrokeJoin.Round)
    fun line(vararg xy: Float) {
        val path = Path().apply {
            moveTo(xy[0] * unit, xy[1] * unit)
            for (i in 2 until xy.size step 2) lineTo(xy[i] * unit, xy[i + 1] * unit)
        }
        drawPath(path, color, style = stroke)
    }
    scale(scaleX = if (mirrored) -1f else 1f, scaleY = 1f) {
        when (icon) {
            SignIcon.Chevrons -> {
                line(s, s, s + 15, 28f, s, 56 - s)
                line(s + 18, s, s + 33, 28f, s + 18, 56 - s)
            }
            SignIcon.Enter -> {
                line(31f, s, 56 - s, s, 56 - s, 56 - s, 31f, 56 - s)
                line(s, 28f, 39f, 28f)
                line(27.5f, 16.5f, 39f, 28f, 27.5f, 39.5f)
            }
            SignIcon.Plus -> {
                line(28f, s, 28f, 56 - s)
                line(s, 28f, 56 - s, 28f)
            }
            SignIcon.Up -> line(10f, 37f, 28f, 19f, 46f, 37f)
            SignIcon.Down -> line(10f, 19f, 28f, 37f, 46f, 19f)
            SignIcon.Right -> line(19f, 10f, 37f, 28f, 19f, 46f)
            SignIcon.Pin -> {
                val pin = Path().apply {
                    moveTo(28f * unit, 52.5f * unit)
                    cubicTo(14f * unit, 38f * unit, 9f * unit, 30f * unit, 9f * unit, 22f * unit)
                    arcTo(PinTop(9f * unit, 3f * unit, 47f * unit, 41f * unit), 180f, 180f, false)
                    cubicTo(47f * unit, 30f * unit, 42f * unit, 38f * unit, 28f * unit, 52.5f * unit)
                }
                drawPath(pin, color, style = stroke)
                drawCircle(color, radius = 6.5f * unit, center = Offset(28f * unit, 22f * unit), style = stroke)
            }
        }
    }
}

@Composable
private fun SignContent(
    title: String,
    subtitle: String,
    titleSize: Int,
    icon: SignIcon,
    ink: Color,
    modifier: Modifier = Modifier,
    eyebrow: String? = null,
    nudging: Boolean = false,
    organiser: (@Composable () -> Unit)? = null,
    showsSubtitle: Boolean = true,
    subtitleMaxLines: Int = Int.MAX_VALUE,
) {
    val base = LocalTextStyle.current
    val eyebrowStyle = base.merge(
        TextStyle(fontFamily = SignFontFamily, fontWeight = FontWeight.Normal, fontSize = 11.sp, letterSpacing = 1.sp),
    )
    val titleStyle = base.merge(
        TextStyle(
            fontFamily = SignFontFamily,
            fontWeight = FontWeight.Normal,
            fontSize = titleSize.sp,
            lineHeight = (titleSize * 1.05f).sp,
        ),
    )
    val subtitleStyle = base.merge(
        TextStyle(fontFamily = SignFontFamily, fontWeight = FontWeight.Normal, fontSize = 13.sp, lineHeight = 17.sp),
    )
    val hasSubtitle = showsSubtitle && organiser == null
    val placement = iconPlacement(icon.scale, eyebrow?.uppercase(), eyebrowStyle, title, titleStyle, subtitle.takeIf { hasSubtitle }, subtitleStyle)
    val mirrored = LocalLayoutDirection.current == LayoutDirection.Rtl && icon != SignIcon.Plus

    Box(modifier = modifier, contentAlignment = Alignment.TopStart) {
        Row(modifier = Modifier.fillMaxWidth(), verticalAlignment = Alignment.Top) {
            Column(modifier = Modifier.weight(1f)) {
                eyebrow?.let { Text(text = it.uppercase(), color = ink, style = eyebrowStyle) }
                Row(
                    verticalAlignment = Alignment.CenterVertically,
                    horizontalArrangement = Arrangement.spacedBy(8.dp),
                ) {
                    organiser?.invoke()
                    FittedSignTitle(
                        title = title, color = ink, style = titleStyle, modifier = Modifier.weight(1f, fill = false),
                    )
                }
                if (hasSubtitle) {
                    Text(
                        text = subtitle,
                        color = ink,
                        style = subtitleStyle,
                        maxLines = subtitleMaxLines,
                        overflow = TextOverflow.Ellipsis,
                        modifier = Modifier.padding(top = SubtitleGap),
                    )
                }
            }
            Spacer(Modifier.width(12.dp))
            val iconModifier = Modifier
                .padding(top = placement.top)
                .size(width = placement.height * (icon.boxWidth / IconBoxHeight), height = placement.height)
            Canvas(if (nudging && animationsEnabled()) iconModifier.nudge() else iconModifier) {
                drawSignIcon(icon, ink, mirrored)
            }
        }
    }
}

private val SubtitleGap = 3.dp

/** The smallest a sign title shrinks to before it is cut with "…" (see [chooseTitleStep]). */
internal const val SignTitleMinimumSize = 24

/** One size a sign title can be drawn at; [tight] is the last step, 2% tighter. */
internal data class TitleStep(val size: Int, val tight: Boolean, val cut: Boolean = false)

/**
 * The rule from .ai/plans/start-screen-font.md, kept apart from Compose so it can be unit tested: try the title's own
 * size, then 2 smaller at a time down to [SignTitleMinimumSize] (that last step 2% tighter), and take the first that
 * [fits] on one line. If none does, the smallest step, cut with "…". A title already at or below the minimum keeps
 * its size and is only cut. Go, Join and Create always fit at their own size.
 */
internal fun chooseTitleStep(
    baseSize: Int,
    minimum: Int = SignTitleMinimumSize,
    fits: (TitleStep) -> Boolean,
): TitleStep {
    val steps = if (baseSize <= minimum) {
        listOf(TitleStep(baseSize, tight = false))
    } else {
        (baseSize downTo minimum step 2).map { TitleStep(it, tight = it == minimum) }
    }
    return steps.firstOrNull(fits) ?: steps.last().copy(cut = true)
}

/**
 * A sign's title, shown lowercase, on one line. Only a title that won't fit changes (see [chooseTitleStep]); it is
 * measured at the phone's text size against the room the tile gives it. The semantics keep the title as written, so
 * TalkBack doesn't read it lowercased or cut.
 */
@Composable
private fun FittedSignTitle(
    title: String,
    color: Color,
    style: TextStyle,
    modifier: Modifier = Modifier,
    minimum: Int = SignTitleMinimumSize,
    shown: String = title.lowercase(),
    lineHeightScale: Float = 1.05f,
) {
    val measurer = rememberTextMeasurer()
    val baseSize = style.fontSize.value.toInt()
    fun styleFor(step: TitleStep) = style.copy(
        fontSize = step.size.sp,
        lineHeight = (step.size * lineHeightScale).sp,
        letterSpacing = if (step.tight) (-0.02).em else style.letterSpacing,
    )
    BoxWithConstraints(modifier.clearAndSetSemantics { contentDescription = title }) {
        val room = constraints.maxWidth
        val step = remember(shown, baseSize, minimum, room, style) {
            chooseTitleStep(baseSize, minimum) { candidate ->
                measurer.measure(shown, styleFor(candidate), maxLines = 1, softWrap = false).size.width <= room
            }
        }
        Text(
            text = shown,
            color = color,
            style = styleFor(step),
            maxLines = 1,
            softWrap = false,
            overflow = TextOverflow.Ellipsis,
        )
    }
}

private class IconPlacement(val top: Dp, val height: Dp)

/**
 * Where a sign's icon goes: [scale] of the height from the top of the title's capitals to the baseline
 * of the line under it (the title's own when there is none), centred on that span. Measured from the text's own layout, from the top of the text.
 */
@Composable
private fun iconPlacement(
    scale: Float,
    eyebrow: String?,
    eyebrowStyle: TextStyle,
    title: String,
    titleStyle: TextStyle,
    subtitle: String?,
    subtitleStyle: TextStyle,
): IconPlacement {
    val measurer = rememberTextMeasurer()
    val density = LocalDensity.current
    val fontResolver = LocalFontFamilyResolver.current
    return remember(scale, eyebrow, title, subtitle, titleStyle, subtitleStyle, eyebrowStyle, density, fontResolver) {
        with(density) {
            val titleTop = eyebrow?.let { measurer.measure(it, eyebrowStyle).size.height.toFloat() } ?: 0f
            val titleLayout = measurer.measure(title, titleStyle)
            val subtitleLayout = subtitle?.let { measurer.measure(it, subtitleStyle, maxLines = 1) }
            val typeface = fontResolver.resolve(SignFontFamily, FontWeight.Normal).value as? Typeface
            val bounds = Rect()
            Paint().apply {
                this.typeface = typeface ?: Typeface.MONOSPACE
                textSize = titleStyle.fontSize.toPx()
            }.getTextBounds("H", 0, 1, bounds)
            val capHeight = -bounds.top.toFloat()
            val capTop = titleTop + titleLayout.firstBaseline - capHeight
            val lastBaseline = if (subtitleLayout == null) {
                titleTop + titleLayout.firstBaseline
            } else {
                titleTop + titleLayout.size.height + SubtitleGap.toPx() + subtitleLayout.firstBaseline
            }
            val span = lastBaseline - capTop
            val height = span * scale
            IconPlacement(top = (capTop + (span - height) / 2).toDp(), height = height.toDp())
        }
    }
}

private const val NudgeMillis = 3500
private const val NudgeStepMillis = 210
private const val NudgePush = 7f

/**
 * Two quick 7dp pushes toward the chevrons' direction, then a rest, every 3.5 seconds: a small
 * "this way" on the Go sign. Moves the drawing only, so the sign's layout doesn't change.
 */
@Composable
internal fun Modifier.nudge(): Modifier {
    val x by rememberInfiniteTransition(label = "arrow nudge").animateFloat(
        initialValue = 0f,
        targetValue = 0f,
        animationSpec = infiniteRepeatable(
            keyframes {
                durationMillis = NudgeMillis
                NudgePush at NudgeStepMillis using FastOutSlowInEasing
                0f at NudgeStepMillis * 2 using FastOutSlowInEasing
                NudgePush at NudgeStepMillis * 3 using FastOutSlowInEasing
                0f at NudgeStepMillis * 4
            },
        ),
        label = "arrow nudge x",
    )
    val rtl = LocalLayoutDirection.current == LayoutDirection.Rtl
    return graphicsLayer { translationX = x.dp.toPx() * if (rtl) -1 else 1 }
}

/** False when the system's animator duration scale is off (Settings > Accessibility > Remove animations). */
@Composable
internal fun animationsEnabled(): Boolean {
    val resolver = LocalContext.current.contentResolver
    return remember(resolver) {
        Settings.Global.getFloat(resolver, Settings.Global.ANIMATOR_DURATION_SCALE, 1f) != 0f
    }
}
