package nz.skelstar.dotwatcher.ui.groups

import androidx.compose.foundation.Canvas
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.aspectRatio
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.selection.selectable
import androidx.compose.foundation.selection.selectableGroup
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.remember
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.geometry.Size
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.Path
import androidx.compose.ui.graphics.PathEffect
import androidx.compose.ui.graphics.drawscope.DrawScope
import androidx.compose.ui.graphics.drawscope.Stroke
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.semantics.clearAndSetSemantics
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.TextMeasurer
import androidx.compose.ui.text.TextStyle
import androidx.compose.ui.text.drawText
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.rememberTextMeasurer
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import nz.skelstar.dotwatcher.groups.GroupRule
import nz.skelstar.dotwatcher.ui.map.RunnerColorPalette

// Pictures of who sees who (mock-up: .ai/mockups/group-rules.html). Matches iOS's GroupRulePicture, GroupAnonDot
// and GroupRulePicker in GroupRules.swift.

private enum class Look { Named, Faint, NoName, Hidden }

private class Person(val spot: Offset, val initials: String, val color: Color)

/** The picture's drawing grid; everything below is placed on it and scaled to the width given. */
private const val GRID_W = 160f
private const val GRID_H = 104f
private val ME = Offset(80f, 58f)
private val ORGANISER = Person(Offset(34f, 30f), "MI", Color(0xFF1F3350))
private val CREW_MATE = Person(Offset(128f, 26f), "JO", Color(0xFF0A8F6C))
private val MEMBERS = listOf(
    Person(Offset(26f, 82f), "AK", Color(0xFFC2185B)),
    Person(Offset(108f, 76f), "TE", Color(0xFF6A3FB5)),
    Person(Offset(140f, 88f), "RU", Color(0xFFB26A00)),
)

/** On the organiser's map, the member whose map the other pictures show, where the blue dot was. */
private val VIEWER_AS_MEMBER = Person(ME, "KI", Color(0xFF2F80ED))

private val MapLand = Color(0xFFE4ECD9)
private val MapWater = Color(0xFFCFE0F3)
private val HiddenRing = Color(0xFF7D8580)
private val FlagOrange = Color(0xFFF28C28)

/** A stranger's grey dot. */
val GroupRuleGreyDot = Color(0xFF9EA3A8)

/** The group yellow's edge, as on the join area and in "Who can see me". */
val GroupRuleStroke = Color(0xFFCA8A04)

/**
 * One person's map under [rule]: the same six people in the same places, so only the rule changes. A member's map
 * by default; [asOrganiser] draws the organiser's, which is the same under every rule (everyone by initials). A dashed
 * ring marks someone who is there but hidden: on the real map nothing is drawn. Decorative.
 */
