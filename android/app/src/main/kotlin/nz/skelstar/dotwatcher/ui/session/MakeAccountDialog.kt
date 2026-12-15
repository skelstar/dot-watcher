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
import androidx.compose.ui.text.input.PasswordVisualTransformation
import androidx.compose.ui.unit.dp
import nz.skelstar.dotwatcher.ui.CodeBoxField

private val EMAIL = Regex("""^[^@\s]+@[^@\s]+\.[^@\s]+$""")

/**
 * A guest makes a full account (.ai/plans/scan-and-run.md, step 6): initials, an email and a password, as Create takes.
 * It's the same account, so their group and what they sent stay theirs, and it's no longer deleted. [onSubmit] gets a
 * callback with null on success (the dialog closes) or words for what went wrong. Matches iOS's `MakeAccountSheet`.
 */
@Composable
fun MakeAccountDialog(
    onSubmit: (email: String, password: String, initials: String, onDone: (String?) -> Unit) -> Unit,
    onDismiss: () -> Unit,
) {
    var initials by remember { mutableStateOf("") }
    var email by remember { mutableStateOf("") }
    var password by remember { mutableStateOf("") }
    var busy by remember { mutableStateOf(false) }
    var error by remember { mutableStateOf<String?>(null) }
    val validEmail = EMAIL.matches(email.trim())

    AlertDialog(
        onDismissRequest = { if (!busy) onDismiss() },
        title = { Text("Make an account") },
        text = {
            Column(verticalArrangement = Arrangement.spacedBy(12.dp)) {
                Text("Your initials", style = MaterialTheme.typography.labelMedium)
                CodeBoxField(value = initials, onValueChange = { initials = it }, length = 2, lettersOnly = true)
                OutlinedTextField(
                    value = email,
                    onValueChange = { email = it },
                    label = { Text("Email address") },
                    singleLine = true,
                    isError = email.isNotBlank() && !validEmail,
                    keyboardOptions = KeyboardOptions(keyboardType = KeyboardType.Email),
                    modifier = Modifier.fillMaxWidth(),
                )
                OutlinedTextField(
                    value = password,
                    onValueChange = { password = it },
                    label = { Text("Password (8 or more characters)") },
                    singleLine = true,
                    visualTransformation = PasswordVisualTransformation(),
                    keyboardOptions = KeyboardOptions(keyboardType = KeyboardType.Password),
                    modifier = Modifier.fillMaxWidth(),
                )
                Text(
                    "You keep your group and where you went, and nothing is deleted after 30 days.",
                    style = MaterialTheme.typography.bodySmall,
                    color = MaterialTheme.colorScheme.onSurfaceVariant,
                )
                error?.let { Text(it, color = MaterialTheme.colorScheme.error) }
            }
        },
        confirmButton = {
            TextButton(
                enabled = !busy && initials.length == 2 && validEmail && password.length >= 8,
                onClick = {
                    busy = true
                    error = null
                    onSubmit(email.trim(), password, initials) { failure ->
                        busy = false
                        if (failure == null) onDismiss() else error = failure
                    }
                },
            ) { Text(if (busy) "Making…" else "Make account") }
        },
        dismissButton = { TextButton(onClick = onDismiss, enabled = !busy) { Text("Cancel") } },
    )
}
