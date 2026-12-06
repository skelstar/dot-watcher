package nz.skelstar.dotwatcher.ui.crew

import nz.skelstar.dotwatcher.ui.landing.SignEdgeKind
import nz.skelstar.dotwatcher.ui.landing.edgeFor
import nz.skelstar.dotwatcher.ui.landing.signEdge
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.offset
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.automirrored.filled.KeyboardArrowRight
import androidx.compose.material.icons.filled.Add
import androidx.compose.material3.Icon
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.semantics.clearAndSetSemantics
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.TextStyle
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.Dp
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import nz.skelstar.dotwatcher.crew.CREW_ROW_FACES
import nz.skelstar.dotwatcher.crew.CrewUiState
import nz.skelstar.dotwatcher.crew.crewRowNotes
import nz.skelstar.dotwatcher.crew.crewRowSummary
import nz.skelstar.dotwatcher.crew.crewTileLabel
import nz.skelstar.dotwatcher.crew.crewTileLine
import nz.skelstar.dotwatcher.ui.CrewDot
import nz.skelstar.dotwatcher.ui.colorFor
import nz.skelstar.dotwatcher.ui.landing.FittedSignLine
import nz.skelstar.dotwatcher.ui.start.TileBadge
import nz.skelstar.dotwatcher.ui.start.TileSpan
import nz.skelstar.dotwatcher.ui.start.accentDotInk
import nz.skelstar.dotwatcher.ui.start.smallTileBg
import nz.skelstar.dotwatcher.ui.theme.SignColors
import nz.skelstar.dotwatcher.ui.theme.UiFontFamily
import nz.skelstar.dotwatcher.ui.theme.animatedSignColors

/**
 * The Crew tile, in the small tiles' look, at 6x1 (faces, "your crew" and any news), 2x2 and 4x2 (faces, "crew" and a
 * line). Two badges on the corner: news (new people plus waiting invites) in the accent, and crew out on Go in Go's
 * colours. [crewOut] is null without Go. Tapping opens the crew sheet. Matches iOS's `CrewTile`.
 */
@Composable
fun CrewTile(state: CrewUiState, crewOut: Int?, span: TileSpan, onClick: () -> Unit) {
    val colors = animatedSignColors()
    val notes = crewRowNotes(state.newMemberIds.size, state.pendingInvites)
    val label = crewTileLabel(state.members.size, crewOut, notes)
    val news = if (state.members.isEmpty()) 0 else state.newMemberIds.size + state.pendingInvites
    val out = crewOut ?: 0

    Box(propagateMinConstraints = true) {
        val tile = Modifier
            .fillMaxWidth()
            .background(colors.smallTileBg())
            .signEdge(colors.edgeFor(SignEdgeKind.Small))
            .clickable(onClickLabel = "Open your crew", role = Role.Button, onClick = onClick)
            .semantics { contentDescription = label }
        if (span.h == 1) CrewRow(state, notes, colors, tile) else CrewBlock(state, crewOut, span.w >= 4, colors, tile)
        if (news > 0 || out > 0) {
            Row(
                modifier = Modifier.offset(x = 7.dp, y = (-7).dp),
                horizontalArrangement = Arrangement.spacedBy((-2).dp, Alignment.End),
                verticalAlignment = Alignment.Top,
            ) {
                if (news > 0) TileBadge(news, colors.accent, colors.accentDotInk())
                if (out > 0) TileBadge(out, colors.goBg, colors.goFg)
            }
        }
    }
}

@Composable
private fun CrewRow(state: CrewUiState, notes: List<String>, colors: SignColors, modifier: Modifier) {
    val summary = crewRowSummary(state.members)
    val line = summary.meta.ifEmpty { notes.joinToString(" · ") }
    Row(
        modifier = modifier.padding(horizontal = 12.dp, vertical = 4.dp).clearAndSetSemantics { },
        horizontalArrangement = Arrangement.spacedBy(10.dp),
        verticalAlignment = Alignment.CenterVertically,
    ) {
        Faces(state, CREW_ROW_FACES, 30.dp, colors)
        Column(Modifier.weight(1f)) {
            FittedSignLine(summary.title.lowercase(), colors.altFg, size = 17, minimum = 11)
            if (line.isNotEmpty()) {
                Text(
                    text = line,
                    color = colors.altFg,
                    maxLines = 1,
                    overflow = TextOverflow.Ellipsis,
                    style = TextStyle(
                        fontFamily = UiFontFamily,
                        fontSize = 11.sp,
                        fontWeight = if (summary.meta.isEmpty()) FontWeight.Bold else FontWeight.Normal,
                    ),
                )
            }
        }
        Icon(
            Icons.AutoMirrored.Filled.KeyboardArrowRight,
            contentDescription = null,
            // The same colour as the words, like the other tiles' arrows.
            tint = colors.altFg,
        )
    }
}

@Composable
private fun CrewBlock(state: CrewUiState, crewOut: Int?, wide: Boolean, colors: SignColors, modifier: Modifier) {
    Column(
        modifier = modifier.padding(10.dp).clearAndSetSemantics { },
        verticalArrangement = Arrangement.SpaceBetween,
    ) {
        Faces(state, if (wide) 5 else 3, if (wide) 28.dp else 22.dp, colors)
        Column(Modifier.padding(top = 4.dp)) {
            FittedSignLine("crew", colors.altFg, size = 20, minimum = 14)
            FittedSignLine(crewTileLine(state.members.size, crewOut, wide), colors.altFg, size = 12, minimum = 8)
        }
    }
}

/** Up to [max] overlapping faces and "+N" for the rest; a "+" to add someone when the crew is empty. */
@Composable
private fun Faces(state: CrewUiState, max: Int, size: Dp, colors: SignColors) {
    if (state.members.isEmpty()) {
        Box(Modifier.size(size).border(2.dp, colors.altFg, CircleShape), contentAlignment = Alignment.Center) {
            Icon(Icons.Filled.Add, contentDescription = null, tint = colors.altFg, modifier = Modifier.size(size * 0.5f))
        }
        return
    }
    // A tile-coloured edge keeps overlapped dots apart; no crew ring, since the tile is already the crew.
    val edge = Modifier.background(colors.smallTileBg(), CircleShape).padding(2.dp)
    val extra = state.members.size - max
    Row(horizontalArrangement = Arrangement.spacedBy(-size * 0.28f)) {
        state.members.take(max).forEach { member ->
            CrewDot(
                initials = member.displayName,
                color = state.colorFor(member.userId),
                modifier = edge,
                size = size,
                isCrew = false,
            )
        }
        if (extra > 0) {
            Box(edge.size(size).background(colors.altFg, CircleShape), contentAlignment = Alignment.Center) {
                Text(
                    text = "+$extra",
                    color = colors.altBg,
                    maxLines = 1,
                    style = TextStyle(
                        fontFamily = UiFontFamily, fontSize = (size.value * 0.34f).sp, fontWeight = FontWeight.Bold,
                    ),
                )
            }
        }
    }
}
