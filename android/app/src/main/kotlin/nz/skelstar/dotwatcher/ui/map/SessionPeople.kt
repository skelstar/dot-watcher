package nz.skelstar.dotwatcher.ui.map

import androidx.compose.foundation.BorderStroke
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.ExperimentalFoundationApi
import androidx.compose.foundation.clickable
import androidx.compose.foundation.combinedClickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.navigationBarsPadding
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.items
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.material3.ExperimentalMaterial3Api
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.ModalBottomSheet
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.Dp
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import nz.skelstar.dotwatcher.network.RunnerPosition
import java.time.Duration
import java.time.Instant
import java.time.OffsetDateTime

/** Up to this many people are shown as separate dots you can tap; past it the dots overlap, as in the
 *  crew row, and the chip opens a list. Six faces fit the bottom-left corner next to the stop pill. */
private const val SEPARATE_DOT_LIMIT = 4
private const val OVERLAPPED_FACES = 6

/** You first, then everyone else who has a position in the session. */
internal fun sessionNames(me: String, positions: List<RunnerPosition>): List<String> =
    listOf(me) + positions.map { it.runnerName }.filter { it != me }.distinct()

/** Seconds since [name]'s last position, or null if they have none (or it can't be read). Your own is
 *  never old: it is this device's own data. */
private fun positionAge(name: String, me: String, positions: List<RunnerPosition>, now: Instant): Duration? {
    if (name == me) return Duration.ZERO
    val position = positions.firstOrNull { it.runnerName == name } ?: return null
    return runCatching { Duration.between(OffsetDateTime.parse(position.timestamp).toInstant(), now) }.getOrNull()
}

/** Whether [name]'s dot should say they have no recent position, by the same limit as their pin. */
private fun hasNoRecentPosition(name: String, age: Duration?, positions: List<RunnerPosition>): Boolean {
    val allowance = positions.firstOrNull { it.runnerName == name }?.let(::ageAllowance) ?: Duration.ZERO
    return age == null || age > DISCONNECTED_AFTER + allowance
}

/** A runner as a dot in their pin colour (blue for you). A dashed edge means no recent position. The letters
 *  come from [label] when given (the account's initials on the Go map, as on its pins), else from [name]. */
@Composable
internal fun PersonDot(
    name: String,
    me: String,
    size: Dp,
    noRecentPosition: Boolean,
    modifier: Modifier = Modifier,
    followed: Boolean = false,
    edge: Boolean = false,
    label: String? = null,
    /** In a group with the viewer but not crew: a pale, solid fill with the letters in the full colour. */
    faint: Boolean = false,
    /** [label] is a race number (.ai/plans/scan-and-run.md): the dot shows all of it, smaller, not two letters, since
     *  1032 cut to "10" would be someone else. */
    wholeLabel: Boolean = false,
) {
    val full = RunnerColorPalette.colorAt(
        if (name == me) RunnerColorPalette.CURRENT_USER_INDEX else RunnerColorPalette.indexForName(name)
    ).toInt()
    val isFaint = faint && name != me
    val color = Color(full)
    val shape = CircleShape
    var dot = modifier.size(size).clip(shape)
    dot = if (noRecentPosition) {
        // See-through centre, dashed edge: drawn as a pale fill with a coloured ring, since a true dashed
        // border needs a canvas and this is only a small dot.
        dot.background(Color.White).border(BorderStroke(2.dp, color), shape)
    } else {
        dot.background(if (isFaint) Color(faintColor(full)) else color)
            .let { if (edge) it.border(BorderStroke(2.dp, Color.White), shape) else it }
    }
    if (followed) dot = dot.border(BorderStroke(2.5.dp, Color.Black), shape)
    Box(modifier = dot, contentAlignment = Alignment.Center) {
        val text = if (wholeLabel) label ?: name else initialsFor(label ?: name)
        Text(
            text = text,
            color = if (noRecentPosition || isFaint) color else Color.White,
            // A longer number gets smaller letters so it still fits the dot.
            fontSize = (size.value * (if (text.length > 3) 0.22f else if (text.length > 2) 0.27f else 0.32f)).sp,
            fontWeight = FontWeight.Bold,
            maxLines = 1,
        )
    }
}

/**
 * The dots bottom left on both maps: everyone in the session, or on the Go map you and your crew who are out.
 * Up to four are separate: tap one to centre the map on them, tap again to let go, and on the session map
 * hold to block. With more than four the dots overlap and the whole chip opens the list ([MapPeopleSheet]).
 * [labels] maps a name to what its dot's letters come from, for names that aren't initials (crew nicknames).
 * [countLabel] is what TalkBack reads for the overlapped chip, e.g. "5 people in this session".
 */
