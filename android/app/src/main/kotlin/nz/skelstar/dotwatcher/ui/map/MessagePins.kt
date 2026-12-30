package nz.skelstar.dotwatcher.ui.map

import android.content.Context
import android.graphics.Bitmap
import android.graphics.Canvas
import android.graphics.Paint
import android.graphics.Path
import android.graphics.RectF
import androidx.compose.ui.platform.LocalContext
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.imePadding
import androidx.compose.foundation.layout.padding
import androidx.compose.material3.Button
import androidx.compose.material3.ExperimentalMaterial3Api
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.ModalBottomSheet
import androidx.compose.material3.OutlinedTextField
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.material3.rememberModalBottomSheetState
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.rememberCoroutineScope
import androidx.compose.runtime.setValue
import androidx.compose.ui.Modifier
import androidx.compose.ui.focus.FocusRequester
import androidx.compose.ui.focus.focusRequester
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.input.KeyboardCapitalization
import androidx.compose.foundation.text.KeyboardOptions
import androidx.compose.ui.unit.dp
import androidx.compose.foundation.background
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.widthIn
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.outlined.Delete
import androidx.compose.material3.AlertDialog
import androidx.compose.material3.Icon
import androidx.compose.foundation.layout.Box
import androidx.compose.ui.Alignment
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.unit.Dp
import androidx.compose.ui.unit.sp
import androidx.compose.ui.geometry.Offset
import androidx.compose.runtime.mutableIntStateOf
import org.json.JSONObject
import kotlinx.coroutines.launch
import nz.skelstar.dotwatcher.groups.GroupRule
import nz.skelstar.dotwatcher.network.MapMessagePin
import nz.skelstar.dotwatcher.network.errorMessageOrStatus
import nz.skelstar.dotwatcher.network.networkMessage
import retrofit2.Response

// Message pins: press and hold on the map (or the rail's pin button), type a short message, and a pin goes there.
// The Android twin of MapMessagePins.swift; see .ai/plans/session-map-pins.md.

/** The "map-pins" feature: pins are shown, and can be dropped, only for accounts granted it. */
internal const val MAP_PINS_FEATURE = "map-pins"

private const val MAX_MESSAGE_LENGTH = 140

// How many pins one person may have on a map: the server's MapPinRules, which is what enforces them.
// The count worked out from these doesn't know about a session's 50 altogether.
internal const val ORGANISER_PIN_ALLOWANCE = 10
internal const val MEMBER_PIN_ALLOWANCE = 1
internal const val GO_PIN_ALLOWANCE = 3

internal fun pinsLeft(allowance: Int, pins: List<MapMessagePin>): Int = (allowance - pins.count { it.isMine }).coerceAtLeast(0)

/** A spot on the map waiting for its message. */
internal data class PendingPin(val latitude: Double, val longitude: Double)

/** Runs a pin request; null when it worked, else what to tell the person. */
internal suspend fun <T> pinRequest(request: suspend () -> Response<T>, onSuccess: (T?) -> Unit): String? {
    val result = runCatching { request() }
    val response = result.getOrNull()
    return when {
        response == null -> result.exceptionOrNull()?.networkMessage() ?: "Network error. Try again."
        !response.isSuccessful -> response.errorMessageOrStatus()
        else -> {
            onSuccess(response.body())
            null
        }
    }
}

/** How big message pins are drawn on the maps. Medium is the size they were before this setting existed. */
internal enum class MessagePinSize(val label: String, val scale: Float) {
    Small("Small", 0.75f),
    Medium("Medium", 1f),
    Large("Large", 1.4f),
}

/** The chosen pin size: kept on this phone, never sent to the server. Compose state, so a map behind the Settings
 *  sheet redraws as soon as it changes. */
internal object MessagePinSizeSetting {
    private const val KEY = "message_pin_size"

    private var chosen by mutableStateOf<MessagePinSize?>(null)

    fun get(context: Context): MessagePinSize = chosen ?: run {
        val saved = mapPrefs(context).getString(KEY, null)
        MessagePinSize.entries.firstOrNull { it.name == saved } ?: MessagePinSize.Medium
    }

    fun set(context: Context, size: MessagePinSize) {
        chosen = size
        mapPrefs(context).edit().putString(KEY, size.name).apply()
    }
}

private const val PIN_WIDTH_DP = 26f
private const val PIN_HEAD_DP = 18f
private const val PIN_NEEDLE_DP = 12f

// Pin heads: this person's own, the organiser's, and everyone else's.
private val MY_PIN_COLOR = 0xFF1F6FEB.toInt()
private val ORGANISER_PIN_COLOR = 0xFFE02D2D.toInt()
private val OTHER_PIN_COLOR = 0xFF4B5563.toInt()

/** In a group, by role; your own stay blue even when you are the organiser. Outside one, the colour of the owner's
 *  dot. */
