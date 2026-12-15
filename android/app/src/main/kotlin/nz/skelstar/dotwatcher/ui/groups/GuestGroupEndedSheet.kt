package nz.skelstar.dotwatcher.ui.groups

import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.navigationBarsPadding
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.verticalScroll
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.filled.AddCircle
import androidx.compose.material.icons.filled.Group
import androidx.compose.material.icons.filled.Notifications
import androidx.compose.material.icons.filled.Star
import androidx.compose.material3.AlertDialog
import androidx.compose.material3.Button
import androidx.compose.material3.ExperimentalMaterial3Api
import androidx.compose.material3.Icon
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.ModalBottomSheet
import androidx.compose.material3.OutlinedButton
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.material3.rememberModalBottomSheetState
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.graphics.vector.ImageVector
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.unit.dp
import java.time.OffsetDateTime
import java.time.ZoneId
import java.time.format.DateTimeFormatter

/**
 * A guest's start screen once their group has ended (.ai/plans/scan-and-run.md, "After the race"): it says so, what an
 * account adds, and when their data goes, with Delete my data now and another code. The server stops listing an ended
 * group, which is how the phone knows. Matches iOS's `GuestGroupEnded`.
 */
@OptIn(ExperimentalMaterial3Api::class)
@Composable
fun GuestGroupEndedSheet(
    /** The group's name, when this run of the app saw it; null says "Your group". */
    groupName: String?,
    /** When the group ended (the server's `endsAt`), for the deletion date. */
    endsAt: String?,
    onEnterCode: () -> Unit,
    /** Opens "Make an account" (step 6). */
    onMakeAccount: () -> Unit,
    /** Deletes the guest account; the callback gets words when it fails. */
    onDeleteData: (onError: (String) -> Unit) -> Unit,
    onDismiss: () -> Unit,
) {
    var confirmDelete by remember { mutableStateOf(false) }
    var deleteError by remember { mutableStateOf<String?>(null) }

    ModalBottomSheet(
        onDismissRequest = onDismiss,
        sheetState = rememberModalBottomSheetState(skipPartiallyExpanded = true),
    ) {
        Column(
            modifier = Modifier
                .verticalScroll(rememberScrollState())
                .navigationBarsPadding()
                .padding(horizontal = 28.dp, vertical = 8.dp),
            verticalArrangement = Arrangement.spacedBy(16.dp),
        ) {
            Text("${groupName ?: "Your group"} has ended", style = MaterialTheme.typography.headlineSmall)
            Text("Thanks for joining. An account adds:")
            Column(verticalArrangement = Arrangement.spacedBy(12.dp)) {
                AddsRow(Icons.Default.Group, "Your crew, who see you by name whenever you hold Go.")
                AddsRow(Icons.Default.Notifications, "An alert when someone in your crew starts tracking, while you're tracking too.")
                AddsRow(Icons.Default.AddCircle, "Your own groups, for a club outing or a race, and you pick who sees who.")
                AddsRow(Icons.Default.Star, "Other groups nearby, or with a code.")
            }
            Button(onClick = onMakeAccount, modifier = Modifier.fillMaxWidth()) {
                Text("Make an account")
            }
            OutlinedButton(onClick = onEnterCode, modifier = Modifier.fillMaxWidth()) {
                Text("Join another group")
            }
            TextButton(onClick = { confirmDelete = true }, modifier = Modifier.fillMaxWidth()) {
                Text("Delete my data now", color = MaterialTheme.colorScheme.error)
            }
            deleteError?.let { Text(it, color = MaterialTheme.colorScheme.error) }
            Text(
                deletionLine(endsAt),
                style = MaterialTheme.typography.bodySmall,
                color = MaterialTheme.colorScheme.onSurfaceVariant,
                textAlign = TextAlign.Center,
                modifier = Modifier.fillMaxWidth(),
            )
        }
    }

    if (confirmDelete) {
        AlertDialog(
            onDismissRequest = { confirmDelete = false },
            title = { Text("Delete your data now?") },
            text = { Text("This deletes where you went and your place in the group. This can't be undone.") },
            confirmButton = {
                TextButton(onClick = {
                    confirmDelete = false
                    onDeleteData { deleteError = it }
                }) { Text("Delete", color = MaterialTheme.colorScheme.error) }
            },
            dismissButton = { TextButton(onClick = { confirmDelete = false }) { Text("Cancel") } },
        )
    }
}

@Composable
private fun AddsRow(icon: ImageVector, text: String) {
    Row(horizontalArrangement = Arrangement.spacedBy(12.dp), verticalAlignment = Alignment.Top) {
        Icon(icon, contentDescription = null, tint = MaterialTheme.colorScheme.primary, modifier = Modifier.size(24.dp))
        Text(text)
    }
}

/** "Otherwise your data is deleted on 12 April": 30 days after the group ended. */
internal fun deletionLine(endsAt: String?, zone: ZoneId = ZoneId.systemDefault()): String {
    val ends = endsAt?.let { runCatching { OffsetDateTime.parse(it) }.getOrNull() }
        ?: return "Otherwise your data is deleted 30 days after the group ended."
    val day = ends.plusDays(30).atZoneSameInstant(zone).format(DateTimeFormatter.ofPattern("d MMMM"))
    return "Otherwise your data is deleted on $day."
}