@OptIn(ExperimentalFoundationApi::class)
@Composable
internal fun MapPeopleChip(
    names: List<String>,
    me: String,
    positions: List<RunnerPosition>,
    followed: String?,
    countLabel: String,
    onFollow: (String) -> Unit,
    onShowAll: () -> Unit,
    modifier: Modifier = Modifier,
    labels: Map<String, String> = emptyMap(),
    onBlock: ((String) -> Unit)? = null,
    /** Names shown because they share a group with the viewer, not as crew: drawn faint. */
    faint: Set<String> = emptySet(),
    /** Names whose label is a race number: their dots show the whole number. */
    raceNumbered: Set<String> = emptySet(),
) {
    val now by rememberSecondClock()
    val overlapped = names.size > SEPARATE_DOT_LIMIT
    val shown = names.take(if (overlapped) OVERLAPPED_FACES else SEPARATE_DOT_LIMIT)
    val extra = names.size - shown.size

    val chip = modifier
        .height(46.dp)
        .clip(CircleShape)
        .background(GlassColor)
        .let { if (overlapped) it.clickable(role = Role.Button, onClick = onShowAll) else it }
        .semantics {
            if (overlapped) contentDescription = "$countLabel. Opens the list."
        }
        .padding(horizontal = 10.dp)

    Row(
        modifier = chip,
        verticalAlignment = Alignment.CenterVertically,
        horizontalArrangement = Arrangement.spacedBy(if (overlapped) (-10).dp else 6.dp),
    ) {
        shown.forEach { name ->
            val age = positionAge(name, me, positions, now)
            val noPosition = hasNoRecentPosition(name, age, positions)
            PersonDot(
                name = name,
                me = me,
                size = 34.dp,
                noRecentPosition = noPosition,
                followed = !overlapped && followed == name,
                edge = overlapped,
                label = labels[name],
                faint = name in faint,
                wholeLabel = name in raceNumbered,
                modifier = if (overlapped) {
                    Modifier
                } else {
                    Modifier
                        .combinedClickable(
                            enabled = true,
                            onClick = { if (age != null) onFollow(name) },
                            // Hold a dot to block or report that person, as on iOS; never yourself.
                            onLongClick = if (name != me && onBlock != null) ({ onBlock(name) }) else null,
                            onLongClickLabel = if (onBlock != null) "Block or report" else null,
                        )
                        .semantics { contentDescription = if (name == me) "You" else name }
                },
            )
        }
        if (extra > 0) {
            Text(
                text = "+$extra",
                fontWeight = FontWeight.Bold,
                fontSize = 12.5.sp,
                color = Color.Black.copy(alpha = 0.6f),
                modifier = Modifier.padding(start = if (overlapped) 14.dp else 6.dp),
            )
        }
    }
}

/** Everyone in the chip, for when there are too many dots to tap one at a time. Tapping someone with a
 *  position closes the list and centres the map on them. [title] is "In this session" or "Out now". */
@OptIn(ExperimentalMaterial3Api::class)
@Composable
internal fun MapPeopleSheet(
    title: String,
    names: List<String>,
    me: String,
    positions: List<RunnerPosition>,
    followed: String?,
    onSelect: (String) -> Unit,
    onDismiss: () -> Unit,
    labels: Map<String, String> = emptyMap(),
    /** Asks to block or report someone; offered on everyone but you. */
    onBlock: ((String) -> Unit)? = null,
    faint: Set<String> = emptySet(),
    /** Names whose label is a race number: their dots show the whole number. */
    raceNumbered: Set<String> = emptySet(),
) {
    val now by rememberSecondClock()
    ModalBottomSheet(onDismissRequest = onDismiss) {
        Text(
            text = "$title · ${names.size}",
            style = MaterialTheme.typography.titleLarge,
            modifier = Modifier.padding(horizontal = 24.dp, vertical = 8.dp),
        )
        LazyColumn(modifier = Modifier.navigationBarsPadding()) {
            items(names, key = { it }) { name ->
                val age = positionAge(name, me, positions, now)
                val noPosition = hasNoRecentPosition(name, age, positions)
                Row(
                    modifier = Modifier
                        .fillMaxWidth()
                        .clickable(enabled = age != null) { onSelect(name) }
                        .padding(horizontal = 24.dp, vertical = 10.dp),
                    verticalAlignment = Alignment.CenterVertically,
                ) {
                    PersonDot(
                        name = name, me = me, size = 40.dp, noRecentPosition = noPosition, label = labels[name],
                        faint = name in faint, wholeLabel = name in raceNumbered,
                    )
                    Spacer(Modifier.width(14.dp))
                    Column(modifier = Modifier.weight(1f)) {
                        Text(if (name == me) "You" else name, style = MaterialTheme.typography.titleMedium)
                        Text(
                            text = statusText(age),
                            style = MaterialTheme.typography.bodySmall,
                            color = MaterialTheme.colorScheme.onSurfaceVariant,
                        )
                    }
                    if (followed == name) Text("Following", style = MaterialTheme.typography.labelMedium)
                    if (name != me && onBlock != null) {
                        TextButton(onClick = { onBlock(name) }) {
                            Text("Block or report", color = MaterialTheme.colorScheme.error)
                        }
                    }
                }
            }
        }
        Spacer(Modifier.height(16.dp))
    }
}

private fun statusText(age: Duration?): String = when {
    age == null -> "No position yet"
    age < Duration.ofSeconds(60) -> "Updated just now"
    else -> "Updated ${age.toMinutes()} min ago"
}
