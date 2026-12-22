package nz.skelstar.dotwatcher.ui.map

import android.content.Context
import android.graphics.Bitmap
import androidx.compose.foundation.Image
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.selection.selectable
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material3.MaterialTheme
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.asImageBitmap
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.unit.dp

/** The runner circle [pinBitmap] draws at scale 1, in dp. */
private const val BASE_CIRCLE_DP = 35f

/** How big runner dots are drawn on the maps, the same three circles as iOS (`MapDotSize`): 27, 33 and 40.5.
 *  [scale] is applied to everything drawn with a dot: the circle, letters, badges and chevron. */
internal enum class MapDotSize(val label: String, circleDp: Float) {
    Small("Small", 27f),
    Medium("Medium", 33f),
    Large("Large", 40.5f);

    val scale: Float = circleDp / BASE_CIRCLE_DP

    /** How much a race-number tag is scaled by: 1 at Medium. */
    val tagScale: Float get() = scale / Medium.scale
}

/** The chosen dot size: kept on this phone, never sent to the server. Compose state, so a map behind the Settings
 *  sheet redraws as soon as it changes. */
internal object MapDotSizeSetting {
    private var chosen by mutableStateOf<MapDotSize?>(null)

    fun get(context: Context): MapDotSize = chosen ?: run {
        val saved = mapPrefs(context).getString(KEY, null)
        MapDotSize.entries.firstOrNull { it.name == saved } ?: MapDotSize.Medium
    }

    fun set(context: Context, size: MapDotSize) {
        chosen = size
        mapPrefs(context).edit().putString(KEY, size.name).apply()
    }

    private const val KEY = "dot_size"
}

/** Where the maps' own preferences (dot and pin size) are kept. */
internal fun mapPrefs(context: Context) =
    context.applicationContext.getSharedPreferences("dotwatcher_map", Context.MODE_PRIVATE)

/** The Dot size choice as three tiles, each showing the person's own dot at that size, or their race-number tag
 *  when [raceNumber] is given. */
@Composable
internal fun DotSizePicker(initials: String, raceNumber: String? = null) {
    val context = LocalContext.current
    val density = context.resources.displayMetrics.density
    val spec = PinSpec(
        label = initials.ifBlank { "ME" },
        colorIndex = RunnerColorPalette.CURRENT_USER_INDEX,
        state = PinState.Live,
        satellite = false,
        ringStep = null,
    )
    SizeTiles(
        sizes = MapDotSize.entries,
        selected = MapDotSizeSetting.get(context),
        label = { it.label },
        image = { size ->
            remember(size, spec.label, raceNumber, density) {
                if (raceNumber.isNullOrBlank()) {
                    pinBitmap(spec, density * size.scale)
                } else {
                    val tag = RaceTagSpec(
                        number = raceNumber,
                        colorIndex = RunnerColorPalette.CURRENT_USER_INDEX,
                        offsetX = wholeDp(RaceTagLayout.ALONE.x),
                        offsetY = wholeDp(RaceTagLayout.ALONE.y),
                        stale = false,
                    )
                    raceTagBitmap(tag, density * size.tagScale).bitmap
                }
            }
        },
        onSelect = { MapDotSizeSetting.set(context, it) },
    )
}

/** A row of tiles, one per size, each showing what is drawn at that size; the chosen tile is outlined. No text on
 *  the tiles, as on iOS: the pictures are the labels (TalkBack still reads the names). */
@Composable
internal fun <T> SizeTiles(
    sizes: List<T>,
    selected: T,
    label: (T) -> String,
    image: @Composable (T) -> Bitmap,
    onSelect: (T) -> Unit,
) {
    Row(horizontalArrangement = Arrangement.spacedBy(10.dp)) {
        sizes.forEach { size ->
            val bitmap = image(size)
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
                    .selectable(selected = size == selected, role = Role.RadioButton) { onSelect(size) },
                contentAlignment = Alignment.Center,
            ) {
                Image(bitmap.asImageBitmap(), contentDescription = label(size))
            }
        }
    }
}