internal fun messagePinColor(pin: MapMessagePin, inGroup: Boolean): Int = when {
    !inGroup -> RunnerColorPalette.colorAt(
        if (pin.isMine) RunnerColorPalette.CURRENT_USER_INDEX else RunnerColorPalette.indexForName(pin.author),
    ).toInt()
    pin.isMine -> MY_PIN_COLOR
    pin.isOrganiser -> ORGANISER_PIN_COLOR
    else -> OTHER_PIN_COLOR
}

/** A drawing pin with a coloured head (your own colour unless told otherwise), its needle's tip at the bottom centre of the bitmap (so the symbol layer
 *  anchors it by the bottom). */
internal fun messagePinBitmap(density: Float, color: Int = MY_PIN_COLOR): Bitmap {
    val width = (PIN_WIDTH_DP * density).toInt()
    val top = 2 * density
    val head = PIN_HEAD_DP * density
    val bottom = top + head + PIN_NEEDLE_DP * density
    val bitmap = Bitmap.createBitmap(width, bottom.toInt(), Bitmap.Config.ARGB_8888)
    val canvas = Canvas(bitmap)
    val centre = width / 2f
    val paint = Paint(Paint.ANTI_ALIAS_FLAG)

    val half = 2 * density
    val needle = Path().apply {
        moveTo(centre - half, top + head - density)
        lineTo(centre + half, top + head - density)
        lineTo(centre + half, bottom - 4 * density)
        lineTo(centre, bottom)
        lineTo(centre - half, bottom - 4 * density)
        close()
    }
    paint.color = 0xFF262626.toInt()
    canvas.drawPath(needle, paint)

    val radius = head / 2
    paint.color = color
    paint.setShadowLayer(1.5f * density, 0f, density, 0x4D000000)
    canvas.drawCircle(centre, top + radius, radius, paint)
    paint.clearShadowLayer()

    paint.style = Paint.Style.STROKE
    paint.color = 0xE6FFFFFF.toInt()
    paint.strokeWidth = 1.5f * density
    canvas.drawCircle(centre, top + radius, radius, paint)
    // The shine: a short white arc on the upper left of the head.
    paint.strokeWidth = 2 * density
    paint.strokeCap = Paint.Cap.ROUND
    val shine = head * 0.3f
    canvas.drawArc(
        RectF(centre - shine, top + radius - shine, centre + shine, top + radius + shine),
        200f, 60f, false, paint,
    )
    return bitmap
}

/** The Pin size choice, laid out like [DotSizePicker]: three tiles, each showing a message pin at that size. */
@Composable
internal fun PinSizePicker() {
    val context = LocalContext.current
    val density = context.resources.displayMetrics.density
    SizeTiles(
        sizes = MessagePinSize.entries,
        selected = MessagePinSizeSetting.get(context),
        label = { it.label },
        image = { size -> remember(size, density) { messagePinBitmap(density * size.scale) } },
        onSelect = { MessagePinSizeSetting.set(context, it) },
    )
}

/** The message as its open card shows it, ending with the author's initials ("Water here - SK") or, in a group shown by
 *  number, their whole number ("Water here - 214"). Matches iOS's `signedMessage`. */
internal fun MapMessagePin.signedMessage(): String = "$message - ${raceNumber ?: initialsFor(author)}"

/** Who will see a Go pin dropped now, and for how long. In a group it's the group's alone, so crew and watch links
 *  don't get it (see the server's SessionStore.MapPins.cs). The organiser's pins show to every member; a member's
 *  follow the group's [rule], so pass Everyone for the organiser. Matches iOS's `pinAudience`. */
internal fun goPinAudience(groupNames: List<String>, crewSees: Boolean, rule: GroupRule = GroupRule.Everyone): String {
    val lasts = "It stays after you stop, until everyone has been stopped for 30 minutes."
    if (groupNames.isNotEmpty()) {
        val who = groupNames.singleOrNull() ?: "your groups"
        val audience = when {
            rule == GroupRule.Everyone -> "Only people in $who can see this pin."
            rule == GroupRule.Anon && crewSees -> "Only you, the organiser and your crew in $who can see this pin."
            else -> "Only you and the organiser of $who can see this pin."
        }
        return "$audience\n$lasts"
    }
    val who = if (crewSees) "You and your crew (except any in a group)" else "You"
    return "$who can see this pin.\n$lasts\nAnyone with your watch link sees it until you stop."
}

