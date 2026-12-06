package nz.skelstar.dotwatcher.ui.start

import nz.skelstar.dotwatcher.ui.landing.SignEdgeKind
import nz.skelstar.dotwatcher.ui.landing.edgeFor
import nz.skelstar.dotwatcher.ui.landing.signEdge
import androidx.compose.foundation.Canvas
import androidx.compose.foundation.background
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.defaultMinSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.ExperimentalMaterial3Api
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.ModalBottomSheet
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.remember
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.Path
import androidx.compose.ui.graphics.compositeOver
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.semantics.clearAndSetSemantics
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.heading
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.AnnotatedString
import androidx.compose.ui.text.SpanStyle
import androidx.compose.ui.text.TextStyle
import androidx.compose.ui.text.buildAnnotatedString
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.withStyle
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import nz.skelstar.dotwatcher.R
import nz.skelstar.dotwatcher.ui.landing.FittedSignLine
import nz.skelstar.dotwatcher.ui.landing.contrastRatio
import nz.skelstar.dotwatcher.ui.theme.SignColors
import nz.skelstar.dotwatcher.ui.theme.UiFontFamily
import nz.skelstar.dotwatcher.ui.theme.animatedScreenColor
import nz.skelstar.dotwatcher.ui.theme.animatedSignColors

/** The small tiles' colour: a shade darker than Join and Create, so it reads as a different kind of tile. */
internal fun SignColors.smallTileBg(): Color = altFg.copy(alpha = 0.08f).compositeOver(altBg)

/** A small tile: at 1x1 an icon only; [large] (2x2) puts the icon in the corner with [label] and [line] along the
 *  bottom. No frame. TalkBack says [label]. */
@Composable
fun IconTile(
    label: String,
    onClick: () -> Unit,
    line: String = "",
    large: Boolean = false,
    icon: @Composable (ink: Color) -> Unit,
) {
    val colors = animatedSignColors()
    val tile = Modifier
        .fillMaxWidth()
        .background(colors.smallTileBg())
        .signEdge(colors.edgeFor(SignEdgeKind.Small))
        .clickable(role = Role.Button, onClick = onClick)
        .semantics { contentDescription = label }
    if (large) {
        Column(tile.padding(10.dp), verticalArrangement = Arrangement.SpaceBetween) {
            Box(Modifier.clearAndSetSemantics { }) { icon(colors.altFg) }
            Column(Modifier.padding(top = 4.dp).clearAndSetSemantics { }) {
                FittedSignLine(label, colors.altFg, size = 20, minimum = 12)
                FittedSignLine(line, colors.altFg, size = 12, minimum = 8)
            }
        }
    } else {
        Box(tile, contentAlignment = Alignment.Center) {
            Box(Modifier.clearAndSetSemantics { }) { icon(colors.altFg) }
        }
    }
}

/** A count on a tile's corner, ringed in the screen's colour. The tile says the count itself, so this is silent. */
@Composable
fun TileBadge(count: Int, fill: Color, ink: Color) {
    Box(
        modifier = Modifier
            .clearAndSetSemantics { }
            .background(animatedScreenColor(), CircleShape)
            .padding(2.dp)
            .background(fill, CircleShape)
            .defaultMinSize(minWidth = 20.dp, minHeight = 20.dp)
            .padding(horizontal = 5.dp),
        contentAlignment = Alignment.Center,
    ) {
        Text(
            text = "$count",
            color = ink,
            maxLines = 1,
            style = TextStyle(fontFamily = UiFontFamily, fontSize = 11.sp, fontWeight = FontWeight.Bold),
        )
    }
}

/** Initials or a count on the accent: white where that stands out by at least 3:1, else the palette's accent ink. */
internal fun SignColors.accentDotInk(): Color =
    if (contrastRatio(Color.White, accent) >= 3f) Color.White else accentInk

/** The account's initials on the palette's accent. */
@Composable
fun AccountDot(initials: String) {
    val colors = animatedSignColors()
    Box(Modifier.size(38.dp).background(colors.accent, CircleShape), contentAlignment = Alignment.Center) {
        Text(
            text = initials.trim().take(2).uppercase(),
            color = colors.accentDotInk(),
            maxLines = 1,
            style = TextStyle(fontFamily = UiFontFamily, fontSize = 13.sp, fontWeight = FontWeight.Bold),
        )
    }
}

/** The What's new sparkle: one four-pointed star. */
@Composable
fun Sparkle(ink: Color) {
    Canvas(Modifier.size(22.dp)) {
        val w = size.width
        val h = size.height
        val star = Path().apply {
            moveTo(w / 2, 0f)
            quadraticTo(w * 0.56f, h * 0.44f, w, h / 2)
            quadraticTo(w * 0.56f, h * 0.56f, w / 2, h)
            quadraticTo(w * 0.44f, h * 0.56f, 0f, h / 2)
            quadraticTo(w * 0.44f, h * 0.44f, w / 2, 0f)
            close()
        }
        drawPath(star, ink)
    }
}

/** What the Help tile opens: res/raw/help.md, adapted from iOS's Help.md. Headings and **bold** only. */
@OptIn(ExperimentalMaterial3Api::class)
@Composable
fun HelpSheet(onDismiss: () -> Unit) {
    val resources = LocalContext.current.resources
    val lines = remember(resources) {
        resources.openRawResource(R.raw.help).bufferedReader().use { it.readLines() }.filter { it.isNotBlank() }
    }
    ModalBottomSheet(onDismissRequest = onDismiss) {
        Column(
            modifier = Modifier
                .fillMaxWidth()
                .verticalScroll(rememberScrollState())
                .padding(start = 24.dp, end = 24.dp, bottom = 32.dp),
            verticalArrangement = Arrangement.spacedBy(10.dp),
        ) {
            lines.forEach { line ->
                when {
                    line.startsWith("## ") -> Text(
                        line.removePrefix("## "),
                        style = MaterialTheme.typography.titleMedium,
                        modifier = Modifier.padding(top = 10.dp).semantics { heading() },
                    )
                    line.startsWith("# ") -> Text(
                        line.removePrefix("# "),
                        style = MaterialTheme.typography.titleLarge,
                        modifier = Modifier.semantics { heading() },
                    )
                    else -> Text(boldMarkdown(line), style = MaterialTheme.typography.bodyMedium)
                }
            }
        }
    }
}

/** [line] with the parts between ** in bold. */
internal fun boldMarkdown(line: String): AnnotatedString = buildAnnotatedString {
    line.split("**").forEachIndexed { index, part ->
        if (index % 2 == 1) withStyle(SpanStyle(fontWeight = FontWeight.Bold)) { append(part) } else append(part)
    }
}
