package nz.skelstar.dotwatcher.ui.session

import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.selection.toggleable
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.ExperimentalMaterial3Api
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.ModalBottomSheet
import androidx.compose.material3.Switch
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.platform.LocalUriHandler
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.unit.dp
import nz.skelstar.dotwatcher.BuildConfig
import nz.skelstar.dotwatcher.location.CrewAlertSettings
import nz.skelstar.dotwatcher.location.GroupsNearbySettings
import nz.skelstar.dotwatcher.ui.map.DotSizePicker
import nz.skelstar.dotwatcher.ui.map.PinSizePicker
import nz.skelstar.dotwatcher.ui.theme.AppearanceMode

internal const val PRIVACY_URL = "https://dot-watcher.skelstar.io/privacy"
internal const val TERMS_URL = "https://dot-watcher.skelstar.io/terms"
internal const val LOCATION_DISCLAIMER = "Location data can be delayed, inaccurate, or unavailable."

/**
 * App preferences, opened from the gear in the start screen's header and the gear on the map rail.
 * Who you are (initials, crew name, blocked users, sign out) lives in [AccountSheet]. Mirrors iOS's
 * `SettingsSheet`, which also has satellite alerts; Android gains those here when it gets them.
 */
@OptIn(ExperimentalMaterial3Api::class)
@Composable
fun SettingsSheet(
    /** Light only for now, as on iOS: the Appearance picker is hidden until dark mode is ready. */
    @Suppress("UNUSED_PARAMETER") appearance: AppearanceMode,
    @Suppress("UNUSED_PARAMETER") onAppearanceChange: (AppearanceMode) -> Unit,
    onDismiss: () -> Unit,
    /** The person's own initials, shown on the Dot size choices. */
    initials: String,
    /** Their number in a group shown by number: the Dot size choices then show their tag instead. */
    raceNumber: String? = null,
    /** Puts the start screen into edit mode. Only from the start screen, for testers; null hides the row. */
    onEditTiles: (() -> Unit)? = null,
    /** Whether this account sees message pins (the "map-pins" feature), and so gets their size. */
    showPinSize: Boolean = false,
    /** A guest account, whose notification switches are disabled. */
    isGuest: Boolean = false,
    /** A guest: opens "Make an account". */
    onMakeAccount: () -> Unit = {},
) {
    val uriHandler = LocalUriHandler.current
    val context = LocalContext.current
    var crewAlerts by remember { mutableStateOf(CrewAlertSettings.isEnabled(context)) }
    var groupsNearby by remember { mutableStateOf(GroupsNearbySettings.isEnabled(context)) }

    ModalBottomSheet(onDismissRequest = onDismiss) {
        Column(
            modifier = Modifier
                .fillMaxWidth()
                .verticalScroll(rememberScrollState())
                .padding(start = 24.dp, end = 24.dp, bottom = 32.dp),
            verticalArrangement = Arrangement.spacedBy(16.dp),
        ) {
            Text("Settings", style = MaterialTheme.typography.titleLarge)

            Text(
                "Appearance",
                style = MaterialTheme.typography.labelLarge,
                color = MaterialTheme.colorScheme.onSurfaceVariant,
            )
            Text("Dot size", style = MaterialTheme.typography.bodyLarge)
            DotSizePicker(initials, raceNumber)
            if (showPinSize) {
                Text("Pin size", style = MaterialTheme.typography.bodyLarge)
                PinSizePicker()
            }

            onEditTiles?.let { edit ->
                TextButton(onClick = edit) { Text("Edit start screen") }
                Text(
                    "Move and resize the start screen's tiles. The layout is kept on this phone.",
                    style = MaterialTheme.typography.bodySmall,
                    color = MaterialTheme.colorScheme.onSurfaceVariant,
                )
            }

            Text(
                "Notifications",
                style = MaterialTheme.typography.labelLarge,
                color = MaterialTheme.colorScheme.onSurfaceVariant,
            )
            // Guests have no crew and aren't told about groups nearby. They see both switches, off and disabled, as a
            // reason to make an account.
            NotificationSwitch(
                label = "Crew alerts",
                description = "While you're tracking, tells you when someone in your crew starts tracking too.".takeUnless { isGuest },
                checked = crewAlerts && !isGuest,
                enabled = !isGuest,
                onCheckedChange = {
                    crewAlerts = it
                    CrewAlertSettings.setEnabled(context, it)
                },
            )
            NotificationSwitch(
                label = "Groups near you",
                description = "Tells you when you reach a group you can join while you're tracking.".takeUnless { isGuest },
                checked = groupsNearby && !isGuest,
                enabled = !isGuest,
                onCheckedChange = {
                    groupsNearby = it
                    GroupsNearbySettings.setEnabled(context, it)
                },
            )
            if (isGuest) {
                Text(
                    "Make an account to turn on Crew alerts and Groups near you. You'll hear when someone in your crew " +
                        "starts tracking, and when you reach a group you can join.",
                    style = MaterialTheme.typography.bodySmall,
                    color = MaterialTheme.colorScheme.onSurfaceVariant,
                )
                TextButton(onClick = onMakeAccount) { Text("Make an account") }
            }

            Text(
                "About",
                style = MaterialTheme.typography.labelLarge,
                color = MaterialTheme.colorScheme.onSurfaceVariant,
            )
            Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                TextButton(onClick = { uriHandler.openUri(PRIVACY_URL) }) { Text("Privacy Policy") }
                TextButton(onClick = { uriHandler.openUri(TERMS_URL) }) { Text("Terms of Use") }
            }
            Row(
                modifier = Modifier.fillMaxWidth(),
                horizontalArrangement = Arrangement.SpaceBetween,
                verticalAlignment = Alignment.CenterVertically,
            ) {
                Text("Version", style = MaterialTheme.typography.bodyLarge)
                Text(
                    "${BuildConfig.VERSION_NAME} (${BuildConfig.VERSION_CODE})",
                    style = MaterialTheme.typography.bodyLarge,
                    color = MaterialTheme.colorScheme.onSurfaceVariant,
                )
            }
            Text(
                LOCATION_DISCLAIMER,
                style = MaterialTheme.typography.bodySmall,
                color = MaterialTheme.colorScheme.onSurfaceVariant,
            )
        }
    }
}

/** A switch row, with what it does underneath. */
@Composable
private fun NotificationSwitch(
    label: String,
    description: String?,
    checked: Boolean,
    enabled: Boolean,
    onCheckedChange: (Boolean) -> Unit,
) {
    Row(
        modifier = Modifier
            .fillMaxWidth()
            .toggleable(value = checked, enabled = enabled, role = Role.Switch, onValueChange = onCheckedChange),
        horizontalArrangement = Arrangement.SpaceBetween,
        verticalAlignment = Alignment.CenterVertically,
    ) {
        Text(
            label,
            style = MaterialTheme.typography.bodyLarge,
            color = MaterialTheme.colorScheme.onSurface.copy(alpha = if (enabled) 1f else 0.38f),
        )
        // The row is the toggle, so the switch itself takes no clicks (one target for TalkBack).
        Switch(checked = checked, onCheckedChange = null, enabled = enabled)
    }
    description?.let {
        Text(it, style = MaterialTheme.typography.bodySmall, color = MaterialTheme.colorScheme.onSurfaceVariant)
    }
}