/** Typing the message for a pin about to be dropped.[onDrop] returns null when the pin went on, else the error. */
@OptIn(ExperimentalMaterial3Api::class)
@Composable
internal fun DropPinSheet(
    audience: String,
    pinsLeft: Int,
    onDrop: suspend (String) -> String?,
    onDismiss: () -> Unit,
) {
    var message by remember { mutableStateOf("") }
    var sending by remember { mutableStateOf(false) }
    var error by remember { mutableStateOf<String?>(null) }
    val scope = rememberCoroutineScope()
    val focus = remember { FocusRequester() }
    LaunchedEffect(Unit) { runCatching { focus.requestFocus() } }

    ModalBottomSheet(
        onDismissRequest = onDismiss,
        sheetState = rememberModalBottomSheetState(skipPartiallyExpanded = true),
    ) {
        Column(
            modifier = Modifier.imePadding().padding(start = 18.dp, end = 18.dp, bottom = 28.dp),
            verticalArrangement = Arrangement.spacedBy(12.dp),
        ) {
            Text("Drop a pin", style = MaterialTheme.typography.titleMedium)
            OutlinedTextField(
                value = message,
                onValueChange = { message = it.take(MAX_MESSAGE_LENGTH) },
                placeholder = { Text("Water here, turn left…") },
                minLines = 2,
                maxLines = 5,
                keyboardOptions = KeyboardOptions(capitalization = KeyboardCapitalization.Sentences),
                modifier = Modifier.fillMaxWidth().focusRequester(focus),
            )
            Row(horizontalArrangement = Arrangement.spacedBy(12.dp)) {
                Text(audience, style = MaterialTheme.typography.bodySmall, modifier = Modifier.weight(1f))
                Text("${message.length}/$MAX_MESSAGE_LENGTH", style = MaterialTheme.typography.bodySmall)
            }
            val count = when (pinsLeft) {
                0 -> "No pins left"
                1 -> "1 pin left"
                else -> "$pinsLeft pins left"
            }
            Text(count, style = MaterialTheme.typography.labelLarge)
            error?.let { Text(it, color = MaterialTheme.colorScheme.error) }
            Row {
                TextButton(onClick = onDismiss) { Text("Cancel") }
                Spacer(Modifier.weight(1f))
                Button(
                    enabled = message.isNotBlank() && !sending && pinsLeft != 0,
                    onClick = {
                        sending = true
                        error = null
                        scope.launch {
                            val failure = onDrop(message.trim())
                            sending = false
                            if (failure == null) onDismiss() else error = failure
                        }
                    },
                ) { Text("Drop") }
            }
        }
    }
}

/**
 * Which pins' and waypoints' cards are open and where each was moved to (in dp, from just above it), kept on this
 * phone so they come back after leaving the map or restarting the app. Entries untouched for two weeks are dropped:
 * Go pins go when the run ends and session pins with the session. Compose state, so the maps redraw when a card
 * opens, closes or moves.
 */
internal object PinCards {
    private const val KEY = "pin_cards"
    private const val KEEP_MS = 14L * 24 * 60 * 60 * 1000
    /** A card let go closer than this to its usual place goes back there. */
    private const val SNAP_DP = 16f

    private class Entry(val open: Boolean, val dx: Float, val dy: Float, val touched: Long)

    private var cache: MutableMap<String, Entry>? = null
    // Bumped on every change, so readers recompose.
    private var version by mutableIntStateOf(0)

    private fun entries(context: Context): MutableMap<String, Entry> {
        @Suppress("UNUSED_VARIABLE") val seen = version
        return cache ?: load(context).also { cache = it }
    }

    private fun load(context: Context): MutableMap<String, Entry> {
        val cutoff = System.currentTimeMillis() - KEEP_MS
        val saved = mapPrefs(context).getString(KEY, null) ?: "{}"
        val json = runCatching { JSONObject(saved) }.getOrNull() ?: JSONObject()
        val result = mutableMapOf<String, Entry>()
        json.keys().forEach { id ->
            val e = json.optJSONObject(id) ?: return@forEach
            val entry = Entry(
                open = e.optBoolean("o"),
                dx = e.optDouble("x", 0.0).toFloat(),
                dy = e.optDouble("y", 0.0).toFloat(),
                touched = e.optLong("t"),
            )
            if (entry.touched > cutoff) result[id] = entry
        }
        return result
    }

    private fun save(context: Context, entries: Map<String, Entry>) {
        val json = JSONObject()
        entries.forEach { (id, e) ->
            json.put(
                id,
                JSONObject().put("o", e.open).put("x", e.dx.toDouble()).put("y", e.dy.toDouble()).put("t", e.touched),
            )
        }
        mapPrefs(context).edit().putString(KEY, json.toString()).apply()
        version++
    }

    private fun change(context: Context, id: String, update: (Entry?) -> Entry?) {
        val entries = entries(context)
        val next = update(entries[id])
        if (next == null) entries.remove(id) else entries[id] = next
        save(context, entries)
    }

    fun openIds(context: Context): Set<String> = entries(context).filterValues { it.open }.keys

