package nz.skelstar.dotwatcher.ui.map

import android.content.ActivityNotFoundException
import android.content.Context
import android.content.Intent
import android.net.Uri
import android.widget.Toast
import androidx.compose.foundation.layout.Column
import androidx.compose.material3.AlertDialog
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.runtime.Composable
import androidx.compose.ui.platform.LocalContext
import java.time.Instant

const val SUPPORT_EMAIL = "dotwatchr@skelstar.io"

/**
 * Block or report someone on the session map or the Go map, as on iOS (`BlockOrReport.swift`). Blocking goes
 * through the server. Reporting opens an email to support with who and where filled in, as the server has no
 * way to send mail (see .ai/plans/app-store-public-release.md, step 4). [userId] is null when the phone doesn't
 * know their account yet: then they can be reported but not blocked. [place] is where they were seen, for the
 * report: "the Go map", "the session …".
 */
@Composable
internal fun BlockOrReportDialog(
    name: String,
    userId: String?,
    place: String,
    blockMessage: String,
    onBlock: (userId: String) -> Unit,
    onDismiss: () -> Unit,
) {
    val context = LocalContext.current
    AlertDialog(
        onDismissRequest = onDismiss,
        title = { Text(name) },
        text = {
            Text(
                if (userId == null) "Report them to DotWatcher by email."
                else "$blockMessage Or report them to DotWatcher by email."
            )
        },
        confirmButton = {
            Column {
                if (userId != null) {
                    TextButton(onClick = {
                        onDismiss()
                        onBlock(userId)
                    }) { Text("Block", color = MaterialTheme.colorScheme.error) }
                }
                TextButton(onClick = {
                    onDismiss()
                    context.sendReport(name, userId, place)
                }) { Text("Report") }
            }
        },
        dismissButton = { TextButton(onClick = onDismiss) { Text("Cancel") } },
    )
}

/** A `mailto:` link to support with who, where and when, and room to say what happened. */
internal fun reportMailto(name: String, userId: String?, place: String, now: Instant = Instant.now()): Uri {
    val body = """
        |What happened?
        |
        |
        |
        |---
        |Name on the map: $name
        |Account: ${userId ?: "unknown"}
        |Seen on: $place
        |Reported at: $now
    """.trimMargin()
    return Uri.parse(
        "mailto:$SUPPORT_EMAIL?subject=${Uri.encode("Report: $name")}&body=${Uri.encode(body)}"
    )
}

private fun Context.sendReport(name: String, userId: String?, place: String) {
    try {
        startActivity(Intent(Intent.ACTION_SENDTO, reportMailto(name, userId, place)))
    } catch (_: ActivityNotFoundException) {
        Toast.makeText(this, "No email app. Write to $SUPPORT_EMAIL.", Toast.LENGTH_LONG).show()
    }
}

/** Blocking failed: the server's reason, or a network error. */
@Composable
internal fun BlockErrorDialog(message: String, onDismiss: () -> Unit) {
    AlertDialog(
        onDismissRequest = onDismiss,
        title = { Text("Couldn't block user") },
        text = { Text(message) },
        confirmButton = { TextButton(onClick = onDismiss) { Text("OK") } },
    )
}