@Composable
fun GroupRulePicture(rule: GroupRule, modifier: Modifier = Modifier, asOrganiser: Boolean = false) {
    val measurer = rememberTextMeasurer()
    val selfColor = Color(RunnerColorPalette.colorAt(RunnerColorPalette.CURRENT_USER_INDEX))
    val drawn = remember(rule, asOrganiser) { drawnPeople(rule, asOrganiser) }
    // The flag marks the organiser wherever they're drawn: the blue dot on their own map, else a named dot.
    val showsFlag = asOrganiser || rule != GroupRule.Organiser

    Canvas(
        modifier
            .aspectRatio(GRID_W / GRID_H)
            .clip(RoundedCornerShape(9.dp))
            .clearAndSetSemantics { },
    ) {
        val k = size.width / GRID_W
        fun at(x: Float, y: Float) = Offset(x * k, y * k)

        drawRect(MapLand)
        drawOval(MapWater, topLeft = at(130f - 26f, 58f - 14f), size = Size(52f * k, 28f * k))
        val road = Path().apply {
            moveTo(-5f * k, 70f * k)
            cubicTo(40f * k, 60f * k, 70f * k, 90f * k, 120f * k, 62f * k)
            cubicTo(150f * k, 48f * k, 160f * k, 40f * k, 170f * k, 40f * k)
        }
        drawPath(road, Color.White.copy(alpha = 0.9f), style = Stroke(width = 7f * k))
        val track = Path().apply {
            moveTo(60f * k, -5f * k)
            cubicTo(66f * k, 30f * k, 52f * k, 60f * k, 70f * k, 110f * k)
        }
        drawPath(track, Color.White.copy(alpha = 0.8f), style = Stroke(width = 4f * k))

        drawn.forEach { (person, look) -> personDot(measurer, person, look, at(person.spot.x, person.spot.y), k) }

        val you = if (asOrganiser) ORGANISER.spot else ME
        val youAt = at(you.x, you.y)
        drawCircle(selfColor.copy(alpha = 0.15f), radius = 15f * k, center = youAt)
        drawCircle(selfColor, radius = 7f * k, center = youAt)
        drawCircle(Color.White, radius = 7f * k, center = youAt, style = Stroke(width = 2.5.dp.toPx()))

        if (showsFlag) {
            // 10 x 12 on the grid, centred 12 right of and 16 above the organiser.
            val topLeft = at(ORGANISER.spot.x + 12f - 5f, ORGANISER.spot.y - 16f - 6f)
            val flag = Path().apply {
                moveTo(topLeft.x, topLeft.y)
                lineTo(topLeft.x + 9f * k, topLeft.y + 3.5f * k)
                lineTo(topLeft.x, topLeft.y + 7f * k)
                close()
            }
            drawPath(flag, FlagOrange)
            drawRect(ORGANISER.color, topLeft = topLeft, size = Size(1.4f * k, 12f * k))
        }
    }
}

private fun drawnPeople(rule: GroupRule, asOrganiser: Boolean): List<Pair<Person, Look>> {
    if (asOrganiser) return (listOf(CREW_MATE) + MEMBERS + VIEWER_AS_MEMBER).map { it to Look.Named }
    val memberLook = when (rule) {
        GroupRule.Everyone -> Look.Faint
        GroupRule.Anon -> Look.NoName
        GroupRule.Organiser -> Look.Hidden
    }
    val closeLook = if (rule == GroupRule.Organiser) Look.Hidden else Look.Named
    return listOf(ORGANISER to closeLook, CREW_MATE to closeLook) + MEMBERS.map { it to memberLook }
}

private fun DrawScope.personDot(measurer: TextMeasurer, person: Person, look: Look, center: Offset, k: Float) {
    val radius = 11f * k
    when (look) {
        Look.Hidden -> drawCircle(
            HiddenRing.copy(alpha = 0.75f),
            radius = radius,
            center = center,
            style = Stroke(
                width = 1.6.dp.toPx(),
                pathEffect = PathEffect.dashPathEffect(floatArrayOf(3.dp.toPx(), 3.dp.toPx())),
            ),
        )
        Look.NoName -> anonDot(measurer, center, radius)
        Look.Named, Look.Faint -> {
            val faint = look == Look.Faint
            drawCircle(Color.White, radius = radius, center = center)
            drawCircle(if (faint) person.color.copy(alpha = 0.22f) else person.color, radius = radius, center = center)
            drawCircle(Color.White, radius = radius, center = center, style = Stroke(width = 2.dp.toPx()))
            centredText(measurer, person.initials, center, 9f * k, if (faint) person.color else Color.White)
        }
    }
}

/** Someone in a "No names" group with you: a grey dot with "?" like a stranger's, edged in the group yellow so the
 *  two can be told apart. */
private fun DrawScope.anonDot(measurer: TextMeasurer, center: Offset, radius: Float) {
    drawCircle(GroupRuleGreyDot, radius = radius, center = center)
    drawCircle(
        GroupRuleStroke,
        radius = radius,
        center = center,
        style = Stroke(width = maxOf(2.dp.toPx(), radius * 2f * 0.1f)),
    )
    centredText(measurer, "?", center, radius * 2f * 0.45f, Color.White)
}