    /** Where the card sits from just above its pin, in dp. */
    fun offset(context: Context, id: String): Offset =
        entries(context)[id]?.let { Offset(it.dx, it.dy) } ?: Offset.Zero

    /** Opens a closed card, closes an open one. A card closed and opened again comes back where it was moved to. */
    fun toggle(context: Context, id: String) = change(context, id) {
        Entry(!(it?.open ?: false), it?.dx ?: 0f, it?.dy ?: 0f, System.currentTimeMillis())
    }

    fun close(context: Context, id: String) = change(context, id) {
        it?.let { e -> Entry(false, e.dx, e.dy, System.currentTimeMillis()) }
    }

    /** Where the card was let go, in dp from just above its pin; close enough to there, it goes back. */
    fun move(context: Context, id: String, to: Offset) = change(context, id) {
        val snaps = to.getDistance() < SNAP_DP
        Entry(it?.open ?: true, if (snaps) 0f else to.x, if (snaps) 0f else to.y, System.currentTimeMillis())
    }

    fun forget(context: Context, id: String) = change(context, id) { null }
}

/** How far the card's bottom edge sits above the pin's head, and its widest. */
internal val PIN_CARD_GAP = 6.dp
private val PIN_CARD_MAX_WIDTH = 240.dp

/** How far above the pin's spot (its needle's tip) a tapped pin's card ends, at the chosen pin size. */
internal fun pinCardLift(size: MessagePinSize): Dp = (PIN_HEAD_DP + PIN_NEEDLE_DP + 2f).dp * size.scale + PIN_CARD_GAP

/** How far above the pin's spot the middle of its head is: where a moved card's line starts. */
internal fun pinHeadCentre(size: MessagePinSize): Dp = (PIN_NEEDLE_DP + PIN_HEAD_DP / 2).dp * size.scale

/** A moved card's line to its pin: thin, the dark grey of the card's text. */
internal val PIN_CARD_LINE_COLOR = Color(0xFF3C4149)

/**
 * A tapped pin's message, or a tapped GPX waypoint's name and description, in a see-through white square above it.
 * It stays until the pin or the card is tapped again ([onClose]), and several can be open at once. Pressing and
 * holding it drags it (MapScreen.kt). The person who dropped the pin also gets a trash can ([onDelete]); it is null
 * for everyone else, and for waypoints.
 */
@Composable
internal fun PinMessageCard(text: String, onClose: () -> Unit, onDelete: (() -> Unit)?, modifier: Modifier = Modifier) {
    Row(
        modifier = modifier
            .widthIn(max = PIN_CARD_MAX_WIDTH)
            .background(Color.White.copy(alpha = 0.7f))
            .clickable(onClickLabel = "Close", onClick = onClose),
        verticalAlignment = Alignment.Top,
    ) {
        Text(
            text = text,
            style = MaterialTheme.typography.bodyLarge,
            fontSize = 15.sp,
            lineHeight = 19.sp,
            fontWeight = FontWeight.SemiBold,
            color = Color(0xFF14181F),
            modifier = Modifier
                .weight(1f, fill = false)
                .padding(start = 6.dp, top = 5.dp, bottom = 5.dp, end = if (onDelete != null) 0.dp else 6.dp),
        )
        if (onDelete != null) {
            // Slim, to match the card's padding; the card's own tap closes it, so the trash can takes its own taps.
            Box(
                contentAlignment = Alignment.Center,
                modifier = Modifier
                    .size(width = 32.dp, height = 29.dp)
                    .clickable(onClickLabel = "Delete pin", onClick = onDelete),
            ) {
                Icon(
                    Icons.Outlined.Delete,
                    contentDescription = "Delete pin",
                    tint = Color(0xFFD32F2F),
                    modifier = Modifier.size(18.dp),
                )
            }
        }
    }
}

/** The trash can's question. [onDelete] returns null when the pin went, else the error, shown in place. */
@Composable
internal fun DeletePinDialog(onDelete: suspend () -> String?, onDismiss: () -> Unit) {
    var deleting by remember { mutableStateOf(false) }
    var error by remember { mutableStateOf<String?>(null) }
    val scope = rememberCoroutineScope()
    AlertDialog(
        onDismissRequest = { if (!deleting) onDismiss() },
        title = { Text("Delete this pin?") },
        text = {
            Text(
                error ?: "No one will see it any more.",
                color = if (error != null) MaterialTheme.colorScheme.error else Color.Unspecified,
            )
        },
        confirmButton = {
            TextButton(
                enabled = !deleting,
                onClick = {
                    deleting = true
                    error = null
                    scope.launch {
                        val failure = onDelete()
                        deleting = false
                        if (failure == null) onDismiss() else error = failure
                    }
                },
            ) { Text("Delete", color = MaterialTheme.colorScheme.error) }
        },
        dismissButton = { TextButton(onClick = onDismiss) { Text("Cancel") } },
    )
}
