package nz.skelstar.dotwatcher.ui.auth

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

private val FORGOT_EMAIL_PATTERN = Regex("""^[^@\s]+@[^@\s]+\.[^@\s]+$""")

/**
 * "Forgot your password?" (.ai/plans/password-reset.md): one email field. The server answers the same whether or not an
 * account has that address, so this does too. The link in the email opens the DotWatcher web page, where the new password
 * is chosen; then they sign in here with it. [onSubmit] gets a callback with null once it's been asked, or words for what
 * went wrong. Matches iOS's `ForgotPasswordView`.
 */
@Composable
fun ForgotPasswordDialog(
    initialEmail: String,
    onSubmit: (email: String, onDone: (String?) -> Unit) -> Unit,
    onDismiss: () -> Unit,
) {
    var email by remember { mutableStateOf(initialEmail.trim().takeIf { FORGOT_EMAIL_PATTERN.matches(it) }.orEmpty()) }
    var busy by remember { mutableStateOf(false) }
    var error by remember { mutableStateOf<String?>(null) }
    var sent by remember { mutableStateOf(false) }
    val validEmail = FORGOT_EMAIL_PATTERN.matches(email.trim())

    AlertDialog(
        onDismissRequest = { if (!busy) onDismiss() },
        title = { Text(if (sent) "Check your email" else "Reset your password") },
        text = {
            Column(verticalArrangement = Arrangement.spacedBy(12.dp)) {
                if (sent) {
                    Text(
                        "If that email has an account, we've sent a link to it. It works for an hour. " +
                            "Open it, choose a new password, then sign in here with it.",
                    )
                } else {
                    Text(
                        "Enter the email you use for DotWatcher and we'll send you a link.",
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
            if (sent) {
                TextButton(onClick = onDismiss) { Text("Close") }
            } else {
                TextButton(
                    enabled = !busy && validEmail,
                    onClick = {
                        busy = true
                        error = null
                        onSubmit(email.trim()) { failure ->
                            busy = false
                            if (failure == null) sent = true else error = failure
                        }
                    },
                ) { Text(if (busy) "Sending…" else "Send link") }
            }
        },
        dismissButton = {
            if (!sent) TextButton(onClick = onDismiss, enabled = !busy) { Text("Cancel") }
        },
    )
}