private fun DrawScope.centredText(measurer: TextMeasurer, text: String, center: Offset, sizePx: Float, color: Color) {
    val layout = measurer.measure(
        text,
        TextStyle(fontSize = sizePx.toSp(), fontWeight = FontWeight.Bold, color = color),
    )
    drawText(layout, topLeft = center - Offset(layout.size.width / 2f, layout.size.height / 2f))
}

/**
 * The New group sheet's "Who sees who": three pictures with one word each, then the chosen rule as a member's map
 * beside the organiser's, and one line.
 */
@Composable
fun GroupRulePicker(rule: GroupRule, onRuleChange: (GroupRule) -> Unit, modifier: Modifier = Modifier) {
    Column(modifier = modifier, verticalArrangement = Arrangement.spacedBy(8.dp)) {
        Text("Who sees who", style = MaterialTheme.typography.titleSmall, fontWeight = FontWeight.SemiBold)
        Row(horizontalArrangement = Arrangement.spacedBy(8.dp), modifier = Modifier.selectableGroup()) {
            GroupRule.entries.forEach { option ->
                val selected = option == rule
                Column(
                    horizontalAlignment = Alignment.CenterHorizontally,
                    verticalArrangement = Arrangement.spacedBy(4.dp),
                    modifier = Modifier
                        .weight(1f)
                        .clip(RoundedCornerShape(12.dp))
                        .background(MaterialTheme.colorScheme.surface)
                        .border(
                            width = if (selected) 2.5.dp else 1.5.dp,
                            color = if (selected) MaterialTheme.colorScheme.primary else MaterialTheme.colorScheme.outlineVariant,
                            shape = RoundedCornerShape(12.dp),
                        )
                        .selectable(selected = selected, role = Role.RadioButton) { onRuleChange(option) }
                        .semantics { contentDescription = "${option.label}. ${option.note}" }
                        .padding(5.dp),
                ) {
                    GroupRulePicture(option, Modifier.fillMaxWidth())
                    Text(
                        option.label,
                        style = MaterialTheme.typography.labelMedium,
                        fontWeight = FontWeight.SemiBold,
                        maxLines = 1,
                        overflow = TextOverflow.Ellipsis,
                        modifier = Modifier.clearAndSetSemantics { },
                    )
                }
            }
        }
        Text(rule.note, style = MaterialTheme.typography.bodySmall, color = MaterialTheme.colorScheme.onSurfaceVariant)
        Row(horizontalArrangement = Arrangement.spacedBy(10.dp), modifier = Modifier.clearAndSetSemantics { }) {
            Captioned(Modifier.weight(1f), "A member sees") { GroupRulePicture(rule, Modifier.fillMaxWidth()) }
            Captioned(Modifier.weight(1f), "You see") { GroupRulePicture(rule, Modifier.fillMaxWidth(), asOrganiser = true) }
        }
    }
}

@Composable
private fun Captioned(modifier: Modifier, caption: String, picture: @Composable () -> Unit) {
    Column(modifier = modifier, horizontalAlignment = Alignment.CenterHorizontally, verticalArrangement = Arrangement.spacedBy(3.dp)) {
        picture()
        Text(caption, style = MaterialTheme.typography.labelSmall, color = MaterialTheme.colorScheme.onSurfaceVariant)
    }
}

/** The rule as a small chip (picture and name), for the join sheet's heading. Matches iOS's `GroupRuleChip`. */
@Composable
fun GroupRuleChip(rule: GroupRule, modifier: Modifier = Modifier) {
    Row(
        verticalAlignment = Alignment.CenterVertically,
        horizontalArrangement = Arrangement.spacedBy(6.dp),
        modifier = modifier
            .clip(RoundedCornerShape(50))
            .background(MaterialTheme.colorScheme.surfaceVariant)
            .padding(start = 4.dp, end = 10.dp, top = 4.dp, bottom = 4.dp)
            .clearAndSetSemantics { contentDescription = "Who sees who: ${rule.label}" },
    ) {
        GroupRulePicture(rule, Modifier.width(44.dp))
        Text(rule.label, style = MaterialTheme.typography.labelMedium, fontWeight = FontWeight.SemiBold)
    }
}
