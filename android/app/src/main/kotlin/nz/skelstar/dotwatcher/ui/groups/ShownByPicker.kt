package nz.skelstar.dotwatcher.ui.groups

import androidx.compose.foundation.Canvas
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.selection.selectable
import androidx.compose.foundation.selection.selectableGroup
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.geometry.Size
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.drawscope.Stroke
import androidx.compose.ui.graphics.drawscope.rotate
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.semantics.clearAndSetSemantics
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.TextStyle
import androidx.compose.ui.text.drawText
import androidx.compose.ui.text.font.FontFamily
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.rememberTextMeasurer
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import nz.skelstar.dotwatcher.groups.GroupShownBy

// Scan and Run (.ai/plans/scan-and-run.md, "Initials or number"): the New group sheet's "People are shown by" choice.
// Matches iOS's ShownByPicker in RaceNumbers.swift.

private val Purple = Color(0xFF6A3FB5)
private val Magenta = Color(0xFFC2185B)

/** "People are shown by": Initials or Number, each with a small picture. */
@Composable
fun ShownByPicker(shownBy: GroupShownBy, onChange: (GroupShownBy) -> Unit, modifier: Modifier = Modifier) {
    Column(modifier = modifier, verticalArrangement = Arrangement.spacedBy(8.dp)) {
        Text("People are shown by", style = MaterialTheme.typography.titleSmall, fontWeight = FontWeight.SemiBold)
        Row(horizontalArrangement = Arrangement.spacedBy(8.dp), modifier = Modifier.selectableGroup()) {
            GroupShownBy.entries.forEach { option ->
                val selected = option == shownBy
                Column(
                    horizontalAlignment = Alignment.CenterHorizontally,
                    verticalArrangement = Arrangement.spacedBy(6.dp),
                    modifier = Modifier
                        .weight(1f)
                        .clip(RoundedCornerShape(12.dp))
                        .background(MaterialTheme.colorScheme.surface)
                        .border(
                            width = if (selected) 2.5.dp else 1.5.dp,
                            color = if (selected) MaterialTheme.colorScheme.primary else MaterialTheme.colorScheme.outlineVariant,
                            shape = RoundedCornerShape(12.dp),
                        )
                        .selectable(selected = selected, role = Role.RadioButton) { onChange(option) }
                        .semantics { contentDescription = "${option.label}. ${option.note}" }
                        .padding(8.dp),
                ) {
                    Box(modifier = Modifier.height(52.dp), contentAlignment = Alignment.Center) {
                        ShownByPicture(option)
                    }
                    Text(
                        option.label,
                        style = MaterialTheme.typography.labelMedium,
                        fontWeight = FontWeight.SemiBold,
                        modifier = Modifier.clearAndSetSemantics { },
                    )
                }
            }
        }
        Text(shownBy.note, style = MaterialTheme.typography.bodySmall, color = MaterialTheme.colorScheme.onSurfaceVariant)
    }
}

/** An initials dot, or a small dot with a number tag running up and to the right at 45°. */
@Composable
private fun ShownByPicture(shownBy: GroupShownBy) {
    when (shownBy) {
        GroupShownBy.Initials -> Box(
            modifier = Modifier
                .size(33.dp)
                .clip(CircleShape)
                .background(Purple)
                .border(2.dp, Color.White, CircleShape),
            contentAlignment = Alignment.Center,
        ) {
            Text("JT", color = Color.White, fontSize = 13.sp, fontWeight = FontWeight.Bold)
        }
        GroupShownBy.Number -> RaceNumberTag("214")
    }
}

/**
 * A runner shown by number: a small dot, and the number in a tag that runs up and to the right at 45°, its square
 * point aimed at the dot (.ai/plans/scan-and-run.md, "Race numbers on the map"). Drawn here for pictures; the map's
 * own tags come in a later step.
 */
@Composable
fun RaceNumberTag(number: String, color: Color = Magenta) {
    val measurer = rememberTextMeasurer()
    val style = TextStyle(color = Color.White, fontSize = 12.sp, fontWeight = FontWeight.Bold, fontFamily = FontFamily.Monospace)
    Canvas(modifier = Modifier.size(width = 60.dp, height = 50.dp)) {
        val dotRadius = 7.dp.toPx()
        val dot = Offset(dotRadius + 1.dp.toPx(), size.height - dotRadius - 1.dp.toPx())
        val text = measurer.measure(number, style)
        val tagHeight = 17.dp.toPx()
        val tagWidth = text.size.width + 10.dp.toPx()
        val gap = 4.dp.toPx()
        rotate(degrees = -45f, pivot = dot) {
            val left = dot.x + dotRadius + gap
            val top = dot.y - tagHeight / 2
            // The square point: a square turned 45°, its far corner aimed at the dot, half under the tag's body.
            val half = tagHeight / 2
            rotate(degrees = 45f, pivot = Offset(left, dot.y)) {
                drawRect(color, topLeft = Offset(left - half / 1.414f, dot.y - half / 1.414f), size = Size(half * 1.414f, half * 1.414f))
            }
            drawRect(color, topLeft = Offset(left, top), size = Size(tagWidth, tagHeight))
            drawText(text, topLeft = Offset(left + 5.dp.toPx(), dot.y - text.size.height / 2))
        }
        drawCircle(color, radius = dotRadius, center = dot)
        drawCircle(Color.White, radius = dotRadius, center = dot, style = Stroke(width = 2.dp.toPx()))
    }
}
