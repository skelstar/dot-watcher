package nz.skelstar.dotwatcher.ui.session

import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.text.KeyboardOptions
import androidx.compose.material3.AlertDialog
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.OutlinedTextField
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Modifier
import androidx.compose.ui.text.input.KeyboardType
import androidx.compose.ui.unit.dp

private val ADD_EMAIL_PATTERN = Regex("""^[^@\s]+@[^@\s]+\.[^@\s]+$""")

/**
 * "Add your email" (.ai/plans/password-reset.md), or "Confirm your email" when an address is already on file but not
 * confirmed (an email username is, until its owner opens the link). One tap sends the link. [onSubmit] gets a callback
 * with null once the link is sent, or words for what went wrong. Matches iOS's `AddEmailSheet`.
 */
@Composable
fun AddEmailDialog(
    initialEmail: String,
    onSubmit: (email: String, onDone: (String?) -> Unit) -> Unit,
    onDismiss: () -> Unit,
) {
    var email by remember { mutableStateOf(initialEmail) }
    var busy by remember { mutableStateOf(false) }
    var error by remember { mutableStateOf<String?>(null) }
    var sentTo by remember { mutableStateOf<String?>(null) }
    val validEmail = ADD_EMAIL_PATTERN.matches(email.trim())

    AlertDialog(
        onDismissRequest = { if (!busy) onDismiss() },
        title = {
            Text(
                when {
                    sentTo != null -> "Check your email"
                    initialEmail.isNotBlank() -> "Confirm your email"
                    else -> "Add your email"
                },
            )
        },
        text = {
            Column(verticalArrangement = Arrangement.spacedBy(12.dp)) {
                val sent = sentTo
                if (sent != null) {
                    Text("We've sent a link to $sent. Open it to finish. It works for 24 hours.")
                } else {
                    Text(
                        "So you can reset your password if you forget it.",
                        style = MaterialTheme.typography.bodySmall,
                        color = MaterialTheme.colorScheme.onSurfaceVariant,
                    )
                    OutlinedTextField(
                        value = email,
                        onValueChange = { email = it },
                        label = { Text("Email address") },
                        singleLine = true,
                        isError = email.isNotBlank() && !validEmail,
                        keyboardOptions = KeyboardOptions(keyboardType = KeyboardType.Email),
                        modifier = Modifier.fillMaxWidth(),
                    )
                    error?.let { Text(it, color = MaterialTheme.colorScheme.error) }
                }
            }
        },
        confirmButton = {
            if (sentTo != null) {
                TextButton(onClick = onDismiss) { Text("Close") }
            } else {
                TextButton(
                    enabled = !busy && validEmail,
                    onClick = {
                        busy = true
                        error = null
                        val typed = email.trim()
                        onSubmit(typed) { failure ->
                            busy = false
                            if (failure == null) sentTo = typed else error = failure
                        }
                    },
                ) { Text(if (busy) "Sending…" else "Send confirmation link") }
            }
        },
        dismissButton = {
            if (sentTo == null) TextButton(onClick = onDismiss, enabled = !busy) { Text("Not now") }
        },
    )
}
