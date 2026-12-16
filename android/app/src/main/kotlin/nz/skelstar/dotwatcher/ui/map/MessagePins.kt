package nz.skelstar.dotwatcher.ui.map

import android.content.Context
import android.graphics.Bitmap
import android.graphics.Canvas
import android.graphics.Paint
import android.graphics.Path
import android.graphics.RectF
import android.text.format.DateUtils
import androidx.compose.foundation.Image
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.selection.selectable
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.ui.Alignment
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.asImageBitmap
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.semantics.Role
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.imePadding
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.text.selection.SelectionContainer
import androidx.compose.material3.Button
import androidx.compose.material3.ExperimentalMaterial3Api
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.ModalBottomSheet
import androidx.compose.material3.OutlinedButton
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
import kotlinx.coroutines.launch
import nz.skelstar.dotwatcher.network.MapMessagePin
import nz.skelstar.dotwatcher.network.errorMessageOrStatus
import nz.skelstar.dotwatcher.network.networkMessage
import retrofit2.Response
import java.time.OffsetDateTime

// Message pins: press and hold on the map (or the rail's pin button), type a short message, and a pin goes there.
// The Android twin of MapMessagePins.swift; see .ai/plans/session-map-pins.md.

/** The "map-pins" feature: pins are shown, and can be dropped, only for accounts granted it. */
internal const val MAP_PINS_FEATURE = "map-pins"

private const val MAX_MESSAGE_LENGTH = 140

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
    private const val PREFS_NAME = "dotwatcher_map"
    private const val KEY = "message_pin_size"

    private var chosen by mutableStateOf<MessagePinSize?>(null)

    fun get(context: Context): MessagePinSize = chosen ?: run {
        val saved = prefs(context).getString(KEY, null)
        MessagePinSize.entries.firstOrNull { it.name == saved } ?: MessagePinSize.Medium
    }

    fun set(context: Context, size: MessagePinSize) {
        chosen = size
        prefs(context).edit().putString(KEY, size.name).apply()
    }

    private fun prefs(context: Context) =
        context.applicationContext.getSharedPreferences(PREFS_NAME, Context.MODE_PRIVATE)
}

private const val PIN_WIDTH_DP = 26f
private const val PIN_HEAD_DP = 18f
private const val PIN_NEEDLE_DP = 12f

/** A drawing pin with a red head, its needle's tip at the bottom centre of the bitmap (so the symbol layer
 *  anchors it by the bottom). */
internal fun messagePinBitmap(density: Float): Bitmap {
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
    paint.color = 0xFFE02D2D.toInt()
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

/** The Pin size choice as three tiles, each showing a pin at that size; the chosen tile is outlined. */
@Composable
internal fun PinSizePicker() {
    val context = LocalContext.current
    val density = context.resources.displayMetrics.density
    val selected = MessagePinSizeSetting.get(context)
    Row(horizontalArrangement = Arrangement.spacedBy(10.dp)) {
        MessagePinSize.entries.forEach { size ->
            val image = remember(size, density) { messagePinBitmap(density * size.scale).asImageBitmap() }
            val shape = RoundedCornerShape(12.dp)
            Box(
                modifier = Modifier
                    .weight(1f)
                    .height(72.dp)
                    .clip(shape)
                    .background(MaterialTheme.colorScheme.surfaceVariant)
                    .border(
                        2.5.dp,
                        if (size == selected) MaterialTheme.colorScheme.primary else Color.Transparent,
                        shape,
                    )
                    .selectable(selected = size == selected, role = Role.RadioButton) {
                        MessagePinSizeSetting.set(context, size)
                    },
                contentAlignment = Alignment.Center,
            ) {
                Image(image, contentDescription = size.label)
            }
        }
    }
}

/** Typing the message for a pin about to be dropped. [onDrop] returns null when the pin went on, else the error. */
@OptIn(ExperimentalMaterial3Api::class)
@Composable
internal fun DropPinSheet(audience: String, onDrop: suspend (String) -> String?, onDismiss: () -> Unit) {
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
            error?.let { Text(it, color = MaterialTheme.colorScheme.error) }
            Row {
                TextButton(onClick = onDismiss) { Text("Cancel") }
                Spacer(Modifier.weight(1f))
                Button(
                    enabled = message.isNotBlank() && !sending,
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

/** A tapped pin: the message, who left it and when, and Delete when this person may. [onDelete] returns null when
 *  the pin went, else the error. */
@OptIn(ExperimentalMaterial3Api::class)
@Composable
internal fun PinDetailSheet(pin: MapMessagePin, onDelete: suspend () -> String?, onDismiss: () -> Unit) {
    var deleting by remember { mutableStateOf(false) }
    var error by remember { mutableStateOf<String?>(null) }
    val scope = rememberCoroutineScope()
    val author = if (pin.isMine) "You" else pin.author
    val age = remember(pin.createdAt) {
        runCatching { OffsetDateTime.parse(pin.createdAt).toInstant().toEpochMilli() }.getOrNull()?.let {
            DateUtils.getRelativeTimeSpanString(it, System.currentTimeMillis(), DateUtils.MINUTE_IN_MILLIS)
        }
    }

    ModalBottomSheet(onDismissRequest = onDismiss) {
        Column(
            modifier = Modifier.fillMaxWidth().padding(start = 24.dp, end = 24.dp, bottom = 28.dp),
            verticalArrangement = Arrangement.spacedBy(12.dp),
        ) {
            SelectionContainer {
                Text(pin.message, style = MaterialTheme.typography.titleMedium, fontWeight = FontWeight.SemiBold)
            }
            Text(
                if (age == null) author else "$author · $age",
                style = MaterialTheme.typography.bodyMedium,
                color = MaterialTheme.colorScheme.onSurfaceVariant,
            )
            error?.let { Text(it, color = MaterialTheme.colorScheme.error) }
            if (pin.canDelete) {
                OutlinedButton(
                    enabled = !deleting,
                    modifier = Modifier.fillMaxWidth(),
                    onClick = {
                        deleting = true
                        error = null
                        scope.launch {
                            val failure = onDelete()
                            deleting = false
                            if (failure == null) onDismiss() else error = failure
                        }
                    },
                ) { Text("Delete pin", color = MaterialTheme.colorScheme.error) }
            }
        }
    }
}
